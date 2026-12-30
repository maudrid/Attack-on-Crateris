// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

/**
 * A code's characters: no vowels, so none spells a word, and none taken for
 * another (0 and O, 1 and I and L). Six of them make 481 million codes.
 */
export const LETTERS = "23456789BCDFGHJKMNPQRSTVWXYZ";
export const LENGTH = 6;

/** A new code, any as likely as another. */
export function newCode(): string {
	let code = "";
	while (code.length < LENGTH)
		for (const byte of crypto.getRandomValues(new Uint8Array(LENGTH)))
			// (Bytes past the last whole round of the letters would favour the first few.)
			if (byte < 256 - (256 % LETTERS.length) && code.length < LENGTH) code += LETTERS[byte % LETTERS.length];
	return code;
}

/** A code as it's typed ("k7m 2qx", "K7M-2QX") in its one form, or null for what can't be one. */
export function readCode(typed: string): string | null {
	const code = typed.replace(/[\s-]/g, "").toUpperCase();
	return code.length === LENGTH && [...code].every((c) => LETTERS.includes(c)) ? code : null;
}

/** Random letters that can't be guessed, of so many bytes. */
export function random(bytes: number): string {
	return btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(bytes)))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

/** What's kept of a secret: enough to know it again, not to tell it. */
export async function hash(secret: string): Promise<string> {
	const bytes = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(secret)));
	return [...bytes].map((b) => b.toString(16).padStart(2, "0")).join("");
}
