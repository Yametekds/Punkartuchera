// Almacén clave-valor de texto sobre IndexedDB.
// Cada almacén guarda registros { key, value } donde value es siempre un string.

const DB_NAME = 'punkartuchera';
const DB_VERSION = 5;
const STORES = ['bands', 'photos', 'matches', 'tournaments', 'campaigns', 'terrain'];

let dbPromise;
let protectAsked = false;

// Pide al navegador que no borre los datos cuando falte espacio. Se pide al guardar algo, una vez
// por visita y solo si aún no están protegidos; si no se puede, todo sigue igual.
async function protectOnce() {
    if (protectAsked) {
        return;
    }
    protectAsked = true;
    try {
        const storage = navigator.storage;
        if (storage?.persist && !(await storage.persisted?.())) {
            await storage.persist();
        }
    } catch {
        // Sin protección, los datos se guardan igual.
    }
}

function openDb() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open(DB_NAME, DB_VERSION);
        request.onupgradeneeded = () => {
            const db = request.result;
            for (const name of STORES) {
                if (!db.objectStoreNames.contains(name)) {
                    db.createObjectStore(name, { keyPath: 'key' });
                }
            }
        };
        request.onsuccess = () => {
            const database = request.result;
            // Otra pestaña abre una versión nueva: se suelta esta conexión para no bloquearla
            // y la siguiente operación vuelve a abrir la base de datos.
            database.onversionchange = () => {
                database.close();
                dbPromise = null;
            };
            resolve(database);
        };
        request.onerror = () => {
            dbPromise = null;
            reject(request.error);
        };
        request.onblocked = () => console.warn('punkDb: otra pestaña de la app tiene abierta una versión anterior de los datos.');
    });
}

function db() {
    dbPromise ??= openDb();
    return dbPromise;
}

async function run(store, mode, action) {
    const database = await db();
    return new Promise((resolve, reject) => {
        const tx = database.transaction(store, mode);
        const request = action(tx.objectStore(store));
        tx.oncomplete = () => resolve(request.result);
        tx.onerror = () => reject(tx.error);
        tx.onabort = () => reject(tx.error);
    });
}

export async function getAll(store) {
    const records = await run(store, 'readonly', s => s.getAll());
    return records.map(r => r.value);
}

export async function get(store, key) {
    const record = await run(store, 'readonly', s => s.get(key));
    return record ? record.value : null;
}

export async function put(store, key, value) {
    await run(store, 'readwrite', s => s.put({ key, value }));
    protectOnce();
}

export async function remove(store, key) {
    await run(store, 'readwrite', s => s.delete(key));
}
