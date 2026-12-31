# Hosting your own lobby server

A lobby server (the game calls it a **lobby service**) introduces players to each other: it gives a hosted game its code, and keeps the list of open games. The games themselves go straight between the players, never through it. What codes and the list are for a player is in [playing over the internet](online.md).

**You don't need one to play.** The project runs one, and the game uses it by itself. Run your own if you'd rather not depend on the project's, want a list of open games for your own group, or want to know who sees the players' internet addresses: you.

> [!IMPORTANT]
> Codes, the list of open games, passwords and lobby servers are newer than the release `v0.1.0-alpha.1`, which joins by address alone. Until the next release, everyone who wants them has to [build the game](../../README.md#build-it-yourself).

There are two ways:

| | On Cloudflare | At home |
| --- | --- | --- |
| **For** | Friends anywhere | Everyone on one home network, a LAN party, or trying it out |
| **You need** | A free [Cloudflare](https://dash.cloudflare.com/sign-up) account | A computer that stays on |
| **Address** | `crateris-lobby.YOUR-NAME.workers.dev`, or one at your own domain | `http://192.168.1.20:8787` |
| **Pings and continents in the list** | Yes | No, `?` |

It's written for Cloudflare Workers, and there's no other way to have it on the internet: don't open the home one to it, which has no https and trusts what it's told.

## What you need for both

- A computer with Windows 11, macOS 13.5 or later, or a 64-bit Linux from about 2022 on (with glibc 2.35: Ubuntu 22.04, Debian 12). Cloudflare doesn't support its tools on older ones, and they may not run. For a service on Cloudflare it needn't stay on: it's only needed to put the service up, change it or take it down.
- [Node.js](https://nodejs.org) 22.19 or later (`node --version` says which you have).
- The project's source: `git clone https://github.com/maudrid/Attack-on-Crateris.git`, or *Code*, *Download ZIP* on [its page](https://github.com/maudrid/Attack-on-Crateris).

Then, in a terminal, in the folder you have it in (on Windows the *Command Prompt*, `cmd`: PowerShell may refuse `npm`, saying that running scripts is disabled):

```sh
cd server/lobby
npm ci
```

This fetches Cloudflare's tools into that folder. It may end with a warning about "vulnerabilities": those are in the tools on your computer, and nothing of them goes into the service on Cloudflare. Don't run the `npm audit fix --force` it suggests, which can break them. The tools also recommend another program of Cloudflare's, `cf`; you don't need it.

## On Cloudflare

1. **Make an account** on [Cloudflare](https://dash.cloudflare.com/sign-up), and confirm your email address. The free plan is enough, and asks for no payment.
2. **Sign in** from the terminal. A browser opens, where you allow it:

   ```sh
   npx wrangler login
   ```

3. **Put the service up:**

   ```sh
   npx wrangler deploy
   ```

   If it's your account's first, it asks you to choose a name for its `workers.dev` address. **Everyone who gets one of your codes sees that name,** so don't choose one you wouldn't tell them. At the end it says the service's address:

   ```
   https://crateris-lobby.YOUR-NAME.workers.dev
   ```

4. **Look whether it's there:** open that address in a browser. It answers with a line like this (a new `workers.dev` name can take a few minutes to work):

   ```
   {"service":"crateris-lobby","version":1,"stun":"stun.cloudflare.com:3478"}
   ```

5. **[Tell the game](#telling-the-game).**

### An address of your own

With a domain that's on your Cloudflare account, the service can be at `lobby.example.org` instead. In `server/lobby/wrangler.jsonc`, change `"workers_dev": true,` to:

```jsonc
"workers_dev": false,
"routes": [{ "pattern": "lobby.example.org", "custom_domain": true }],
```

and run `npx wrangler deploy` again. Cloudflare makes the DNS entry and the certificate itself; the name mustn't have a CNAME entry yet ([its guide](https://developers.cloudflare.com/workers/configuration/routing/custom-domains/)). The first line takes the `workers.dev` address away, as everyone has to use the same one: to the game two addresses are two services, even if they lead to the same.

Choose before you tell your friends: whoever has the old address in their Setup has to change it.

### What it costs

Nothing on the free plan, which allows 100,000 requests a day, for all the account's Workers together. A join takes a few. Someone with the list of open games before them takes one every 15 seconds, 240 an hour, and none after two minutes without a key. When the day's are used up there are no codes and no list until midnight UTC; games already going aren't disturbed, and joining by address goes on working. The *Workers & Pages* page of Cloudflare's dashboard shows how many it has had.

## At home

In `server/lobby`, once `npm ci` is done:

```sh
npm run home
```

It runs until you press Ctrl-C or close the terminal. Once it's up it says its addresses, one on each of this computer's networks:

```
Ready on http://0.0.0.0:8787
- http://127.0.0.1:8787
- http://192.168.1.20:8787
```

The one to use is that on your home network, mostly 192.168.x; the game's host screen shows the computer's address there too ("On your network"). Open it in a browser **on another computer**. If nothing answers there, let TCP port 8787 through this computer's firewall. For another port: `npm run home -- --port 9000`.

- **Use the computer's own address, not `localhost`:** friends' games couldn't reach that, so a host with it gets no code.
- **The `http://` belongs to the address:** without it the game tries https.
- **The address may change** when the router gives out new ones. Most routers can keep one for a computer.
- **It's for home networks only.** The game takes an address without https only if it's 10.x, 172.16-31.x, 192.168.x or 169.254.x, so not Tailscale's 100.x: join by address there.
- **The internet is still needed,** for codes and the list alike: players' games ask a server there for their public address. Without it, join by address.
- What it keeps (codes, for an hour after their host has gone) is in `server/lobby/.wrangler/`, which may be deleted while it isn't running.

## Telling the game

Whoever wants to host through your service, or see its list, types its address once: *Setup*, *Network*, **Lobby service**. The `https://` may be left out. The line says "Works." if all's well. For one run, start the game with `-- --lobby ADDRESS` after its name (`Crateris.exe -- --lobby ADDRESS`; the first `--` belongs there).

- **Codes** from your service have its address in them: `K7M 2QX@crateris-lobby.your-name.workers.dev`. A friend types all of it, and needs no setting: their game says which service it is and asks before it uses it.
- **The list** has only your service's games. Those of the project's own, and of anyone else's, aren't in it, and yours aren't in theirs.
- **Back to the project's own:** empty the line.

To give a game you build yourself your service from the start, change `LobbyAddress.Default` in `src/Crateris.Core/Net/LobbyAddress.cs`. Its codes without an `@` are then your service's, so they don't work in the project's builds, nor the other way round.

## Settings

They're in `server/lobby/wrangler.jsonc`. A change takes `npx wrangler deploy` again (at home, a new start).

| Setting | What it does | As it comes |
| --- | --- | --- |
| `HIDE` | Names not shown in the list, with commas between them: a game whose host's name has one of them in it isn't listed. Its code goes on working | None |
| `PLACES` | `no`: the list tells neither the games' continents nor about how far they are | `yes` |
| `HOST_LIMIT`, `JOIN_LIMIT`, `LIST_LIMIT` | How often one internet address may host, join and look at the list, in 60 seconds (`limit`) | 10, 30 and 30 |
| `STUN` | The server players' games ask for their own public address | Cloudflare's, free |

At home everyone's place is unknown, whatever `PLACES` says. There are no accounts and no password for the service itself: anyone who knows its address can use it. A game can have a password, and its host can kick and ban players ([who's in charge](online.md#whos-in-charge)).

## Looking after it

- **Keep it up to date:** get the new source (`git pull`, or a new ZIP), then `npm ci` and `npx wrangler deploy` (at home: stop it, `npm ci`, and `npm run home` again). If you've changed `wrangler.jsonc`, note what, take the new file (`git checkout wrangler.jsonc` before the `git pull`) and make your changes in it again: it has more in it than your settings, which has to fit the new source. Keep its `name` as it is, or it becomes a second service. Hosts' connections break for a moment and come back by themselves with the same codes; someone just then joining tries again. If a later version of the game speaks another version of the service's language, it says "That service is for another version of the game." until you've done this.
- **Take it down:** `npx wrangler delete`, which deletes what it keeps too (at home: Ctrl-C). Games already going aren't disturbed.
- **What you're trusted with:** the service sees its players' internet addresses and roughly where they are. It writes none of it down, and keeps a code only until an hour after its host has gone. As its owner you could change that, so your players have to trust you, as you'd have to trust someone else's. All of it: [what it sees and keeps](../../server/lobby/README.md#what-it-sees-and-keeps).

## When it doesn't work

| What's said | What to do |
| --- | --- |
| "Nothing answers there." (Setup) | For one at home, is the `http://` there? Then open the address in a browser on the same computer. No answer there either: is the service up, the address right, the firewall open (at home)? A new `workers.dev` name needs a few minutes |
| "That isn't a lobby service." | Something else answers at that address: a typing mistake, or another program on that port |
| "That service is for another version of the game." | Update whichever is older, the service (above) or the game |
| "A lobby service without https has to be on your home network." | An `http://` address only works at home. On Cloudflare leave the `http://` out |
| "Works, but only on this computer." | The address is `localhost` or 127.x: put this computer's address on your network in its place |
| "The lobby service is busy. Try again in a minute." | Too many tries from one internet address within a minute; or, if it stays so, the day's free requests are used up |
| Friends don't see a game in the list | Its host has to choose *Advertise*, and you all need the same service in Setup |

The service's own tests, and what games and service say to each other, are in [`server/lobby/README.md`](../../server/lobby/README.md).
