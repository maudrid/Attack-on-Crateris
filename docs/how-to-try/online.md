# Playing over the internet

Four ways for friends to get into your game, easiest first, and how to let strangers in or keep them out. The plan and its reasons are in `docs/plans/online-lobby.md`.

> [!IMPORTANT]
> Codes, the list of open games, passwords and the choice of a lobby service or a network are newer than the release `v0.1.0-alpha.1`, which joins by address alone. Until the next release, everyone who wants them has to [build the game](../../README.md#build-it-yourself).

| | You need | Friends type |
| --- | --- | --- |
| **From the list of open games** | The game advertised | Nothing: they pick it |
| **By a code** | Nothing more | `K7M 2QX`, as the host's screen shows it |
| **By address, over the internet** | UDP port 24642 let through by the host's router | `203.0.113.9:24642` |
| **By address, at home or over a private network** | The same home network, or [Tailscale](https://tailscale.com/) or [ZeroTier](https://www.zerotier.com/) | `192.168.1.20:24642` |

The game itself always goes straight from each friend to the host. A **lobby service** only introduces them.

## The lobby service

The game uses the project's own, `crateris-lobby.maudrid.workers.dev`, and there's nothing to set up. It sees the internet address of whoever hosts, for as long as the game is hosted (advertised or not), and of whoever looks at the list or joins; and roughly where they are, from which the list tells everyone an advertised game's continent and about how far it is. A host's address and place go with their connection to it, and where someone who looks at the list is isn't kept at all; only the game's code is kept, for an hour more, so that its host can take it back ([what it sees and keeps](../../server/lobby/README.md#what-it-sees-and-keeps)).

**Your own:** anyone may run one, on their Cloudflare account (the free plan is enough) or, at home, on their own computer: [hosting your own lobby server](lobby-server.md). Each of you types its address in *Setup*, *Network*, **Lobby service**. The codes then have it after an `@` (`K7M 2QX@lobby.example.org`), and friends type all of it. One who hasn't the service in their Setup can join by code all the same, once they've said yes to using it.

- *Setup*, *Network* also turns online codes and games off: then no service is ever contacted.
- From the command line, after a `--` of its own: `Crateris.exe -- --lobby ADDRESS`, or `-- --no-lobby` for none.
- Whoever runs a service sees its players' internet addresses, so use one run by someone you trust.

## Choosing the network

A computer can be on several networks at once: a cable and Wi-Fi, a VPN, those that Docker and virtual machines make. The game tells friends the address your computer goes out with first, which is right for most. If friends can't reach you, choose one in *Setup*, *Network*, **Network to use**, or for one run with `-- --network NAME` after the game's name (`Wi-Fi`, `eth0`; `--network ""` is Automatic).

- **A game you host** is then on that network alone: the host screen, the code and the router's port are its address's. A second copy on your own computer joins by that address too, not by `127.0.0.1`. (On one home network twice, by cable and Wi-Fi, a strict router may refuse to open the port for the one your computer doesn't prefer: the host screen says so, and a code mostly works without it.)
- **Joining by a code or from the list** goes over it as well. Joining by an address doesn't need it: the address says which network it's on.
- **If it isn't there** when you host or join (Wi-Fi off, say), any is used. The host screen says so, and so does a join that fails.
- **It doesn't change your computer's routes.** On Linux, with a VPN that everything goes through, choosing the cable gives no code, as the packets still go to the VPN: the host screen and the list of open games say that only that network is used. Turn the VPN off, or leave it at Automatic.

## Hosting

*New Game*, *Host* (or a save, or *Super Melee*). The host screen shows the code and the addresses, and has two choices:

| | No password | Password |
| --- | --- | --- |
| **Not advertised** | Friends with the code or the address get in | The same, and they type the password |
| **Advertised** | Anyone gets in | Anyone sees the game; those who know the password get in |

A game advertised without a password gives your internet address to whoever joins it. Each hosting starts with neither. Both can be changed during the game: *Settings*, *hosting* in a story game, *Net...* in Super Melee, or `/set` in the chat.

## Joining

*New Game*, *Join*. The open games come first: Enter joins the lit one. For a code or an address choose the first line, *Enter a code or an address*.

## Who's in charge

In the chat (**T**) the host has `/kick NAME`, `/ban NAME`, `/ban NAME 2h`, `/bans`, `/unban NAME` and `/set`; `/help` lists them, and Tab completes them ([chat](chat.md)). A ban also changes the code.

**Your ship is yours:** a key on your computer proves it's you. If you join from another computer, the host has to let you have your ship: tell them the sign your screen shows ([menus](menus.md)).

## When it doesn't work

| What's said | What to do |
| --- | --- |
| "Couldn't connect: your router or the host's won't allow it." | Some routers, mostly on mobile networks and at work, can't be got through. Let another of you host, or use Tailscale or ZeroTier |
| No game has that code | The code changes with each hosting, and with a ban: ask for the one on the host's screen now |
| No code on the host screen | The *Code* line says so if codes are turned off; else the lines under *Play* say why. Joining by address still works |
| "Only the network ... is used" | *Setup*, *Network* has one chosen that may not lead to the internet: try Automatic |
| "Couldn't get the list." | The service can't be reached (is a network chosen in *Setup*, *Network* that doesn't lead there?), or its free allowance for the day is used up: that's over at midnight UTC. A code or an address may still work |
| "The lobby service is busy. Try again in a minute." | Too many tries from your internet address within a minute; or, if it stays so, the day's allowance |
| "Someone plays another version" or a dimmed game | Everyone needs the same version of the game |
| A friend is refused over and over with the right password | 10 wrong tries from one internet address shut it out for 10 minutes |

## Trying it on one computer

```
cd server/lobby && npm ci && npm run home
```

Then, with `ADDRESS` this computer's on your home network (not `localhost`: friends couldn't reach that, so the game gives no code for it):

```
godot --path game -- --lobby http://ADDRESS:8787 --name Hal
godot --path game -- --lobby http://ADDRESS:8787 --name Gus --id gus --port 24901
```

(`--id` makes the second another player: the two share their settings.) Host on the first, with *Advertise* at Yes; join from the second's list. Pings and places are `?` there, as only Cloudflare's own servers know them.

`python3 tools/test_codes.py` plays it all without a window on simulated home networks (Linux): codes, passwords, bans, the list, `/set`, and routers that can't be got through. `--help` names its cases.
