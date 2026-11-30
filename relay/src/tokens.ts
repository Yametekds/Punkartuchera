import { CODE_ALPHABET, CODE_LENGTH } from "./protocol";

const encoder = new TextEncoder();

/** Código nuevo con un generador criptográfico, sin sesgo hacia ningún carácter. */
export function newCode(): string {
  const limit = 256 - (256 % CODE_ALPHABET.length);
  let code = "";
  while (code.length < CODE_LENGTH) {
    for (const byte of crypto.getRandomValues(new Uint8Array(CODE_LENGTH * 2))) {
      if (byte < limit && code.length < CODE_LENGTH) {
        code += CODE_ALPHABET[byte % CODE_ALPHABET.length];
      }
    }
  }

  return code;
}

/**
 * Llave de jugador: 32 bytes aleatorios (256 bits) en Base64 apto para URL.
 * Se guarda solo su SHA-256. Con tanta entropía no hace falta sal ni un hash lento.
 */
export function newToken(): string {
  return base64Url(crypto.getRandomValues(new Uint8Array(32)));
}

/** Identificador público del jugador. No da acceso a nada por sí solo. */
export function newPlayerId(): string {
  return base64Url(crypto.getRandomValues(new Uint8Array(16)));
}

export async function hashToken(token: string): Promise<string> {
  const digest = await crypto.subtle.digest("SHA-256", encoder.encode(token));
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

/** Compara en tiempo constante, para que lo que tarda la respuesta no revele cuánto coincide. */
export function sameHash(a: string, b: string | undefined): boolean {
  if (b === undefined || a.length !== b.length) {
    return false;
  }

  return crypto.subtle.timingSafeEqual(encoder.encode(a), encoder.encode(b));
}

function base64Url(bytes: Uint8Array): string {
  return btoa(String.fromCharCode(...bytes)).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
}
