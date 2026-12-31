# The lobby service

It introduces players of Attack on Crateris to each other: the host's game gets a short code, and whoever types it is brought to that game; a host may also have the game in a list that anyone with the game can see and join from. The games then talk directly; nothing of a game goes through here. The plan is `docs/plans/online-lobby.md`; the game's side of it is `src/Crateris.Core/Net/LobbyHost.cs` and `LobbyJoin.cs`, and `LobbyList.cs` for the list.

It's a Cloudflare Worker (`src/index.ts`) with one Durable Object (`src/lobby.ts`), under the project's licence. Anyone may run their own.

## Running it on this computer

It needs [Node.js](https://nodejs.org) 22 or later, and no Cloudflare account.

```sh
cd server/lobby
npm ci
npx wrangler dev                    # http://localhost:8787, for this computer alone
npx wrangler dev --ip 0.0.0.0       # for everyone on the home network, at http://THIS-COMPUTER'S-ADDRESS:8787
```

Open the address in a browser: it answers with a line that says `crateris-lobby`. What it keeps is in `.wrangler/`, which may be deleted while it isn't running.

Don't open it to the internet like this: it has no https, and it's made for trying things out. The list tells no pings there: Cloudflare's tools don't know where players are.

## Running it on Cloudflare

The free plan is enough: it has 100,000 requests a day, a join takes a few and each look at the list one (every 15 seconds while it's up). When they're used up there are no codes and no list until the next day; joining by address goes on working.

```sh
npx wrangler login                  # once: opens the browser
npx wrangler deploy                 # says the address, https://crateris-lobby.YOUR-NAME.workers.dev
```

Everyone can see the account's name in that address; with a domain of your own on Cloudflare it can have another ([custom domains](https://developers.cloudflare.com/workers/configuration/routing/custom-domains/)).

`npx wrangler delete` takes it down, with all it keeps.

**Settings**, in `wrangler.jsonc`: `STUN` is the server players' games ask for their own public address (Cloudflare's own, free); `HOST_LIMIT`, `JOIN_LIMIT` and `LIST_LIMIT` are about how often a minute one internet address may host, join and look at the list (Cloudflare counts them at each of its places apart); `PLACES`, set to `no`, leaves the games' continents and pings out of the list; `HIDE` has names that aren't to be seen there, with commas between them: a game whose host's name has one of them in it isn't listed. A change takes `npx wrangler deploy` again, and the games connected are listed anew by themselves.

The limits keep players from getting in each other's way. Someone set on it can still use up the free plan's day.

## What it sees and keeps

- **Players' internet addresses,** while a host is connected or a join is being made. They're kept with the connection and go with it; nothing is logged.
- **Roughly where a host is** (latitude and longitude, the continent, and Cloudflare's round trip to them), as Cloudflare tells it, is kept with its connection too, for the pings in the list. That of someone who looks at the list isn't kept. The list tells everyone a listed game's continent and an estimate of its ping, which gives a rough idea of where its host is, and never an address.
- **Stored** are only the codes, each with a hash of the secret that takes it back and the id its game has in the list, until an hour after its host has gone (one that goes without a word is noticed within some 10 minutes). Cloudflare itself can bring such storage back for 30 days.
- **Who joins whom** passes through as a hash of the player's id and a word used once, so the service isn't told the id. It could still tell whether it's one it knows from elsewhere, or a short one it can guess, as it gives out the words. The same goes for the player's key.
- **A game's password** isn't said to it, but a number the host's game asks with, what the password is stretched with, and the guest's answer pass through. Whoever has those three can try passwords against them: a long one holds, a short or common one may be guessed.

Whoever runs a service sees all that, so use one run by someone you trust.

## What's said

`GET /` answers `{"service":"crateris-lobby","version":1,"stun":"HOST:PORT"}`. A game that knows another `version` doesn't go on.

`GET /list` answers `{"service":"crateris-lobby","version":1,"games":[...]}`, at most 100, the nearest first, those with no ping last by name:

```json
{"id":"dGhlIGdhbWU","name":"Zelnick","kind":"story","year":2156,"players":2,"seats":4,"password":true,"protocol":67,"continent":"EU","ping":30}
```

`kind` is `story` or `melee` (which has no `year`), `protocol` the version of what the games say to each other. `ping` is an estimate, in ms to the nearest 10; it and `continent` are left out where the service doesn't know them. `id` is good for a join while the game is listed, and stays the game's for as long as its code is kept, or goes on with a new one.

The rest is JSON on WebSockets, a message each. An address is IPv4, `203.0.113.9:24642`. A **place** is `{"address": the public one a STUN server saw, "router": the port its router opened there, if it did, "local": up to 8 on the home network, 10.x, 172.16-31.x, 192.168.x or 169.254.x}`. `address` has to be the one the service sees the game at, whatever its port, so that no one can have other players' games send to someone else's; so a game connects to the service over IPv4. (A service on the home network can't see it, and takes it as it's said.)

**A host, on `/host`:**

| It says | It's told |
| --- | --- |
| `{"type":"host","place":PLACE}`, with `"code"` and `"secret"` to take a code back | `{"type":"hosting","code","secret","seen"}`: its code (another, if the old one isn't kept any more), the secret that takes it back, and the address it's seen at |
| `{"type":"newcode"}` | `hosting` again; the old code leads nowhere from then on. Or `{"type":"kept","code"}`: too many new ones were asked for within a minute (10 for an address), and it still has this one |
| | `{"type":"knock","token","player","key","seen"}`: someone wants in, from the address `seen`; `player` is the SHA-256, in hex, of `TOKEN:ID`, the token and their player id, and `key` the same of their public key, so that the host's game can make the same of each player it has banned |
| `{"type":"ask","token","number","salt","service"}`, where the game has a password: a number (32 hex digits) to answer with it, what the password's stretched with, and this service's address as the host's game has it | `{"type":"proof","token","proof"}`: the guest's answer, 64 hex digits (`JoinProof.Password` in the game says of what) |
| `{"type":"list","game":GAME}`: in the list from now on, or listed as it is by now; GAME is what the list has, but for `id`, `continent` and `ping`. The name has at most 32 characters, all of them visible | `{"type":"listed"}` as it comes into the list, or `{"type":"unlisted","reason"}`: `hidden` (its name is one the service hides) or `many` (4 of its address are listed already; the game asks again every minute) |
| `{"type":"unlist"}` | |
| `{"type":"answer","token","ok":true}`, or `"ok":false` with `"reason"` (small letters) and perhaps `"until"` (Unix seconds) | |
| | `{"type":"guest","token","place"}`: where a guest it said yes to will come from |
| `ping`, as it stands, every 30 s | `pong` |

A host not heard from for 90 s counts as gone, and isn't in the list. A new connection has to ask for the list again. One that takes its code back on another connection is sent again the `knock`s and `proof`s it hasn't answered.

**A guest, on `/join`,** each step within a time (10 s; the host's answer 15 s; the password's 15 s; its place 30 s):

| It says | It's told |
| --- | --- |
| `{"type":"join","code"}`, or `{"type":"join","game"}` with the `id` of one in the list | `{"type":"token","token"}`, good for this join |
| `{"type":"player","player","key"}` | `{"type":"welcome"}`, once the host's game has said yes; or `{"type":"ask","number","salt","service"}` where it has a password |
| `{"type":"proof","proof"}`, or it goes, and comes again once its player has typed the password | `{"type":"welcome"}` |
| `{"type":"place","place":PLACE}` | `{"type":"host","place"}`, and the connection is closed (1000) |

`local` is passed on only between two the service sees at one address, or both on its own home network.

**Refused**, either is told `{"type":"refused","reason"}` and the connection is closed (4000). The host's own reasons reach the guest as they are, with `until`. The service's: `nocode` (no host has it), `gone` (the host has gone, changed the code, or isn't in the list any more), `busy` (16 are on their way in already, or 3 from the same address), `elsewhere` (its place isn't where it's seen), `late`, `slow` (too many messages), `bad` (not what's said here). A host's older connection is closed with 4001 as it takes its code back on another. Too many tries from one address are answered with HTTP 429 instead of a WebSocket, and a web page's with 403.

## Tests

```sh
npm test
```

They take half a minute and run on this computer, without Cloudflare: inside its runtime (`test/lobby.test.ts`), then the service as it's run here with a host and guests over real sockets (`test/live.mjs`). `tools/run_tests.py` doesn't run them.

`tools/test_codes.py` tries it with the game itself: headless hosts and guests on simulated home networks, this service between them. To try it by hand on this computer, with the service running as above: `--host --lobby http://localhost:8787` for the host, whose log says the code, and `--join CODE@http://localhost:8787` for the guest.
