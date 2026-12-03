import { DurableObject } from "cloudflare:workers";
import {
  BYE,
  CLOSE_ENDED,
  CLOSE_REJECTED,
  CLOSE_REPLACED,
  MAX_MESSAGE_BYTES,
  MAX_STATE_BYTES,
  MAX_TOURNAMENT_PLAYERS,
  ORGANIZER_MESSAGE_TYPES,
  PING,
  PLAYER_MESSAGE_TYPES,
  PONG,
  READY,
  SUBPROTOCOL,
  TOURNAMENT_IDLE_MS,
  parseAllowed,
} from "./protocol";
import { type RateState, type Ticket, byteLength, tryClose, trySend, withinLimit } from "./room";
import { hashToken, newPlayerId, newToken, sameHash } from "./tokens";

/**
 * Un torneo guardado en el relé: la llave del organizador, las de los jugadores (como huella SHA-256)
 * y hasta cuándo vale el código. Del juego solo guarda el último estado que mandó el organizador,
 * tal cual, para dárselo a quien se conecte aunque el organizador esté sin red.
 */
interface TournamentRecord {
  code: string;
  hostId: string;
  hostHash: string;
  /** Id de cada jugador y la huella de su llave. */
  players: Record<string, string>;
  expiresAt: number;
}

interface SocketState extends RateState {
  playerId: string;
  host: boolean;
}

const RECORD_KEY = "tournament";
const STATE_KEY = "state";
const HOST_TAG = "organizador";
const PLAYER_TAG = "jugador";

/** Solo se vuelve a guardar la caducidad si ha avanzado más de esto, para no escribir en cada mensaje. */
const EXTEND_STEP_MS = 60 * 60 * 1000;

/**
 * Un Durable Object por código de torneo. Igual que una partida, pero con un organizador y muchos
 * jugadores: lo que manda el organizador ("state") llega a todos los jugadores, y lo que manda un
 * jugador ("join", "report") solo al organizador, con "from" puesto por el relé para que nadie se
 * haga pasar por otro.
 */
export class TournamentRoom extends DurableObject<Env> {
  private record: TournamentRecord | null | undefined;

  constructor(ctx: DurableObjectState, env: Env) {
    super(ctx, env);
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair(PING, PONG));
  }

  /** Abre el torneo. Devuelve null si el código ya está en uso (muy raro). */
  async create(code: string): Promise<Ticket | null> {
    const now = Date.now();
    if (await this.load(now)) {
      return null;
    }

    const token = newToken();
    const record: TournamentRecord = {
      code,
      hostId: newPlayerId(),
      hostHash: await hashToken(token),
      players: {},
      expiresAt: now + TOURNAMENT_IDLE_MS,
    };

    await this.save(record);
    return ticket(record, record.hostId, token, true);
  }

  /** Entra como jugador. Devuelve null si el torneo no existe, ha caducado o está lleno. */
  async join(): Promise<Ticket | null> {
    const now = Date.now();
    const record = await this.load(now);
    if (!record || Object.keys(record.players).length >= MAX_TOURNAMENT_PLAYERS) {
      return null;
    }

    const token = newToken();
    const playerId = newPlayerId();
    record.players[playerId] = await hashToken(token);
    record.expiresAt = now + TOURNAMENT_IDLE_MS;
    await this.save(record);
    return ticket(record, playerId, token, false);
  }

  /**
   * Con la llave del organizador cierra el torneo para todos; con la de un jugador, solo lo saca a él
   * y avisa al organizador. Devuelve false si la llave no vale.
   */
  async leave(token: string): Promise<boolean> {
    const record = await this.load(Date.now());
    const who = record && (await this.authenticate(record, token));
    if (!record || !who) {
      return false;
    }

    if (who.host) {
      for (const ws of this.ctx.getWebSockets(PLAYER_TAG)) {
        trySend(ws, BYE);
      }

      await this.end("Torneo cerrado");
      return true;
    }

    delete record.players[who.playerId];
    await this.save(record);
    for (const ws of this.ctx.getWebSockets(who.playerId)) {
      tryClose(ws, CLOSE_ENDED, "Fuera del torneo");
    }

    for (const ws of this.ctx.getWebSockets(HOST_TAG)) {
      trySend(ws, JSON.stringify({ type: "left", from: who.playerId }));
    }

    return true;
  }

  /** Conexión WebSocket. La llave llega como segundo subprotocolo. */
  override async fetch(request: Request): Promise<Response> {
    const offered = (request.headers.get("Sec-WebSocket-Protocol") ?? "").split(",").map((p) => p.trim());
    const token = offered[0] === SUBPROTOCOL ? offered[1] : undefined;
    const now = Date.now();
    const record = await this.load(now);
    const who = record && token ? await this.authenticate(record, token) : null;

    const [client, server] = Object.values(new WebSocketPair()) as [WebSocket, WebSocket];
    const headers = { "Sec-WebSocket-Protocol": SUBPROTOCOL };

    if (!record || !who) {
      server.accept();
      server.close(CLOSE_REJECTED, "Torneo desconocido");
      return new Response(null, { status: 101, webSocket: client, headers });
    }

    for (const old of this.ctx.getWebSockets(who.playerId)) {
      tryClose(old, CLOSE_REPLACED, "Otra conexión");
    }

    this.ctx.acceptWebSocket(server, [who.playerId, who.host ? HOST_TAG : PLAYER_TAG]);
    server.serializeAttachment({ ...who, windowStart: now, count: 0 } satisfies SocketState);
    server.send(READY);
    if (!who.host) {
      // Lo último del organizador, aunque ahora mismo no esté conectado.
      const state = await this.ctx.storage.get<string>(STATE_KEY);
      if (state) {
        server.send(state);
      }
    }

    await this.extend(record, now);
    return new Response(null, { status: 101, webSocket: client, headers });
  }

  override async webSocketMessage(ws: WebSocket, message: string | ArrayBuffer): Promise<void> {
    const now = Date.now();
    const record = await this.load(now);
    if (!record) {
      tryClose(ws, CLOSE_ENDED, "Torneo cerrado");
      return;
    }

    const state = ws.deserializeAttachment() as SocketState;
    const limit = state.host ? MAX_STATE_BYTES : MAX_MESSAGE_BYTES;
    if (typeof message !== "string" || byteLength(message, limit) > limit || !withinLimit(ws)) {
      return;
    }

    // Un jugador al que el organizador ya ha sacado no puede seguir hablando.
    if (!state.host && !(state.playerId in record.players)) {
      tryClose(ws, CLOSE_ENDED, "Fuera del torneo");
      return;
    }

    const parsed = parseAllowed(message, state.host ? ORGANIZER_MESSAGE_TYPES : PLAYER_MESSAGE_TYPES);
    if (!parsed) {
      return;
    }

    if (state.host) {
      await this.ctx.storage.put(STATE_KEY, message);
      for (const peer of this.ctx.getWebSockets(PLAYER_TAG)) {
        trySend(peer, message);
      }
    } else {
      parsed.from = state.playerId;
      const forwarded = JSON.stringify(parsed);
      for (const peer of this.ctx.getWebSockets(HOST_TAG)) {
        trySend(peer, forwarded);
      }
    }

    await this.extend(record, now);
  }

  override async webSocketClose(ws: WebSocket, code: number, reason: string): Promise<void> {
    tryClose(ws, code, reason);
  }

  override async alarm(): Promise<void> {
    const record = await this.load(Date.now());
    if (record) {
      await this.ctx.storage.setAlarm(record.expiresAt);
    } else {
      await this.end("Torneo caducado");
    }
  }

  private async load(now: number): Promise<TournamentRecord | null> {
    if (this.record === undefined) {
      this.record = (await this.ctx.storage.get<TournamentRecord>(RECORD_KEY)) ?? null;
    }

    if (this.record && this.record.expiresAt <= now) {
      await this.end("Torneo caducado");
    }

    return this.record;
  }

  private async save(record: TournamentRecord): Promise<void> {
    this.record = record;
    await this.ctx.storage.put(RECORD_KEY, record);
    await this.ctx.storage.setAlarm(record.expiresAt);
  }

  /** Con actividad, el código sigue valiendo otro día entero. */
  private async extend(record: TournamentRecord, now: number): Promise<void> {
    if (now + TOURNAMENT_IDLE_MS - record.expiresAt >= EXTEND_STEP_MS) {
      record.expiresAt = now + TOURNAMENT_IDLE_MS;
      await this.save(record);
    }
  }

  private async end(reason: string): Promise<void> {
    this.record = null;
    for (const ws of this.ctx.getWebSockets()) {
      tryClose(ws, CLOSE_ENDED, reason);
    }

    await this.ctx.storage.deleteAlarm();
    await this.ctx.storage.deleteAll();
  }

  /** Quién es el dueño de la llave. Compara con todas las huellas, para tardar lo mismo sea quien sea. */
  private async authenticate(record: TournamentRecord, token: string): Promise<{ playerId: string; host: boolean } | null> {
    if (token.length === 0 || token.length > 100) {
      return null;
    }

    const hash = await hashToken(token);
    let found: { playerId: string; host: boolean } | null = sameHash(hash, record.hostHash) ? { playerId: record.hostId, host: true } : null;
    for (const [playerId, playerHash] of Object.entries(record.players)) {
      if (sameHash(hash, playerHash) && !found) {
        found = { playerId, host: false };
      }
    }

    return found;
  }
}

function ticket(record: TournamentRecord, playerId: string, token: string, host: boolean): Ticket {
  return { code: record.code, playerId, token, host, expiresAt: new Date(record.expiresAt).toISOString() };
}
