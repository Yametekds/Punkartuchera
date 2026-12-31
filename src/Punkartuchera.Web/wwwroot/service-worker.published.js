// Service worker de la app publicada. Ver https://aka.ms/blazor-offline-considerations
//
// - Al instalar guarda solo lo que hace falta para arrancar sin conexión (la "carcasa"): el
//   runtime, el código, los estilos, las fuentes de siempre, el logo y las texturas.
// - Lo demás (fotos de misiones y tutoriales, emblemas, fuentes del PDF y de accesibilidad, el
//   lector de QR...) se descarga después en segundo plano, cuando la app ya está en marcha, y lo
//   que se use antes se guarda la primera vez. Si se corta, sigue en el siguiente arranque.
// - Las fotos oficiales de las miniaturas (de la tienda) se guardan la primera vez que se ven.
// - Una versión nueva se queda esperando hasta que la app la pide (aviso de «Recargar»).

self.importScripts('./service-worker-assets.js');
self.addEventListener('install', event => event.waitUntil(onInstall()));
self.addEventListener('activate', event => event.waitUntil(onActivate()));
self.addEventListener('fetch', event => {
    const url = new URL(event.request.url);
    if (url.origin !== self.location.origin) {
        // De otras webs solo se guardan las fotos oficiales; lo demás va directo.
        if (event.request.method === 'GET' && officialPhotoHosts.includes(url.hostname)) {
            event.respondWith(fromPhotos(event));
        }
        return;
    }
    event.respondWith(onFetch(event));
});
self.addEventListener('message', event => {
    if (event.data === 'skipWaiting') self.skipWaiting();
    if (event.data === 'warmMedia') event.waitUntil(warmMedia());
});

const shellCachePrefix = 'offline-cache-';
const shellCacheName = `${shellCachePrefix}${self.assetsManifest.version}`;
const mediaCacheName = 'media-cache';
const photosCacheName = 'photos-cache';
const officialPhotoHosts = ['www.badrollgames.com', 'badrollgames.com'];
// Tope de fotos oficiales guardadas; al pasarse se quitan las más antiguas.
const maxPhotos = 120;

const shellInclude = [
    /^_framework\//,
    /\.(html|css|json|webmanifest)$/,
    /\.js$/,
    /^_content\/Punkartuchera\.UI\/fonts\/(sora-latin|black-ops-one|wellfleet|permanent-marker)[^/]*\.woff2$/,
    /^_content\/Punkartuchera\.UI\/img\/(logo|tex)\//,
    /^(favicon|icon-|apple-touch-icon)/,
];
// Página con la que se abre cualquier ruta de la app. Al publicar, carcasa.html es una copia del
// index.html: Cloudflare Pages redirige /index.html a /, y en / sirve la portada prerenderizada,
// que no es el index.html y no cuadra con su huella. Sin la copia (en local) se usa el index.html.
const hasShellCopy = self.assetsManifest.assets.some(asset => asset.url === 'carcasa.html');
const shellPage = hasShellCopy ? 'carcasa.html' : 'index.html';
const shellExclude = [
    /^service-worker\.js$/,
    /\/vendor\//,
    hasShellCopy ? /^index\.html$/ : /^carcasa\.html$/,
];

// Lo que se descarga en segundo plano: todo lo que no va en la carcasa salvo licencias, la imagen
// para redes sociales, que la app no usa, y las páginas de los documentos de las misiones, que pesan
// mucho y se guardan solo las que se abren.
const warmExclude = [/\.txt$/, /^og-image\./, /\.html$/, /\/img\/misiones\/paginas\//];

// La base es el ámbito del service worker, así funciona también en un subdirectorio (GitHub Pages).
const baseUrl = new URL(self.registration.scope);
const indexUrl = new URL(shellPage, baseUrl).href;

// Huella (hash de integridad) de cada archivo publicado, por su dirección completa.
const hashes = new Map(self.assetsManifest.assets.map(asset => [new URL(asset.url, baseUrl).href, asset.hash]));
const shellUrls = new Set(self.assetsManifest.assets
    .filter(asset => shellInclude.some(pattern => pattern.test(asset.url)))
    .filter(asset => !shellExclude.some(pattern => pattern.test(asset.url)))
    .map(asset => new URL(asset.url, baseUrl).href));

async function onInstall() {
    // 'no-cache' revalida con el servidor: si el navegador ya tiene el archivo (la app acaba de
    // arrancar con él), la respuesta es un 304 sin contenido y no se descarga dos veces.
    const requests = [...shellUrls].map(url => new Request(url, { integrity: hashes.get(url), cache: 'no-cache' }));
    const cache = await caches.open(shellCacheName);
    await cache.addAll(requests);
}

async function onActivate() {
    const keys = await caches.keys();
    await Promise.all(keys
        .filter(key => key.startsWith(shellCachePrefix) && key !== shellCacheName)
        .map(key => caches.delete(key)));
    await pruneMedia();
    await self.clients.claim();
}

// Descarga en segundo plano, de una en una, lo que aún no esté guardado. Se llama al arrancar la app.
let warming = null;
function warmMedia() {
    warming ??= (async () => {
        const cache = await caches.open(mediaCacheName);
        const saved = new Set((await cache.keys()).map(request => request.url));
        const pending = [...hashes]
            .filter(([url]) => !shellUrls.has(url) && url !== indexUrl)
            .filter(([url]) => !warmExclude.some(pattern => pattern.test(url.slice(baseUrl.href.length))))
            .filter(([url, hash]) => !saved.has(mediaKey(url, hash)));
        for (const [url, hash] of pending) {
            try {
                const response = await fetch(new Request(url, { integrity: hash }));
                if (response.ok) await cache.put(mediaKey(url, hash), response);
            } catch {
                // Sin conexión o cortado: se intenta en el siguiente arranque.
            }
        }
    })().finally(() => { warming = null; });
    return warming;
}

// Fotos oficiales: la copia guardada si la hay; si no, la de la red, que se guarda para la próxima.
// Se pide con CORS si la tienda lo permite (la copia ocupa lo que pesa); si no, sin CORS.
async function fromPhotos(event) {
    const request = event.request;
    try {
        const cache = await caches.open(photosCacheName);
        const cached = await cache.match(request.url);
        if (cached) return cached;

        let response;
        try {
            response = await fetch(new Request(request.url, { mode: 'cors', credentials: 'omit', referrerPolicy: 'no-referrer' }));
        } catch {
            response = await fetch(new Request(request.url, { mode: 'no-cors', credentials: 'omit', referrerPolicy: 'no-referrer' }));
        }
        if (response.ok || response.type === 'opaque') {
            event.waitUntil(cache.put(request.url, response.clone()).then(() => trimPhotos(cache)).catch(() => {}));
        }
        return response;
    } catch {
        return fetch(request);
    }
}

async function trimPhotos(cache) {
    const keys = await cache.keys();
    await Promise.all(keys.slice(0, Math.max(0, keys.length - maxPhotos)).map(key => cache.delete(key)));
}

// Quita de la caché bajo demanda lo que ya no existe o ha cambiado en esta versión.
async function pruneMedia() {
    const cache = await caches.open(mediaCacheName);
    const current = new Set([...hashes].map(([url, hash]) => mediaKey(url, hash)));
    const stale = (await cache.keys()).filter(request => !current.has(request.url));
    await Promise.all(stale.map(request => cache.delete(request)));
}

async function onFetch(event) {
    const request = event.request;
    if (request.method !== 'GET') return fetch(request);

    // Cualquier ruta de la app (/reglas, /bandas/...) se abre con el index.html guardado.
    if (request.mode === 'navigate' && !hashes.has(request.url)) {
        return (await fromShell(indexUrl)) ?? fetch(request);
    }

    if (shellUrls.has(request.url)) {
        return (await fromShell(request.url)) ?? fetch(request);
    }

    const hash = hashes.get(request.url);
    return hash ? fromMedia(event, hash) : fetch(request);
}

async function fromShell(url) {
    const cache = await caches.open(shellCacheName);
    return servable(await cache.match(url));
}

async function fromMedia(event, hash) {
    const request = event.request;
    const key = mediaKey(request.url, hash);
    try {
        const cache = await caches.open(mediaCacheName);
        const cached = await cache.match(key);
        if (cached?.ok) return cached;

        // Con la huella, el navegador rechaza una copia que no sea la de esta versión.
        const response = await fetch(new Request(request.url, { integrity: hash }));
        // Se guarda aparte, sin hacer esperar a la página: si la caché falla o va lenta
        // (móvil sin espacio, por ejemplo), la imagen sale igual.
        if (response.ok) event.waitUntil(cache.put(key, response.clone()).catch(() => {}));
        return response;
    } catch {
        return fetch(request);
    }
}

// La huella va en la clave: al cambiar un archivo, la copia vieja deja de coincidir.
function mediaKey(url, hash) {
    return `${url}?v=${encodeURIComponent(hash)}`;
}

// Cloudflare Pages quita el .html de la dirección (carcasa.html → carcasa), así que la copia
// guardada viene de una redirección. El navegador no acepta una respuesta redirigida para abrir una página:
// se sirve una copia limpia con el mismo contenido.
function servable(response) {
    if (!response?.redirected) return response;
    return new Response(response.body, {
        status: response.status,
        statusText: response.statusText,
        headers: response.headers,
    });
}
