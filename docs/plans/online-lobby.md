# Online lobby: join codes, then a list of open games

**Status:** a plan, waiting for the owner's answers (see "Questions for the owner"). Nothing is built. The owner chose on 2026-12-30: codes through a Cloudflare Durable Object, the game staying on ENet; and asked for a list of open games from the same service.

## Goal

- **Codes.** The host gets a short code; a friend types it on the join screen and is connected, with no address to look up and, on most home routers, no port to forward.
- **Open games.** A host may also show their game in a list that anyone with the game can see and ask to join.

Joining by address stays as it is, and needs no service.

UQM has nothing like this, so nothing here is ported. The background is `docs/research-lobbies.md`.

## How it works

The service only introduces players to each other. The game's traffic never goes through it.

1. The host's game finds its public address and port by asking a STUN server (`stun.cloudflare.com`, free) from the game's own UDP port, before ENet takes that port. It keeps the router's opening alive with a small packet every 20 seconds or so (`ENetConnection.SocketSend`). This is over IPv4 on both sides, so the two addresses can reach each other; an IPv6 address is an extra one to try. ENet gives no way to ask STUN again while it has the port, so if the router restarts mid-game the code would lead nowhere: the WebSocket goes over IPv4 too, and each time it connects the service tells the host's game the address it sees; the game compares it with the last one and, if it changed, tells the host to host again; after any other break the host screen says the code may no longer work.
2. It opens a WebSocket to the service and is given a code. The code lasts as long as the host is connected; after a short break the host takes the same code back with a secret it was given.
3. A guest's game sends the code to the service (in a listed game, asks to join, and the host says yes or no first). Only then does it ask STUN for its own public address, so its router's opening is fresh. The service gives each side the other's addresses, and the guest a token, good for one join, which the host's game is sent too.
4. The host sends a small packet to the guest's address several times a second, which opens the host's router for it (hole punching), until the guest's hello arrives or 30 seconds pass. The guest connects with ENet from the same local port (`CreateClient`'s `localPort`), trying in turn, about 4 seconds each (ENet's own limit is 30): the host's home-network address if both have the same public address, the STUN address, then the UPnP port if the router opened one.
5. From then on it's a join as today, the hello carrying the token as well. The host's game checks it itself: the service introduces players, but doesn't decide who gets in.

**What it can't do:** there's no relay. Where the routers' port numbers can't be known beforehand (symmetric NAT: some mobile and shared provider connections) and UPnP doesn't help, the join fails, and the game says so and names the ways round it (another player hosting, Tailscale or ZeroTier). If that turns out to be common, WebRTC with Cloudflare's TURN relay is the next step, and this service would be kept for it.

## The service

- A Cloudflare Worker with one Durable Object, in `server/lobby/` (TypeScript), under the project's licence. The game's address for it is a setting, so anyone can run their own.
- **The list looks after itself.** Each host's entry is kept with its WebSocket and goes when that closes. A host that crashes may never close it, so each host pings every 30 seconds and one silent for 90 is hidden; the Durable Object answers pings without waking (`setWebSocketAutoResponse`). A host taking its code back replaces its old connection. Durable Objects sleep between messages (WebSocket hibernation), so an idle host costs next to nothing.
- **Cost:** nothing expected. The free plan has 100,000 requests a day; a join takes a handful and each look at the list takes one. If the allowance runs out, codes and the list stop until the next day and joining by address goes on working.
- **What it sees:** players' internet addresses, while a host is connected or a join is being made. It stores none of them: only a code and its secret's hash, until an hour after the host's connection ends. Limits on tries per address stop codes being guessed. The README says all this.

## What an open list changes

The game has been built for friends: `docs/design.md` has clients trusted, with no anti-cheat. Four things have to come before strangers can join:

1. **The host can't remove a player.** Nothing in the game does it today.
2. **A player's id is all that proves who they are.** It's the same in every game they join, and it goes to the host and to every other guest (`ShipSnapshot.Id` and other messages). So a stranger, as a guest or as the host of a listed game, could learn a friend's id and take their ship in another game while they're away. Hiding ids from guests isn't enough, as the host still sees them. Instead each player's game makes a key pair once and keeps the private half to itself: the host's game sends a random number, the joining game signs it with the host's game's id and its join token (or that it has none, joining by address), and the host checks it against the public key kept with the ship since its first join. A host takes only tokens given out for its own game, so a dishonest host can't pass a friend's signature on to another game's code. With no token it still could, live, while the friend joins it: what's left open for joins by address.
3. **A guest matters.** Any player can start story talks, whose choices hold for everyone, and each one's ship stays in the host's save.
4. **The player's name is their computer's user name unless they change it** (`MainSettings.cs`). The list would publish it.

So: a stranger is let in by the host, and addresses are only exchanged after that; the host can remove a player; and a name is asked for before a game is first listed. The host's game enforces it, since anyone who has its address can connect without the service: a player new to it who brings neither the code's token nor a yes is asked about, however they connect. A game that was ever listed keeps to this for good (kept in its save); one that never was lets joins by address in as today, but for the question about a ship's key (item 5). Removing a player also bars their id for that game and changes the code. Someone set on it could come back under a new id, but only by asking again. The list never shows an address. It shows the host's name, story game or Super Melee, players and seats, and whether the version matches yours.

## Work, in order

Codes first (items 1 to 4), then the list (5 to 7).

1. **A trial between two real networks (S).** Hole punching with Godot's ENet, addresses swapped by hand, no service: does ENet take the port STUN used, does the opening stay alive for 10 minutes, does a guest get in with UPnP off? Needs a second connection, such as a phone's hotspot, and tells us whether the rest is worth building.
2. **The service, codes only (M).** Codes, taking one back, swapping addresses, limits, its version. Tests run on this computer without Cloudflare.
3. **The game's side, without screens (M).** In `src/Crateris.Core/Net/`: a STUN client, a lobby client, the order addresses are tried in. Tests against a local stand-in.
4. **Codes in the game (M).** The host screen shows the code; the join screen's Host line takes a code or an address; Setup's Network page can turn it off, and so can `--no-lobby`. The host screen warns when the router's own address isn't a public one (the provider shares it, so a forwarded port won't work); today it says the port is open. The README gets the Tailscale way. **Then stop for the owner to try it with friends.**
5. **Strangers (M).** Removing a player; "NAME asks to join" for the host; ids no longer enough to take someone's ship. The check is the host's game's, for joins by address too. It must also settle:
   - **Waiting for the host's yes.** A connection not in the game is closed after 10 seconds today (`HostConnections`), and one that waits takes a player's place in ENet. It needs an answer that says "waiting", a longer limit, a few places to spare and a cap on how many wait; in Super Melee (`MeleeHost`) too.
   - **A ship with no key yet, or a new key** (an existing save; a player's new computer): the host is asked before the key is set or changed, so nobody claims a ship by its id alone.
   - **Loading a save** makes every guest say hello again on the same connection: once let in, a player stays let in for the session, their token used or not.
6. **The list (M).** The host's choice to show the game; the service's list; New Game's third choice, "Open games", with the list, refresh and asking to join.
7. **Documents (S).** `docs/how-to-try/online.md`, the design's network rows, the README, the release notes.

## Questions for the owner

1. **May item 1 start?** It needs you for a few minutes, with a second internet connection. Recommended: yes, before anything else.
2. **A Cloudflare account.** The service needs one of yours: I can write and test it here, but you sign in and deploy it. Its address would be a free `workers.dev` one, which shows the account's subdomain, or a domain of the project's (still open in `design.md`). Recommended: a free account just for the game, on `workers.dev`, until there's a domain.
3. **Codes on by default?** Recommended: yes, for each hosted game, with the setting to turn them off. It means the game contacts Cloudflare whenever you host.
4. **The list.** Recommended: off unless the host turns it on for that game, for both story games and Super Melee, the host letting each stranger in. A code is an invitation in itself, so friends with one aren't asked about, except once when a ship already in the save gets its first key or a new one (item 5).
5. **A removed player.** Recommended: their ship stays in the save, unused, and the host can let them back in.
6. **Names strangers see.** Recommended: no filter or reporting to begin with, only cleaned as chat's are and kept short; whoever runs the service can hide an entry.
7. **Going public.** `design.md`'s open items want the UQM community and a lawyer asked before a public release. Does the list wait for them? Recommended: yes for the list, no for codes between friends.
