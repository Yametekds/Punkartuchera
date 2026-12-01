// Versiones nuevas de la app. El service worker de una versión nueva se queda esperando y aquí se
// avisa a la app para que ofrezca recargar; al aceptar, toma el relevo y la página se recarga.
// Con la app abierta mucho rato (instalada en el móvil), se vuelve a mirar al volver a ella.

const CHECK_EVERY_MS = 30 * 60 * 1000;

let waiting = null;

export async function watch(dotnet) {
    if (!('serviceWorker' in navigator)) return;

    const registration = await navigator.serviceWorker.ready;
    const offer = worker => {
        // Sin controlador es la primera instalación: no hay versión anterior que sustituir.
        if (!navigator.serviceWorker.controller) return;
        waiting = worker;
        dotnet.invokeMethodAsync('OnUpdateReady');
    };
    const track = worker => worker?.addEventListener('statechange', () => {
        if (worker.state === 'installed') offer(worker);
    });

    if (registration.waiting) offer(registration.waiting);
    track(registration.installing);
    registration.addEventListener('updatefound', () => track(registration.installing));

    let lastCheck = Date.now();
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState !== 'visible' || Date.now() - lastCheck < CHECK_EVERY_MS) return;
        lastCheck = Date.now();
        registration.update().catch(() => { });
    });
}

export function apply() {
    if (!waiting) {
        location.reload();
        return;
    }
    navigator.serviceWorker.addEventListener('controllerchange', () => location.reload(), { once: true });
    waiting.postMessage('skipWaiting');
}
