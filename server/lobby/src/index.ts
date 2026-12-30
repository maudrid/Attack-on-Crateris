// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

import { LobbyObject } from "./lobby";
import { tooMany, whose } from "./limits";
import { VERSION } from "./messages";

export { LobbyObject };

export interface Env {
	LOBBY: DurableObjectNamespace<LobbyObject>;
	/** The STUN server players' games ask for their own public address. */
	STUN: string;
	/** How often one internet address may host or join: before the lobby is asked, so that a flood doesn't use up its day's requests. */
	HOST_LIMIT: RateLimit;
	JOIN_LIMIT: RateLimit;
}

/**
 * The service's address, answered without waking the lobby: `/` says what it
 * is (its greeting), `/host` and `/join` are the WebSockets of a host's game
 * and of a guest's. What's said on them: README.md, "What's said".
 */
export default {
	async fetch(request, env): Promise<Response> {
		const { pathname } = new URL(request.url);
		if (pathname === "/" && request.method === "GET")
			return Response.json({ service: "crateris-lobby", version: VERSION, stun: env.STUN }, { headers: { "Cache-Control": "no-store" } });
		if (pathname !== "/host" && pathname !== "/join")
			return new Response("Not found", { status: 404 });
		if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket")
			return new Response("A WebSocket is needed here", { status: 426, headers: { Upgrade: "websocket" } });
		// The game never says an origin; a web page's visitors aren't to be made hosts or guests unawares.
		if (request.headers.has("Origin"))
			return new Response("Not from a web page", { status: 403 });
		const from = whose(request.headers.get("CF-Connecting-IP") ?? "");
		if (!(await (pathname === "/host" ? env.HOST_LIMIT : env.JOIN_LIMIT).limit({ key: from })).success) return tooMany();
		return env.LOBBY.get(env.LOBBY.idFromName("lobby")).fetch(request);
	},
} satisfies ExportedHandler<Env>;
