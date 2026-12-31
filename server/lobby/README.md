# The lobby server

The lobby server introduces players of Attack on Crateris to each other. It gives each hosted game a short code, and connects whoever enters that code with the host. A host can also advertise the game in a list that everyone with the game can see and join from. The games then communicate directly with each other: no game data passes through the lobby server. (The game's settings and the code call it the *lobby service*.)

The design is in `docs/plans/online-lobby.md`. The game's side of the protocol is in `src/Crateris.Core/Net/LobbyHost.cs` and `LobbyJoin.cs`, and in `LobbyList.cs` for the list.

The server is a Cloudflare Worker (`src/index.ts`) with one Durable Object (`src/lobby.ts`), under the project's licence. Anyone may run their own.

## Running it

**[Hosting your own lobby server](../../docs/how-to-try/lobby-server.md)** is the step-by-step guide for Cloudflare and for a server at home. It covers the settings (`wrangler.jsonc`), using your own domain, updates and troubleshooting. In short, with [Node.js](https://nodejs.org) 22.19 or later:

```sh
cd server/lobby
npm ci
npm run dev            # http://localhost:8787, for this computer only
npm run home           # for the home network, at http://THIS-COMPUTER'S-ADDRESS:8787
npx wrangler login     # once, then
npx wrangler deploy    # on Cloudflare: prints the address
```

`npm run home` runs `wrangler dev` on all of this computer's addresses, with two features of Cloudflare's tools turned off (`home.env`): the local page that shows and edits the stored data, which others on the network could open, and the log of requests.

The limits (`HOST_LIMIT`, `JOIN_LIMIT`, `LIST_LIMIT`) stop players from using up each other's share of requests. Cloudflare applies them separately in each of its data centres. A determined attacker could still use up the free plan's daily requests.

## What it sees and keeps

- **Players' internet addresses,** while a host is connected or a player is joining. The server keeps an address only as long as the connection it belongs to, and logs nothing.
- **A host's rough location,** as Cloudflare reports it: latitude and longitude, the continent, and the round-trip time to Cloudflare. The server keeps this with the host's connection too, and uses it to estimate the pings in the list. It doesn't store the location of someone who only requests the list. The list shows everyone each advertised game's continent and estimated ping, which gives a rough idea of where the host is. It never shows an address.
- **Stored data.** The server stores only the codes, each with a hash of the secret that lets its host reclaim it, and with the id of its game in the list. It deletes them an hour after the host disconnects (if a host disappears without closing the connection, the server notices within about 10 minutes). Cloudflare can restore such storage for up to 30 days.
- **Who joins whom.** The server never receives a player's id, only a hash of it combined with a one-time token. As the server issues those tokens, it could still recognise an id it already knows, or guess a short one. The same goes for the player's public key.
- **A game's password** is never sent to the server. What does pass through it is the proof that a guest knows the password: a random number from the host's game, the salt, and the guest's answer computed from both. Whoever runs the server could use those three to test guesses, so a short or common password may be found out, while a long one is safe.

Whoever runs a lobby server can see all of this, so use one run by someone you trust.

## Protocol

`GET /` returns `{"service":"crateris-lobby","version":1,"stun":"HOST:PORT"}`. A game that uses another `version` of the protocol stops there.

`GET /list` returns `{"service":"crateris-lobby","version":1,"games":[...]}` with at most 100 games, the nearest first. Games without a ping come last, sorted by name:

```json
{"id":"dGhlIGdhbWU","name":"Zelnick","kind":"story","year":2156,"players":2,"seats":4,"password":true,"protocol":67,"continent":"EU","ping":30}
```

`kind` is `story` or `melee` (which has no `year`). `protocol` is the version of the protocol between the games themselves. `ping` is an estimate in ms, rounded to the nearest 10. The server leaves out `ping` and `continent` if it doesn't know them. `id` can be used to join while the game is listed. A game keeps its `id` for as long as the server stores its code, and also when it gets a new code.

Everything else is sent as JSON over WebSockets, one object per message. Addresses are IPv4, `203.0.113.9:24642`. A **place** is `{"address": the public address that a STUN server saw, "router": the port that the player's router opened, if it did, "local": up to 8 addresses on the home network, 10.x, 172.16-31.x, 192.168.x or 169.254.x}`. `address` must match the address from which the server sees the game connect, whatever the port, so that nobody can direct other players' games to send packets to a third party. This check is why a game connects to the server over IPv4. (A server on the home network can't see the public address, so it accepts `address` unchecked.)

**Host, on `/host`:**

| Host sends | Server sends |
| --- | --- |
| `{"type":"host","place":PLACE}`, with `"code"` and `"secret"` to reclaim a code | `{"type":"hosting","code","secret","seen"}`: the game's code (a different one if the server no longer stores the old one), the secret for reclaiming it, and the address the server sees the host at |
| `{"type":"newcode"}` | `hosting` again; the old code stops working. Or `{"type":"kept","code"}` if there were too many requests for new codes within a minute (10 for one address): the game keeps its current code |
| | `{"type":"knock","token","player","key","seen"}`: a player at the address `seen` wants to join. `player` is the SHA-256, in hex, of `TOKEN:ID`, the token and the player's id. `key` is the same for the player's public key. The host's game can compute both for each player it has banned, and compare |
| `{"type":"ask","token","number","salt","service"}`, if the game has a password: a random number (32 hex digits) for the guest's proof, the salt for the password, and this server's address as the host's game knows it | `{"type":"proof","token","proof"}`: the guest's proof, 64 hex digits (`JoinProof.Password` in the game defines how it's computed) |
| `{"type":"list","game":GAME}`: adds the game to the list, or updates its entry. GAME has the fields shown above, without `id`, `continent` and `ping`. The name has at most 32 characters, all of them visible | `{"type":"listed"}` when the game appears in the list, or `{"type":"unlisted","reason"}`: `hidden` (`HIDE` matches the name) or `many` (4 games from this address are listed already; the game repeats the request every minute) |
| `{"type":"unlist"}` | |
| `{"type":"answer","token","ok":true}`, or `"ok":false` with `"reason"` (lowercase letters) and optionally `"until"` (Unix seconds) | |
| | `{"type":"guest","token","place"}`: the place from which an accepted guest will connect |
| `ping`, as plain text, every 30 s | `pong` |

If a host sends nothing for 90 s, the server treats it as gone and removes it from the list. After reconnecting, a host has to request its list entry again. When a host reclaims its code on a new connection, the server sends it any `knock`s and `proof`s it hasn't answered yet.

**Guest, on `/join`,** with a time limit for each step (10 s; 15 s for the host's answer; 15 s for the password; 30 s for the guest's place):

| Guest sends | Server sends |
| --- | --- |
| `{"type":"join","code"}`, or `{"type":"join","game"}` with the `id` of a game in the list | `{"type":"token","token"}`, valid for this join only |
| `{"type":"player","player","key"}` | `{"type":"welcome"}` once the host's game has accepted the player, or `{"type":"ask","number","salt","service"}` if the game has a password |
| `{"type":"proof","proof"}`. Or the guest disconnects, and starts again after the player has entered the password | `{"type":"welcome"}` |
| `{"type":"place","place":PLACE}` | `{"type":"host","place"}`, and the server closes the connection (1000) |

The server passes on `local` only if it sees both players at the same address, or both on its own home network.

**Refusals:** the server sends either side `{"type":"refused","reason"}` and closes the connection (4000). It forwards the host's own reasons to the guest unchanged, with `until`. The server's own reasons are: `nocode` (no host has that code), `gone` (the host has left, changed the code, or is no longer in the list), `busy` (16 players are joining already, or 3 from the same address), `elsewhere` (the place doesn't match the address the server sees), `late`, `slow` (too many messages) and `bad` (the message doesn't follow this protocol). When a host reclaims its code on a new connection, the server closes the old one with 4001. If there are too many attempts from one address, the server responds with HTTP 429 instead of opening a WebSocket. It responds to requests from web pages with 403.

## Tests

```sh
npm test
```

The tests take half a minute and run on this computer, without Cloudflare: first inside Cloudflare's runtime (`test/lobby.test.ts`), then against a running server, with a host and guests over real sockets (`test/live.mjs`). `tools/run_tests.py` doesn't include them.

`tools/test_codes.py` tests the server with the game itself: headless hosts and guests on simulated home networks, with this server between them. To try it by hand on this computer, start the server as described above. Then start the host with `--host --lobby http://localhost:8787`, which writes the code to its log, and the guest with `--join CODE@http://localhost:8787`.
