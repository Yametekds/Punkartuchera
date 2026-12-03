import { env, runDurableObjectAlarm, runInDurableObject } from "cloudflare:test";
import { exports } from "cloudflare:workers";
import { describe, expect, it } from "vitest";
import { CLOSE_ENDED, CLOSE_REJECTED, MAX_TOURNAMENT_PLAYERS, TOURNAMENT_IDLE_MS } from "../src/protocol";
import type { Ticket } from "../src/room";

const ORIGIN = "https://app.example";
const BASE = "https://relay.example/api/torneos";
let ipCounter = 0;

function newIp(): string {
  ipCounter++;
  return `10.9.${Math.floor(ipCounter / 250)}.${ipCounter % 250}`;
}

function call(path: string, init: RequestInit & { ip?: string } = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  headers.set("Origin", ORIGIN);
  headers.set("CF-Connecting-IP", init.ip ?? newIp());
  return exports.default.fetch(new Request(`${BASE}${path}`, { method: "POST", ...init, headers }));
}

async function open(): Promise<Ticket> {
  const response = await call("");
  expect(response.status).toBe(201);
  return response.json();
}

async function join(code: string): Promise<Ticket> {
  const response = await call(`/${code}/entrar`);
  expect(response.status).toBe(200);
  return response.json();
}

interface Socket {
  ws: WebSocket;
  closed: Promise<CloseEvent>;
  next(): Promise<string>;
  pending(): number;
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
    const waiter = waiting.shift();
    if (waiter) {
      waiter(e.data as string);
    } else {
      messages.push(e.data as string);
    }
  });
  const closed = new Promise<CloseEvent>((resolve) => ws.addEventListener("close", resolve));
  return {
    ws,
    closed,
    pending: () => messages.length,
    next: () => (messages.length > 0 ? Promise.resolve(messages.shift()!) : new Promise((resolve) => waiting.push(resolve))),
  };
}

function sleep(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function stubFor(code: string) {
  return env.TOURNAMENTS.get(env.TOURNAMENTS.idFromName(code));
}

describe("torneos", () => {
  it("el organizador abre el torneo y entran varios jugadores con el mismo código", async () => {
    const host = await open();
    expect(host.host).toBe(true);
    expect(Date.parse(host.expiresAt) - Date.now()).toBeGreaterThan(TOURNAMENT_IDLE_MS - 60_000);

    const a = await join(host.code);
    const b = await join(host.code);
    expect(a.host).toBe(false);
    expect(a.playerId).not.toBe(b.playerId);
  });

  it("un código de partida no sirve para entrar en un torneo", async () => {
    const response = await exports.default.fetch(
      new Request("https://relay.example/api/partidas", { method: "POST", headers: { Origin: ORIGIN, "CF-Connecting-IP": newIp() } }),
    );
    const match: Ticket = await response.json();
    expect((await call(`/${match.code}/entrar`)).status).toBe(404);
  });

  it("el estado del organizador llega a todos los jugadores y se guarda para los que lleguen después", async () => {
    const host = await open();
    const a = await join(host.code);
    const b = await join(host.code);
    const hostSocket = await connect(host.code, host.token);
    const aSocket = await connect(host.code, a.token);
    expect(await hostSocket.next()).toBe('{"type":"ready"}');
    expect(await aSocket.next()).toBe('{"type":"ready"}');

    const state = JSON.stringify({ type: "state", t: { name: "Torneo del garaje" } });
    hostSocket.ws.send(state);
    expect(await aSocket.next()).toBe(state);

    // B se conecta más tarde, con el organizador ya desconectado.
    hostSocket.ws.close(1000);
    const bSocket = await connect(host.code, b.token);
    expect(await bSocket.next()).toBe('{"type":"ready"}');
    expect(await bSocket.next()).toBe(state);
  });

  it("lo de un jugador solo le llega al organizador, con quién lo manda puesto por el relé", async () => {
    const host = await open();
    const a = await join(host.code);
    const b = await join(host.code);
    const hostSocket = await connect(host.code, host.token);
    const aSocket = await connect(host.code, a.token);
    const bSocket = await connect(host.code, b.token);
    await hostSocket.next();
    await aSocket.next();
    await bSocket.next();

    aSocket.ws.send(JSON.stringify({ type: "report", from: b.playerId, round: 1 }));
    const received = JSON.parse(await hostSocket.next());
    expect(received).toEqual({ type: "report", from: a.playerId, round: 1 });
    await sleep(50);
    expect(bSocket.pending()).toBe(0);
  });

  it("cada uno solo puede mandar sus tipos de mensaje", async () => {
    const host = await open();
    const a = await join(host.code);
    const hostSocket = await connect(host.code, host.token);
    const aSocket = await connect(host.code, a.token);
    await hostSocket.next();
    await aSocket.next();

    aSocket.ws.send(JSON.stringify({ type: "state", t: {} }));
    hostSocket.ws.send(JSON.stringify({ type: "report" }));
    aSocket.ws.send(JSON.stringify({ type: "bye" }));
    aSocket.ws.send(JSON.stringify({ type: "join", name: "Pepe" }));
    expect(JSON.parse(await hostSocket.next()).type).toBe("join");
    await sleep(50);
    expect(aSocket.pending()).toBe(0);
  });

  it("un jugador que se va avisa al organizador y su llave deja de valer", async () => {
    const host = await open();
    const a = await join(host.code);
    const hostSocket = await connect(host.code, host.token);
    await hostSocket.next();

    const response = await call(`/${host.code}/salir`, { headers: { Authorization: `Bearer ${a.token}` } });
    expect(response.status).toBe(204);
    expect(JSON.parse(await hostSocket.next())).toEqual({ type: "left", from: a.playerId });

    const again = await connect(host.code, a.token);
    expect((await again.closed).code).toBe(CLOSE_REJECTED);
  });

  it("al cerrarlo el organizador avisa a todos con bye y el código deja de valer", async () => {
    const host = await open();
    const a = await join(host.code);
    const aSocket = await connect(host.code, a.token);
    await aSocket.next();

    const response = await call(`/${host.code}/salir`, { headers: { Authorization: `Bearer ${host.token}` } });
    expect(response.status).toBe(204);
    expect(await aSocket.next()).toBe('{"type":"bye"}');
    expect((await aSocket.closed).code).toBe(CLOSE_ENDED);
    expect((await call(`/${host.code}/entrar`)).status).toBe(404);
  });

  it("no admite más jugadores que los que caben en un torneo", async () => {
    const host = await open();
    await runInDurableObject(stubFor(host.code), async (_room, state) => {
      const record = (await state.storage.get<{ players: Record<string, string> }>("tournament"))!;
      for (let i = 0; i < MAX_TOURNAMENT_PLAYERS; i++) {
        record.players[`j${i}`] = "x";
      }

      await state.storage.put("tournament", record);
    });
    await runInDurableObject(stubFor(host.code), (room) => {
      (room as unknown as { record: undefined }).record = undefined;
    });

    expect((await call(`/${host.code}/entrar`)).status).toBe(404);
  });

  it("no guarda las llaves en claro", async () => {
    const host = await open();
    const a = await join(host.code);
    await runInDurableObject(stubFor(host.code), async (_room, state) => {
      const stored = JSON.stringify(await state.storage.get("tournament"));
      expect(stored).not.toContain(host.token);
      expect(stored).not.toContain(a.token);
    });
  });

  it("tras un día sin actividad se borra y cierra las conexiones", async () => {
    const host = await open();
    const socket = await connect(host.code, host.token);
    await socket.next();
    const stub = stubFor(host.code);
    await runInDurableObject(stub, async (_room, state) => {
      const record = (await state.storage.get<{ expiresAt: number }>("tournament"))!;
      await state.storage.put("tournament", { ...record, expiresAt: Date.now() - 1 });
    });
    await runInDurableObject(stub, (room) => {
      (room as unknown as { record: undefined }).record = undefined;
    });

    expect(await runDurableObjectAlarm(stub)).toBe(true);
    expect((await socket.closed).code).toBe(CLOSE_ENDED);
    await runInDurableObject(stub, async (_room, state) => {
      expect(await state.storage.list()).toHaveProperty("size", 0);
    });
  });

  it("los mensajes alargan la caducidad", async () => {
    const host = await open();
    const stub = stubFor(host.code);
    await runInDurableObject(stub, async (_room, state) => {
      const record = (await state.storage.get<{ expiresAt: number }>("tournament"))!;
      await state.storage.put("tournament", { ...record, expiresAt: Date.now() + 60_000 });
    });
    await runInDurableObject(stub, (room) => {
      (room as unknown as { record: undefined }).record = undefined;
    });

    const socket = await connect(host.code, host.token);
    await socket.next();
    socket.ws.send(JSON.stringify({ type: "state", t: {} }));
    await sleep(50);
    await runInDurableObject(stub, async (_room, state) => {
      const record = (await state.storage.get<{ expiresAt: number }>("tournament"))!;
      expect(record.expiresAt - Date.now()).toBeGreaterThan(TOURNAMENT_IDLE_MS - 60_000);
    });
  });
});
