import { normalizeCode } from "./protocol";
import { MatchRoom, type Ticket } from "./room";
import { newCode } from "./tokens";
import { TournamentRoom } from "./tournament";

export { MatchRoom, TournamentRoom };

// Env lo genera "npm run types" a partir de wrangler.jsonc (worker-configuration.d.ts).

const CREATE_ATTEMPTS = 5;

/**
 * Relé de partidas y torneos en línea. No sabe nada del juego: solo deja que los móviles con el
 * mismo código se pasen mensajes. Las rutas son las de RelayProtocol en la app:
 *
 *   POST api/partidas                    crear partida
 *   POST api/partidas/{código}/entrar     entrar como rival
 *   GET  api/partidas/{código}/conexion   WebSocket (la llave va como subprotocolo)
 *   POST api/partidas/{código}/salir      cerrar la partida (Authorization: Bearer <llave>)
 *
 * Y lo mismo con api/torneos: el organizador abre el torneo y los jugadores entran con el código.
 */
export default {
  async fetch(request, env): Promise<Response> {
    const origin = request.headers.get("Origin");
    const allowed = allowedOrigin(origin, env);
    if (origin !== null && allowed === null) {
      // Otra web no puede usar el relé desde el navegador de nadie.
      return new Response(null, { status: 403 });
    }

    const cors = corsHeaders(allowed);
    if (request.method === "OPTIONS") {
      return new Response(null, { status: 204, headers: cors });
    }

    const response = await route(request, env);
    for (const [name, value] of Object.entries(cors)) {
      // Las respuestas de WebSocket (101) traen cabeceras que no se pueden tocar.
      if (response.status !== 101) {
        response.headers.set(name, value);
      }
    }

    return response;
  },
} satisfies ExportedHandler<Env>;

/** Lo que cambia entre partidas y torneos. */
interface Kind {
  rooms: DurableObjectNamespace<MatchRoom> | DurableObjectNamespace<TournamentRoom>;
  joinLimit: RateLimit;
  /** Conexiones por dirección y por código. */
  connectLimit: RateLimit;
  connectPerCodeLimit: RateLimit;
}

async function route(request: Request, env: Env): Promise<Response> {
  const path = new URL(request.url).pathname.replace(/\/+$/, "");
  const ip = request.headers.get("CF-Connecting-IP") ?? "desconocida";

  const match = /^\/api\/(partidas|torneos)(?:\/([^/]{1,20})\/(entrar|conexion|salir))?$/.exec(path);
  if (!match) {
    return status(404);
  }

  // En un torneo entran muchos móviles, a menudo desde la misma wifi: sus límites son más altos.
  const kind: Kind =
    match[1] === "torneos"
      ? { rooms: env.TOURNAMENTS, joinLimit: env.TOURNAMENT_JOIN_LIMIT, connectLimit: env.TOURNAMENT_CONNECT_LIMIT, connectPerCodeLimit: env.TOURNAMENT_ROOM_LIMIT }
      : { rooms: env.MATCHES, joinLimit: env.JOIN_LIMIT, connectLimit: env.CONNECT_LIMIT, connectPerCodeLimit: env.CONNECT_LIMIT };

  if (match[2] === undefined) {
    return request.method === "POST" ? create(env, kind, ip) : status(405);
  }

  const code = normalizeCode(decodeURIComponent(match[2]));
  if (!code) {
    return status(404);
  }

  const room = roomFor(kind, code);
  switch (match[3]) {
    case "entrar": {
      if (request.method !== "POST") {
        return status(405);
      }

      if (!(await kind.joinLimit.limit({ key: ip })).success) {
        return status(429);
      }

      const ticket = await room.join();
      return ticket ? json(ticket, 200) : status(404);
    }

    case "conexion": {
      if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") {
        return status(426);
      }

      // Por dirección y por código, antes de despertar al Durable Object.
      if (!(await kind.connectLimit.limit({ key: ip })).success || !(await kind.connectPerCodeLimit.limit({ key: code })).success) {
        return status(429);
      }

      return room.fetch(request);
    }

    default: {
      if (request.method !== "POST") {
        return status(405);
      }

      if (!(await env.LEAVE_LIMIT.limit({ key: ip })).success) {
        return status(429);
      }

      const token = bearer(request);
      return token && (await room.leave(token)) ? status(204) : status(401);
    }
  }
}

/** Las dos salas tienen las mismas operaciones. */
interface Room {
  create(code: string): Promise<Ticket | null>;
  join(): Promise<Ticket | null>;
  leave(token: string): Promise<boolean>;
  fetch(request: Request): Promise<Response>;
}

function roomFor(kind: Kind, code: string): Room {
  const rooms = kind.rooms as DurableObjectNamespace<MatchRoom>;
  return rooms.get(rooms.idFromName(code)) as unknown as Room;
}

async function create(env: Env, kind: Kind, ip: string): Promise<Response> {
  if (!(await env.CREATE_LIMIT.limit({ key: ip })).success) {
    return status(429);
  }

  // Tope común a todas las direcciones; después del de la dirección, para que quien abusa
  // desde una sola IP no gaste el cupo de los demás.
  if (!(await env.CREATE_TOTAL_LIMIT.limit({ key: "todas" })).success) {
    return status(429);
  }

  for (let attempt = 0; attempt < CREATE_ATTEMPTS; attempt++) {
    const code = newCode();
    const ticket = await roomFor(kind, code).create(code);
    if (ticket) {
      return json(ticket, 201);
    }
  }

  return status(503);
}

function bearer(request: Request): string | null {
  const header = request.headers.get("Authorization") ?? "";
  return /^Bearer /i.test(header) ? header.slice(7).trim() : null;
}

function allowedOrigin(origin: string | null, env: Env): string | null {
  if (origin === null) {
    return null;
  }

  const list = (env.ALLOWED_ORIGINS as string).split(",").map((o) => o.trim()).filter(Boolean);
  return list.includes(origin) ? origin : null;
}

function corsHeaders(origin: string | null): Record<string, string> {
  if (origin === null) {
    return {};
  }

  return {
    "Access-Control-Allow-Origin": origin,
    "Access-Control-Allow-Methods": "POST",
    "Access-Control-Allow-Headers": "Authorization, Content-Type",
    "Access-Control-Max-Age": "86400",
    Vary: "Origin",
  };
}

/** Las respuestas con llaves no se guardan en ninguna caché. */
function json(body: unknown, statusCode: number): Response {
  return Response.json(body, { status: statusCode, headers: { "Cache-Control": "no-store" } });
}

function status(statusCode: number): Response {
  return new Response(null, { status: statusCode });
}
