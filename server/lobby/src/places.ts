// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

/** Roughly where a player is, as Cloudflare tells it with each connection, and how long its round trip to them takes. */
export interface Whereabouts {
	lat: number;
	lon: number;
	/** Cloudflare's round trip to the player, in ms. */
	rtt: number;
	/** Two letters: AF, AN, AS, EU, NA, OC, SA. */
	continent?: string;
}

/** The header the way in tells the lobby in. What a game itself says in it is thrown away. */
export const WHEREABOUTS = "X-Lobby-Whereabouts";

/** How far a round trip gets in a millisecond, there and back: a guess, to be put right from what the games' logs say (docs/plans/online-lobby.md, "Ping in the list"). */
export const KM_A_MS = 60;

/** A request on its way to the lobby, with where it's from in place of whatever it said of that itself. */
export function placed(request: Request, places: boolean): Request {
	const { latitude, longitude, continent, clientTcpRtt, clientQuicRtt } = (request.cf ?? {}) as { [name: string]: unknown };
	const [lat, lon, rtt] = [latitude, longitude, clientTcpRtt ?? clientQuicRtt].map((n) => (n === undefined || n === null || n === "" ? NaN : Number(n))) as [number, number, number];
	const known = places && [lat, lon, rtt].every(Number.isFinite) && rtt >= 0;
	const headers = new Headers(request.headers);
	headers.delete(WHEREABOUTS);
	if (known) headers.set(WHEREABOUTS, JSON.stringify({ lat, lon, rtt, ...(typeof continent === "string" && { continent }) } satisfies Whereabouts));
	return new Request(request, { headers });
}

export function whereabouts(request: Request): Whereabouts | undefined {
	const said = request.headers.get(WHEREABOUTS);
	return said === null ? undefined : (JSON.parse(said) as Whereabouts);
}

/** The round trip between two players, in ms: an estimate, never a measurement. */
export function between(a: Whereabouts, b: Whereabouts): number {
	const rad = Math.PI / 180;
	const half = (from: number, to: number) => Math.sin(((to - from) * rad) / 2) ** 2;
	const h = half(a.lat, b.lat) + Math.cos(a.lat * rad) * Math.cos(b.lat * rad) * half(a.lon, b.lon);
	return a.rtt + b.rtt + (2 * 6371 * Math.asin(Math.min(1, Math.sqrt(h)))) / KM_A_MS;
}
