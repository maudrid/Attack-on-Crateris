# Attack on Crateris: Co-op Engine Design

By @My Dark Lord, first written on Oct 31, 2026 and kept up to date since.

> This file is the source of truth for the design: the rules, what's built, and what's still open. `docs/differences.md` describes each difference from UQM in detail, and `docs/handoff.md` records where the work stands.

## Overview

**Attack on Crateris** (short name **Crateris**) is a free, GPLv2-or-later engine for drop-in co-op play of up to 4 players, built in Godot with C#. It plays The Ur-Quan Masters content, which players download separately.

- **Rewrite, not fork.** UQM is single-player throughout: one global game state, one current activity, 2-sided battles. Its netplay covers only Super Melee. Crateris's server must run a separate activity per player, so the core is new code.
- **Port freely.** Because Crateris is GPL, it can port UQM's data and logic directly, including ship stats, the star map, planet generators, events and conversation logic.
- **Solo to co-op and back.** A game starts single-player. Friends drop in and out at any time, and the host's save keeps their progress.

## Licensing

The engine is GPL version 2 or later, the same terms as UQM's code; the content stays CC BY-NC-SA 2.5, and the project must stay non-commercial. Matching UQM lets code flow both ways: Crateris can port UQM code, and UQM and its forks can take Crateris fixes. Users may still choose GPLv3, and builds that include libraries needing GPLv3 (such as Apache-2.0 ones) are released under v3. Godot is MIT, which is compatible.

| Part | License or owner | Rule for Crateris |
| --- | --- | --- |
| Crateris engine | GPLv2 or later | Offer source with every binary. Forks are allowed; pull requests are optional. |
| UQM source code | GPLv2 or later | May be read, ported and translated. Keep copyright notices on ported code. |
| UQM content: voiceovers, dialogue, graphics, sounds, music | CC BY-NC-SA 2.5 | Separate download. Credit, non-commercial, share-alike. |
| UQM documentation | CC BY 2.0 | Usable with credit. |
| "Star Control" trademark | Stardock | Never in names or marketing. |
| Star Control I and II universe, characters, story | Paul Reiche III and Fred Ford | Respect the content license; credit them. |
| "The Ur-Quan Masters" name | Licensed by Reiche and Ford to the fan project | Not the engine's name; "compatible with" is fine. |

### What lives where in UQM 0.8.0

Most gameplay data is in the GPL source, not the content package. Checked in the 0.8.0 source on 2026-10-31. Paths are relative to `sc2/` in the official repository (branch `v0.8.0`); see `docs/porting-inventory.md`.

| Data | Location | Notes |
| --- | --- | --- |
| Ship stats (crew, energy, thrust, mass, weapon cost) | `src/uqm/ships/<race>/<race>.c` | One file per ship, as `#define`s |
| Star map (502 hyperspace stars, plus 16 QuasiSpace entries) | `src/uqm/plandata.c` | `starmap_array` table |
| Special planets and systems | `src/uqm/planets/generate/gen*.c` | One generator per special system |
| Minerals, lifeforms, lander | `src/uqm/planets/` | `elemdata.h`, `lander.c` (`CreatureData`) |
| Story events and deadlines | `src/uqm/gameev.c` | Arilou arrival, Kohr-Ah victory and others |
| Fleet strengths and encounters | `src/uqm/grpinfo.c`, `encount.c` | |
| Conversation logic (branches, conditions, effects) | `src/uqm/comm/<race>/*.c` | The lines are content; the tree is code |
| Prices | e.g. `comm/melnorm/melnorm.c` | |
| Ship text, art, sounds, dialogue lines | Content package, by resource id | e.g. `ship.spathi.text`, `comm.spathi.dialogue` |

Reiche and Ford re-released the game as Free Stars: The Ur-Quan Masters in February 2024 and are developing a commercial sequel, Free Stars: Children of Infinity. Any commercial angle would conflict with them and with the content license.

This is not legal advice. No lawyer has been consulted yet (see Open items).

## Co-op design decisions

Every rule below has been decided, and has been built unless its row says otherwise. Some values are placeholders until playtesting sets them (see Open items). They are settings stored in the save (`GameSettings`). The host can change them in the chat with `/set` while the game is played ([chat](how-to-try/chat.md)), and the clock's rate with `--seconds-per-day` too. Three settings can't be changed: the input delay, the most objects in a battle, and the name a new escort starts with.

| Topic | Decision | Implication |
| --- | --- | --- |
| Saving | Host keeps the save | Guests' ships live in the host's save. Only the host saves and loads (since stage 6a). There are UQM's 50 named slots with their summaries, plus an autosave for each game, written every 60 s and on quitting (the autosaves of the newest three games are kept). When the host loads a save in a running game, the connected guests are carried over into the loaded game |
| Drop-in / drop-out | Players join and leave at any time; a game can go solo → co-op → solo | No lobby-only start; joining is a normal in-game event |
| Joining | The first time a player joins a host's game, their new escort starts where the host is and undocks: in the normal flight view, it backs out from under the host's ship and stops just behind it, which takes two seconds. Its player can't steer until it ends, and nothing can touch the escort meanwhile. The host and other players aren't interrupted; those nearby see the escort come out | Needs a basic escort loadout and the undocking (new; UQM has none). If the host isn't flying (battle, talk, orbit, planet, starbase), the escort appears at the host's position in the surrounding hyperspace or solar system. Rejoining players return to where they left |
| Leaving | Ship, crew and cargo wait in the host's save until that player rejoins | Players need a stable identity per host save |
| Disconnect | The player's ship vanishes, and returns when they rejoin | The host's game releases any dialogue lock the player held; a dead player's wreck stays |
| Disconnect mid-battle | Counts as a retreat, with its fuel cost (see Retreat) | Never a loss, as in UQM. Also applies where UQM forbids retreat, because a disconnected ship has to leave |
| Game clock | One shared clock | Story deadlines and fleet movement are shared threats |
| Clock rate | Constant: one fixed rate (seconds per game day, a setting, 45 s for now), whatever the players are doing. Only a story pause or the host's pause stops the clock. The intro of a new game, and a menu opened by a host who's alone (see Menus), hold the game with the host's pause too. Hyperspace encounters don't depend on the game's days: the game rolls for them at a fixed interval of real time (every 5 s, a setting) | Simple and the same for solo and co-op; more players don't make deadlines come sooner. Differs from UQM, whose rate depends on the activity (see `docs/differences.md`) |
| Story conversations and events | Story conversations and time skips pause the game for everyone, and all players see them. The clock's events run on time, and every player is notified of them (next row). The exception is the last event, when the Kohr-Ah have destroyed every race: it shows the Black Ur-Quan's last talk to everyone as a story pause and ends the game. The finale's two talks, the Yehat rebels' cavalry and the Talking Pet's pep talk, are story pauses for everyone too, and take no dialogue lock. Between them comes the host's encounter screen with the Sa-Matra, which is outside any pause: the world keeps running (the endgame plan's question 3, the owner, 2026-11-29) | Replaces the old "crucial events interrupt all" rule. One exception: the Talking Pet's days (5, not UQM's 15) are the hypnotised ship's own journey. Its player sees a black screen with a captain's log while everyone else plays on (the owner, 2026-11-29). `docs/differences.md` rows 2 and 69 |
| Story events with several players | The clock's events run on their day, wherever the players are. An event that UQM holds back while "the player" is in a race's system waits while any player is there. An event that changes a race runs even while a player is talking to that race, and the meeting goes on as it began. Every player is notified of every event that changes a race (the stage 3c plan's questions 1 and 2, the owner, 2026-11-27) | `docs/differences.md` row 88 |
| The endgame | The Talking Pet compels the Sa-Matra's guards only when the host's bomb ship is in the system. Anyone may touch the Sa-Matra, and what they meet there is fixed at the moment of the touch. Before the compulsion, every ship meets the endless fleet. After it, the bomb ship meets the six remnants, and any other ship still meets the endless fleet (so only the host can start the finale). Players join the last battle by flying into its marker, as with any battle, but only the bomb ship goes through the gate. The genocide, and no other event, is held back during the finale, from the destruction of the six remnants to the end of the last battle. A save made in the finale loads into the step it was made in (the cavalry's talk or the last battle's encounter screen). The victory is everyone's: the world stops, and each client plays UQM's ending slides, credits and out-takes on its own clock. Nothing is saved after the victory, and the game ends. At a new game UQM's intro plays on the host's screen while the game waits; on a player's first join it plays on that player's screen alone (the endgame plan's questions 1 to 7, the owner, 2026-11-29) | `docs/differences.md` rows 95 to 100 (and 2, 14, 51, 69, 88); built in the endgame (`docs/plans/endgame.md`) |
| Who replies in story talks | Whoever started the talk; the others watch. If that player leaves, the replies pass to the next player in join order, the host first | Whoever replies may make any choice, and it affects everyone. The host alone answers the finale's talks, and only the host's answer to the Chmmr brings the bomb ship (`docs/differences.md` row 2) |
| Dialogue lock | One player per alien race in conversation at a time | Applies to ordinary conversations. Ships met in space are talked to without it where the talk changes nothing (the Slylandro probes, the Kohr-Ah, the Mycon, the VUX, the Ilwrath, the Ur-Quan), and so is a race that has turned on the players for good. Where it applies, a player whom the race's ships pass through is told who's talking, and again at most once every 10 seconds |
| Pausing | Only the host can pause | The pause freezes the world, every battle and the clock for everyone (`docs/differences.md` row 12) |
| Menus | Each player's menus are their own (since stage 6a): the main menu, Setup, the game menu, its save/load screen and Settings. One player's menu doesn't stop the world. When the host is alone in the game, though, the game waits while their game menu, "Really Quit?" or the host screen is open | A run started without options starts at UQM's title and main menu (`--host`, `--join`, `--load` and the like skip them). Every game ends back at the main menu, each client when its own game ends (a guest's credits or game over play on after the host has gone) |
| Quitting | Anyone can choose "Really Quit?" (the game menu's Quit, or F10). When a guest quits, it counts as a disconnect: their ship waits in the host's save. When the host quits, the game writes the autosave and disconnects everyone | Both go back to the main menu |
| Settings | Each client keeps its own in `user://settings.json`: the window, the flight and battle keys, the name and player id, the port and UPnP, the lobby server, the network used, the sound's options, Super Melee's last setup, and a second player's name and keys for it. It also keeps the player's melee teams, as UQM's `.mle` files in a `teams` folder | In a story game a joining client sends only the name and id, with a public key that is used to prove whose ship it is (the private key stays in `keys/`, beside the settings). In Super Melee a guest also sends their team, and a second player's name. The host's game rules stay in the save |
| Super Melee | A separate kind of hosted game for up to 4 players, joined in the same way as a story game (since stage 6d). Each player takes a side, shares one with others (taking turns ship by ship) or watches. Each side has one ship at a time in UQM's arena, and everyone sees the arena through the same camera. Each side's players edit its team, and the host edits a computer's. The battle starts once everyone on the sides has chosen Battle!. Only the host can pause. When the host or anyone on a side confirms "Really Quit?", the battle ends for everyone; a guest who is watching uses it to leave the melee. When a player leaves, their next teammate takes over the side, or else the computer at Good. When the host leaves, the melee ends | No story and no save. Each player keeps their own teams and last setup. The rules are `docs/plans/stage-6.md`'s 20 to 27; `docs/differences.md` rows 137 to 142 |
| Two at one keyboard | In Super Melee only: when both sides are played at one computer, the second player has the top side, with their own keys (W, S, A, D, V and B by default) | The two count as one of the 4 players, and share one cursor and one Battle! on the setup screen |
| Ships | Host flies the flagship; others captain escorts | Escorts need their own landers, fuel and cargo |
| Escort abilities | Full: land, mine, talk to aliens | Escorts are effectively small flagships |
| Escort size | Three quarters of the flagship's size, both as drawn and for collisions, in battle, hyperspace and star systems; an escort also turns more quickly (2026-12-30) | The smaller ship is the nimbler one |
| Escort upgrades | A smaller module list at the starbase: the flagship's list without the high-efficiency fuel system and the bomb's parts. A setting for each caps crew pods, fuel tanks, thrusters and turning jets below the flagship's number | Flagship keeps its unique upgrades. Built (`docs/plans/escort-upgrades.md`). The caps are placeholders (thrusters 8, turning jets 6, fuel tanks 4, crew pods 2), and the starbase's screen shows them. An escort starts with 20 crew and turns more quickly than the flagship, because it is smaller (the owner, 2026-12-30). A new escort's kit can be sold back, as the flagship's starting modules can. Joining again and again under new player ids and selling the kits therefore makes money without end (about 6,000 resource units per id). This is accepted (the owner, 2026-11-17: how a player plays is up to them) |
| Host's fleet | Stays as in the original: the allied races' ships, which UQM calls escorts. Only the host has a fleet, and builds, crews and scraps its ships at the shipyard | The host flies them as UQM's player does. In a battle the host chooses which ship to send, a fleet ship or the flagship, and chooses the next one when that ship dies or retreats; the flagship is the last choice (stage 4b, decision 1). Guests fly their own ships |
| Key story items | Held by ships (since stage 3c item 5; the owner, 2026-11-27). The portal spawner and the Lunar base belong to everyone once anyone has them. Every other device is on one ship: only that ship's player can use it, only that ship's talks take account of it, and the player can hand it over to another player close by. When a player leaves, their devices stay in a container where their ship was. The Utwig bomb can be set off only aboard the host's ship, which ends the game for everyone. Only the host's flagship becomes the bomb ship (when the host answers the Chmmr) | Plot checks look at the ship of the player answering the talk; the story's records of which items were found, sold or given are shared (`docs/differences.md` rows 10 and 87) |
| Finding each other | Arrows at the screen's edge point to the other players, wrecks and leavers' containers that are off the screen, in hyperspace, QuasiSpace and systems (the owner, 2026-11-27). Since stage 6b the star map and the radar show them too, along with the battle markers. On the star map, Tab chooses one and Enter sets the autopilot to the place where it is at that moment. The arrows stay | New; UQM has one ship (`docs/differences.md` rows 90, 118, 119) |
| Star map | Each player has their own, opened with Starmap in the hyperspace, system and orbit menus and drawn as UQM's (since stage 6b). The world doesn't pause for it: the ship ignores the flight keys, the map follows the ship as it flies, and the map closes when the ship leaves the place where it was opened. During the host's pause or a story pause the map waits. Other players' autopilot lines aren't shown | Each client runs its own map at 60 frames a second, with UQM's `menu.key` keys. It sends the host only what changes the world (`docs/differences.md` rows 114, 116, 118) |
| Autopilot | Each ship has its own, run by the host. The player sets it on the map (choosing another player sets it to the place where they are at that moment), and the host checks it. The ship flies on while the map is open. The autopilot is cleared where UQM clears it, and when the ship is destroyed; it is saved with the ship. A ship in orbit leaves orbit as the map closes, but the host refuses this while its lander is down. A new destination unlocks the heading at once | The map's messages are one reliable stream, held back during a pause; the snapshot carries every ship's autopilot (`docs/differences.md` row 112) |
| Spheres of influence | Each player has their own known spheres, updated when their map opens outside QuasiSpace, as in UQM. Which races are tracked is shared story: a tracking call starts tracking the race in every player's copy, including those of absent players, and a player who joins later gets every tracked race | The host stores each player's spheres in the story state, saves them with the player and sends them only to that player. The client animates their change to the actual spheres (the "walk"), one redraw a frame (`docs/differences.md` row 115) |
| Radar | Each player has their own, in UQM's box, in hyperspace and QuasiSpace while their flight menu is closed. It shows the encounters that the host sends them, and the other players, wrecks, containers and battles as blips in the edge markers' colours | Drawn by each client from its snapshot (`docs/differences.md` row 119) |
| Resource units | Separate wallets, transfers allowed | |
| Cargo trading | Players can trade cargo (minerals and bio data) when both are in the same solar system | Not across hyperspace or between systems. Minerals are limited by the receiver's free storage, less what a lander the receiver has out may still bring up; bio data has no limit, as in UQM |
| Melnorme credits | Separate per player, like resource units. Players can transfer them during conversations too, but not in a battle, from or to a wreck, or while the game is paused (`docs/differences.md` row 19) | Others can top up a player in the middle of a talk with the Melnorme |
| Fuel between players | A player can give fuel from their own tanks to a player close by: within a screen of each other in hyperspace, or in the same system (the owner, 2026-11-22) | New; UQM has one ship. Players can rescue each other (`docs/differences.md` row 79) |
| The Melnorme's rescue | A stranded player with nothing to trade is rescued even while another player trades with the Melnorme: a talk that only offers a rescue takes no lock, and each player has their own copy of the rescue's fields (the owner, 2026-11-22) | Nobody has to wait for another player's trading to end before being rescued (`docs/differences.md` row 80) |
| Splitting rewards | Only battle salvage is split (see Battle salvage). Gifts in talks, such as the starbase's 2,500 resource units, go to whoever answers | The owner's rules (2026-11-12); players can give units to each other |
| Whose ship talks | A talk belongs to the ship of whoever answers it, and uses that ship's names, hold, crew and fuel. If the replies pass to another player, the talk goes on with that player's ship | The group as a whole starts the story; the owner's rule (2026-11-12) |
| Battle salvage | Fungible rewards split equally between the players in the battle when it's won. In UQM salvage is only resource units, paid per enemy ship destroyed | Players whose ship was destroyed, who retreated or who disconnected get none; in UQM too, fleeing earns nothing (`docs/differences.md` row 18) |
| Targeting | Enemy ships, weapons and specials target the nearest opponent | Matches UQM's `TrackShip`, so most ship code ports unchanged |
| Planet landing | Players on the same planet share one landing screen, each with their own lander | Each mineral, bio or energy node can be taken once |
| Chat | Text chat between players, in every activity: T opens the chat line, and everyone in the game sees every message. **Built, in the story game and in Super Melee** (`docs/plans/chat.md`). With chat commands the host can also kick and ban players and change a few of the game's settings (`docs/plans/online-lobby.md`) | New; UQM has none |
| Notices | A player is notified when another player's actions change their game, e.g. when a race's ships hold off because another player is meeting them, and then how that meeting ended (the owner, 2026-11-17) | New; UQM has one player. In place from stage 3b-1 on (`docs/plans/stage-3b.md`, decision 11), with each stage adding its own events |
| Alien ships' standing | When one player meets a race's ships in a system, those ships stand down toward every player. After any player's battle with them there, they turn on everyone (the owner, 2026-11-17) | Shared, not per player; lasts until every player has left the system (stage 3b, decision 8) |
| Battles | A battle shows as a marker at its location in the solar system or in hyperspace, visible to the other players there. A player joins by flying into the marker, the same way an alien ship that reaches you starts an encounter. All players in the battle fight at once | "Nearby" means reaching the marker in flight (within 8 pixels, a setting). Bigger arenas |
| Enemy side | One enemy ship at a time, as in the original | Players gang up on it |
| Enemy scaling | None; groups have it easier | Solo players keep original difficulty |
| Battle camera | Own camera per player, plus an arena minimap | Clients render only near their ship |
| Player death | The player loses their crew, and their ship becomes a wreck at the battle's marker; all of a battle's wrecks are in one place | The wreck stays for revival (`docs/differences.md` row 54) |
| Revival | A rescuer flies to the wreck and transfers crew, keeping at least 1 | The rescuer can give all but 1 crew; no higher minimum |
| Flagship destroyed | Game over for the whole group | The flagship can revive escorts, so the group can't get stuck |
| Retreat | As in UQM 0.8.0: allowed only in encounters and the final battle, after the starbase is available, when not carrying the bomb. The ship warps out keeping its crew and can't rejoin that battle. When a player's last ship leaves, that player loses 5 fuel units, down to no lower than 0 | Each player retreats on their own. Host: fleet ships that retreat are out for that battle; the 5-unit cost applies when the flagship leaves |
| Player count | Up to 4 | Keeps hosting feasible on a home connection |

## Architecture

The host runs an authoritative server that owns all state that matters to others; clients render it and send input. Anything that only one player sees runs on that player's client: the star map, the animated change of the known spheres, the menus, the ending's slides and credits. Players can be in different places at once, so the server runs one activity per player: hyperspace, a solar system, a planet surface, the starbase, a conversation or a battle.

```
Host machine
 ├─ Authoritative server  (world state, player state, one activity per player, combat)
 │    └─ Host save        (keeps away players' ships until they rejoin)
 │
 ├─ same process  ─ Host's own client  (no connection: it reads the world and gives its input directly)
 ├─ input / state ─ Guest client
 ├─ input / state ─ Guest client
 └─ input / state ─ Guest client
                       (every client loads the UQM 0.8.0 content: art, audio, dialogue lines)
```

Guests connect over the internet to the host's game. The host always plays too: there's no dedicated server.

- **World state (server):** story flags, alliances, mined-out planets, the game date, alien fleet positions, the shared devices (the portal spawner, the Lunar base), the leavers' containers and the host's fleet. All other devices are stored in the hold of the ship that has them.
- **Player state (server):** stable player id, location, current activity, ship, modules, crew, fuel, cargo, wallet, alive or wreck, the ship's autopilot, the spheres of influence the player knows (kept in the story state, by player). Saved in the host's save even while the player is away.
- **Client:** rendering, input, audio, the battle camera and minimap, its own menus and settings, its own star map (including the animated spheres) and radar.
- **Planets:** generated deterministically from seeds, so the server sends seeds, not planet data.
- **Combat:** runs on the host's server, with clients sending inputs, since any fight can become multiplayer.
- **Story pause:** moves every player into a shared "watching" state until it ends. The table above lists what causes a story pause (*Story conversations and events*), and each talk's rule is in `src/Crateris.Core/Comm/TalkRules.cs`.

| Choice | Decision |
| --- | --- |
| Engine | Godot 4 with C#: built-in networking (ENet), runs without a window for tests, MIT license |
| Platforms | Windows and Linux |
| Network | Friends over the internet, host at home; tune combat for typical home-internet lag |
| Networking approach | Keep it simple and cheap. Use Godot's built-in multiplayer (`MultiplayerAPI` with ENet and RPCs) the same way in every activity, carrying the project's own compact messages (`src/Crateris.Core/Net/`). The host runs the whole game; clients send input and show the state they receive. The game uses a small fixed input delay instead of client-side prediction, like UQM's Super Melee netplay (2 frames, about 83 ms at 24 fps). The delay is a setting in story games' saves; it is fixed in Super Melee, where the host's own keys act at once. Clients are trusted: no anti-cheat, no lag compensation, no encryption. Players do prove who they are with a key, though, and a game may have a password (`docs/plans/online-lobby.md`). Requests (buy, transfer, pick up) go through the host only to keep one copy of the data. In a frame with no input from a guest, the host repeats that guest's last input for half a second (to cover a lost packet), and after that applies none. The host closes a connection that sends no hello within 10 s (audit finding F10). If a guest's connection dies without closing, the host drops the guest after 5 s with no input, and the player leaves as at a disconnect; a stall of the host's own game doesn't count towards that time (`HostSession.HeldUp`). ENet drops a connection that leaves the other end's packets unacknowledged for 10 s (set on both ends, not ENet's own 5 to 30 s), which frees the slot. A player whose old connection has been silent for a second can rejoin, and the new connection takes over from the old one at once (audit finding F11: `InputBuffer`, `HostSession.TakePeersToDrop`, `Main`'s `GuestTimeoutMs`). A guest watching the intro sends no input, so if their connection dies then, it is dropped only by ENet's 10 s limit |
| Finding a game | By a join code, or from a list of the games that hosts advertise; both come from a lobby server (`server/lobby`, a Cloudflare Worker with a Durable Object). The game uses the public lobby server, hosted by the maintainers, by default, and anyone may host their own (`docs/how-to-try/lobby-server.md`). The lobby server introduces a guest's game to the host's, and the two then connect directly, through most home routers (UDP hole punching). Joining by address needs no lobby server (`docs/plans/online-lobby.md`, `docs/how-to-try/online.md`) |
| Simulation | The host steps the world 24 times a second (UQM's battle frame rate). Flight in systems keeps UQM's 30 frames a second, and a planet's surface UQM's 35; both are simulated within those steps. Ported code is checked against traces recorded from UQM's own C code (`tools/extract/golden_uqm.py`, `tests/golden/`) |
| Code layout | `src/Crateris.Core`: rules and simulation, plain C# with no Godot, tested with `dotnet test`. This includes the session logic in `Session/`: the host's side, the local player's side, scripted input, star entries, since stage 6a the main menu, the join, host and Setup screens and the client's settings, and since stage 6b the player's star map and UQM's menu input. The map's model, the animated spheres and the other players and places on the map are in `Hyperspace/`, Super Melee (since stage 6d) is in `Melee/`, and the choice of which sound plays when is in `Audio/`. `src/Crateris.Presentation`: what UQM draws, computed without Godot (sprite frames and places, colour maps, fonts, planet surfaces and the rotating planet, the lander's screens, the communication screen, the starbase's screens, and since stage 6b the star map with UQM's ovals, the title, message and status boxes and the radar). It is a separate assembly, so the simulation can't depend on it. `game/`: the Godot project, which only connects these to networking, files and keys, and draws what the sessions and the presentation produce. `data/`: extracted UQM data. `tools/`: the extractors and recorders, setup, the test runner, the network test, the screenshots and the builds players download |
| Content | On first run, a screen shows the content notice and a Download button; the engine fetches the official UQM 0.8.0 packages and checks them. See "First-run content download" below |

## First-run content download

The engine ships without UQM content. On first run the player sees one screen with the notice below, the files and a **Download** button.

- **The screen** (the owner's layout, 2026-12-30) starts with the notice's first paragraph. Below it, a section has a row for each file: a tick box, whether the file is needed or optional, its size, what it is, and its state ("Not found locally", "Found locally", or the progress of its download or copy). Under the rows are **Download**, whose size counts the ticked files that weren't found, and **Use files I already have...**. Then come **Play**, which starts the game and is available only once the content is installed or found, and **Quit**. The notice's other two paragraphs, smaller, are at the bottom.
- **The ticks are choices** (the owner, 2026-12-30). An add-on found in the chosen folder is ticked. An add-on that is already in the game's folder is ticked whatever folder is chosen, unless it is turned off in Setup. The player can untick any add-on until they choose **Play** or **Download**. **Play** first copies the ticked files that were found, then starts the game; if a file turns out to be wrong, the screen stays open and shows why. If an add-on in the game's folder isn't ticked, the engine keeps the file but turns off its option on Setup's Sound page (3DO music, speech); it turns on the option of a ticked add-on.
- **What is fetched:** the official UQM 0.8.0 packages from the UQM project's SourceForge downloads (`https://sourceforge.net/projects/sc2/files/UQM/0.8/`): `uqm-0.8.0-content.uqm` (required, 11.5 MB), and optionally `uqm-0.8.0-voice.uqm` (the 3DO voiceovers, 115 MB) and `uqm-0.8.0-3domusic.uqm` (3DO music, 19 MB), with tick boxes. The add-ons' boxes start unticked; the content's is ticked and can't be changed. Since 2026-11-06 (the owner's request, changing content stage decision 2) the player can download the add-ons on the first-run screen or later from the about screen. The engine keeps them unchanged, and the game plays them since stage 6c.
- **Files the player already has:** "Use files I already have" lets the player choose a folder. Play then copies the content and the ticked add-ons from it, unchanged, with the same check (content stage, decision 3; a folder rather than the content's file alone since 2026-12-30, the owner's design). The engine looks in the folder itself and in UQM's own subfolders (`packages`, `addons`), so an installed UQM's `content` folder will do. Each file's row shows whether the file was found, and the screen also shows a message if the content isn't there. Download then covers only the ticked files that weren't found. If an add-on was ticked only because the chosen folder had it, choosing another folder without that file unticks it again. The download stays the main path.
- **Needed to play:** hosting or joining needs the content, because the host detects collisions by the sprites' shapes (content stage, decision 4).
- **Checks:** each file's SHA-256 is pinned in the engine; the engine deletes a file that doesn't match and notifies the player. Files are stored unchanged, so their own copyright notices stay intact.
- **No "I agree":** CC BY-NC-SA 2.5 needs no acceptance, and section 4a forbids adding terms that restrict it. The button says Download, not Accept.
- **Where else the notice appears:** the about screen (F1), so it stays available after the first run. The README has its credits, copyright line and license link too.

This is the notice, which the game shows word for word (a test compares them). A lawyer hasn't checked it yet (see Open items). On the first-run screen the files' rows stand between the notice's first paragraph and the others, and their sizes come from the packages:

> **Game content from The Ur-Quan Masters**
>
> To play, Attack on Crateris needs the game content of The Ur-Quan Masters 0.8.0. The voiceovers and music from the 3DO version are optional. All of it comes from the official Ur-Quan Masters project.
>
> The content is copyright © 1992, 1993, 2002 Toys for Bob, Inc. or its respective creators. The game was created by Paul Reiche III and Fred Ford. It is licensed under the Creative Commons Attribution-NonCommercial-ShareAlike 2.5 license (https://creativecommons.org/licenses/by-nc-sa/2.5/). You may not use it commercially.
>
> Attack on Crateris is a separate, free program under the GNU GPL (version 2 or later). It is not made or endorsed by Toys for Bob, Paul Reiche III, Fred Ford or The Ur-Quan Masters project.
>
> [x] Game content (needed, 11.5 MB)  [ ] 3DO voiceovers (optional, 115.2 MB)  [ ] 3DO music (optional, 19.0 MB)
>
> **Download (11.5 MB)**

The license requires keeping the copyright notices, crediting the authors and the title, linking the license, and non-commercial use (CC BY-NC-SA 2.5, sections 4a, 4c and 4d, as included in UQM's `COPYING`). UQM's own permission to copy the content "as part of a distribution of The Ur-Quan Masters" doesn't cover Crateris, which is a different program, so Crateris relies on the CC license.

## Fidelity and bugs

Crateris matches vanilla UQM 0.8.0 in solo play, except where the co-op rules above change things.

- Keep gameplay quirks that players rely on.
- Fix crashes and clear bugs.
- Log every deliberate difference from 0.8.0 in `docs/differences.md`: what UQM does, what Crateris does, and why.
- When behaviour is unclear, the UQM source is the reference, checked by playing 0.8.0.

## Distribution and donations

The engine is free, with optional donations for development. Creative Commons Denmark's guidance treats voluntary donations as non-commercial and required payment as commercial. That is a regional interpretation, not an official ruling.

- Never gate anything behind donations: no donor-only features, early access or faster downloads.
- Ask for support of the engine work, not the content.
- Keep the content download separate: the engine fetches it from the official UQM project on first run, after the player clicks Download.
- Use a separate donation platform (Ko-fi, GitHub Sponsors or Open Collective), linked rather than in the download flow.
- Credit Reiche, Ford and the UQM project on the download page and in the game.
- The engine's name is **Attack on Crateris**, after the constellation where the game's final battle takes place (a real astronomical name, not a UQM term). Use the short name **Crateris** for code, folders and the executable. Describe it as compatible with The Ur-Quan Masters content.
- Publish the source under GPLv2 or later. Contributions are optional; say so in the README.
- Be open about AI-written code from the start.
- Talk to the UQM community. Still to do: by the owner's decision, the first alpha went out on 2026-12-30 without waiting for this (see Open items).

## How it's built

### Build order

The work began with an inventory of UQM's systems (`docs/porting-inventory.md`). All six stages that followed are built. Stages 3 and 4 were interleaved: 3a, 4a, 4b, 3b, 3c.

| Stage | What it brought | Plan | Try it |
| --- | --- | --- | --- |
| 1 | Flying hyperspace together, joining and leaving at will | | `stage-1.md` |
| 2 | Solar systems and planets from seeds | `stage-2.md` | `stage-2.md` |
| Content | The first-run download, and reading UQM's content | `content-stage.md` | `content-stage.md` |
| 2b | Landing and mining: the lander, creatures, hazards, cargo, the shared landing screen | `stage-2b.md` | `stage-2b.md` |
| 3a | Talking, story pauses, the opening at Earth, the starbase, wallets and trading | `stage-3.md` | `stage-3a.md` |
| 3b-1 | Alien ships in space, the clock's events, the first five races | `stage-3b.md` | `stage-3b-1.md` |
| 3b-2 | Every other race, alliances, the Melnorme's trading and rescue, fuel between players | `stage-3b-2.md` | `stage-3b-2.md` |
| 3c | The event calendar, every device, QuasiSpace, the story's worlds, the bomb ship | `stage-3c.md` | `stage-3c.md` |
| 4a | Battles together: joining, cameras and minimap, retreat, wrecks and revival, salvage | `stage-4.md` | `stage-4a.md` |
| 4b | Every race's ship and its AI, and the host's fleet | `stage-4b.md` | `stage-4b.md` |
| Escorts | The escorts' upgrades | `escort-upgrades.md` | `escort-upgrades.md` |
| 5 | The endgame: the Sa-Matra, the last battle, the ending, UQM's intro | `endgame.md` | `endgame.md` |
| 6a | The menus: title, main menu, saves, joining, Setup | `stage-6.md` | `menus.md` |
| 6b | The star map, the autopilot and the hyperspace radar | `stage-6.md` | `star-map.md` |
| 6c | Music, sound effects and speech | `stage-6.md` | `audio.md` |
| 6d | Super Melee | `stage-6.md` | `super-melee.md` |

The plans are in `docs/plans/`, the guides in `docs/how-to-try/`. One part of the plans remains, a pass on the game's look (visual fidelity); the owner decides when to do it.

### Working rules

- The code is AI-written; the project owner playtests and reviews rather than writing code.
- Every change comes with automated tests that run headless (`dotnet test`, or Godot with `--headless`).
- Every change comes with a short "how to try it" note: what to run, what to do in game, what should happen.
- Every piece of work is reviewed, and its fixes too, before it's reported complete: `CLAUDE.md` has the rule, and lists which tests to run when.
- Port UQM data into readable data files (JSON in `data/`), keeping GPL notices.
- Make every number that is still to be decided a setting.
- Keep `docs/handoff.md`, `docs/design.md`, `docs/porting-inventory.md`, `docs/differences.md` and `docs/uqm-data.md` current.
- UQM data comes into `data/` only through `tools/extract/extract_uqm.py`, never by hand, so it can be regenerated and checked against the source.

### Development setup

| Where | Setup | Used for |
| --- | --- | --- |
| Code session (on the owner's machine or in the cloud) | .NET 8 SDK, Godot 4.7.2 .NET (`tools/setup-toolchain.sh`); `docs/handoff.md` lists the rest: UQM's source and content, and Godot's export templates | Writing code, building, tests, pictures, the builds players download |
| Owner's Linux machine | .NET 8 SDK, Godot 4.7.2 .NET editor, Git (`sudo tools/setup-toolchain.sh` installs the first two) | Pulling changes, playing builds, checking scenes and errors |
| Owner's code editor | VSCodium with godot-tools and the free C# extension (muhammad-sammy, Open VSX) | Reading code and diffs, small fixes |

Bugs found in play are reported to the code session with the error text, a screenshot and the expected behaviour.

## Open items

To do:

- [ ] **Contact the UQM community.** Meant to come before going public; the first alpha went out without it, and the list of open games won't wait for it either (the owner's decisions, 2026-12-30)
- [ ] **Consult a lawyer**, on the content notice, and on the license of the builds: Godot includes parts under Apache-2.0, which goes with GPLv3 but not GPLv2, while the zips' README says "version 2 or later" (see Licensing). Also meant to come before a public release; the list of open games won't wait for it (the owner's decision, 2026-12-30)
- [ ] **The name:** search the USPTO and EUIPO trademark registers for Attack on Crateris, and register a domain. The name itself was checked for collisions on 2026-10-31

To set by playtesting (each is a placeholder now, and the host can change it in the game with `/set`):

- [ ] The clock's rate: 45 s per game day (the owner, 2026-11-29: 5 s, UQM's hyperspace rate, gave too little play before the deadlines, as this clock also runs where UQM's stops)
- [ ] How often hyperspace encounters roll (every 5 s), and how long the Talking Pet's journey takes (5 days, not UQM's 15)
- [ ] The escorts' starting kit, and their caps (`GameSettings.EscortCaps`: thrusters 8, turning jets 6, fuel tanks 4, crew pods 2)

## Backlog

Ideas the owner wants kept but not built now. Each would need a plan decision before it's taken up.

- **Guests' ships with an alien hull (2026-11-13).** A guest's ship gets a hull: an allied race's ship, or the flagship-style one it has now. Outside battle the ship flies, lands, mines and talks as now, but is drawn with the race's look (marked so that players don't take it for a hostile alien). In battle it is that race's ship, with UQM's code for it (stage 4b ports every race's ship for players), and the guest doesn't pick a ship when a battle starts. Rules suggested when the idea was raised: the guest buys the hull at the shipyard with their own units, from the allied races only, at UQM's ship cost; the hull can be changed only at the starbase, where the old one is sold back as a scrapped fleet ship is; the crew limit is the race's maximum, and the same crew mans the lander; the escort's combat modules work only with the flagship-style hull, while fuel tanks, storage bays and landers still work; a ship that dies becomes a wreck and is revived with its hull. The idea costs about one plan item (the hull in the save and in the network messages, the shipyard's choice, the look in systems and hyperspace) on top of stage 4b. It makes battles easier, as several players would fly strong race ships at one enemy.

## Sources

- [UQM 0.8.0 source mirror (MacSourcePorts/uqm)](https://github.com/MacSourcePorts/uqm): `COPYING` for the license split, `src/uqm/` for data locations
- [OpenRA discussion on GPL engine vs mod data](https://github.com/OpenRA/OpenRAModSDK/pull/82)
- [Godot docs: C# basics](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html)
- [Godot docs: Compiling with .NET](https://docs.godotengine.org/en/stable/engine_details/development/compiling/compiling_with_dotnet.html)
- [free-vscode-csharp (C# extension for VSCodium)](https://github.com/muhammadsammy/free-vscode-csharp)
- From the original notes: Stardock Systems, Inc. v. Reiche (Wikipedia); Free Stars: Children of Infinity (Wikipedia); The Ur-Quan Masters (Wikipedia); Tetris Holding v. Xio Interactive (Game Developer); Creative Commons Denmark guidance on non-commercial use
