// Service worker de la app publicada. Ver https://aka.ms/blazor-offline-considerations
//
// - Al instalar guarda solo lo que hace falta para arrancar sin conexión (la "carcasa"): el
//   runtime, el código, los estilos, las fuentes de siempre, el logo y las texturas.
// - Lo demás (fotos de misiones y tutoriales, fuentes de accesibilidad, el lector de QR...) se
//   guarda la primera vez que se usa y desde entonces sale de la caché.
// - Una versión nueva se queda esperando hasta que la app la pide (aviso de «Recargar»).

self.importScripts('./service-worker-assets.js');
self.addEventListener('install', event => event.waitUntil(onInstall()));
self.addEventListener('activate', event => event.waitUntil(onActivate()));
self.addEventListener('fetch', event => {
    // Lo de otras webs (las fotos de la tienda oficial) va directo: el service worker no lo toca.
    if (new URL(event.request.url).origin !== self.location.origin) return;
    event.respondWith(onFetch(event));
});
self.addEventListener('message', event => {
    if (event.data === 'skipWaiting') self.skipWaiting();
});

const shellCachePrefix = 'offline-cache-';
const shellCacheName = `${shellCachePrefix}${self.assetsManifest.version}`;
const mediaCacheName = 'media-cache';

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
