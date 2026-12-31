// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

// The service as players' games meet it: `wrangler dev` on this computer, and a host and guests over real
// sockets. The other tests run inside Cloudflare's runtime, where a connection's end isn't seen as it is here.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import { mkdtemp, rm } from "node:fs/promises";
import { connect, createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";

const wait = (ms) => new Promise((done) => setTimeout(done, ms));
const within = (what, promise, ms = 5000) => Promise.race([promise, wait(ms).then(() => assert.fail(`${what}: nothing in ${ms / 1000} s`))]);

const port = await new Promise((done) => {
	const server = createServer().listen(0, "127.0.0.1", () => {
		const { port } = server.address();
		server.close(() => done(port));
	});
});
const base = `127.0.0.1:${port}`;

/** A WebSocket to the service: what's said on it one after the other, and how it ends. */
async function open(path) {
	const ws = new WebSocket(`ws://${base}${path}`);
	const told = [];
	const waiting = [];
	const closed = new Promise((done) => ws.addEventListener("close", ({ code, wasClean }) => done({ code, wasClean })));
	ws.addEventListener("message", ({ data }) => {
		const said = data === "pong" ? data : JSON.parse(data);
		if (waiting.length > 0) waiting.shift()(said);
		else told.push(said);
	});
	await within(`opening ${path}`, new Promise((done, failed) => ((ws.onopen = done), (ws.onerror = () => failed(new Error(`${path} didn't open`))))));
	return {
		ws,
		say: (said) => ws.send(typeof said === "string" ? said : JSON.stringify(said)),
		told: () => within(path, told.length > 0 ? Promise.resolve(told.shift()) : new Promise((next) => waiting.push(next))),
		closed: () => within(`the end of ${path}`, closed),
	};
}

/** One that never answers a close, as a game whose connection broke: a WebSocket by hand, as Node's own always answers. */
async function openDeaf(path) {
	const socket = connect(port, "127.0.0.1");
	let read = "";
	socket.on("data", (bytes) => (read += bytes.toString("latin1")));
	socket.on("error", () => {});
	socket.write(`GET ${path} HTTP/1.1\r\nHost: ${base}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: ${randomBytes(16).toString("base64")}\r\nSec-WebSocket-Version: 13\r\n\r\n`);
	const has = async (text) => {
		for (let tries = 0; !read.includes(text) && tries < 100; ++tries) await wait(50);
		assert.ok(read.includes(text), `${path}: no ${text}`);
	};
	await has(" 101 ");
	return {
		socket,
		has,
		read: (part) => part.exec(read)?.[1],
		say(said) {
			const text = Buffer.from(JSON.stringify(said));
			assert.ok(text.length < 65536);
			const head = text.length < 126 ? [0x81, 0x80 | text.length] : [0x81, 0x80 | 126, text.length >> 8, text.length & 255];
			socket.write(Buffer.concat([Buffer.from([...head, 0, 0, 0, 0]), text])); // (masked with nothing)
		},
	};
}

const state = await mkdtemp(join(tmpdir(), "crateris-lobby-"));
const output = [];
// In a group of its own: wrangler starts others, which outlive it otherwise.
const service = spawn("npx", ["wrangler", "dev", "--ip", "127.0.0.1", "--port", String(port), "--persist-to", state, "--inspector-port", "0"], { detached: true, stdio: ["ignore", "pipe", "pipe"], env: { ...process.env, WRANGLER_SEND_METRICS: "false" } });
for (const stream of [service.stdout, service.stderr]) stream.on("data", (text) => output.push(text));
const stop = () => {
	try {
		process.kill(-service.pid, "SIGTERM");
	} catch {
		// (Ended already.)
	}
};
process.on("exit", stop);
for (const signal of ["SIGINT", "SIGTERM"]) process.on(signal, () => process.exit(1));

try {
	let greeting;
	for (let tries = 0; !greeting && tries < 100; ++tries) greeting = await fetch(`http://${base}/`).then((r) => r.json(), () => wait(200));
	assert.equal(greeting?.service, "crateris-lobby");

	const place = { address: "203.0.113.9:24642", local: ["192.168.1.20:24642"] };
	const host = await open("/host");
	host.say({ type: "host", place });
	const { type, code, secret, seen } = await host.told();
	assert.deepEqual([type, seen], ["hosting", "127.0.0.1"]);
	host.say("ping");
	assert.equal(await host.told(), "pong");

	const guest = await open("/join");
	guest.say({ type: "join", code: code.toLowerCase() });
	const { token } = await guest.told();
	guest.say({ type: "player", player: "ab".repeat(32), key: "cd".repeat(32) });
	assert.deepEqual(await host.told(), { type: "knock", token, player: "ab".repeat(32), key: "cd".repeat(32), seen: "127.0.0.1" });
	host.say({ type: "answer", token, ok: true });
	assert.deepEqual(await guest.told(), { type: "welcome" });
	guest.say({ type: "place", place: { address: "203.0.113.9:50000" } });
	assert.deepEqual(await host.told(), { type: "guest", token, place: { address: "203.0.113.9:50000", local: [] } });
	assert.deepEqual(await guest.told(), { type: "host", place });
	assert.deepEqual(await guest.closed(), { code: 1000, wasClean: true });

	// In the list, and joined from there. (At home no one's place is told.)
	const game = { name: "Zelnick", kind: "story", year: 2156, players: 2, seats: 4, password: false, protocol: 67 };
	host.say({ type: "list", game });
	assert.deepEqual(await host.told(), { type: "listed" });
	const { games } = await fetch(`http://${base}/list`).then((r) => r.json());
	assert.deepEqual(games, [{ id: games[0].id, ...game }]);
	const picking = await open("/join");
	picking.say({ type: "join", game: games[0].id });
	assert.equal((await picking.told()).type, "token");
	picking.ws.close(1000);
	await picking.closed();

	// A game that closes its connection is answered, with a code or without; and its host may take its code back.
	const other = await open("/join");
	other.ws.close(1000);
	assert.deepEqual(await other.closed(), { code: 1000, wasClean: true });
	host.ws.close();
	assert.equal((await host.closed()).wasClean, true);
	const back = await open("/host");
	back.say({ type: "host", place, code, secret });
	assert.equal((await back.told()).code, code);
	back.ws.close();
	await back.closed();

	// One refused isn't heard any more, though it never says it has gone.
	const deafGuest = await openDeaf("/join");
	const again = await open("/host");
	again.say({ type: "host", place });
	const its = (await again.told()).code;
	for (const said of ["nonsense", { type: "join", code: its }]) deafGuest.say(said);
	await deafGuest.has("bad");
	again.say("ping");
	assert.equal(await again.told(), "pong");
	assert.equal(deafGuest.read(/"token"/), undefined);

	// A host whose connection broke, and who has its code back on another: it's still theirs once the lobby has slept
	// (it does 10 s after its last work, here its alarm's; 22 s were enough and 18 not) and the broken one has ended at last.
	const lost = await openDeaf("/host");
	lost.say({ type: "host", place });
	await lost.has('"secret"');
	const mine = { code: lost.read(/"code":"(\w+)"/), secret: lost.read(/"secret":"([\w-]+)"/) };
	const now = await open("/host");
	now.say({ type: "host", place, ...mine });
	assert.equal((await now.told()).code, mine.code);
	const knocks = async () => {
		const guest = await open("/join");
		guest.say({ type: "join", code: mine.code });
		assert.equal((await guest.told()).type, "token");
		guest.ws.close(1000);
		await guest.closed();
	};
	await knocks();
	await wait(25_000);
	await knocks();
	lost.socket.destroy();
	await wait(300);
	await knocks();
	for (const one of [again, now]) one.ws.close(1000);
	console.log("live: the service, a host and guests over real sockets: ok");
} catch (error) {
	console.error(Buffer.concat(output).toString());
	throw error;
} finally {
	stop();
	await wait(500);
	await rm(state, { recursive: true, force: true });
}
process.exit(0);
