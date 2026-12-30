# How to try it: chat

Players in a story game or a Super Melee can write to each other, whatever each is doing (`docs/plans/chat.md`).

**The giving screen has moved:** T opens the chat now, and **G** gives. If you had bound G to a flight or battle control, that key is left out (the log says so): bind another in Setup.

## Try it

Two windows on one computer:

```
dotnet build game/Crateris.Game.csproj
godot --path game -- --host --no-upnp --name Host --id host --start-at 1752:1450 --save /tmp/chat/save.json
godot --path game -- --join 127.0.0.1 --name Guest --id guest-1
```

Use the Godot 4 .NET (mono) build, and give a testing host a `--save` file of its own, as above.

1. **Write.** Press T: "Say:" with a cursor, just above the messages at the window's foot. Type, and press Enter. Both windows show it after your name for 10 seconds. Esc closes the line and sends nothing.
2. **Fly on.** Hold thrust, press T: the ship coasts while you type, and the world goes on. Keys still held as the line closes do nothing until you let go of them.
3. **Read back.** Press T again after the messages have gone: the last 10 are there while the line is open.
4. **Anywhere.** Try T over the flight menu, on the star map, in orbit, on a planet, in a battle, in a talk (the messages are at the foot of the alien's picture there) and under the host's pause (P). While a name or the map's search is typed, T is a letter.
5. **Limits.** A line takes 200 characters. Send more than five quickly: the sixth says to wait a second and keeps your text.
6. **Alone.** As the host with no guest, T says there's no one to write to.

## In Super Melee

```
godot --path game -- --melee --no-upnp --name Hal
godot --path game -- --join 127.0.0.1 --name Ann --id ann --settings /tmp/ann.json
```

1. **On the setup screen.** Press T and write: the messages are just above the line at the foot, or above the green one ("Waiting for Hal to confirm.") while that's up. Hold the Enter that sends: it doesn't press Battle!.
2. **In a pick and a battle.** The cursor stays and the ship coasts while you type. With two at one keyboard that goes for both ships, and either writes, under the first one's name.
3. **At the game over.** Write "gg": what you type doesn't end it; Enter or Esc with the line closed does, 10 seconds after another player's, or after 4 seconds with a computer on both sides. A line still open then stays open on the setup screen.
4. **Watching.** A friend on no side writes and reads too.
5. **A team's name.** T is a letter there. Alone in the melee, T says there's no one to write to.

## What to judge

- Whether 10 seconds is long enough, and whether you miss messages with no sound as they come.
- Whether the messages are in the way in a battle or a talk.

## The tests

`python3 tools/run_tests.py world drawing` has `ChatTests` and `ChatLayoutTests`; `MeleeGuestTests` (topic `melee`) has Super Melee's. `python3 tools/test_network.py --only chat,melee-chat` plays a host and two guests writing to each other in each, one through a connection that loses a fifth of its packets.
