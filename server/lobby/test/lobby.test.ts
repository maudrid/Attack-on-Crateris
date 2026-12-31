// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

import { evictDurableObject, runDurableObjectAlarm, runInDurableObject } from "cloudflare:test";
import { env, exports } from "cloudflare:workers";
import { afterEach, describe, expect, it } from "vitest";
import { hash, LETTERS, newCode, readCode } from "../src/codes";
import { Limit, seenAt, whose } from "../src/limits";
import { ANSWER, CODE_KEPT, FIRST, type LobbyObject, MOST_CODES, MOST_LISTED, MOST_OPEN, MOST_TOLD, MOST_TOGETHER, MOST_WAITING, PLACE, PROOF, SILENT, SWEEP } from "../src/lobby";
import { endpoint, fromGuest, fromHost, isNear, MOST_NAME, VERSION } from "../src/messages";
import { between, KM_A_MS, WHEREABOUTS } from "../src/places";

type Said = Record<string, any>;

const lobby = () => env.LOBBY.get(env.LOBBY.idFromName("lobby"));
const PLAYER = "ab".repeat(32);
const KEY = "cd".repeat(32);

// Every player has an internet address of their own, so that no test meets another's limits.
let last = 0;
const address = () => `198.51.${100 + (++last >> 8)}.${last & 255}`;

/** One end of a WebSocket to the service, and what it's been told. */
class Game {
	readonly #told: Said[] = [];
	readonly #waiting: ((said: Said) => void)[] = [];
	closed: { code: number; reason: string } | null = null;

	constructor(
		readonly ws: WebSocket,
		readonly from: string,
	) {
		ws.accept();
		ws.addEventListener("message", ({ data }) => {
			const said = data === "pong" ? { type: "pong" } : (JSON.parse(data as string) as Said);
			const next = this.#waiting.shift();
			if (next) next(said);
			else this.#told.push(said);
		});
		ws.addEventListener("close", ({ code, reason }) => {
			this.closed = { code, reason };
			for (const next of this.#waiting.splice(0)) next({ type: "closed", code });
		});
		games.push(this);
	}

	say(said: object | string): this {
		this.ws.send(typeof said === "string" ? said : JSON.stringify(said));
		return this;
	}

	async told(): Promise<Said> {
		const said = this.#told.shift();
		if (said) return said;
		if (this.closed) return { type: "closed", code: this.closed.code };
		return new Promise((next) => this.#waiting.push(next));
	}

	/** Nothing more had been said, once the service has answered something else. */
	async quiet(): Promise<void> {
		expect(await this.say("ping").told()).toEqual({ type: "pong" });
	}
}

const games: Game[] = [];

async function open(path: "/host" | "/join", from = address(), headers: Record<string, string> = {}, cf: object = {}): Promise<Game> {
	const answer = await exports.default.fetch(`https://lobby.test${path}`, { cf, headers: { Upgrade: "websocket", "CF-Connecting-IP": from, ...headers } } as RequestInit);
	expect(answer.status).toBe(101);
	return new Game(answer.webSocket!, from);
}

const place = (from: string, more: object = {}) => ({ address: `${from}:24642`, local: ["192.168.1.20:24642"], ...more });

async function host(from = address(), more: object = {}, cf: object = {}): Promise<Game & { code: string; secret: string }> {
	const game = await open("/host", from, {}, cf);
	const said = await game.say({ type: "host", place: place(from), ...more }).told();
	expect(said).toMatchObject({ type: "hosting", seen: from });
	return Object.assign(game, { code: said.code as string, secret: said.secret as string });
}

/** A guest with a code, as far as the host's being asked. */
async function knock(at: Game & { code: string }, from = address()): Promise<Game & { token: string }> {
	const game = await open("/join", from);
	const { type, token } = await game.say({ type: "join", code: at.code }).told();
	expect(type).toBe("token");
	game.say({ type: "player", player: PLAYER, key: KEY });
	expect(await at.told()).toEqual({ type: "knock", token, player: PLAYER, key: KEY, seen: from });
	return Object.assign(game, { token: token as string });
}

/** The lobby's clock goes on by so much, and its alarm goes off. */
let ahead = 0;
async function later(time: number): Promise<void> {
	ahead += time;
	const by = ahead;
	await runInDurableObject(lobby(), (it: LobbyObject) => void (it.now = () => Date.now() + by));
	await runDurableObjectAlarm(lobby());
}

const codes = () => runInDurableObject(lobby(), (_, state) => state.storage.sql.exec("SELECT * FROM codes").toArray());

afterEach(async () => {
	for (const game of games.splice(0)) if (!game.closed) game.ws.close(1000, "over");
	await later(0);
});

describe("the greeting", () => {
	it("says what the service is, and the STUN server to ask", async () => {
		const answer = await exports.default.fetch("https://lobby.test/");
		expect(await answer.json()).toEqual({ service: "crateris-lobby", version: VERSION, stun: "stun.cloudflare.com:3478" });
	});

	it("has nothing else for a browser", async () => {
		const status = async (path: string, init?: RequestInit) => (await exports.default.fetch(`https://lobby.test${path}`, init)).status;
		expect(await status("/games")).toBe(404);
		expect(await status("/list", { method: "POST" })).toBe(404);
		expect(await status("/list", { headers: { Origin: "https://example.org" } })).toBe(403);
		expect(await status("/", { method: "POST" })).toBe(404);
		expect(await status("/host")).toBe(426);
		expect(await status("/host", { headers: { Upgrade: "websocket", Origin: "https://example.org" } })).toBe(403);
	});
});

// Where Cloudflare says a player is, and its round trip to them.
const LONDON = { latitude: "51.50000", longitude: "-0.10000", continent: "EU", clientTcpRtt: 10 };
const PARIS = { latitude: "48.90000", longitude: "2.30000", continent: "EU", clientTcpRtt: 14 };
const SYDNEY = { latitude: "-33.90000", longitude: "151.20000", continent: "OC", clientTcpRtt: 20 };
const GAME = { name: "Zelnick", kind: "story", year: 2156, players: 2, seats: 4, password: false, protocol: 67 };

async function list(cf: object = LONDON, from = address(), headers: Record<string, string> = {}): Promise<Said[]> {
	const answer = await exports.default.fetch("https://lobby.test/list", { cf, headers: { "CF-Connecting-IP": from, ...headers } } as RequestInit);
	expect(answer.status).toBe(200);
	return ((await answer.json()) as { games: Said[] }).games;
}

async function listed(game: object = {}, cf: object = PARIS, from = address()): Promise<Game & { code: string; secret: string }> {
	const its = await host(from, {}, cf);
	expect(await its.say({ type: "list", game: { ...GAME, ...game } }).told()).toEqual({ type: "listed" });
	return its;
}

describe("the list", () => {
	it("has the games whose hosts asked for it, and tells no address, code or place", async () => {
		await host();
		const from = address();
		const game = await listed({}, PARIS, from);
		const [one, ...others] = await list();
		expect(others).toEqual([]);
		expect(one).toEqual({ id: expect.stringMatching(/^[\w-]{11}$/), ...GAME, continent: "EU", ping: 30 });
		for (const secret of [from, game.code, "48.9", "2.3"]) expect(JSON.stringify(one)).not.toContain(secret);
	});

	it("has the nearest first, those it can't tell of last, by name", async () => {
		await listed({ name: "Far" }, SYDNEY);
		await listed({ name: "Nowhere" }, {});
		await listed({ name: "Lost" }, { ...PARIS, clientTcpRtt: undefined });
		await listed({ name: "Near" }, PARIS);
		const games = await list();
		expect(games.map((g) => [g.name, g.ping, g.continent])).toEqual([["Near", 30, "EU"], ["Far", 310, "OC"], ["Lost", undefined, undefined], ["Nowhere", undefined, undefined]]);
		// One the service knows no place of sees them all without.
		expect((await list({})).map((g) => [g.name, g.ping])).toEqual([["Far", undefined], ["Lost", undefined], ["Near", undefined], ["Nowhere", undefined]]);
	});

	it("takes no one's own word for where they are", async () => {
		await listed();
		const lie = { [WHEREABOUTS]: JSON.stringify({ lat: 48.9, lon: 2.3, rtt: 0 }) };
		expect((await list({}, address(), lie))[0]!.ping).toBeUndefined();
		expect((await list(LONDON, address(), lie))[0]!.ping).toBe(30);
	});

	it("tells no places at home, where Cloudflare's tools make one up", async () => {
		await listed();
		expect((await list(LONDON, "192.168.1.7"))[0]!.ping).toBeUndefined();
		const home = await host("192.168.1.20", { place: place("203.0.113.9") }, LONDON);
		await home.say({ type: "list", game: { ...GAME, name: "Home" } }).told();
		const its = (await list()).find((g) => g.name === "Home")!;
		expect([its.ping, its.continent]).toEqual([undefined, undefined]);
	});

	it("has a game as it is by now, under the same name for it, till its host takes it out or goes", async () => {
		const game = await listed();
		const id = (await list())[0]!.id;
		await game.say({ type: "list", game: { ...GAME, players: 4, password: true } }).quiet();
		expect(await list()).toMatchObject([{ id, players: 4, password: true }]);
		// Another code doesn't change it.
		expect((await game.say({ type: "newcode" }).told()).type).toBe("hosting");
		expect(await list()).toMatchObject([{ id }]);
		await game.say({ type: "unlist" }).quiet();
		expect(await list()).toEqual([]);
		await game.say({ type: "list", game: GAME }).told();
		expect(await list()).toMatchObject([{ id }]);
		game.ws.close(1000);
		await expect.poll(async () => (await list()).length).toBe(0);
	});

	it("calls a game the same when its host is back after a break, new code or not", async () => {
		const game = await listed();
		const id = (await list())[0]!.id;
		const { code, secret } = await game.say({ type: "newcode" }).told();
		game.ws.close(1000);
		await expect.poll(async () => (await list()).length).toBe(0);
		const back = await host(address(), { code, secret });
		expect(back.code).toBe(code);
		await back.say({ type: "list", game: GAME }).told();
		expect(await list()).toMatchObject([{ id }]);
		const guest = await open("/join");
		expect((await guest.say({ type: "join", game: id }).told()).type).toBe("token");
	});

	it("leaves out a host that isn't heard from, and outlasts the lobby's sleep", async () => {
		await listed();
		await evictDurableObject(lobby());
		expect(await list()).toHaveLength(1);
		await later(SILENT);
		expect(await list()).toHaveLength(0);
		ahead = 0;
	});

	it("brings one who picks a game to its host, as a code does", async () => {
		const game = await listed();
		const id = (await list())[0]!.id;
		const from = address();
		const guest = await open("/join", from);
		const { token } = await guest.say({ type: "join", game: id }).told();
		guest.say({ type: "player", player: PLAYER, key: KEY });
		expect(await game.told()).toEqual({ type: "knock", token, player: PLAYER, key: KEY, seen: from });
		game.say({ type: "answer", token, ok: true });
		expect(await guest.told()).toEqual({ type: "welcome" });
		guest.say({ type: "place", place: place(from) });
		expect(await guest.told()).toMatchObject({ type: "host" });

		await game.say({ type: "unlist" }).told();   // (the guest's place)
		await game.quiet();
		const late = await open("/join");
		expect(await late.say({ type: "join", game: id }).told()).toEqual({ type: "refused", reason: "gone" });
	});

	it("has so many games of one address, and none by a name the service hides", async () => {
		const from = address();
		const games = [];
		for (let i = 0; i < MOST_LISTED; ++i) games.push(await listed({}, PARIS, from));
		const more = await host(from);
		expect(await more.say({ type: "list", game: GAME }).told()).toEqual({ type: "unlisted", reason: "many" });
		await games[0]!.say({ type: "unlist" }).quiet();
		expect(await more.say({ type: "list", game: GAME }).told()).toEqual({ type: "listed" });
		await runInDurableObject(lobby(), (it: LobbyObject) => void ((it as unknown as { env: { HIDE: string } }).env = { ...env, HIDE: "rude, Other " }));
		const rude = await listed({ name: "Nice" });
		expect(await rude.say({ type: "list", game: { ...GAME, name: "so RUDE" } }).told()).toEqual({ type: "unlisted", reason: "hidden" });
		expect((await list()).map((g) => g.name)).not.toContain("Nice");
		await evictDurableObject(lobby());
	});

	it("takes only what a game can be", async () => {
		const says = (more: object) => fromHost(JSON.stringify({ type: "list", game: { ...GAME, ...more } }));
		expect(says({ more: 1 })).toEqual({ type: "list", game: GAME });
		expect(says({ kind: "melee", year: undefined })).not.toBeNull();
		for (const name of ["Ünï 7", "Капитан", "x".repeat(MOST_NAME)]) expect(says({ name })).not.toBeNull();
		for (const name of ["", " a", "a\nb", "a\u202eb", "a\u2028b", "\ud800", "x".repeat(MOST_NAME + 1), 7]) expect(says({ name })).toBeNull();
		for (const more of [{ kind: "other" }, { year: -1 }, { players: 1.5 }, { players: "2" }, { seats: 100 }, { password: 1 }, { protocol: undefined }]) expect(says(more)).toBeNull();
		// Not before the game is hosted, which is a code's to say.
		expect(await (await open("/host")).say({ type: "list", game: GAME }).told()).toEqual({ type: "refused", reason: "bad" });
	});

	it("tells of the nearest, however many there are", async () => {
		const all = [];
		for (let i = 0; i <= MOST_TOLD; ++i) all.push(await listed({ name: `n${i}` }, { ...PARIS, clientTcpRtt: i * 10 }));
		const games = await list();
		expect(games).toHaveLength(MOST_TOLD);
		expect(games.map((g) => g.name)).not.toContain(`n${MOST_TOLD}`);
	});

	it("estimates the way between two", () => {
		const at = (lat: number, lon: number, rtt = 0) => ({ lat, lon, rtt });
		expect(between(at(10, 20, 3), at(10, 20, 4))).toBe(7);
		expect(between(at(0, 0), at(0, 180)) * KM_A_MS).toBeCloseTo(20015, 0);
		expect(between(at(0, 179), at(0, -179)) * KM_A_MS).toBeCloseTo(222.4, 0);
	});
});

describe("a host", () => {
	it("is given a code, and the address it's seen at", async () => {
		const [a, b] = [await host(), await host()];
		expect(readCode(a.code)).toBe(a.code);
		expect(a.code).not.toBe(b.code);
		// Of the secret only a hash is kept, and of the host's address nothing.
		const kept = await codes();
		expect(kept).toContainEqual({ game: expect.any(String), code: a.code, secret: await hash(a.secret), until: null });
		expect(JSON.stringify(kept)).not.toContain(a.from);
	});

	it("takes its code back with its secret, an hour long", async () => {
		const first = await host();
		first.ws.close(1000);
		await expect.poll(async () => (await codes()).find((c) => c.code === first.code)?.until).toBeTypeOf("number");
		await later(CODE_KEPT - 60_000);
		const again = await host(address(), { code: first.code, secret: first.secret });
		expect([again.code, again.secret]).toEqual([first.code, first.secret]);
		again.ws.close(1000);
		await expect.poll(async () => (await codes()).find((c) => c.code === first.code)?.until).toBeTypeOf("number");
		await later(CODE_KEPT + 60_000);
		expect((await codes()).find((c) => c.code === first.code)).toBeUndefined();
		const late = await host(address(), { code: first.code, secret: first.secret });
		expect(late.code).not.toBe(first.code);
		expect(late.secret).not.toBe(first.secret);
	});

	it("doesn't get another's code without its secret", async () => {
		const one = await host();
		const other = await host(address(), { code: one.code, secret: "x".repeat(43) });
		expect(other.code).not.toBe(one.code);
		await knock(one);
	});

	it("replaces its own older connection, which a break may have left open", async () => {
		const old = await host();
		const back = await host(address(), { code: old.code, secret: old.secret });
		expect(await old.told()).toEqual({ type: "closed", code: 4001 });
		await knock(back);
		expect((await codes()).find((c) => c.code === old.code)?.until).toBeNull();
	});

	it("changes its code, the old one leading nowhere", async () => {
		const game = await host();
		const old = game.code;
		const guest = await knock(game);
		const { type, code, secret } = await game.say({ type: "newcode" }).told();
		expect(type).toBe("hosting");
		expect(code).not.toBe(old);
		expect(secret).not.toBe(game.secret);
		expect(await guest.told()).toEqual({ type: "refused", reason: "gone" });
		expect(await (await open("/join")).say({ type: "join", code: old }).told()).toEqual({ type: "refused", reason: "nocode" });
		game.code = code;
		await knock(game);
		expect((await codes()).map((c) => c.code)).not.toContain(old);
	});

	it("has one code, however fast it asks for others", async () => {
		const before = (await codes()).length;
		const game = await host();
		for (let i = 0; i < 5; ++i) game.say({ type: "newcode" });
		const given: string[] = [];
		await expect.poll(async () => (given.push((await game.told()).code as string), given.length)).toBe(5);
		const kept = (await codes()).map((c) => c.code);
		expect(kept).toContain(given.at(-1));
		expect(kept.length).toBe(before + 1);
	});
});

describe("a guest", () => {
	it("is brought to the host once the host has said yes", async () => {
		const at = await host();
		const guest = await open("/join");
		const { token } = await guest.say({ type: "join", code: ` ${at.code.slice(0, 3).toLowerCase()} ${at.code.slice(3)}` }).told();
		await at.quiet(); // not asked before who it is is known
		guest.say({ type: "player", player: PLAYER, key: KEY });
		expect(await at.told()).toEqual({ type: "knock", token, player: PLAYER, key: KEY, seen: guest.from });
		await guest.quiet();
		at.say({ type: "answer", token, ok: true });
		expect(await guest.told()).toEqual({ type: "welcome" });
		guest.say({ type: "place", place: place(guest.from) });
		// Neither is told the other's places at home, as they're at different ones.
		expect(await at.told()).toEqual({ type: "guest", token, place: { address: `${guest.from}:24642`, local: [] } });
		expect(await guest.told()).toEqual({ type: "host", place: { address: `${at.from}:24642`, local: [] } });
		expect(await guest.told()).toEqual({ type: "closed", code: 1000 });
	});

	it("is told the host's place at home when both are behind one address, and the port its router opened", async () => {
		const home = address();
		const game = await open("/host", home);
		const { code } = await game.say({ type: "host", place: place(home, { router: 24643 }) }).told();
		const guest = await knock(Object.assign(game, { code: code as string }), home);
		game.say({ type: "answer", token: guest.token, ok: true });
		await guest.told();
		guest.say({ type: "place", place: { address: `${home}:50000`, local: ["192.168.1.21:24642"] } });
		expect(await game.told()).toMatchObject({ type: "guest", place: { local: ["192.168.1.21:24642"] } });
		expect(await guest.told()).toEqual({ type: "host", place: { address: `${home}:24642`, router: 24643, local: ["192.168.1.20:24642"] } });
	});

	it("isn't told where the host is by a host that says no, but why and until when", async () => {
		const at = await host();
		const guest = await knock(at);
		at.say({ type: "answer", token: guest.token, ok: false, reason: "banned", until: 1798761600 });
		expect(await guest.told()).toEqual({ type: "refused", reason: "banned", until: 1798761600 });
		expect(await guest.told()).toEqual({ type: "closed", code: 4000 });
	});

	it("can't go ahead of the host's answer", async () => {
		const at = await host();
		const guest = await knock(at);
		guest.say({ type: "place", place: place(guest.from) });
		expect(await guest.told()).toEqual({ type: "refused", reason: "bad" });
		await at.quiet();
	});

	it("isn't let in by another host", async () => {
		const [at, other] = [await host(), await host()];
		const guest = await knock(at);
		other.say({ type: "answer", token: guest.token, ok: true });
		await other.quiet();
		await guest.quiet();
	});

	it("is refused a code no host has", async () => {
		for (const code of [newCode(), "", "AAAAAA", "K7M2Q", "x".repeat(500)])
			expect(await (await open("/join")).say({ type: "join", code }).told()).toEqual({ type: "refused", reason: "nocode" });
	});

	it("is told when the host goes", async () => {
		const at = await host();
		const guest = await knock(at);
		at.ws.close(1000);
		expect(await guest.told()).toEqual({ type: "refused", reason: "gone" });
	});

	it("isn't waited for, nor waits, for ever", async () => {
		const [idle, silent] = [await open("/join"), await open("/host")];
		const at = await host();
		await later(FIRST);
		for (const game of [idle, silent]) expect(await game.told()).toEqual({ type: "refused", reason: "late" });
		const asked = await knock(at);
		await later(ANSWER);
		expect(await asked.told()).toEqual({ type: "refused", reason: "late" });
		const welcome = await knock(at);
		at.say({ type: "answer", token: welcome.token, ok: true });
		await welcome.told();
		await later(PLACE);
		expect(await welcome.told()).toEqual({ type: "refused", reason: "late" });
		await at.quiet(); // the host stays
	});
});

describe("a password", () => {
	const ask = { type: "ask", number: "01".repeat(16), salt: "23".repeat(16), service: "http://192.168.1.5:8787" };
	const proof = "ef".repeat(32);

	it("is asked for and answered through the lobby, before anyone's told where the other is", async () => {
		const at = await host();
		const guest = await knock(at);
		at.say({ ...ask, token: guest.token });
		expect(await guest.told()).toEqual(ask);
		expect(await guest.say({ type: "proof", proof }).quiet()).toBeUndefined();
		expect(await at.told()).toEqual({ type: "proof", token: guest.token, proof });
		at.say({ type: "answer", token: guest.token, ok: true });
		expect(await guest.told()).toEqual({ type: "welcome" });
	});

	it("that's wrong ends the join", async () => {
		const at = await host();
		const guest = await knock(at);
		at.say({ ...ask, token: guest.token });
		await guest.told();
		guest.say({ type: "proof", proof });
		await at.told();
		at.say({ type: "answer", token: guest.token, ok: false, reason: "wrongpassword" });
		expect(await guest.told()).toEqual({ type: "refused", reason: "wrongpassword" });
		expect(await guest.told()).toEqual({ type: "closed", code: 4000 });
	});

	it("isn't gone past: nothing but the answer is taken, and that in time", async () => {
		const at = await host();
		const [hasty, slow] = [await knock(at), await knock(at)];
		for (const guest of [hasty, slow]) {
			at.say({ ...ask, token: guest.token });
			await guest.told();
		}
		at.say({ type: "answer", token: hasty.token, ok: true }); // (a yes to what wasn't answered is none)
		await at.quiet();
		expect(await hasty.say({ type: "place", place: place(hasty.from) }).told()).toEqual({ type: "refused", reason: "bad" });
		await later(PROOF);
		expect(await slow.told()).toEqual({ type: "refused", reason: "late" });
	});

	it("is asked for by the guest's own host alone", async () => {
		const [at, other] = [await host(), await host()];
		const guest = await knock(at);
		await other.say({ ...ask, token: guest.token }).quiet();
		await guest.quiet();
	});

	it("answered as the host's connection broke is said again to its next", async () => {
		const at = await host();
		const guest = await knock(at);
		at.say({ ...ask, token: guest.token });
		await guest.told();
		guest.say({ type: "proof", proof });
		await at.told();
		const back = await host(address(), { code: at.code, secret: at.secret });
		expect(await back.told()).toEqual({ type: "proof", token: guest.token, proof });
		// Asked anew (the password changed meanwhile, say), it's answered anew.
		back.say({ ...ask, token: guest.token, number: "45".repeat(16) });
		expect(await guest.told()).toEqual({ ...ask, number: "45".repeat(16) });
		await guest.say({ type: "proof", proof: PLAYER }).quiet();
		expect(await back.told()).toEqual({ type: "proof", token: guest.token, proof: PLAYER });
	});
});

describe("the lobby", () => {
	it("remembers everyone through its sleep", async () => {
		const at = await host();
		const guest = await knock(at);
		await evictDurableObject(lobby());
		at.say({ type: "answer", token: guest.token, ok: true });
		expect(await guest.told()).toEqual({ type: "welcome" });
		await evictDurableObject(lobby());
		guest.say({ type: "place", place: place(guest.from) });
		expect(await at.told()).toMatchObject({ type: "guest", token: guest.token });
		expect(await guest.told()).toMatchObject({ type: "host" });
	});

	it("keeps the codes of hosts it lost without a word", async () => {
		const at = await host();
		await evictDurableObject(lobby(), { webSockets: "close" });
		await runInDurableObject(lobby(), () => {});
		expect((await codes()).find((c) => c.code === at.code)?.until).toBeTypeOf("number");
		expect((await host(address(), { code: at.code, secret: at.secret })).code).toBe(at.code);
	});

	it("takes a host not heard from for one that's gone", async () => {
		const at = await host();
		await later(SILENT);
		expect(await (await open("/join")).say({ type: "join", code: at.code }).told()).toEqual({ type: "refused", reason: "nocode" });
	});

	it("refuses what it doesn't know", async () => {
		for (const [path, said] of [
			["/host", "hello"],
			["/host", { type: "newcode" }], // before it's hosting
			["/host", { type: "host", place: { address: "nowhere" } }],
			["/join", { type: "player", player: PLAYER, key: KEY }],
			["/join", { type: "join", code: "K7M2QX", more: "x".repeat(3000) }],
		] as const)
			expect(await (await open(path)).say(said).told()).toEqual({ type: "refused", reason: "bad" });
		const twice = await host();
		expect(await twice.say({ type: "host", place: place(twice.from) }).told()).toEqual({ type: "refused", reason: "bad" });
	});

	it("limits how often one address tries, and how many it has open", async () => {
		const status = async (path: string, from: string) =>
			(await exports.default.fetch(`https://lobby.test${path}`, { headers: { Upgrade: "websocket", "CF-Connecting-IP": from } })).status;
		const from = address();
		// (Asked of the lobby itself: from outside, no address may open so many in a minute.)
		const inside = async () => {
			const answer = await lobby().fetch("https://lobby.test/host", { headers: { Upgrade: "websocket", "CF-Connecting-IP": from } });
			if (answer.webSocket) new Game(answer.webSocket, from);
			return answer.status;
		};
		for (let i = 0; i < MOST_OPEN; ++i) expect(await inside()).toBe(101);
		expect(await inside()).toBe(429);
		const hosting = address();
		for (let i = 0; i < 10; ++i) expect(await status("/host", hosting)).toBe(101);
		expect(await status("/host", hosting)).toBe(429);
		const guesser = address();
		let tries = 0;
		for (; tries < 100; ++tries) {
			const answer = await exports.default.fetch("https://lobby.test/join", { headers: { Upgrade: "websocket", "CF-Connecting-IP": guesser } });
			if (answer.status === 429) break;
			const game = new Game(answer.webSocket!, guesser);
			expect(await game.say({ type: "join", code: newCode() }).told()).toEqual({ type: "refused", reason: "nocode" });
		}
		expect(tries).toBe(30);
		expect(await status("/join", address())).toBe(101);
	});

	it("lets only so many on their way in at once, few of them from one address", async () => {
		const at = await host();
		const one = address();
		for (let i = 0; i < MOST_TOGETHER; ++i) await knock(at, one);
		expect(await (await open("/join", one)).say({ type: "join", code: at.code }).told()).toEqual({ type: "refused", reason: "busy" });
		for (let i = MOST_TOGETHER; i < MOST_WAITING; ++i) await knock(at);
		expect(await (await open("/join")).say({ type: "join", code: at.code }).told()).toEqual({ type: "refused", reason: "busy" });
	});
});

describe("those who don't do as they should", () => {
	const onTheirWay = (code: string) =>
		runInDurableObject(lobby(), (_, state) => state.getWebSockets().filter((ws) => (ws.deserializeAttachment() as Said).is === "guest" && (ws.deserializeAttachment() as Said).code === code).length);

	it("are heard no more once refused", async () => {
		const at = await host();
		const game = await open("/join");
		game.say("nonsense").say({ type: "join", code: at.code });
		expect(await game.told()).toEqual({ type: "refused", reason: "bad" });
		expect(await game.told()).toEqual({ type: "closed", code: 4000 });
		expect(await onTheirWay(at.code)).toBe(0);
	});

	it("don't put out others at their address", async () => {
		const from = address();
		const at = await host(from);
		const noisy = await open("/join", from);
		for (let i = 0; i < 300; ++i) noisy.say("noise");
		await at.say({ type: "newcode" }).told();
		await at.quiet();
	});

	it("can't have others send to someone else's address, nor learn a home's by claiming its address", async () => {
		const at = await host();
		const guest = await knock(at);
		at.say({ type: "answer", token: guest.token, ok: true });
		await guest.told();
		expect(await guest.say({ type: "place", place: place(at.from) }).told()).toEqual({ type: "refused", reason: "elsewhere" });
		await at.quiet();
		expect(await (await open("/host")).say({ type: "host", place: place("8.8.8.8") }).told()).toEqual({ type: "refused", reason: "elsewhere" });
	});

	it("get only so many new codes, and keep the last", async () => {
		const at = await host();
		let last = at.code;
		for (let i = 0; i < MOST_CODES; ++i) last = (await at.say({ type: "newcode" }).told()).code;
		expect(await at.say({ type: "newcode" }).told()).toEqual({ type: "kept", code: last });
		at.code = last;
		await knock(at);
	});

	it("are let go when they've been silent, their code kept its hour", async () => {
		const at = await host();
		await later(SWEEP);
		expect(await at.told()).toEqual({ type: "refused", reason: "late" });
		expect((await codes()).find((c) => c.code === at.code)?.until).toBeTypeOf("number");
	});
});

describe("the alarm", () => {
	// In how long it goes off, by the lobby's clock.
	const next = () => runInDurableObject(lobby(), async (it: LobbyObject, state) => (await state.storage.getAlarm())! - it.now());

	it("goes off again in time after letting a silent host go", async () => {
		const silent = await host();
		await later(SWEEP - 1000);
		const other = await host(); // not silent yet as the sweep comes
		const guest = await knock(other);
		await later(2000);
		expect(await silent.told()).toEqual({ type: "refused", reason: "late" });
		expect(await next()).toBeLessThanOrEqual(ANSWER);
		await later(ANSWER);
		expect(await guest.told()).toEqual({ type: "refused", reason: "late" });
		const left = await next();
		expect(left).toBeGreaterThan(SWEEP - ANSWER - 5000);
		expect(left).toBeLessThanOrEqual(SWEEP);
	});

	it("isn't set for what it has just done", async () => {
		const gone = await host();
		gone.ws.close(1000);
		await expect.poll(async () => (await codes()).find((c) => c.code === gone.code)?.until).toBeTypeOf("number");
		await later(CODE_KEPT - 2 * SILENT);
		const silent = await host();
		await later(2 * SILENT + 1000); // the code's hour ends, and a host is let go
		expect(await silent.told()).toEqual({ type: "refused", reason: "late" });
		expect((await codes()).find((c) => c.code === gone.code)).toBeUndefined();
		expect(await next()).toBeGreaterThan(0);
	});

	it("is set again by what comes next, though it failed and was given up on", async () => {
		await host();
		await runInDurableObject(lobby(), async (it: LobbyObject, state) => {
			const now = it.now;
			it.now = () => {
				throw new Error("failing");
			};
			expect(() => it.alarm()).toThrow("failing");
			it.now = now;
			await state.storage.deleteAlarm();
		});
		await open("/join");
		expect(await next()).toBeLessThanOrEqual(FIRST);
		expect(await next()).toBeGreaterThan(0);
	});

	it("isn't put off by the lobby's sleep", async () => {
		const set = () => runInDurableObject(lobby(), (_, state) => state.storage.getAlarm());
		ahead = 0; // (the clock is the real one again)
		await evictDurableObject(lobby());
		const at = await host();
		await at.say({ type: "newcode" }).told();
		await later(0);
		const before = await set();
		await evictDurableObject(lobby());
		await new Promise((done) => setTimeout(done, 20));
		await at.say({ type: "newcode" }).told();
		expect(await set()).toBe(before);
	});

});

describe("a host back on another connection", () => {
	it("is asked again of those who wait for its answer", async () => {
		const old = await host();
		const guest = await knock(old);
		const back = await host(old.from, { code: old.code, secret: old.secret });
		expect(await back.told()).toEqual({ type: "knock", token: guest.token, player: PLAYER, key: KEY, seen: guest.from });
		back.say({ type: "answer", token: guest.token, ok: true });
		expect(await guest.told()).toEqual({ type: "welcome" });
	});

	it("tells those who wait, when it's lost while the lobby slept", async () => {
		const at = await host();
		const guest = await knock(at);
		// The host's connection goes without the lobby being told, as when the service is put up anew.
		await runInDurableObject(lobby(), (_, state) => {
			for (const ws of state.getWebSockets()) {
				const who = ws.deserializeAttachment() as Said;
				if (who.is === "host" && who.code === at.code) ws.serializeAttachment({ is: "host", from: who.from, since: who.since });
			}
		});
		await evictDurableObject(lobby());
		await runInDurableObject(lobby(), () => {});
		expect(await guest.told()).toEqual({ type: "refused", reason: "gone" });
	});
});

describe("the parts", () => {
	it("reads a code however it's typed", () => {
		expect(readCode("k7m 2qx")).toBe("K7M2QX");
		expect(readCode(" K7M-2QX ")).toBe("K7M2QX");
		for (const wrong of ["K7M2Q", "K7M2QXX", "K7M2Q0", "K7M2QA", ""]) expect(readCode(wrong)).toBeNull();
		const seen = new Set(Array.from({ length: 500 }, newCode).join(""));
		expect([...seen].sort().join("")).toBe([...LETTERS].sort().join(""));
	});

	it("takes only an address and port of one computer", () => {
		expect(endpoint("203.0.113.9:24642", "public")).toBe("203.0.113.9:24642");
		for (const home of ["192.168.1.20:1", "10.0.0.1:1", "172.16.0.1:1", "169.254.1.1:1"]) {
			expect(endpoint(home, "home")).toBe(home);
			expect(endpoint(home, "public")).toBeNull();
		}
		for (const out of ["8.8.8.8:53", "172.32.0.1:1", "192.169.0.1:1"]) expect(endpoint(out, "home")).toBeNull();
		for (const wrong of ["203.0.113.9", "203.0.113.9:0", "203.0.113.9:70000", "203.0.113.256:1", "0.0.0.0:1", "127.0.0.1:1", "224.0.0.1:1", "255.255.255.255:1", "example.org:1", "[::1]:1", "100.64.0.1:1", 5, null])
			for (const where of ["public", "home"] as const) expect(endpoint(wrong, where)).toBeNull();
	});

	it("takes nothing it doesn't know", () => {
		const at = { address: "203.0.113.9:1", local: [] };
		expect(fromHost(JSON.stringify({ type: "host", place: { address: at.address } }))).toEqual({ type: "host", place: at });
		for (const wrong of [
			"null",
			"[]",
			'{"type":"join","code":"K7M2QX"}',
			JSON.stringify({ type: "host", place: { ...at, router: "x" } }),
			JSON.stringify({ type: "host", place: { ...at, router: 70000 } }),
			JSON.stringify({ type: "host", place: { ...at, local: ["8.8.8.8:53"] } }),
			JSON.stringify({ type: "host", place: { ...at, local: Array(9).fill("10.0.0.1:1") } }),
			JSON.stringify({ type: "host", place: at, code: "K7M2QX" }),
			JSON.stringify({ type: "answer", token: "a".repeat(22), ok: false }),
			JSON.stringify({ type: "answer", token: "a".repeat(22), ok: false, reason: "<b>" }),
			JSON.stringify({ type: "answer", token: "a".repeat(22), ok: false, reason: "banned", until: 1.5 }),
		])
			expect(fromHost(wrong)).toBeNull();
		for (const wrong of ['{"type":"newcode"}', '{"type":"join"}', '{"type":"player","player":"me"}', JSON.stringify({ type: "player", player: PLAYER }), '{"type":"proof","proof":"x"}', '{"type":"place"}']) expect(fromGuest(wrong)).toBeNull();
		expect(fromGuest(new ArrayBuffer(4))).toBeNull();
	});

	it("knows an address on the home network", () => {
		for (const near of ["127.0.0.1", "192.168.1.20", "10.1.2.3", "172.31.0.1", "::1", "fd12:3456::1", "fe80::1"]) expect(isNear(near)).toBe(true);
		for (const far of ["203.0.113.9", "172.32.0.1", "2001:db8::1", "::", "2001:fd00::1", ""]) expect(isNear(far)).toBe(false);
	});

	it("counts an IPv6 network as one address", () => {
		expect(whose("2001:db8:0:2:3:4:5:6")).toBe("2001:db8:0:2");
		expect(whose("2001:DB8::3:4:5:6:7")).toBe("2001:db8:0:3");
		expect(whose("2001:db8::1")).toBe("2001:db8:0:0");
		expect(seenAt(new Request("https://lobby.test", { headers: { "CF-Connecting-IP": "::ffff:203.0.113.9" } }))).toBe("203.0.113.9");
		const limit = new Limit<string>(2, 1000);
		expect([limit.take("a", 5000), limit.take("a", 5001), limit.take("a", 5002), limit.take("b", 5002), limit.take("a", 6000)]).toEqual([true, true, false, true, true]);
	});
});
