// Lo mismo que src/Punkartuchera.Relay.Contracts (MatchCode y RelayProtocol) en la app.
// Si cambia algo aquí, cámbialo también allí.

/** Sin las letras y números que se confunden al leerlos (0/O, 1/I/L, U/V). */
export const CODE_ALPHABET = "ABCDEFGHJKMNPQRSTWXYZ23456789";
export const CODE_LENGTH = 6;

/** Tiempo que espera una partida a que entre el rival. */
export const OPEN_FOR_MS = 30 * 60 * 1000;

/** Duración máxima de una partida desde que entra el rival. */
export const PLAY_FOR_MS = 12 * 60 * 60 * 1000;

/** Cabe una foto reducida de un miembro (unos 20 KB en base64); la banda en formato QR ocupa como mucho 2400 caracteres. */
export const MAX_MESSAGE_BYTES = 32 * 1024;

/** Mensajes por minuto que puede mandar un jugador. */
export const MESSAGES_PER_MINUTE = 90;

/** Tipos que puede mandar un jugador. "bye" solo lo manda el relé al salir el rival. */
export const CLIENT_MESSAGE_TYPES: ReadonlySet<string> = new Set(["hello", "status", "round", "photo", "mission", "ready"]);

/** Subprotocolo del WebSocket. La llave del jugador va como segundo subprotocolo. */
export const SUBPROTOCOL = "punkartuchera";

/** Primer mensaje del relé al aceptar la conexión. */
export const READY = '{"type":"ready"}';
export const BYE = '{"type":"bye"}';

/** Latido: el relé contesta sin despertar al Durable Object. */
export const PING = "ping";
export const PONG = "pong";

/** Códigos de cierre del WebSocket. */
export const CLOSE_REJECTED = 4401; // la llave no vale o la partida ya no existe
export const CLOSE_ENDED = 4410; // la partida se ha cerrado o ha caducado
export const CLOSE_REPLACED = 4409; // el mismo jugador ha abierto otra conexión

/** Pasa a mayúsculas y quita espacios y guiones. Devuelve null si no puede ser un código. */
export function normalizeCode(input: string | null | undefined): string | null {
  if (!input || input.length > 20) {
    return null;
  }

  const code = input.replace(/[ -]/g, "").toUpperCase();
  if (code.length !== CODE_LENGTH) {
    return null;
  }

  for (const c of code) {
    if (!CODE_ALPHABET.includes(c)) {
      return null;
    }
  }

  return code;
}

/**
 * Un objeto JSON con "type" de los que puede mandar un jugador y como mucho 8 niveles.
 * El resto del contenido es cosa de la app.
 */
export function isAllowedMessage(text: string): boolean {
  let value: unknown;
  try {
    value = JSON.parse(text);
  } catch {
    return false;
  }

  if (!isPlainObject(value) || typeof value.type !== "string" || !CLIENT_MESSAGE_TYPES.has(value.type)) {
    return false;
  }

  return depth(value) <= 8;
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function depth(root: unknown): number {
  let max = 0;
  const pending: Array<[unknown, number]> = [[root, 1]];
  while (pending.length > 0) {
    const [value, level] = pending.pop()!;
    if (typeof value !== "object" || value === null) {
      continue;
    }

    max = Math.max(max, level);
    for (const child of Object.values(value)) {
      pending.push([child, level + 1]);
    }
  }

  return max;
}
