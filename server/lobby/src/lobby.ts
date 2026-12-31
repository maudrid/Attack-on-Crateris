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
import { Limit, seenAt, tooMany, whose } from "./limits";
import { addressOf, fromGuest, fromHost, isNear, type Game, type GuestSays, type HostSays, type Place, VERSION } from "./messages";
import { between, whereabouts, type Whereabouts } from "./places";

const SECOND = 1000;
const MINUTE = 60 * SECOND;

/** How long a code is kept for its host once their connection has ended. */
export const CODE_KEPT = 60 * MINUTE;
/** A host not heard from (it pings every 30 s) for so long isn't there. */
export const SILENT = 90 * SECOND;
/** How long each next thing is waited for: a first message, the host's answer, the guest's place (which it asks a STUN server for). */
export const FIRST = 10 * SECOND;
export const ANSWER = 15 * SECOND;
export const PROOF = 15 * SECOND; // (a slow computer's stretching of the password in it)
export const PLACE = 30 * SECOND;
/** How often the hosts are looked over for those that have gone without a word. */
export const SWEEP = 10 * MINUTE;
/** How many guests may be on their way into one game at once, and how many of them from one address. */
export const MOST_WAITING = 16;
export const MOST_TOGETHER = 3;
/** How many WebSockets of each kind one address may have open. */
export const MOST_OPEN = 16;
/** How many new codes a minute the hosts at one address may have: each is written down, and the free plan has so many writes a day. */
export const MOST_CODES = 10;
/** How many games one address may have in the list, and how many the list tells of at once, the nearest. */
export const MOST_LISTED = 4;
export const MOST_TOLD = 100;

// What's kept with each WebSocket, for as long as it's open: it outlasts the lobby's sleep.
type Host = { is: "host"; from: string; since: number; code?: string; place?: Place; until?: number; where?: Whereabouts; id?: string; listed?: Game };
type Guest = {
	is: "guest";
	from: string;
	/** When it's given up on. */
	until: number;
	step: "join" | "player" | "answer" | "proof" | "place";
	code?: string;
	token?: string;
	player?: string;
	key?: string;
	/** Their answer to the password the host's game asked for, till that has looked at it. */
	proof?: string;
};

const open = (ws: WebSocket): boolean => ws.readyState === WebSocket.OPEN;

/**
 * The lobby, one for everyone: it gives hosts their codes, and introduces
 * whoever has one to its host. Players' addresses are kept with their
 * WebSockets alone; stored are only the codes, each with a hash of the secret
 * that takes it back and its game's id in the list, until an hour after its host has gone.
 */
export class LobbyObject extends DurableObject<Env> {
	/** The time (tests set their own). */
	now = (): number => Date.now();

	readonly #hosts = new Map<string, WebSocket>(); // by code
	readonly #guests = new Map<string, WebSocket>(); // by token
	#alarm: number | null = null; // when it's set for
	readonly #says = new Limit<WebSocket>(240, MINUTE);
	readonly #codes = new Limit<string>(MOST_CODES, MINUTE);

	constructor(ctx: DurableObjectState, env: Env) {
		super(ctx, env);
		ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
		ctx.storage.sql.exec("CREATE TABLE IF NOT EXISTS codes (code TEXT PRIMARY KEY, secret TEXT NOT NULL, game TEXT NOT NULL, until INTEGER) WITHOUT ROWID");
		void ctx.blockConcurrencyWhile(async () => this.#recall(await ctx.storage.getAlarm()));
	}

	// All it knew before it slept.
	#recall(alarm: number | null): void {
		this.#alarm = alarm;
		for (const ws of this.ctx.getWebSockets()) {
			// One closed here may be among them yet, till the game says so too: another may have its code since.
			if (!open(ws)) continue;
			const who = this.#who(ws);
			if (who.is === "host" && who.code) this.#hosts.set(who.code, ws);
			else if (who.is === "guest" && who.token) this.#guests.set(who.token, ws);
		}
		// The hosts whose connections ended without a word, as they do when the service is put up anew.
		for (const { code } of this.ctx.storage.sql.exec<{ code: string }>("SELECT code FROM codes WHERE until IS NULL").toArray())
			if (!this.#hosts.has(code)) this.#left(code);
	}

	override fetch(request: Request): Response {
		const from = seenAt(request);
		const { pathname } = new URL(request.url);
		if (pathname === "/list") return Response.json({ service: "crateris-lobby", version: VERSION, games: this.#list(whereabouts(request)) }, { headers: { "Cache-Control": "no-store" } });
		const kind = pathname === "/host" ? "host" : "guest";
		const where = kind === "host" ? whereabouts(request) : undefined; // (a guest's isn't kept)
		const now = this.now();
		if (this.ctx.getWebSockets(`${kind} ${whose(from)}`).filter(open).length >= MOST_OPEN) return tooMany();
		const { 0: theirs, 1: ours } = new WebSocketPair();
		this.ctx.acceptWebSocket(ours, [`${kind} ${whose(from)}`]);
		const until = now + FIRST;
		this.#keep(ours, kind === "host" ? { is: "host", from, since: now, until, ...(where && { where }) } : { is: "guest", from, until, step: "join" });
		this.#wake();
		return new Response(null, { status: 101, webSocket: theirs });
	}

	override async webSocketMessage(ws: WebSocket, text: string | ArrayBuffer): Promise<void> {
		if (!open(ws)) return; // (refused already)
		const who = this.#who(ws);
		if (!this.#says.take(ws, this.now())) return this.#refuse(ws, "slow");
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

	override alarm(): void {
		this.#alarm = 0; // (not to be set again before all that's due is done)
		try {
			const now = this.now();
			for (const ws of this.ctx.getWebSockets()) {
				const who = this.#who(ws);
				if (!open(ws)) continue;
				if (who.until !== undefined ? who.until <= now : who.is === "host" && this.#silent(ws, who)) this.#refuse(ws, "late");
			}
			this.ctx.storage.sql.exec("DELETE FROM codes WHERE until <= ?", now);
		} finally {
			this.#alarm = null; // (though it failed: whatever comes next then sets it)
		}
		this.#wake();
	}

	// ------------------------------------------------------------ the list

	// The open games as one who's there sees them: the nearest first, by the estimate itself, so that a change in their
	// own part of it moves every game's alike; then those it can't tell of, by name. No address, code or place is told.
	#list(where: Whereabouts | undefined): object[] {
		const games = [...this.#hosts]
			.filter(([code]) => this.#there(code))
			.map(([, ws]) => this.#who(ws) as Host)
			.flatMap(({ listed, id, where: theirs }) => (listed ? [{ id, game: listed, continent: theirs?.continent, ping: where && theirs ? between(where, theirs) : Infinity }] : []));
		return games
			.sort((a, b) => (a.ping === b.ping ? (a.game.name < b.game.name ? -1 : 1) : a.ping - b.ping))
			.slice(0, MOST_TOLD)
			.map(({ id, game, continent, ping }) => ({ id, ...game, ...(continent && { continent }), ...(ping < Infinity && { ping: Math.max(10, Math.round(ping / 10) * 10) }) }));
	}

	// A host's game in the list, or as it is by now.
	#listed(ws: WebSocket, who: Host, game: Game): void {
		const hidden = this.env.HIDE.toLowerCase().split(",").map((name) => name.trim()).filter(Boolean);
		const others = [...this.#hosts].filter(([code, other]) => other !== ws && this.#there(code)).map(([, other]) => this.#who(other) as Host);
		const why = hidden.some((name) => game.name.toLowerCase().includes(name)) ? "hidden"
			: others.filter((other) => other.listed && whose(other.from) === whose(who.from)).length >= MOST_LISTED ? "many" : null;
		const { listed, ...rest } = who;
		this.#keep(ws, why ? rest : { ...rest, listed: game });
		if (why || !listed) this.#send(ws, why ? { type: "unlisted", reason: why } : { type: "listed" });
	}

	// ------------------------------------------------------------ a host

	async #host(ws: WebSocket, who: Host, said: HostSays): Promise<void> {
		if (said.type === "answer") return this.#answered(who, said);
		if (said.type === "ask") return this.#asked(who, said);
		if (said.type === "list" && who.code !== undefined) return this.#listed(ws, who, said.game);
		if (said.type === "unlist" && who.code !== undefined) {
			const { listed: _, ...rest } = who;
			return this.#keep(ws, rest);
		}
		if (said.type === "list" || said.type === "unlist" || (said.type === "host") === (who.code !== undefined)) return this.#refuse(ws, "bad");
		if (said.type === "host" && !this.#own(who.from, said.place)) return this.#refuse(ws, "elsewhere");
		// (The code stays; no reason to put a game out of the lobby.)
		if (said.type === "newcode" && !this.#codes.take(whose(who.from), this.now())) return this.#send(ws, { type: "kept", code: who.code });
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
		// What the list calls the game is its own for as long as its code is kept, and goes on with a new code: one who has just picked it gets there, though its host's connection broke meanwhile.
		const id = who.id ?? this.ctx.storage.sql.exec<{ game: string }>("SELECT game FROM codes WHERE code = ?", code).toArray()[0]?.game ?? random(8);
		const before = this.#hosts.get(code);
		this.#hosts.set(code, ws);
		this.#keep(ws, { ...who, code, id });
		this.ctx.storage.sql.exec("INSERT OR REPLACE INTO codes (code, secret, game, until) VALUES (?, ?, ?, NULL)", code, secret, id);
		if (before && before !== ws) this.#close(before, 4001, "replaced");
		this.#send(ws, { type: "hosting", code, secret: mine, seen: who.from });
		// Those whose knock, or their answer about the password, went to the connection it had before.
		for (const guest of this.#waiting(code)) if (guest.step === "answer") this.#knock(ws, guest);
		this.#wake();
	}

	// One of a host's guests that waits for its answer, if they haven't gone meanwhile.
	#theirs(who: Host, token: string): [WebSocket, Guest] | null {
		const guest = this.#guests.get(token);
		const them = guest && this.#who(guest);
		return guest && them?.is === "guest" && them.code === who.code && them.step === "answer" ? [guest, them] : null;
	}

	// The game has a password: the guest's game answers the host's, or goes, to come again once its player has typed one.
	#asked(who: Host, said: HostSays & { type: "ask" }): void {
		const [guest, them] = this.#theirs(who, said.token) ?? [];
		if (!guest || !them) return;
		const { proof: _, ...rest } = them;
		this.#step(guest, { ...rest, step: "proof" }, PROOF);
		this.#send(guest, { type: "ask", number: said.number, salt: said.salt, service: said.service });
	}

	#answered(who: Host, said: HostSays & { type: "answer" }): void {
		const [guest, them] = this.#theirs(who, said.token) ?? [];
		if (!guest || !them) return;
		if (!said.ok) return this.#refuse(guest, said.reason!, said.until);
		this.#step(guest, { ...them, step: "place" }, PLACE);
		this.#send(guest, { type: "welcome" });
	}

	// ------------------------------------------------------------ a guest

	#guest(ws: WebSocket, who: Guest, said: GuestSays): void {
		if (said.type !== who.step) return this.#refuse(ws, "bad");
		if (said.type === "join") {
			const code = "game" in said ? this.#codeOf(said.game) : readCode(said.code);
			const host = code && this.#there(code);
			if (!host) return this.#refuse(ws, "game" in said ? "gone" : "nocode");
			const others = this.#waiting(code);
			if (others.length >= MOST_WAITING || others.filter((g) => whose(g.from) === whose(who.from)).length >= MOST_TOGETHER) return this.#refuse(ws, "busy");
			const token = random(16);
			this.#guests.set(token, ws);
			this.#step(ws, { ...who, step: "player", code, token }, FIRST);
			return this.#send(ws, { type: "token", token });
		}
		const host = this.#there(who.code!);
		if (!host) return this.#refuse(ws, "gone");
		if (said.type === "player") {
			const knocking = { ...who, step: "answer", player: said.player, key: said.key } as const;
			this.#step(ws, knocking, ANSWER);
			return this.#knock(host, knocking);
		}
		if (said.type === "proof") {
			const answering = { ...who, step: "answer", proof: said.proof } as const;
			this.#step(ws, answering, ANSWER);
			return this.#knock(host, answering);
		}
		if (!this.#own(who.from, said.place)) return this.#refuse(ws, "elsewhere");
		// Each is told where the other is; behind one address (or with the lobby on their home network), at home too.
		const { from, place } = this.#who(host) as Host;
		const at = place!;
		const near = whose(from) === whose(who.from) || (isNear(from) && isNear(who.from));
		this.#send(host, { type: "guest", token: who.token, place: near ? said.place : { ...said.place, local: [] } });
		this.#send(ws, { type: "host", place: near ? at : { ...at, local: [] } });
		this.#guests.delete(who.token!);
		this.#close(ws, 1000, "done");
	}

	#knock(host: WebSocket, guest: Guest): void {
		if (guest.proof !== undefined) this.#send(host, { type: "proof", token: guest.token, proof: guest.proof });
		else this.#send(host, { type: "knock", token: guest.token, player: guest.player, key: guest.key, seen: guest.from });
	}

	// Whether a place is where its game is seen to be: no one may have others' games send to someone else's address.
	// (With the lobby on the home network the public address can't be seen.)
	#own(from: string, place: Place): boolean {
		return isNear(from) || addressOf(place.address) === from;
	}

	// The code of a game that's in the list.
	#codeOf(id: string): string | null {
		return [...this.#hosts].find(([, ws]) => {
			const its = this.#who(ws) as Host;
			return its.listed && its.id === id;
		})?.[0] ?? null;
	}

	// The guests on their way in by a code.
	#waiting(code: string): Guest[] {
		return [...this.#guests.values()].map((ws) => this.#who(ws) as Guest).filter((g) => g.code === code);
	}

	// The host with this code, if they're heard from.
	#there(code: string): WebSocket | null {
		const ws = this.#hosts.get(code);
		return ws && open(ws) && !this.#silent(ws, this.#who(ws) as Host) ? ws : null;
	}

	#silent(ws: WebSocket, who: Host): boolean {
		const heard = this.ctx.getWebSocketAutoResponseTimestamp(ws)?.getTime() ?? 0;
		return this.now() - Math.max(heard, who.since) >= SILENT;
	}

	#step(ws: WebSocket, who: Guest, time: number): void {
		this.#keep(ws, { ...who, until: this.now() + time });
		this.#wake();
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
		this.ctx.storage.sql.exec("UPDATE codes SET until = ? WHERE code = ?", this.now() + CODE_KEPT, code);
		this.#wake();
	}

	#letGo(code: string): void {
		for (const ws of [...this.#guests.values()]) if ((this.#who(ws) as Guest).code === code) this.#refuse(ws, "gone");
	}

	// Has the alarm go off when there's next something to do. (Nothing waits here, so no two of these mix up their times.)
	#wake(): void {
		const now = this.now();
		const next = [
			...this.ctx.getWebSockets().filter(open).map((ws) => this.#who(ws).until ?? now + SWEEP),
			this.ctx.storage.sql.exec<{ until: number | null }>("SELECT MIN(until) AS until FROM codes").one().until,
		].filter((t) => t !== null);
		const by = Math.min(...next);
		if (next.length === 0 || (this.#alarm !== null && this.#alarm <= by)) return;
		this.#alarm = by;
		this.ctx.waitUntil(this.ctx.storage.setAlarm(by));
	}

}
