<p align="center">
  <img src="docs/images/banner.svg" alt="Attack on Crateris: drop-in co-op for up to 4 captains, compatible with The Ur-Quan Masters" width="100%">
</p>

<p align="center">
  <a href="https://github.com/maudrid/Attack-on-Crateris/actions/workflows/builds.yml?query=branch%3Amain"><img src="https://github.com/maudrid/Attack-on-Crateris/actions/workflows/builds.yml/badge.svg?branch=main" alt="Build status"></a>
  <a href="https://github.com/maudrid/Attack-on-Crateris/releases"><img src="https://img.shields.io/github/v/release/maudrid/Attack-on-Crateris?include_prereleases&label=release&color=ffb54d" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/plays%20on-Windows%20%7C%20Linux-3a6ea5" alt="Plays on Windows and Linux">
  <a href="COPYING"><img src="https://img.shields.io/badge/license-GPL--2.0--or--later-4c8a4c" alt="License: GPL 2.0 or later"></a>
</p>

<p align="center">
  <b>Explore the galaxy of The Ur-Quan Masters with your friends.</b><br>
  One of you flies the flagship, the others captain escorts of their own. Join and leave whenever you like: the story goes on.
</p>

<p align="center">
  A fan-made port of <a href="https://sc2.sourceforge.net/">The Ur-Quan Masters</a> from its C source code to <b>C#</b> and the <b>Godot</b> engine, with co-op added.<br>
  Free and open source, and compatible with The Ur-Quan Masters 0.8.0 content.
</p>

<p align="center">
  <a href="https://github.com/maudrid/Attack-on-Crateris/releases"><b>⬇ Download for Windows or Linux</b></a>
  &nbsp;·&nbsp; <a href="#play">How to play</a>
  &nbsp;·&nbsp; <a href="#play-with-friends">Play with friends</a>
  &nbsp;·&nbsp; <a href="#build-it-yourself">Build it yourself</a>
</p>

<p align="center">
  <img src="docs/screenshots/readme-landing.gif" alt="Four players' landers on one planet, amid lightning, earthquakes and creatures" width="640"><br>
  <sub>Four captains, one very unfriendly planet.</sub>
</p>

> [!NOTE]
> **This is an early alpha.** The whole story can be played, but hardly anyone has done so yet. Expect bugs, and please [tell us about them](https://github.com/maudrid/Attack-on-Crateris/issues).

## What's in it

- **The whole story, together.** Hyperspace, star systems, landings, the starbase, every alien race, and the last battle, for 1 to 4 players.
- **Drop in, drop out.** Start alone and let friends join mid-game. The host's save keeps everyone's ship, crew and cargo until they're back.
- **Go your own way.** Mine a moon while a friend talks to aliens three stars away, or fly into their battle and help.
- **A ship of your own.** Every escort lands, mines, trades, fights and upgrades. If yours is wrecked, a friend can fly over and revive you.
- **Easy to meet.** Friends join with a short code, or pick your game from the list of open games. A password, kick and ban keep it yours.
- **Super Melee.** Ship against ship: against the computer, two at one keyboard, or up to four online.
- **True to the original.** The rules are ported from The Ur-Quan Masters' own C source code (version 0.8.0), and [every difference is written down](docs/differences.md).

<table>
  <tr>
    <td width="33%"><img src="docs/screenshots/readme-talk.png" alt="A talk with the Zoq-Fot-Pik"><br><sub>Make friends. Or don't.</sub></td>
    <td width="33%"><img src="docs/screenshots/stage-3a-starbase-menu.png" alt="The starbase above Earth"><br><sub>Refit at the starbase above Earth</sub></td>
    <td width="33%"><img src="docs/screenshots/readme-star-map.png" alt="The star map with the races' spheres of influence"><br><sub>Find your way among the stars</sub></td>
  </tr>
  <tr>
    <td width="33%"><img src="docs/screenshots/stage1-guest.png" alt="Two players' ships in hyperspace"><br><sub>Cross hyperspace side by side</sub></td>
    <td width="33%"><img src="docs/screenshots/stage6d-melee-battle.png" alt="A battle between a VUX and an Earthling ship"><br><sub>Fight with every race's ship</sub></td>
    <td width="33%"><img src="docs/screenshots/stage6d-melee-setup.png" alt="Choosing ships for Super Melee"><br><sub>Pick your fleet for Super Melee</sub></td>
  </tr>
</table>

## Play

1. Get the zip for your system from the [Releases page](https://github.com/maudrid/Attack-on-Crateris/releases), and unpack it.
2. Start `Crateris.exe` (Windows) or `Crateris.x86_64` (Linux).
3. The first time, choose **Download** (mouse or keyboard): the game fetches The Ur-Quan Masters' official content (11.5 MB) and keeps it; then choose **Play**. The 3DO version's voices and music are optional extras.

Windows may say it protected your PC, as the game isn't signed: choose *More info*, then *Run anyway*. If nothing happens on Linux, install the ICU library (`libicu`).

The game keeps the content, your saves, settings and Super Melee teams in one folder. Every version you download shares it, so the game asks for the content only once:

- Windows: `%APPDATA%\Godot\app_userdata\Attack on Crateris`
- Linux: `~/.local/share/godot/app_userdata/Attack on Crateris`

The content is in the `content` folder inside it, with the 3DO voices and music if you added them. To download it all again, delete only the `content` folder, start the game and tick the extras you want.

| Key | What it does |
| --- | --- |
| Arrows | Turn and thrust; move in menus |
| Enter | Select |
| Space, Shift | Fire, special weapon |
| Esc | Open the menu, or go back. **In a battle: retreat**, where that's allowed |
| T | Write to the other players |
| G | Give another player something |
| P, Pause | Pause the game (the host) |
| F1, F11, F10 | All the keys, fullscreen, quit |

## Play with friends

Everyone needs the same version of the game.

> [!IMPORTANT]
> Codes, the list of open games and passwords are newer than the release `v0.1.0-alpha.1`, which joins by address alone. Until the next release, [build the game yourself](#build-it-yourself) to have them.

1. **One player hosts:** *New Game*, then *Host*. The host screen shows what to share: a code, and the address and port. Set a password there if you like, or advertise the game in the list of open games, then *Play*.
2. **The others join:** *New Game*, then *Join*, and pick the game from the list, or type in the code or the address. They appear beside the flagship.

With a code, or from the list, no router needs setting up, mostly. The project's lobby service brings you together, and the game itself goes straight between you. The service sees the internet address, and roughly the place, of the host for as long as the game is hosted, and of anyone who opens the list of open games or joins, while they do. You can turn it off in Setup, or [host your own lobby server](docs/how-to-try/lobby-server.md).

More on codes, the list, passwords, kicking and banning, and what to do when a friend can't get in: [playing over the internet](docs/how-to-try/online.md).

By address, over the internet, the host's router must let UDP port 24642 through. The game asks it to (UPnP), and the host screen says whether it did. If it didn't, forward the port by hand. If the screen shows no address for friends on the internet, give them your public one (a "what is my IP" website shows it).

If the router can't be opened, or your provider shares one internet address among its customers, put everyone on a private network of your own with [Tailscale](https://tailscale.com/) or [ZeroTier](https://www.zerotier.com/) (both free for a few friends), and join with the host's address there.

## Build it yourself

You need the .NET 8 SDK and the Godot 4.7.2 .NET build. On Linux, `sudo tools/setup-toolchain.sh` installs both.

```
dotnet build game/Crateris.Game.csproj
godot --headless --import --path game
godot --path game                              # play
```

<details>
<summary>Tests, options and making the zips</summary>

```
dotnet test                                    # core tests
python3 tools/test_network.py                  # host and guests, end to end
python3 -m unittest discover -s tools/extract  # data checks
python3 tools/build_release.py                 # the zips players download
```

- The tests that need UQM's content read it from the package `CRATERIS_CONTENT` names, and are skipped without it.
- `godot --path game -- --host` hosts at once, and `-- --join ADDRESS` joins a friend's game, skipping the menu ([menus](docs/how-to-try/menus.md)).
- [Hosting your own lobby server](docs/how-to-try/lobby-server.md), on Cloudflare or at home.
- [How the builds and releases are made](docs/how-to-try/builds.md).

</details>

| To read | What it has |
| --- | --- |
| [Design](docs/design.md) | The co-op rules, the architecture and what's still open |
| [Differences](docs/differences.md) | Every deliberate difference from The Ur-Quan Masters 0.8.0 |
| [How to try](docs/how-to-try/) | A guide to each part of the game |
| [Porting inventory](docs/porting-inventory.md) and [data](docs/uqm-data.md) | What's ported from UQM, and how its data is extracted |
| [Plans](docs/plans/) and [lobby research](docs/research-lobbies.md) | How each stage was planned, and how other open-source games find players |

## Help out

The most useful thing you can do is play it and [report what's wrong](https://github.com/maudrid/Attack-on-Crateris/issues). Code is welcome too, and so are forks: you don't have to send changes back.

The code is written by an AI coding assistant (Claude). The project's owner designs, reviews and playtests it.

## Credits and license

**The Ur-Quan Masters** was created by Paul Reiche III and Fred Ford of Toys for Bob, and is kept alive by [The Ur-Quan Masters project](https://sc2.sourceforge.net/). Attack on Crateris is a separate, non-commercial project. It is not The Ur-Quan Masters and is not made or endorsed by any of them.

- **The engine** is free software under the GNU General Public License, version 2 or (at your option) any later version: see [COPYING](COPYING). Parts are ported from The Ur-Quan Masters' source code (also GPL). The MOD music player is ported from the libmikmod it bundles (GNU LGPL, version 2 or later, used under the GPL as the LGPL allows).
- **The content**, which is not included and which the pictures above show, is copyright © 1992, 1993, 2002 Toys for Bob, Inc. or its respective creators, under [CC BY-NC-SA 2.5](https://creativecommons.org/licenses/by-nc-sa/2.5/).
