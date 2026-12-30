// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

import { DurableObject } from "cloudflare:workers";
import { hash, newCode, random, readCode } from "./codes";
import type { Env } from "./index";
import { Limit, tooMany, whose } from "./limits";
import { addressOf, fromGuest, fromHost, type GuestSays, type HostSays, type Place } from "./messages";

const SECOND = 1000;
const MINUTE = 60 * SECOND;

/** How long a code is kept for its host once their connection has ended. */
export const CODE_KEPT = 60 * MINUTE;
/** A host not heard from (it pings every 30 s) for so long isn't there. */
export const SILENT = 90 * SECOND;
/** How long each next thing is waited for: a first message, the host's answer, the guest's place (which it asks a STUN server for). */
export const FIRST = 10 * SECOND;
export const ANSWER = 15 * SECOND;
export const PLACE = 30 * SECOND;
/** How many guests may be on their way into one game at once, and how many WebSockets of each kind one address may have open. */
export const MOST_WAITING = 16;
export const MOST_OPEN = 16;

// What's kept with each WebSocket, for as long as it's open: it outlasts the lobby's sleep.
type Host = { is: "host"; from: string; since: number; code?: string; place?: Place; until?: number };
type Guest = {
	is: "guest";
	from: string;
	/** When it's given up on. */
	until: number;
	step: "join" | "player" | "answer" | "place";
	code?: string;
	token?: string;
};

const open = (ws: WebSocket): boolean => ws.readyState === WebSocket.OPEN;

/**
 * The lobby, one for everyone: it gives hosts their codes, and introduces
 * whoever has one to its host. Players' addresses are kept with their
 * WebSockets alone; stored are only the codes, each with a hash of the secret
 * that takes it back, until an hour after its host has gone.
 */
export class LobbyObject extends DurableObject<Env> {
	/** The time (tests set their own). */
	now = (): number => Date.now();

	readonly #hosts = new Map<string, WebSocket>(); // by code
	readonly #guests = new Map<string, WebSocket>(); // by token
	readonly #says = new Limit(240, MINUTE);

	constructor(ctx: DurableObjectState, env: Env) {
		super(ctx, env);
		ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
		ctx.storage.sql.exec("CREATE TABLE IF NOT EXISTS codes (code TEXT PRIMARY KEY, secret TEXT NOT NULL, until INTEGER) WITHOUT ROWID");
		for (const ws of ctx.getWebSockets()) {
			const who = this.#who(ws);
			if (who.is === "host" && who.code) this.#hosts.set(who.code, ws);
			else if (who.is === "guest" && who.token) this.#guests.set(who.token, ws);
		}
		// The hosts whose connections ended without a word, as they do when the service is put up anew.
		for (const { code } of ctx.storage.sql.exec<{ code: string }>("SELECT code FROM codes WHERE until IS NULL").toArray())
			if (!this.#hosts.has(code)) this.#leave(code);
	}

	override async fetch(request: Request): Promise<Response> {
		const from = request.headers.get("CF-Connecting-IP") ?? "";
		const kind = new URL(request.url).pathname === "/host" ? "host" : "guest";
		const now = this.now();
		if (this.ctx.getWebSockets(`${kind} ${whose(from)}`).filter(open).length >= MOST_OPEN) return tooMany();
		const { 0: theirs, 1: ours } = new WebSocketPair();
		this.ctx.acceptWebSocket(ours, [`${kind} ${whose(from)}`]);
		const until = now + FIRST;
		this.#keep(ours, kind === "host" ? { is: "host", from, since: now, until } : { is: "guest", from, until, step: "join" });
		await this.#wake(until);
		return new Response(null, { status: 101, webSocket: theirs });
	}

	override async webSocketMessage(ws: WebSocket, text: string | ArrayBuffer): Promise<void> {
		const who = this.#who(ws);
		if (!this.#says.take(whose(who.from), this.now())) return this.#refuse(ws, "slow");
		if (who.is === "host") {
			const said = fromHost(text);
			return said ? this.#host(ws, who, said) : this.#refuse(ws, "bad");
		}
		const said = fromGuest(text);
		return said ? this.#guest(ws, who, said) : this.#refuse(ws, "bad");
	}

	override webSocketClose(ws: WebSocket, code: number): void {
		this.#gone(ws);
		// Said back, or the game would wait for it (test/live.mjs: under `wrangler dev` nothing else does). A close without a code comes as 1005, which can't be sent.
		this.#close(ws, code === 1005 || code === 1006 ? 1000 : code, "");
	}

	override webSocketError(ws: WebSocket): void {
		this.#gone(ws);
	}

	override async alarm(): Promise<void> {
		const now = this.now();
		for (const ws of this.ctx.getWebSockets()) {
			const who = this.#who(ws);
			if (open(ws) && who.until !== undefined && who.until <= now) this.#refuse(ws, "late");
		}
		this.ctx.storage.sql.exec("DELETE FROM codes WHERE until <= ?", now);
		// The next time there's something to do.
		const next = [
			...this.ctx.getWebSockets().filter(open).map((ws) => this.#who(ws).until),
			this.ctx.storage.sql.exec<{ until: number | null }>("SELECT MIN(until) AS until FROM codes").one().until,
		].filter((t) => typeof t === "number");
		if (next.length > 0) await this.ctx.storage.setAlarm(Math.min(...next));
	}

	// ------------------------------------------------------------ a host

	async #host(ws: WebSocket, who: Host, said: HostSays): Promise<void> {
		if (said.type === "answer") return this.#answered(who, said);
		if ((said.type === "host") === (who.code !== undefined)) return this.#refuse(ws, "bad");
		const mine = said.type === "host" && said.secret !== undefined ? said.secret : random(32);
		const secret = await hash(mine);
		// (Other messages may have come, or the connection gone, while that was made. From here on nothing waits.)
		who = this.#who(ws) as Host;
		if (!open(ws) || (said.type === "host") === (who.code !== undefined)) return;
		if (said.type === "newcode") {
			// The old one leads nowhere from now on, and those on their way in by it are let go.
			const old = who.code!;
			this.ctx.storage.sql.exec("DELETE FROM codes WHERE code = ?", old);
			this.#hosts.delete(old);
			this.#letGo(old);
			return this.#give(ws, who, newCode(), mine, secret);
		}
		const { until: _, ...rest } = who;
		const back = said.code === undefined ? null : readCode(said.code);
		const kept = back !== null && this.ctx.storage.sql.exec("SELECT 1 FROM codes WHERE code = ? AND secret = ?", back, secret).toArray().length > 0;
		// One whose code isn't kept any more gets another, and another secret with it.
		if (said.secret !== undefined && !kept) {
			const another = random(32);
			const theirs = await hash(another);
			who = this.#who(ws) as Host;
			if (open(ws) && who.code === undefined) this.#give(ws, { ...rest, place: said.place }, newCode(), another, theirs);
			return;
		}
		this.#give(ws, { ...rest, place: said.place }, kept ? back : newCode(), mine, secret);
	}

	// Gives a host this code: their own from before, or a new one (another, if it's taken).
	#give(ws: WebSocket, who: Host, code: string, mine: string, secret: string): void {
		const taken = this.ctx.storage.sql.exec("SELECT 1 FROM codes WHERE code = ? AND secret <> ?", code, secret).toArray().length > 0;
		if (taken) return this.#give(ws, who, newCode(), mine, secret);
		const before = this.#hosts.get(code);
		this.#hosts.set(code, ws);
		this.#keep(ws, { ...who, code });
		this.ctx.storage.sql.exec("INSERT OR REPLACE INTO codes (code, secret, until) VALUES (?, ?, NULL)", code, secret);
		if (before && before !== ws) this.#close(before, 4001, "replaced");
		this.#send(ws, { type: "hosting", code, secret: mine, seen: who.from });
	}

	async #answered(who: Host, said: HostSays & { type: "answer" }): Promise<void> {
		const guest = this.#guests.get(said.token);
		const them = guest && this.#who(guest);
		if (!guest || them?.is !== "guest" || them.code !== who.code || them.step !== "answer") return; // (gone meanwhile)
		if (!said.ok) return this.#refuse(guest, said.reason!, said.until);
		await this.#step(guest, { ...them, step: "place" }, PLACE);
		this.#send(guest, { type: "welcome" });
	}

	// ------------------------------------------------------------ a guest

	async #guest(ws: WebSocket, who: Guest, said: GuestSays): Promise<void> {
		if (said.type !== who.step) return this.#refuse(ws, "bad");
		if (said.type === "join") {
			const code = readCode(said.code);
			const host = code && this.#there(code);
			if (!host) return this.#refuse(ws, "nocode");
			if ([...this.#guests.values()].filter((g) => (this.#who(g) as Guest).code === code).length >= MOST_WAITING) return this.#refuse(ws, "busy");
			const token = random(16);
			this.#guests.set(token, ws);
			await this.#step(ws, { ...who, step: "player", code, token }, FIRST);
			return this.#send(ws, { type: "token", token });
		}
		const host = this.#there(who.code!);
		if (!host) return this.#refuse(ws, "gone");
		if (said.type === "player") {
			await this.#step(ws, { ...who, step: "answer" }, ANSWER);
			return this.#send(host, { type: "knock", token: who.token, player: said.player });
		}
		// Each is told where the other is; at the same public address, on the home network too.
		const at = (this.#who(host) as Host).place!;
		const near = addressOf(at.address) === addressOf(said.place.address);
		this.#send(host, { type: "guest", token: who.token, place: near ? said.place : { ...said.place, local: [] } });
		this.#send(ws, { type: "host", place: near ? at : { ...at, local: [] } });
		this.#guests.delete(who.token!);
		this.#close(ws, 1000, "done");
	}

	// The host with this code, if they're heard from.
	#there(code: string): WebSocket | null {
		const ws = this.#hosts.get(code);
		if (!ws || !open(ws)) return null;
		const heard = this.ctx.getWebSocketAutoResponseTimestamp(ws)?.getTime() ?? 0;
		return this.now() - Math.max(heard, (this.#who(ws) as Host).since) < SILENT ? ws : null;
	}

	async #step(ws: WebSocket, who: Guest, time: number): Promise<void> {
		const until = this.now() + time;
		this.#keep(ws, { ...who, until });
		await this.#wake(until);
	}

	// ------------------------------------------------------------ all of them

	#who(ws: WebSocket): Host | Guest {
		return ws.deserializeAttachment() as Host | Guest;
	}

	#keep(ws: WebSocket, who: Host | Guest): void {
		ws.serializeAttachment(who);
	}

	#send(ws: WebSocket, said: object): void {
		try {
			ws.send(JSON.stringify(said));
		} catch {
			// (Closed a moment ago: its own end is seen to as it's told.)
		}
	}

	#close(ws: WebSocket, code: number, why: string): void {
		try {
			ws.close(code, why);
		} catch {
			// (Closed already.)
		}
	}

	#refuse(ws: WebSocket, reason: string, until?: number): void {
		const who = this.#who(ws);
		if (who.is === "guest" && who.token) this.#guests.delete(who.token);
		this.#send(ws, { type: "refused", reason, ...(until !== undefined && { until }) });
		this.#close(ws, 4000, reason);
		if (who.is === "host" && who.code && this.#hosts.get(who.code) === ws) this.#left(who.code);
	}

	#gone(ws: WebSocket): void {
		const who = this.#who(ws);
		if (who.is === "guest") {
			if (who.token && this.#guests.get(who.token) === ws) this.#guests.delete(who.token);
		} else if (who.code && this.#hosts.get(who.code) === ws) {
			this.#left(who.code);
		}
	}

	// A host has gone: their code is kept for them a while, and those on their way in are told.
	#left(code: string): void {
		this.#hosts.delete(code);
		this.#leave(code);
		this.#letGo(code);
	}

	#leave(code: string): void {
		const until = this.now() + CODE_KEPT;
		this.ctx.storage.sql.exec("UPDATE codes SET until = ? WHERE code = ?", until, code);
		this.ctx.waitUntil(this.#wake(until));
	}

	#letGo(code: string): void {
		for (const ws of [...this.#guests.values()]) if ((this.#who(ws) as Guest).code === code) this.#refuse(ws, "gone");
	}

	// Has the alarm go off by then.
	async #wake(by: number): Promise<void> {
		const set = await this.ctx.storage.getAlarm();
		if (set === null || set > by) await this.ctx.storage.setAlarm(by);
	}
}
