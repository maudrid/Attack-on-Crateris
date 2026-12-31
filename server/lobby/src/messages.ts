// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

/** What's said on the WebSockets, a JSON object a message (README.md, "What's said"), and what's taken of it. */

/** The version of all this: a game that knows another says so rather than going on. */
export const VERSION = 1;

/** The longest message taken, in characters. */
export const MOST_CHARS = 2048;

/** Where a game can be reached: its public address as a STUN server saw it, the port its router opened there if it did, and its own on the home network. */
export interface Place {
	address: string;
	router?: number;
	local: string[];
}

/** What a listed game says of itself. */
export interface Game {
	/** The host's name. */
	name: string;
	kind: "story" | "melee";
	/** The year in a story game. */
	year?: number;
	players: number;
	seats: number;
	password: boolean;
	/** The version of what the games say to each other: another's can't be joined. */
	protocol: number;
}

export type HostSays =
	| { type: "list"; game: Game }
	| { type: "unlist" }
	| { type: "host"; place: Place; code?: string; secret?: string }
	| { type: "newcode" }
	| { type: "ask"; token: string; number: string; salt: string; service: string }
	| { type: "answer"; token: string; ok: boolean; reason?: string; until?: number };

export type GuestSays =
	| { type: "join"; code: string }
	| { type: "join"; game: string }
	| { type: "player"; player: string; key: string }
	| { type: "proof"; proof: string }
	| { type: "place"; place: Place };

type Said = Record<string, unknown>;

function read(text: string | ArrayBuffer): Said | null {
	if (typeof text !== "string" || text.length > MOST_CHARS) return null;
	try {
		const said: unknown = JSON.parse(text);
		return typeof said === "object" && said !== null && !Array.isArray(said) ? (said as Said) : null;
	} catch {
		return null;
	}
}

const matches = (value: unknown, form: RegExp): value is string => typeof value === "string" && form.test(value);

const TOKEN = /^[\w-]{22}$/;
const LISTED = /^[\w-]{11}$/;
const HASH = /^[0-9a-f]{64}$/;

/** Whether an address is of a home network, or this computer's own. */
export function isNear(address: string): boolean {
	if (address.includes(":")) return /^(::1$|f[cd]|fe[89ab])/i.test(address);
	const [a, b] = address.split(".").map(Number) as [number, number];
	return a === 10 || a === 127 || (a === 172 && b >= 16 && b < 32) || (a === 192 && b === 168) || (a === 169 && b === 254);
}

const isPort = (port: unknown): port is number => Number.isInteger(port) && (port as number) > 0 && (port as number) < 65536;

/** An IPv4 address and port as they're written ("203.0.113.9:24642"), of one computer: a public one, or else a home network's. Null for anything else. */
export function endpoint(value: unknown, where: "public" | "home"): string | null {
	const parts = typeof value === "string" ? /^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3}):(\d{1,5})$/.exec(value) : null;
	if (!parts) return null;
	const [a, b, c, d, port] = parts.slice(1).map(Number) as [number, number, number, number, number];
	if ([a, b, c, d].some((n) => n > 255) || !isPort(port)) return null;
	// Not a computer's own, nor everyone's at once, nor one a provider shares among its own.
	if (a === 0 || a === 127 || a >= 224 || (a === 100 && b >= 64 && b < 128)) return null;
	const address = `${a}.${b}.${c}.${d}`;
	return isNear(address) === (where === "home") ? `${address}:${port}` : null;
}

/** The part of an endpoint before its port. */
export const addressOf = (at: string): string => at.slice(0, at.lastIndexOf(":"));

function place(value: unknown): Place | null {
	if (typeof value !== "object" || value === null) return null;
	const { address, router, local } = value as Said;
	const at = endpoint(address, "public");
	if (!at || (router !== undefined && !isPort(router)) || (local !== undefined && (!Array.isArray(local) || local.length > 8))) return null;
	const near = ((local ?? []) as unknown[]).map((l) => endpoint(l, "home"));
	if (near.includes(null)) return null;
	return { address: at, ...(router !== undefined && { router: router as number }), local: near as string[] };
}

const isCount = (n: unknown, most: number): n is number => Number.isInteger(n) && (n as number) >= 0 && (n as number) <= most;

/** The longest name shown in the list, in characters. */
export const MOST_NAME = 32;

function game(value: unknown): Game | null {
	if (typeof value !== "object" || value === null) return null;
	const { name, kind, year, players, seats, password, protocol } = value as Said;
	// (Letters, marks, numbers, signs and plain spaces; nothing that isn't seen.)
	if (!matches(name, /^[^\p{C}\p{Zl}\p{Zp}]+$/u) || [...name].length > MOST_NAME || name.trim() !== name) return null;
	if ((kind !== "story" && kind !== "melee") || !(year === undefined || isCount(year, 9999)) || typeof password !== "boolean") return null;
	if (!isCount(players, 99) || !isCount(seats, 99) || !isCount(protocol, 999999)) return null;
	return { name, kind, ...(year !== undefined && { year }), players, seats, password, protocol };
}

/** A host's message, or null for what isn't one. */
export function fromHost(text: string | ArrayBuffer): HostSays | null {
	const said = read(text);
	switch (said?.type) {
		case "host": {
			const at = place(said.place);
			if (!at) return null;
			if (said.code === undefined && said.secret === undefined) return { type: "host", place: at };
			return typeof said.code === "string" && matches(said.secret, /^[\w-]{43}$/) ? { type: "host", place: at, code: said.code, secret: said.secret } : null;
		}
		case "newcode":
			return { type: "newcode" };
		case "list": {
			const listed = game(said.game);
			return listed && { type: "list", game: listed };
		}
		case "unlist":
			return { type: "unlist" };
		case "ask": {
			const { token, number, salt, service } = said;
			return matches(token, TOKEN) && matches(number, /^[0-9a-f]{32}$/) && matches(salt, /^[0-9a-f]{32}$/) && matches(service, /^[!-~]{1,300}$/)
				? { type: "ask", token, number, salt, service }
				: null;
		}
		case "answer": {
			const { token, ok, reason, until } = said;
			if (!matches(token, TOKEN) || typeof ok !== "boolean") return null;
			if (ok) return { type: "answer", token, ok };
			if (!matches(reason, /^[a-z]{1,20}$/) || !(until === undefined || (Number.isSafeInteger(until) && (until as number) >= 0))) return null;
			return { type: "answer", token, ok, reason, ...(until !== undefined && { until: until as number }) };
		}
		default:
			return null;
	}
}

/** A guest's message, or null for what isn't one. */
export function fromGuest(text: string | ArrayBuffer): GuestSays | null {
	const said = read(text);
	switch (said?.type) {
		case "join":
			if (matches(said.game, LISTED)) return { type: "join", game: said.game };
			return typeof said.code === "string" ? { type: "join", code: said.code } : null;
		case "player":
			return matches(said.player, HASH) && matches(said.key, HASH) ? { type: "player", player: said.player, key: said.key } : null;
		case "proof":
			return matches(said.proof, HASH) ? { type: "proof", proof: said.proof } : null;
		case "place": {
			const at = place(said.place);
			return at && { type: "place", place: at };
		}
		default:
			return null;
	}
}
