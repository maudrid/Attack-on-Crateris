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

/** Where a game can be reached: its public address as a STUN server saw it, the port its router opened if it did, and its own on the home network. */
export interface Place {
	address: string;
	router?: string;
	local: string[];
}

export type HostSays =
	| { type: "host"; place: Place; code?: string; secret?: string }
	| { type: "newcode" }
	| { type: "answer"; token: string; ok: boolean; reason?: string; until?: number };

export type GuestSays =
	| { type: "join"; code: string }
	| { type: "player"; player: string }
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

/** An IPv4 address and port as they're written ("203.0.113.9:24642"), of one computer: null for anything else. */
export function endpoint(value: unknown): string | null {
	const parts = typeof value === "string" ? /^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3}):(\d{1,5})$/.exec(value) : null;
	if (!parts) return null;
	const [a, b, c, d, port] = parts.slice(1).map(Number) as [number, number, number, number, number];
	if ([a, b, c, d].some((n) => n > 255) || port < 1 || port > 65535) return null;
	// Not this computer's own, nor everyone's at once.
	if (a === 0 || a === 127 || a >= 224) return null;
	return `${a}.${b}.${c}.${d}:${port}`;
}

/** The part of an endpoint before its port. */
export const addressOf = (at: string): string => at.slice(0, at.lastIndexOf(":"));

function place(value: unknown): Place | null {
	if (typeof value !== "object" || value === null) return null;
	const { address, router, local } = value as Said;
	const at = endpoint(address);
	const opened = router === undefined ? undefined : endpoint(router);
	if (!at || opened === null || (local !== undefined && (!Array.isArray(local) || local.length > 8))) return null;
	const near = ((local ?? []) as unknown[]).map(endpoint);
	if (near.includes(null)) return null;
	return { address: at, ...(opened && { router: opened }), local: near as string[] };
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
		case "answer": {
			const { token, ok, reason, until } = said;
			if (!matches(token, /^[\w-]{22}$/) || typeof ok !== "boolean") return null;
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
			return typeof said.code === "string" ? { type: "join", code: said.code } : null;
		case "player":
			return matches(said.player, /^[0-9a-f]{64}$/) ? { type: "player", player: said.player } : null;
		case "place": {
			const at = place(said.place);
			return at && { type: "place", place: at };
		}
		default:
			return null;
	}
}
