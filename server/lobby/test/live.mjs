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
import { mkdtemp, rm } from "node:fs/promises";
import { createServer } from "node:net";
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

const state = await mkdtemp(join(tmpdir(), "crateris-lobby-"));
const output = [];
// In a group of its own: wrangler starts others, which outlive it otherwise.
const service = spawn("npx", ["wrangler", "dev", "--ip", "127.0.0.1", "--port", String(port), "--persist-to", state], { detached: true, stdio: ["ignore", "pipe", "pipe"], env: { ...process.env, WRANGLER_SEND_METRICS: "false" } });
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
	guest.say({ type: "player", player: "ab".repeat(32) });
	assert.deepEqual(await host.told(), { type: "knock", token, player: "ab".repeat(32) });
	host.say({ type: "answer", token, ok: true });
	assert.deepEqual(await guest.told(), { type: "welcome" });
	guest.say({ type: "place", place: { address: "203.0.113.9:50000" } });
	assert.deepEqual(await host.told(), { type: "guest", token, place: { address: "203.0.113.9:50000", local: [] } });
	assert.deepEqual(await guest.told(), { type: "host", place });
	assert.deepEqual(await guest.closed(), { code: 1000, wasClean: true });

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
