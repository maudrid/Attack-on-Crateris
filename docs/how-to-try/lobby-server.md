# Hosting your own lobby server

A lobby server (called *Lobby service* in the game's settings) introduces players to each other. It creates the code for each hosted game and maintains the list of open games. During a game, data travels directly between the players, never through the lobby server. [Playing over the internet](online.md) explains codes and the list from a player's point of view.

**You don't need your own server to play.** A public lobby server, hosted by the maintainers, is used by default. Host your own if you'd rather not depend on that one, if you want a list of open games for your own group, or if you want to be the only one who can see the players' internet addresses.

You can host it in two ways:

| | On Cloudflare | At home |
| --- | --- | --- |
| **Suitable for** | Friends anywhere | Players on one home network, a LAN party, or trying the server out |
| **You need** | A free [Cloudflare](https://dash.cloudflare.com/sign-up) account | A computer that stays on |
| **Address** | `crateris-lobby.YOUR-NAME.workers.dev`, or an address at your own domain | `http://192.168.1.20:8787` |
| **Pings and continents in the list** | Yes | No, the list shows `?` |

The server is written for Cloudflare Workers, and Cloudflare is the only supported way to run it on the internet. Don't open a server at home to the internet: it has no https, and it can't verify the addresses that players send it.

## What you need

- A computer with Windows 11, macOS 13.5 or later, or a 64-bit Linux from about 2022 on (with glibc 2.35: Ubuntu 22.04, Debian 12). Cloudflare doesn't support its tools on older systems, and they may not run there. If you host on Cloudflare, this computer doesn't have to stay on: you only need it to install, change or remove the server.
- [Node.js](https://nodejs.org) 22.19 or later (`node --version` shows your version).
- The project's source code: run `git clone https://github.com/maudrid/Attack-on-Crateris.git`, or choose *Code*, *Download ZIP* on [the project's page](https://github.com/maudrid/Attack-on-Crateris).

Then open a terminal in the folder with the source code. On Windows, use the *Command Prompt* (`cmd`), because PowerShell may refuse to run `npm` with the message that running scripts is disabled. Enter:

```sh
cd server/lobby
npm ci
```

This installs Cloudflare's tools in that folder. The command may end with a warning about "vulnerabilities". They are in the tools on your computer, which are not part of the server on Cloudflare. Don't run the suggested `npm audit fix --force`, which can break the tools. The tools also recommend another Cloudflare program, `cf`; you don't need it.

## On Cloudflare

1. **Create an account** on [Cloudflare](https://dash.cloudflare.com/sign-up), and confirm your email address. The free plan is enough and requires no payment.
2. **Sign in** from the terminal. The command opens a browser, where you allow the access:

   ```sh
   npx wrangler login
   ```

3. **Install the server:**

   ```sh
   npx wrangler deploy
   ```

   If this is the first Worker on your account, the command asks you to choose a name for your `workers.dev` address. **Everyone who receives one of your codes can see that name,** so choose one you don't mind sharing. When the command finishes, it shows the server's address:

   ```
   https://crateris-lobby.YOUR-NAME.workers.dev
   ```

4. **Check that the server is running:** open that address in a browser. You should see a line like this (a new `workers.dev` name can take a few minutes to work):

   ```
   {"service":"crateris-lobby","version":1,"stun":"stun.cloudflare.com:3478"}
   ```

5. **[Set the game to use your server](#set-the-game-to-use-your-server).**

### An address of your own

If your Cloudflare account manages a domain, the server can use an address such as `lobby.example.org` instead. In `server/lobby/wrangler.jsonc`, change `"workers_dev": true,` to:

```jsonc
"workers_dev": false,
"routes": [{ "pattern": "lobby.example.org", "custom_domain": true }],
```

Then run `npx wrangler deploy` again. Cloudflare creates the DNS entry and the certificate for you. The name must not have a CNAME entry already ([Cloudflare's guide](https://developers.cloudflare.com/workers/configuration/routing/custom-domains/)). The first line turns the `workers.dev` address off, because all your players have to use the same address: the game treats two addresses as two different servers, even if both lead to the same one.

Decide on the address before you share it. If you change it later, everyone who entered the old address in Setup has to change it too.

### What it costs

Nothing on the free plan, which allows 100,000 requests a day for all the Workers on your account together. A join uses a few requests. A player with the list of open games on screen uses one every 15 seconds, which is 240 an hour; the game stops refreshing the list after two minutes without a key press. When the day's requests are used up, codes and the list stop working until midnight UTC. Games in progress continue, and joining by address still works. The *Workers & Pages* page of Cloudflare's dashboard shows how many requests your server has received.

## At home

After `npm ci`, enter this in `server/lobby`:

```sh
npm run home
```

The server runs until you press Ctrl-C or close the terminal. When it's ready, it lists its addresses, one for each of this computer's networks:

```
Ready on http://0.0.0.0:8787
- http://127.0.0.1:8787
- http://192.168.1.20:8787
```

Use the address on your home network, which usually starts with 192.168. The game's host screen shows this computer's address on that network too ("On your network"). Open the server's address in a browser **on another computer** to check it. If there's no answer, allow TCP port 8787 through this computer's firewall. To use another port, enter `npm run home -- --port 9000`.

- **Don't use `localhost`.** Your friends' games can't reach it, so the game shows no code for a server at that address.
- **Include `http://`** when you enter the address in the game. Without it, the game tries https.
- **The address may change** when your router assigns new ones. Most routers can reserve an address for a computer.
- **It works on home networks only.** The game accepts an address without https only if it starts with 10, 172.16-31, 192.168 or 169.254. That excludes Tailscale's addresses, which start with 100: join by address there.
- **You still need the internet,** both for codes and for the list, because the players' games contact a server there to find out their public addresses. Without the internet, join by address.
- The server stores its data (each code, for an hour after its host disconnects) in `server/lobby/.wrangler/`. You can delete that folder while the server isn't running.

## Set the game to use your server

Everyone who wants to host through your server, or see its list of games, enters its address once in the game: *Setup*, *Network*, **Lobby service**. You can leave out `https://`. The line shows "Works." if the game can reach the server. To use a server for one run only, start the game from the command line with `-- --lobby ADDRESS` after its name (`Crateris.exe -- --lobby ADDRESS`; the first `--` is required).

- **Codes** from your server include its address: `K7M 2QX@crateris-lobby.your-name.workers.dev`. A friend enters the whole code and doesn't have to change any setting: the game shows the server's address and asks for permission before connecting to it.
- **The list** shows only games hosted through your server. It doesn't include games on the public server or anyone else's, and their lists don't include yours.
- **To go back to the public server,** clear the line.

If you build the game yourself, you can make your server the default: change `LobbyAddress.Default` in `src/Crateris.Core/Net/LobbyAddress.cs`. Codes without an `@` then belong to your server, so they don't work in the released game, and the released game's codes don't work in yours.

## Server settings

The settings are in `server/lobby/wrangler.jsonc`. After changing one, run `npx wrangler deploy` again (at home, restart the server).

| Setting | What it does | Default |
| --- | --- | --- |
| `HIDE` | A list of names, separated by commas. If a host's name contains one of them, the game doesn't appear in the list of open games. Its code still works | Empty |
| `PLACES` | Set to `no` to remove continents and pings from the list | `yes` |
| `HOST_LIMIT`, `JOIN_LIMIT`, `LIST_LIMIT` | How many times one internet address may host, join and request the list in 60 seconds (`limit`) | 10, 30 and 30 |
| `STUN` | The server that players' games contact to find out their own public address | Cloudflare's, free |

A server at home never shows continents and pings, whatever the value of `PLACES`. The lobby server has no accounts and no password of its own: anyone who knows its address can use it. Each game can have a password, and its host can kick and ban players ([who's in charge](online.md#whos-in-charge)).

## Updating it and taking it down

- **To update the server,** get the new source code (`git pull`, or a new ZIP). Then run `npm ci` and `npx wrangler deploy`. At home, stop the server, run `npm ci`, and start it with `npm run home` again.
  - If you've changed `wrangler.jsonc`, make a note of your changes first. Take the new version of the file (run `git checkout wrangler.jsonc` before `git pull`), and make your changes again in that. The file also contains configuration that has to match the new source code. Don't change its `name`, or you'll create a second server.
  - Hosts lose their connection to the server for a moment, then reconnect automatically and keep their codes. Anyone who is joining at that moment has to try again.
  - A future version of the game may need a newer server. It then shows "That service is for another version of the game." until you update.
- **To take the server down,** run `npx wrangler delete`, which also deletes the data it stores. At home, press Ctrl-C. Games in progress continue.

## What it sees of your players

The server sees its players' internet addresses and rough locations. It doesn't log them, and it stores only each game's code, until an hour after the host disconnects. As the owner of the server you could change that, so your players have to trust you, just as you'd have to trust the owner of any other server. The full details are in [what it sees and keeps](../../server/lobby/README.md#what-it-sees-and-keeps).

## When it doesn't work

| Message or problem | What to do |
| --- | --- |
| "Nothing answers there." (Setup) | If the server is at home, check that you included `http://`. Then open the address in a browser on the same computer. If that doesn't work either, check that the server is running, that the address is right and, at home, that the firewall allows the port. A new `workers.dev` name needs a few minutes |
| "That isn't a lobby service." | Another program is running at that address. Check the address and the port for typing mistakes |
| "That service is for another version of the game." | Update whichever is older, the server (see above) or the game |
| "A lobby service without https has to be on your home network." | Addresses that start with `http://` work only at home. For a server on Cloudflare, leave out `http://` |
| "Works, but only on this computer." | The address is `localhost` or starts with 127. Use this computer's address on your home network instead |
| "The lobby service is busy. Try again in a minute." | There were too many attempts from one internet address within a minute. If the message stays, the server's free requests for the day may be used up |
| Friends don't see a game in the list | The host has to turn on *Advertise*, and all of you need the same server in Setup |

[`server/lobby/README.md`](../../server/lobby/README.md) describes the server's tests and its protocol.
