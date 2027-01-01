# How to try it: chat

Players in a story game or a Super Melee can write to each other, whatever each is doing (`docs/plans/chat.md`).

**The giving screen has moved:** T opens the chat now, and **G** gives. If you had bound G to a flight or battle control, that key is left out (the log says so): bind another in Setup.

## Try it

Two windows on one computer:

```
dotnet build game/Crateris.Game.csproj
godot --path game -- --host --no-upnp --no-lobby --name Host --id host --start-at 1752:1450 --save /tmp/chat/save.json
godot --path game -- --join 127.0.0.1 --name Guest --id guest-1
```

Use the Godot 4 .NET (mono) build, and give a testing host a `--save` file of its own, as above.

1. **Write.** Press T: "Say:" with a cursor, just above the messages at the window's foot. Type, and press Enter. Both windows show it after your name for 10 seconds. Esc closes the line and sends nothing.
2. **Fly on.** Hold thrust, press T: the ship coasts while you type, and the world goes on. Keys still held as the line closes do nothing until you let go of them.
3. **Read back.** Press T again after the messages have gone: the last 10 are there while the line is open.
4. **Anywhere.** Try T over the flight menu, on the star map, in orbit, on a planet, in a battle, in a talk (the messages are at the foot of the alien's picture there) and under the host's pause (P). While a name or the map's search is typed, T is a letter.
5. **Limits.** A line takes 200 characters. Send more than five quickly: the sixth says to wait a second and keeps your text.
6. **Alone.** As the host with no guest, T opens the line for the commands below; Enter on a message says there's no one to write to.

## Commands: kick and ban

A line that starts with `/` is a command, never a message (`docs/plans/online-lobby.md`, "Kick and ban"). In a story game:

| Command | What it does |
| --- | --- |
| `/kick NAME` | Puts a player out. They may join again at once |
| `/ban NAME`, `/ban NAME 2h` | Keeps a player out of every game you host, for good or for a time (`30m`, `2h`, `7d`) |
| `/bans` | Lists who's banned |
| `/unban NAME` | Lets them back in |
| `/allow NAME SIGN` | Gives a player who joins from another computer than before their ship: the chat says when one asks. The sign is the one the player's own screen shows (`K7M2-QXBD-9FGH`; Tab completes it), as a stranger could be asking for the ship too |
| `/set SETTING VALUE` | Changes a setting of your game while it's played: `advertise on` or `off`, `password WORD` or `none`, `players 3` (1 to 4, you among them; no one is put out), and in a story game `day 60` (the seconds a day in the game takes, 5 to 3600) and the rules below. `/set` alone lists the settings with their values, and `/set day` says what one is |
| `/help`, `/help ban` | Lists the commands, or says how one is written. The only one guests have |

The rules of a story game that `/set` changes. The save keeps them, and a game saved before they could be changed has the starting values:

| Setting | What it changes | Values | At the start |
| --- | --- | --- | --- |
| `encounters` | The seconds between two rolls for alien ships in hyperspace; fewer seconds bring more ships | 1 to 600 | 5 |
| `groups` | The most groups of alien ships in hyperspace at once. When you lower it, the groups already there stay | 1 to 64 | 16 |
| `journey` | The days a ship hypnotised by the Talking Pet is gone, including a ship already on its way. The captain's log is spread over them, and entries already shown stay | 1 to 15 | 5 |
| `portal` | The seconds a portal stays open for the others to follow. One that is already closing keeps its time | 1 to 600 | 5 |
| `arena` | The size of a battle's space each way, as a multiple of UQM's, from the next battle on | 1 to 3, such as `1.5` | 1.5 |
| `reach` | How close a ship must fly to a battle's marker to join the battle, to a wreck to revive it, or to the container a player who left has left behind, in pixels. A ship that a longer reach takes in must fly out and come back | 1 to 64 | 8 |
| `kit PART` | What the escort of a player who is new to the game starts with. Escorts already in the game don't change | `thrusters` 1 to 10, `jets` 1 to 7, `tanks` and `bays` 0 to 15, `guns` 0 to 4, `landers` 0 to 10, `crew` 1 to 50, `fuel` 1 to 760. Tanks, bays and guns share 16 slots, and the tanks must hold the fuel | 2, 2, 1, 1, 1, 1, 20, 10 |
| `caps PART` | The most of each module an escort may buy. An escort that has more keeps them | `thrusters` 0 to 10, `jets` 0 to 7, `tanks` and `pods` 0 to 15 | 8, 6, 4, 2 |

For example: `/set kit crew 30`, `/set caps pods 3`.

With two guests in (`--name Bob --id guest-2` for the second):

1. **Complete one.** In the host's window press T, then `/`: the commands show over the line. Type `b`, press Tab, a space: the players show. Tab puts one in, Tab again the next, Shift+Tab goes back; Up and Down move the light. What can't be right is red.
2. **Kick** the first guest: they're back at the main menu, told so, and the other reads that they were removed. They can join again, their ship where it was.
3. **Ban** one for `1m`: joining again is refused, saying until when; after a minute it isn't. One who has just left can be banned too.
4. **By address.** From another network the player's internet address is kept out as well, for 7 days at most, so a new id alone doesn't get them in. An address on your own network never is.
5. **As a guest**, `/kick` says only the host can.
6. **Set something:** `/set `, and the settings show, each with what it is now; Tab, a space, and its values. `/set day 10` makes the days fly by; a save made then keeps it, as it keeps the number of players and the rules above. `/set kit `, with a space, shows the parts of a new escort's kit; Tab, another space, and the number.

The bans are in `bans.json`, beside the settings (`--settings FILE`: in that file's folder), and hold in Super Melee too, where the host has the same commands but `/allow` (no one's ships are kept there).

## In Super Melee

```
godot --path game -- --melee --no-upnp --no-lobby --name Hal
godot --path game -- --join 127.0.0.1 --name Ann --id ann --settings /tmp/ann.json
```

1. **On the setup screen.** Press T and write: the messages are just above the line at the foot, or above the green one ("Waiting for Hal to confirm.") while that's up. Hold the Enter that sends: it doesn't press Battle!.
2. **In a pick and a battle.** The cursor stays and the ship coasts while you type. With two at one keyboard that goes for both ships, and either writes, under the first one's name.
3. **At the game over.** Write "gg": what you type doesn't end it; Enter or Esc with the line closed does, 10 seconds after another player's, or after 4 seconds with a computer on both sides. A line still open then stays open on the setup screen.
4. **Watching.** A friend on no side writes and reads too.
5. **A team's name.** T is a letter there. Alone in the melee, T opens the line for the host's commands, and Enter on a message says there's no one to write to.

## What to judge

- Whether 10 seconds is long enough, and whether you miss messages with no sound as they come.
- Whether the messages are in the way in a battle or a talk.

## The tests

`python3 tools/run_tests.py world drawing` has `ChatTests`, `CommandTests` and `ChatLayoutTests`; `MeleeGuestTests` (topic `melee`) has Super Melee's. `python3 tools/test_network.py --only chat,melee-chat` plays a host and two guests writing to each other in each, one through a connection that loses a fifth of its packets; `--only kick` has a host kick one guest and ban another.
