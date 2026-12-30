// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

/**
 * How many times each (an internet address, a connection) may do something within a time. Kept
 * in memory alone: the lobby sleeps, and forgets, only once no one has asked
 * it anything for a while.
 */
export class Limit<Who> {
	#since = 0;
	readonly #times = new Map<Who, number>();

	constructor(
		private readonly most: number,
		private readonly within: number,
	) {}

	/** Counts one more, and says whether that's still allowed. */
	take(who: Who, now: number): boolean {
		if (now - this.#since >= this.within) {
			this.#since = now;
			this.#times.clear();
		}
		const times = (this.#times.get(who) ?? 0) + 1;
		this.#times.set(who, times);
		return times <= this.most;
	}
}

/** The address a request comes from, an IPv4 one in its own form. */
export function seenAt(request: Request): string {
	const address = request.headers.get("CF-Connecting-IP") ?? "";
	return /^::ffff:([\d.]+)$/i.exec(address)?.[1] ?? address;
}

/** Who an address counts as: of an IPv6 one its first 64 bits, as a computer changes the rest itself. */
export function whose(address: string): string {
	if (!address.includes(":")) return address;
	const [head = "", tail] = address.toLowerCase().split("::");
	const left = head.split(":").filter(Boolean);
	const right = tail?.split(":").filter(Boolean) ?? [];
	const all = tail === undefined ? left : [...left, ...Array<string>(Math.max(0, 8 - left.length - right.length)).fill("0"), ...right];
	return all.slice(0, 4).map((part) => part.replace(/^0+(?=.)/, "")).join(":");
}

export const tooMany = (): Response => new Response("Too many tries. Wait a minute.", { status: 429, headers: { "Retry-After": "60" } });
