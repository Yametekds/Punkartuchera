// Arranque de la app. Primero Blazor y, cuando ya está en marcha, el service worker: así lo que
// este guarda para usar sin conexión no compite con la primera carga. Si el arranque falla (sin
// conexión, una descarga cortada...), la plancha de carga lo dice y ofrece reintentar en lugar de
// quedarse cargando para siempre.
(function () {
    // El navegador avisa de que la app se puede instalar en cualquier momento, a veces antes de que
    // Blazor arranque: se guarda el aviso para que la app ofrezca instalarla con su propio botón.
    window.addEventListener('beforeinstallprompt', function (event) {
        event.preventDefault();
        window.punkInstallPrompt = event;
        window.dispatchEvent(new Event('punk-install-change'));
    });
    window.addEventListener('appinstalled', function () {
        window.punkInstallPrompt = null;
        window.dispatchEvent(new Event('punk-install-change'));
    });

    // Del 25 de diciembre al 6 de enero la plancha de carga sale con el logo navideño.
    var today = new Date();
    var month = today.getMonth() + 1, day = today.getDate();
    if ((month === 12 && day >= 25) || (month === 1 && day <= 6)) {
        var bootLogo = document.querySelector('.boot__logo');
        if (bootLogo) bootLogo.src = bootLogo.src.replace('.svg', '-navidad.svg');
    }

    function showError(error) {
        console.error(error);
        var boot = document.querySelector('.boot');
        if (!boot || boot.classList.contains('boot--failed')) return;
        boot.classList.add('boot--failed');
        boot.querySelector('.boot__retry').addEventListener('click', retry);
    }

    // Reintentar borra la copia sin conexión (service worker y sus cachés) por si es lo que falla:
    // las bandas, partidas y ajustes están en localStorage e IndexedDB y no se tocan.
    function retry() {
        var cleanup = [];
        if ('serviceWorker' in navigator) {
            cleanup.push(navigator.serviceWorker.getRegistrations().then(function (registrations) {
                return Promise.all(registrations.map(function (registration) { return registration.unregister(); }));
            }));
        }
        if ('caches' in window) {
            cleanup.push(caches.keys().then(function (keys) {
                return Promise.all(keys.map(function (key) { return caches.delete(key); }));
            }));
        }
        Promise.all(cleanup).catch(console.error).then(function () { location.reload(); });
    }

    // Blazor no rechaza la promesa de start() si falla una descarga: el error sale suelto.
    function onBootError(event) {
        showError(event.reason || event.error);
    }

    function started() {
        window.removeEventListener('error', onBootError);
        window.removeEventListener('unhandledrejection', onBootError);
        if ('serviceWorker' in navigator) {
            navigator.serviceWorker.register('service-worker.js', { updateViaCache: 'none' }).catch(console.error);
            // Con la app ya en marcha, el service worker descarga el resto para usarla sin conexión
            // (salvo con el ahorro de datos del navegador puesto).
            var saveData = navigator.connection && navigator.connection.saveData;
            if (!saveData) {
                navigator.serviceWorker.ready.then(function (registration) {
                    if (registration.active) registration.active.postMessage('warmMedia');
                }).catch(console.error);
            }
        }
    }

    if (!window.Blazor) {
        showError(new Error('No se ha podido descargar blazor.webassembly.js.'));
        return;
    }

    window.addEventListener('error', onBootError);
    window.addEventListener('unhandledrejection', onBootError);
    Blazor.start().then(started, showError);
})();
