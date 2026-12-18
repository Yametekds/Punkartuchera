// Ubicación aproximada para el buscador de jugadores. Se pide solo al pulsar el botón,
// sin alta precisión, y las coordenadas no se guardan en ningún sitio.

export function locate() {
    return new Promise(resolve => {
        if (!('geolocation' in navigator)) {
            resolve({ error: 'unsupported' });
            return;
        }

        navigator.geolocation.getCurrentPosition(
            p => resolve({ latitude: p.coords.latitude, longitude: p.coords.longitude }),
            e => resolve({ error: e.code === 1 ? 'denied' : 'unavailable' }),
            { enableHighAccuracy: false, timeout: 15000, maximumAge: 600000 });
    });
}
