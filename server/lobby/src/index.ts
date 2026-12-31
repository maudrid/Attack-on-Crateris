// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

import { LobbyObject } from "./lobby";
import { seenAt, tooMany, whose } from "./limits";
import { isNear, VERSION } from "./messages";
import { placed } from "./places";

export { LobbyObject };

export interface Env {
	LOBBY: DurableObjectNamespace<LobbyObject>;
	/** The STUN server players' games ask for their own public address. */
	STUN: string;
	/** How often one internet address may host or join: counted before the lobby is asked, so that a flood of tries uses up none of its own requests. */
	HOST_LIMIT: RateLimit;
	JOIN_LIMIT: RateLimit;
	LIST_LIMIT: RateLimit;
	/** Whether the list tells of each game's continent and about how far it is: "no" where Cloudflare doesn't say where players are. */
	PLACES: string;
	/** Names that aren't shown in the list, with commas between them: a game whose host's name has one in it isn't listed. */
	HIDE: string;
}

/**
 * The service's address, answered without waking the lobby: `/` says what it
 * is (its greeting), `/list` the open games, `/host` and `/join` are the
 * WebSockets of a host's game and of a guest's. README.md, "Protocol",
 * describes the messages.
 */
export default {
	async fetch(request, env): Promise<Response> {
		const { pathname } = new URL(request.url);
		if (pathname === "/" && request.method === "GET")
			return Response.json({ service: "crateris-lobby", version: VERSION, stun: env.STUN }, { headers: { "Cache-Control": "no-store" } });
		const list = pathname === "/list" && request.method === "GET";
		if (!list && pathname !== "/host" && pathname !== "/join")
			return new Response("Not found", { status: 404 });
		if (!list && request.headers.get("Upgrade")?.toLowerCase() !== "websocket")
			return new Response("A WebSocket is needed here", { status: 426, headers: { Upgrade: "websocket" } });
		// The game never says an origin; a web page's visitors aren't to be made hosts or guests unawares.
		if (request.headers.has("Origin"))
			return new Response("Not from a web page", { status: 403 });
		const from = seenAt(request);
		const limit = list ? env.LIST_LIMIT : pathname === "/host" ? env.HOST_LIMIT : env.JOIN_LIMIT;
		if (!(await limit.limit({ key: whose(from) })).success) return tooMany();
		// (Run on a home network, it's told one place for everyone, and a made-up one.)
		return env.LOBBY.get(env.LOBBY.idFromName("lobby")).fetch(placed(request, env.PLACES !== "no" && !isNear(from)));
	},
} satisfies ExportedHandler<Env>;
