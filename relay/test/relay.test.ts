import { env, runDurableObjectAlarm, runInDurableObject } from "cloudflare:test";
import { exports } from "cloudflare:workers";
import { describe, expect, it } from "vitest";
import { CLOSE_ENDED, CLOSE_REJECTED, CLOSE_REPLACED, MAX_MESSAGE_BYTES, isAllowedMessage, normalizeCode } from "../src/protocol";
import type { Ticket } from "../src/room";

const ORIGIN = "https://app.example";
const BASE = "https://relay.example/api/partidas";
let ipCounter = 0;

/** Cada test usa su propia IP para no chocar con los límites por minuto. */
function newIp(): string {
  ipCounter++;
  return `10.0.${Math.floor(ipCounter / 250)}.${ipCounter % 250}`;
}

function call(path: string, init: RequestInit & { ip?: string; origin?: string | null } = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  if (init.origin !== null) {
    headers.set("Origin", init.origin ?? ORIGIN);
  }

  headers.set("CF-Connecting-IP", init.ip ?? newIp());
  return exports.default.fetch(new Request(`${BASE}${path}`, { method: "POST", ...init, headers }));
}

async function createMatch(): Promise<Ticket> {
  const response = await call("");
  expect(response.status).toBe(201);
  return response.json();
}

async function joinMatch(code: string): Promise<Ticket> {
  const response = await call(`/${code}/entrar`);
  expect(response.status).toBe(200);
  return response.json();
}

interface Socket {
  ws: WebSocket;
  messages: string[];
  closed: Promise<CloseEvent>;
  next(): Promise<string>;
}

async function connect(code: string, token: string): Promise<Socket> {
  const response = await call(`/${code}/conexion`, {
    method: "GET",
    headers: { Upgrade: "websocket", "Sec-WebSocket-Protocol": `punkartuchera, ${token}` },
  });
  expect(response.status).toBe(101);
  const ws = response.webSocket!;
  const messages: string[] = [];
  const waiting: Array<(m: string) => void> = [];
  ws.accept();
  ws.addEventListener("message", (e) => {
    const text = e.data as string;
    const waiter = waiting.shift();
    if (waiter) {
      waiter(text);
    } else {
      messages.push(text);
    }
  });
  const closed = new Promise<CloseEvent>((resolve) => ws.addEventListener("close", resolve));
  return {
    ws,
    messages,
    closed,
    next: () => (messages.length > 0 ? Promise.resolve(messages.shift()!) : new Promise((resolve) => waiting.push(resolve))),
  };
}

function sleep(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

describe("códigos", () => {
  it("acepta mayúsculas, minúsculas, espacios y guiones", () => {
    expect(normalizeCode("k7q2xm")).toBe("K7Q2XM");
    expect(normalizeCode(" K7Q-2XM ")).toBe("K7Q2XM");
  });

  it("rechaza lo que no puede ser un código", () => {
    for (const bad of ["", "K7Q2X", "K7Q2XMM", "K7Q2X0", "K7Q2XI", "../../x", "K7Q2XM' or '1'='1"]) {
      expect(normalizeCode(bad)).toBeNull();
    }
  });
});

describe("mensajes", () => {
  it("solo pasan objetos JSON con un tipo de jugador", () => {
    expect(isAllowedMessage('{"type":"hello","band":"x"}')).toBe(true);
    expect(isAllowedMessage('{"type":"photo","need":[0,2]}')).toBe(true);
    expect(isAllowedMessage('{"type":"mission","mission":"punkalabazas","ms":1}')).toBe(true);
    expect(isAllowedMessage('{"type":"map","map":"codigo=K7Q2XM","mps":1}')).toBe(true);
    expect(isAllowedMessage('{"type":"ready","ready":2,"stamp":3}')).toBe(true);
    expect(isAllowedMessage('{"type":"bye"}')).toBe(false);
    expect(isAllowedMessage('{"type":"hello"} basura')).toBe(false);
    expect(isAllowedMessage("[1,2]")).toBe(false);
    expect(isAllowedMessage('{"tipo":"hello"}')).toBe(false);
    expect(isAllowedMessage('{"type":"status","a":' + "[".repeat(9) + "]".repeat(9) + "}")).toBe(false);
  });
});

describe("crear y entrar", () => {
  it("crea una partida con código, llave y caducidad de 30 minutos", async () => {
    const ticket = await createMatch();
    expect(normalizeCode(ticket.code)).toBe(ticket.code);
    expect(ticket.host).toBe(true);
    expect(ticket.token).toMatch(/^[A-Za-z0-9_-]{43}$/);
    const minutes = (Date.parse(ticket.expiresAt) - Date.now()) / 60_000;
    expect(minutes).toBeGreaterThan(29);
    expect(minutes).toBeLessThanOrEqual(30);
  });

  it("el rival entra una sola vez y la partida pasa a durar 12 horas", async () => {
    const host = await createMatch();
    const guest = await joinMatch(host.code.toLowerCase());
    expect(guest.host).toBe(false);
    expect(guest.playerId).not.toBe(host.playerId);
    expect((Date.parse(guest.expiresAt) - Date.now()) / 3_600_000).toBeGreaterThan(11.9);

    expect((await call(`/${host.code}/entrar`)).status).toBe(404);
  });

  it("un código que no existe responde igual que uno lleno", async () => {
    expect((await call("/ABCDEF/entrar")).status).toBe(404);
    expect((await call("/XX/entrar")).status).toBe(404);
  });

  it("no guarda la llave en claro", async () => {
    const ticket = await createMatch();
    const stub = env.MATCHES.get(env.MATCHES.idFromName(ticket.code));
    await runInDurableObject(stub, async (_room, state) => {
      const stored = JSON.stringify(await state.storage.get("match"));
      expect(stored).not.toContain(ticket.token);
    });
  });

  it("las respuestas con llave no se guardan en caché", async () => {
    const response = await call("");
    expect(response.headers.get("Cache-Control")).toBe("no-store");
  });
});

describe("conexión y mensajes", () => {
  it("contesta al latido", async () => {
    const host = await createMatch();
    const a = await connect(host.code, host.token);
    await a.next();
    a.ws.send("ping");
    expect(await a.next()).toBe("pong");
  });

  it("pasa los mensajes al rival y no al que los manda", async () => {
    const host = await createMatch();
    const guest = await joinMatch(host.code);
    const a = await connect(host.code, host.token);
    const b = await connect(guest.code, guest.token);
    expect(await a.next()).toBe('{"type":"ready"}');
    expect(await b.next()).toBe('{"type":"ready"}');

    b.ws.send('{"type":"hello","band":"x","reply":true}');
    expect(await a.next()).toBe('{"type":"hello","band":"x","reply":true}');
    a.ws.send('{"type":"round","round":2,"stamp":1}');
    expect(await b.next()).toBe('{"type":"round","round":2,"stamp":1}');

    await sleep(100);
    expect(a.messages).toEqual([]);
  });

  it("descarta lo que no es un mensaje permitido", async () => {
    const host = await createMatch();
    const guest = await joinMatch(host.code);
    const a = await connect(host.code, host.token);
    const b = await connect(guest.code, guest.token);
    await a.next();
    await b.next();

    b.ws.send('{"type":"bye"}');
    b.ws.send("no es json");
    b.ws.send(JSON.stringify({ type: "status", relleno: "x".repeat(MAX_MESSAGE_BYTES + 100) }));
    b.ws.send(new Uint8Array([1, 2, 3]));
    b.ws.send('{"type":"status"}');
    // Los mensajes se procesan en orden: si el primero que llega es el bueno, los demás se descartaron.
    expect(await a.next()).toBe('{"type":"status"}');
  });

  it("corta a quien inunda al rival", async () => {
    const host = await createMatch();
    const guest = await joinMatch(host.code);
    const a = await connect(host.code, host.token);
    const b = await connect(guest.code, guest.token);
    await a.next();
    await b.next();

    for (let i = 0; i < 120; i++) {
      b.ws.send(`{"type":"status","n":${i}}`);
    }

    for (let i = 0; i < 50 && a.messages.length < 90; i++) {
      await sleep(20);
    }

    await sleep(200);
    expect(a.messages.length).toBe(90);
  });

  it("con una llave que no vale cierra con el código de rechazo", async () => {
    const host = await createMatch();
    const socket = await connect(host.code, "llave-inventada");
    expect((await socket.closed).code).toBe(CLOSE_REJECTED);

    const unknown = await connect("ABCDEF", host.token);
    expect((await unknown.closed).code).toBe(CLOSE_REJECTED);
  });

  it("una conexión nueva del mismo jugador sustituye a la anterior", async () => {
    const host = await createMatch();
    const first = await connect(host.code, host.token);
    await first.next();
    const second = await connect(host.code, host.token);
    expect(await second.next()).toBe('{"type":"ready"}');
    expect((await first.closed).code).toBe(CLOSE_REPLACED);
  });

  it("sin subprotocolo pide WebSocket o rechaza", async () => {
    const host = await createMatch();
    expect((await call(`/${host.code}/conexion`, { method: "GET" })).status).toBe(426);
  });
});

describe("salir y caducar", () => {
  it("al salir avisa al rival con bye y cierra la partida", async () => {
    const host = await createMatch();
    const guest = await joinMatch(host.code);
    const a = await connect(host.code, host.token);
    const b = await connect(guest.code, guest.token);
    await a.next();
    await b.next();

    expect((await call(`/${host.code}/salir`, { headers: { Authorization: "Bearer llave-inventada" } })).status).toBe(401);
    expect((await call(`/${host.code}/salir`, { headers: { Authorization: `Bearer ${host.token}` } })).status).toBe(204);

    expect(await b.next()).toBe('{"type":"bye"}');
    expect((await b.closed).code).toBe(CLOSE_ENDED);
    expect((await a.closed).code).toBe(CLOSE_ENDED);
    expect((await call(`/${host.code}/salir`, { headers: { Authorization: `Bearer ${guest.token}` } })).status).toBe(401);
  });

  it("al caducar se borra y cierra las conexiones", async () => {
    const host = await createMatch();
    const socket = await connect(host.code, host.token);
    await socket.next();
    const stub = env.MATCHES.get(env.MATCHES.idFromName(host.code));
    await runInDurableObject(stub, async (_room, state) => {
      const record = (await state.storage.get<{ expiresAt: number }>("match"))!;
      await state.storage.put("match", { ...record, expiresAt: Date.now() - 1 });
    });
    // El objeto guarda la partida en memoria: se descarga para que lea la caducada.
    await runInDurableObject(stub, (room) => {
      (room as unknown as { record: undefined }).record = undefined;
    });

    expect(await runDurableObjectAlarm(stub)).toBe(true);
    expect((await socket.closed).code).toBe(CLOSE_ENDED);
    expect((await call(`/${host.code}/entrar`)).status).toBe(404);
    await runInDurableObject(stub, async (_room, state) => {
      expect(await state.storage.list()).toHaveProperty("size", 0);
    });
  });
});

describe("abusos", () => {
  it("otra web no puede usar el relé", async () => {
    expect((await call("", { origin: "https://malvada.example" })).status).toBe(403);
  });

  it("devuelve CORS solo a la web permitida", async () => {
    const response = await call("", { method: "OPTIONS" });
    expect(response.status).toBe(204);
    expect(response.headers.get("Access-Control-Allow-Origin")).toBe(ORIGIN);
    expect(response.headers.get("Access-Control-Allow-Headers")).toContain("Authorization");
  });

  it("limita las partidas creadas por minuto desde una misma dirección", async () => {
    const ip = newIp();
    const statuses: number[] = [];
    for (let i = 0; i < 8; i++) {
      statuses.push((await call("", { ip })).status);
    }

    expect(statuses.slice(0, 6)).toEqual([201, 201, 201, 201, 201, 201]);
    expect(statuses.slice(6)).toEqual([429, 429]);
  });

  it("limita los intentos de entrar por minuto desde una misma dirección", async () => {
    const ip = newIp();
    const statuses: number[] = [];
    for (let i = 0; i < 14; i++) {
      statuses.push((await call("/ABCDEF/entrar", { ip })).status);
    }

    expect(statuses.filter((s) => s === 404)).toHaveLength(12);
    expect(statuses.slice(12)).toEqual([429, 429]);
  });

  it("limita los intentos de cerrar partida por minuto desde una misma dirección", async () => {
    const ip = newIp();
    const statuses: number[] = [];
    for (let i = 0; i < 14; i++) {
      statuses.push((await call("/ABCDEF/salir", { ip, headers: { Authorization: "Bearer falsa" } })).status);
    }

    expect(statuses.filter((s) => s === 401)).toHaveLength(12);
    expect(statuses.slice(12)).toEqual([429, 429]);
  });

  it("solo admite los métodos de cada ruta", async () => {
    expect((await call("", { method: "GET" })).status).toBe(405);
    expect((await call("/ABCDEF/entrar", { method: "GET" })).status).toBe(405);
    expect((await call("/ABCDEF/otra")).status).toBe(404);
  });

  // El último: agota el tope común del minuto y dejaría sin crear a los tests de después.
  it("pone un tope a las partidas nuevas por minuto aunque vengan de muchas direcciones", async () => {
    const statuses: number[] = [];
    for (let i = 0; i < 130; i++) {
      statuses.push((await call("")).status);
    }

    expect(statuses).toContain(201);
    expect(statuses.at(-1)).toBe(429);
    expect(statuses.filter((s) => s === 201).length).toBeLessThanOrEqual(120);
  });
});
