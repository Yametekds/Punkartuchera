// Perfil del jugador (nickname, tamaño de letra y tipografía) en localStorage.
// Se usa localStorage y no IndexedDB porque el index.html lo lee de forma síncrona al arrancar,
// así la letra elegida ya está puesta antes de que se pinte nada.

const KEY = 'punkartuchera.user';

export function load() {
    try {
        return localStorage.getItem(KEY);
    } catch {
        return null;
    }
}

export function save(json) {
    try {
        localStorage.setItem(KEY, json);
        return true;
    } catch {
        return false;
    }
}

// Aplica el tamaño (porcentaje) y la tipografía a toda la página.
export function apply(scale, font) {
    const root = document.documentElement;
    root.style.fontSize = scale === 100 ? '' : scale + '%';
    if (font && font !== 'punk') {
        root.dataset.font = font;
    } else {
        delete root.dataset.font;
    }
}

// Marcas sueltas de este navegador, como un aviso que el jugador ya ha cerrado.
export function hasFlag(name) {
    try {
        return localStorage.getItem('punkartuchera.flag.' + name) === '1';
    } catch {
        return false;
    }
}

export function setFlag(name) {
    try {
        localStorage.setItem('punkartuchera.flag.' + name, '1');
    } catch {
        // Sin localStorage el aviso vuelve a salir la próxima vez; no pasa nada más.
    }
}

// Valores sueltos de este navegador, como la fecha hasta la que no se repite un aviso.
export function getValue(name) {
    try {
        return localStorage.getItem('punkartuchera.flag.' + name);
    } catch {
        return null;
    }
}

export function setValue(name, value) {
    try {
        localStorage.setItem('punkartuchera.flag.' + name, value);
    } catch {
        // Sin localStorage el aviso vuelve a salir la próxima vez; no pasa nada más.
    }
}
