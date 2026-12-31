# Playing over the internet

There are four ways for friends to join your game, listed here with the easiest first. This page also explains how to let strangers in, or keep them out. The design and the reasons behind it are in `docs/plans/online-lobby.md`.

| | What you need | What friends enter |
| --- | --- | --- |
| **From the list of open games** | An advertised game | Nothing: they pick the game from the list |
| **By a code** | Nothing more | `K7M 2QX`, as shown on the host's screen |
| **By address, over the internet** | A router that lets UDP port 24642 through to the host | `203.0.113.9:24642` |
| **By address, at home or over a private network** | The same home network, or [Tailscale](https://tailscale.com/) or [ZeroTier](https://www.zerotier.com/) | `192.168.1.20:24642` |

During the game, data always travels directly between the host and each friend. The **lobby server** (called *Lobby service* in the game's settings) only introduces them to each other.

## The lobby service

A public lobby server, hosted by the maintainers, is used by default: `crateris-lobby.maudrid.workers.dev`. There's nothing to set up.

The server sees the internet address and rough location of:

- **the host,** for as long as the game is hosted, whether it's advertised or not. The server discards both when the host disconnects.
- **anyone who opens the list or joins a game,** while they do. The location of someone who only opens the list isn't stored at all.

From those locations the server works out what the list shows to everyone: each advertised game's continent and an estimate of its ping. The server keeps only the game's code for longer, for an hour after the host disconnects, so that the host can get the same code back. The full details are in [what it sees and keeps](../../server/lobby/README.md#what-it-sees-and-keeps).

**Using your own server:** anyone can run a lobby server, on a Cloudflare account (the free plan is enough) or on a computer at home: see [hosting your own lobby server](lobby-server.md). Everyone who wants to host through it, or see its list, enters its address in *Setup*, *Network*, **Lobby service**. Codes from your server then include its address after an `@` (`K7M 2QX@lobby.example.org`), and friends enter the whole code. A friend who hasn't set your server in Setup can still join by code: the game first asks whether to connect to that server.

- To stop the game contacting any lobby server, set *Online codes and games* to No in *Setup*, *Network*.
- To choose a server for one run, start the game from the command line with `Crateris.exe -- --lobby ADDRESS`, or with `-- --no-lobby` for none. The first `--` is required.
- Whoever runs a lobby server can see its players' internet addresses, so use one run by someone you trust.

## Choosing the network

A computer can be on several networks at once: cable and Wi-Fi, a VPN, or the virtual networks that Docker and virtual machines create. By default the game gives friends the address your computer uses to reach the internet first, which works for most people. If friends can't reach you, choose a network in *Setup*, *Network*, **Network to use**. To choose one for a single run, add `-- --network NAME` after the game's name on the command line (for example `Wi-Fi` or `eth0`; `--network ""` means Automatic).

- **A game you host** is then available on that network only. The host screen, the code and the router's open port all use its address. A second copy of the game on your own computer must also join by that address, not by `127.0.0.1`. (If your computer is on one home network twice, by cable and by Wi-Fi, a strict router may refuse to open the port for the connection your computer doesn't prefer. The host screen tells you if that happens; joining by code usually works without the open port.)
- **Joining by code or from the list** uses the chosen network too. Joining by address doesn't, because the address already determines the network.
- **If the chosen network is unavailable** when you host or join, for example because Wi-Fi is off, the game uses any network. The host screen shows a note about it, and so does the error message if a join fails.
- **The setting doesn't change your computer's routing.** On Linux, if a VPN carries all your traffic, choosing the cable gives you no code, because the traffic still goes through the VPN. The host screen and the list of open games then point out that only the chosen network is in use. Turn the VPN off, or leave the setting at Automatic.

## Hosting

Choose *New Game*, *Host* (or load a save, or open *Super Melee*). The host screen shows the code and the addresses, and offers two choices, a password and advertising:

| | No password | Password |
| --- | --- | --- |
| **Not advertised** | Friends who have the code or the address can join | The same, but they must also enter the password |
| **Advertised** | Anyone can join | Anyone can see the game, but only those who know the password can join |

If you advertise a game without a password, anyone who joins it receives your internet address. Every new hosting starts without a password and not advertised. You can change both during the game: in *Settings*, *hosting* in a story game, in *Net...* in Super Melee, or with `/set` in the chat.

## Joining

Choose *New Game*, *Join*. The list of open games appears first: press Enter to join the highlighted game. To enter a code or an address, choose the first line, *Enter a code or an address*.

## Who's in charge

The host has these commands in the chat (**T**): `/kick NAME`, `/ban NAME`, `/ban NAME 2h`, `/bans`, `/unban NAME` and `/set`. `/help` lists them, and Tab completes them ([chat](chat.md)). Banning a player also changes the game's code.

**Nobody else can take your ship:** a key stored on your computer proves who you are. If you join from another computer, the host has to approve you before you get your ship back: give the host the sign shown on your screen ([menus](menus.md)).

## When it doesn't work

| Message or problem | What to do |
| --- | --- |
| "Couldn't connect: your router or the host's won't allow it." | Direct connections aren't possible through some routers, mostly on mobile networks and at work. Let someone else host, or use Tailscale or ZeroTier |
| No game has that code | The code changes each time a game is hosted, and after a ban. Ask the host for the code on their screen now |
| No code on the host screen | If codes are turned off, the *Code* line shows it; otherwise the lines under *Play* explain why. Joining by address still works |
| "Only the network ... is used" | The network chosen in *Setup*, *Network* may not lead to the internet. Try Automatic |
| "Couldn't get the list." | The game can't reach the lobby server (is a network chosen in *Setup*, *Network* that doesn't lead to the internet?), or the server has used up its free allowance for the day, which is renewed at midnight UTC. A code or an address may still work |
| "The lobby service is busy. Try again in a minute." | There were too many attempts from your internet address within a minute. If the message stays, the server's daily allowance may be used up |
| "Someone plays another version" or a dimmed game | Everyone needs the same version of the game |
| The host keeps refusing a friend who enters the right password | After 10 wrong passwords from one internet address, that address is blocked for 10 minutes |

## Trying it on one computer

```
cd server/lobby && npm ci && npm run home
```

Then start the game twice. Replace `ADDRESS` with this computer's address on your home network. Don't use `localhost`: friends couldn't reach it, so the game shows no code for it.

```
godot --path game -- --lobby http://ADDRESS:8787 --name Hal
godot --path game -- --lobby http://ADDRESS:8787 --name Gus --id gus --port 24901
```

(Both copies share one settings file, so `--id` is what makes the second one a different player.) Host on the first copy with *Advertise* set to Yes, then join from the list on the second. The list shows `?` for pings and continents, because only Cloudflare's own servers can estimate where players are.

`python3 tools/test_codes.py` tests all of this on Linux, without opening a window, on simulated home networks: codes, passwords, bans, the list, `/set`, and routers that block direct connections. `--help` lists its test cases.
