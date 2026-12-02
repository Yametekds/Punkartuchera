// Instalar la app. En Android y escritorio, boot.js guarda el aviso del navegador
// (beforeinstallprompt) y aquí se lanza su ventana de instalación. En iPhone y iPad no hay aviso:
// se instala a mano desde Compartir.

export function state() {
    const standalone = window.matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
    const ios = /iPad|iPhone|iPod/.test(navigator.userAgent)
        || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
    return { standalone, canPrompt: !!window.punkInstallPrompt, ios };
}

let listener = null;

export function watch(dotnet) {
    unwatch();
    listener = () => dotnet.invokeMethodAsync('OnInstallChanged', state());
    window.addEventListener('punk-install-change', listener);
}

export function unwatch() {
    if (listener) window.removeEventListener('punk-install-change', listener);
    listener = null;
}

// Devuelve 'accepted', 'dismissed' o 'unavailable'. El aviso del navegador solo sirve una vez.
export async function prompt() {
    const event = window.punkInstallPrompt;
    if (!event) return 'unavailable';
    window.punkInstallPrompt = null;
    await event.prompt();
    const choice = await event.userChoice;
    window.dispatchEvent(new Event('punk-install-change'));
    return choice.outcome;
}
