# Online lobby: join codes, then a list of open games

**Status:** a plan, waiting for the owner's answers (see "Questions for the owner"). Nothing is built. The owner chose on 2026-12-30: codes through a Cloudflare Durable Object, the game staying on ENet; and asked for a list of open games from the same service.

## Goal

- **Codes.** The host gets a short code; a friend types it on the join screen and is connected, with no address to look up and, on most home routers, no port to forward.
- **Open games.** A host may also show their game in a list that anyone with the game can see and ask to join.

Joining by address stays as it is, and needs no service.

UQM has nothing like this, so nothing here is ported. The background is `docs/research-lobbies.md`.

## How it works

The service only introduces players to each other. The game's traffic never goes through it.

1. The host's game finds its public address and port by asking a STUN server (`stun.cloudflare.com`, free) from the game's own UDP port, before ENet takes that port. It keeps the router's opening alive with a small packet every 20 seconds or so (`ENetConnection.SocketSend`).
2. It opens a WebSocket to the service and is given a code. The code lasts as long as the host is connected; after a short break the host takes the same code back with a secret it was given.
3. A guest's game asks STUN for its own public address, then sends the code to the service. The service gives each side the other's addresses.
4. The host sends a few packets to the guest's address, which opens the host's router for it (hole punching). The guest connects with ENet from the same local port (`CreateClient`'s `localPort`), trying in turn: the host's home-network address if both have the same public address, the UPnP port if the router opened one, then the STUN address.
5. From then on it's the same as a join by address: the hello, the welcome and the version check don't change.

**What it can't do:** there's no relay. Where the routers' port numbers can't be known beforehand (symmetric NAT: some mobile and shared provider connections) and UPnP doesn't help, the join fails, and the game says so and names the ways round it (another player hosting, Tailscale or ZeroTier). If that turns out to be common, WebRTC with Cloudflare's TURN relay is the next step, and this service would be kept for it.

## The service

- A Cloudflare Worker with one Durable Object, in `server/lobby/` (TypeScript), under the project's licence. The game's address for it is a setting, so anyone can run their own.
- **The list needs no upkeep.** Each host's entry is kept with its WebSocket, so it goes when the host does. Durable Objects sleep between messages (WebSocket hibernation), so an idle host costs next to nothing.
- **Cost:** nothing expected. The free plan has 100,000 requests a day; a join takes a handful and each look at the list takes one. If the allowance runs out, codes and the list stop until the next day and joining by address goes on working.
- **What it sees:** players' internet addresses, while a host is connected or a join is being made. It stores none of them: only a code and its secret's hash, for an hour. Limits on tries per address stop codes being guessed. The README says all this.

## What an open list changes

The game has been built for friends: `docs/design.md` has clients trusted, with no anti-cheat. Four things have to come before strangers can join:

1. **The host can't remove a player.** Nothing in the game does it today.
2. **A player's id is all that proves who they are, and every guest is sent everyone's** (`ShipSnapshot.Id`). A stranger who joined once could come back as a friend who's away and take their ship. Ids need to be kept from other guests, or a secret added to them.
3. **A guest matters.** Any player can start story talks, whose choices hold for everyone, and each one's ship stays in the host's save.
4. **The player's name is their computer's user name unless they change it** (`MainSettings.cs`). The list would publish it.

So: a stranger is let in by the host, and addresses are only exchanged after that; the host can remove a player; and a name is asked for before a game is first listed. The list never shows an address. It shows the host's name, story game or Super Melee, players and seats, and whether the version matches yours.

## Work, in order

Codes first (items 1 to 4), then the list (5 to 7).

1. **A trial between two real networks (S).** Hole punching with Godot's ENet, addresses swapped by hand, no service: does ENet take the port STUN used, does the opening stay alive for 10 minutes, does a guest get in with UPnP off? Needs a second connection, such as a phone's hotspot, and tells us whether the rest is worth building.
2. **The service, codes only (M).** Codes, taking one back, swapping addresses, limits, its version. Tests run on this computer without Cloudflare.
3. **The game's side, without screens (M).** In `src/Crateris.Core/Net/`: a STUN client, a lobby client, the order addresses are tried in. Tests against a local stand-in.
4. **Codes in the game (M).** The host screen shows the code; the join screen's Host line takes a code or an address; Setup's Network page can turn it off, and so can `--no-lobby`. The host screen warns when the router's own address isn't a public one (the provider shares it, so a forwarded port won't work); today it says the port is open. The README gets the Tailscale way. **Then stop for the owner to try it with friends.**
5. **Strangers (M).** Removing a player; "NAME asks to join" for the host; ids no longer enough to take someone's ship.
6. **The list (M).** The host's choice to show the game; the service's list; New Game's third choice, "Open games", with the list, refresh and asking to join.
7. **Documents (S).** `docs/how-to-try/online.md`, the design's network rows, the README, the release notes.

## Questions for the owner

1. **May item 1 start?** It needs you for a few minutes, with a second internet connection. Recommended: yes, before anything else.
2. **A Cloudflare account.** The service needs one of yours: I can write and test it here, but you sign in and deploy it. Its address would be a free `workers.dev` one, which shows the account's subdomain, or a domain of the project's (still open in `design.md`). Recommended: a free account just for the game, on `workers.dev`, until there's a domain.
3. **Codes on by default?** Recommended: yes, for each hosted game, with the setting to turn them off. It means the game contacts Cloudflare whenever you host.
4. **The list.** Recommended: off unless the host turns it on for that game, for both story games and Super Melee, the host letting each stranger in. A code is an invitation in itself, so friends with one aren't asked about.
