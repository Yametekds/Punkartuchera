// Arranque de la app. Primero Blazor y, cuando ya está en marcha, el service worker: así lo que
// este guarda para usar sin conexión no compite con la primera carga. Si el arranque falla (sin
// conexión, una descarga cortada...), la plancha de carga lo dice y ofrece reintentar en lugar de
// quedarse cargando para siempre.
(function () {
    function showError(error) {
        console.error(error);
        var boot = document.querySelector('.boot');
        if (!boot || boot.classList.contains('boot--failed')) return;
        boot.classList.add('boot--failed');
        boot.querySelector('.boot__retry').addEventListener('click', function () { location.reload(); });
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
