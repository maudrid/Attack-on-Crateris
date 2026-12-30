# How to try it: chat

Players in a story game can write to each other, whatever each is doing. Super Melee doesn't have it yet (`docs/plans/chat.md`, item 3).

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

## What to judge

- Whether 10 seconds is long enough, and whether you miss messages with no sound as they come.
- Whether the messages are in the way in a battle or a talk.

## The tests

`python3 tools/run_tests.py world drawing` has `ChatTests` and `ChatLayoutTests`; `python3 tools/test_network.py --only chat` plays a host and two guests writing to each other, one through a connection that loses a fifth of its packets.
