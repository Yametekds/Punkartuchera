import { DurableObject } from "cloudflare:workers";
import {
  BYE,
  CLOSE_ENDED,
  CLOSE_REJECTED,
  CLOSE_REPLACED,
  MAX_MESSAGE_BYTES,
  MESSAGES_PER_MINUTE,
  OPEN_FOR_MS,
  PING,
  PLAY_FOR_MS,
  PONG,
  READY,
  SUBPROTOCOL,
  isAllowedMessage,
} from "./protocol";
import { hashToken, newPlayerId, newToken, sameHash } from "./tokens";

/**
 * Una partida guardada en el relé. No contiene nada del juego: solo quién puede hablar con quién
 * y hasta cuándo. Las llaves se guardan como huella SHA-256, nunca en claro.
 */
interface MatchRecord {
  code: string;
  hostId: string;
  hostHash: string;
  guestId?: string;
  guestHash?: string;
  createdAt: number;
  expiresAt: number;
}

/** Lo que el relé devuelve al crear una partida o entrar en ella (RelayTicket en la app). */
export interface Ticket {
  code: string;
  playerId: string;
  token: string;
  host: boolean;
  expiresAt: string;
}

/** Lo que va pegado a cada WebSocket y sobrevive a la hibernación. */
interface SocketState {
  playerId: string;
  windowStart: number;
  count: number;
}

const RECORD_KEY = "match";

/**
 * Un Durable Object por código de partida. Cloudflare garantiza que solo hay una instancia
 * de cada uno y que atiende las peticiones de una en una, así que dos rivales que entran
 * a la vez no pueden colarse los dos.
 *
 * Los WebSocket usan la API de hibernación: con los dos jugadores conectados pero sin mandar
 * nada, el objeto se descarga de memoria y no cuenta tiempo. El latido (ping/pong) lo contesta
 * Cloudflare sin despertarlo.
 */
export class MatchRoom extends DurableObject<Env> {
  private record: MatchRecord | null | undefined;

  constructor(ctx: DurableObjectState, env: Env) {
    super(ctx, env);
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair(PING, PONG));
  }

  /** Crea la partida. Devuelve null si el código ya está en uso (muy raro). */
  async create(code: string): Promise<Ticket | null> {
    const now = Date.now();
    if (await this.load(now)) {
      return null;
    }

    const token = newToken();
    const record: MatchRecord = {
      code,
      hostId: newPlayerId(),
      hostHash: await hashToken(token),
      createdAt: now,
      expiresAt: now + OPEN_FOR_MS,
    };

    await this.save(record);
    return { code, playerId: record.hostId, token, host: true, expiresAt: new Date(record.expiresAt).toISOString() };
  }

  /**
   * Entra como rival. Devuelve null si la partida no existe, ha caducado o ya tiene rival:
   * los tres casos responden igual para no dar pistas a quien pruebe códigos.
   */
  async join(): Promise<Ticket | null> {
    const now = Date.now();
    const record = await this.load(now);
    if (!record || record.guestId) {
      return null;
    }

    const token = newToken();
    record.guestId = newPlayerId();
    record.guestHash = await hashToken(token);
    record.expiresAt = now + PLAY_FOR_MS;
    await this.save(record);
    return { code: record.code, playerId: record.guestId, token, host: false, expiresAt: new Date(record.expiresAt).toISOString() };
  }

  /** Cierra la partida para los dos y avisa al rival. Devuelve false si la llave no vale. */
  async leave(token: string): Promise<boolean> {
    const record = await this.load(Date.now());
    const playerId = record && (await this.authenticate(record, token));
    if (!record || !playerId) {
      return false;
    }

    const opponent = opponentOf(record, playerId);
    for (const ws of opponent ? this.ctx.getWebSockets(opponent) : []) {
      trySend(ws, BYE);
    }

    await this.end("Partida cerrada");
    return true;
  }

  /** Conexión WebSocket de un jugador. La llave llega como segundo subprotocolo. */
  override async fetch(request: Request): Promise<Response> {
    const offered = (request.headers.get("Sec-WebSocket-Protocol") ?? "").split(",").map((p) => p.trim());
    const token = offered[0] === SUBPROTOCOL ? offered[1] : undefined;
    const record = await this.load(Date.now());
    const playerId = record && token ? await this.authenticate(record, token) : null;

    const [client, server] = Object.values(new WebSocketPair()) as [WebSocket, WebSocket];
    const headers = { "Sec-WebSocket-Protocol": SUBPROTOCOL };

    if (!playerId) {
      // Se acepta y se cierra con un código propio: el navegador no deja leer el estado HTTP
      // de un WebSocket rechazado, y la app tiene que distinguir "partida cerrada" de "sin red".
      server.accept();
      server.close(CLOSE_REJECTED, "Partida desconocida");
      return new Response(null, { status: 101, webSocket: client, headers });
    }

    // Una sola conexión por jugador: la nueva sustituye a la anterior.
    for (const old of this.ctx.getWebSockets(playerId)) {
      tryClose(old, CLOSE_REPLACED, "Otra conexión");
    }

    this.ctx.acceptWebSocket(server, [playerId]);
    server.serializeAttachment({ playerId, windowStart: Date.now(), count: 0 } satisfies SocketState);
    server.send(READY);
    return new Response(null, { status: 101, webSocket: client, headers });
  }

  override async webSocketMessage(ws: WebSocket, message: string | ArrayBuffer): Promise<void> {
    const record = await this.load(Date.now());
    if (!record) {
      tryClose(ws, CLOSE_ENDED, "Partida cerrada");
      return;
    }

    // Lo que no cumpla se descarta sin más: la app ya valida lo que manda.
    if (typeof message !== "string" || byteLength(message, MAX_MESSAGE_BYTES) > MAX_MESSAGE_BYTES || !withinLimit(ws)) {
      return;
    }

    if (!isAllowedMessage(message)) {
      return;
    }

    const state = ws.deserializeAttachment() as SocketState;
    const opponent = opponentOf(record, state.playerId);
    for (const peer of opponent ? this.ctx.getWebSockets(opponent) : []) {
      trySend(peer, message);
    }
  }

  override async webSocketClose(ws: WebSocket, code: number, reason: string): Promise<void> {
    tryClose(ws, code, reason);
  }

  override async alarm(): Promise<void> {
    const record = await this.load(Date.now());
    if (record) {
      // La caducidad cambió (entró el rival): se vuelve a programar.
      await this.ctx.storage.setAlarm(record.expiresAt);
    } else {
      await this.end("Partida caducada");
    }
  }

  /** Carga la partida y la borra si ha caducado. */
  private async load(now: number): Promise<MatchRecord | null> {
    if (this.record === undefined) {
      this.record = (await this.ctx.storage.get<MatchRecord>(RECORD_KEY)) ?? null;
    }

    if (this.record && this.record.expiresAt <= now) {
      await this.end("Partida caducada");
    }

    return this.record;
  }

  private async save(record: MatchRecord): Promise<void> {
    this.record = record;
    await this.ctx.storage.put(RECORD_KEY, record);
    await this.ctx.storage.setAlarm(record.expiresAt);
  }

  /** Borra la partida y cierra todas sus conexiones. */
  private async end(reason: string): Promise<void> {
    this.record = null;
    for (const ws of this.ctx.getWebSockets()) {
      tryClose(ws, CLOSE_ENDED, reason);
    }

    await this.ctx.storage.deleteAlarm();
    await this.ctx.storage.deleteAll();
  }

  /** Id del jugador dueño de la llave, o null. Compara las dos huellas siempre, para tardar lo mismo. */
  private async authenticate(record: MatchRecord, token: string): Promise<string | null> {
    if (token.length === 0 || token.length > 100) {
      return null;
    }

    const hash = await hashToken(token);
    const isHost = sameHash(hash, record.hostHash);
    const isGuest = sameHash(hash, record.guestHash);
    return isHost ? record.hostId : isGuest ? record.guestId! : null;
  }
}

function opponentOf(record: MatchRecord, playerId: string): string | undefined {
  return playerId === record.hostId ? record.guestId : playerId === record.guestId ? record.hostId : undefined;
}

/** Lo que va pegado a cada WebSocket para contar sus mensajes por minuto. */
export interface RateState {
  windowStart: number;
  count: number;
}

/** Ventana fija de un minuto por conexión. */
export function withinLimit(ws: WebSocket): boolean {
  const state = ws.deserializeAttachment() as RateState;
  const now = Date.now();
  if (now - state.windowStart >= 60_000) {
    state.windowStart = now;
    state.count = 0;
  }

  state.count++;
  ws.serializeAttachment(state);
  return state.count <= MESSAGES_PER_MINUTE;
}

export function byteLength(text: string, limit: number): number {
  // Un carácter UTF-16 ocupa como mucho 3 bytes en UTF-8: si así ya cabe, no hace falta codificar.
  return text.length * 3 <= limit ? text.length : new TextEncoder().encode(text).length;
}

export function trySend(ws: WebSocket, message: string): void {
  try {
    ws.send(message);
  } catch {
    // Conexión ya cerrada.
  }
}

export function tryClose(ws: WebSocket, code: number, reason: string): void {
  try {
    ws.close(code, reason);
  } catch {
    // Ya estaba cerrada.
  }
}
