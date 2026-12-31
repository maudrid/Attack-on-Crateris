# Text chat between players

**Status:** all three items are built: the story game's (items 1 and 2), and Super Melee's (item 3, the owner's go-ahead of 2026-12-30). See "Progress".

## Goal

Players in a game can write to each other, whatever each of them is doing (`docs/design.md`, "Chat"; `docs/differences.md` row 21). UQM has nothing like it, so nothing here is ported.

## Decided by the owner (2026-12-30)

1. **T opens the chat line.** The giving screen, which had T, moves to **G**.
2. **The story game first.** Super Melee gets chat after the owner has tried it there.

## The readings

Mine, each the simplest that fits "in every activity"; the owner may change any.

1. **Everyone reads everything.** No private messages. The host relays: a guest sends its text alone, the host puts the sender's name to it (so no one can write as another) and sends it to every player in the game, the sender too, so all see the same messages in the same order. A player watching the intro before their first join isn't in the game yet, and gets none.
2. **Typing doesn't stop the world.** While the line is open it takes every key but F3 and F11; the ship gets none and coasts (in a battle too), and a lander stops. Enter sends and closes it, Esc closes it. A key held as it closes is the game's again once it's come up, as when the giving screen closes.
3. **Where it opens:** everywhere in a game, in a talk, a battle, a pause and on the star map too, but not where a key is already typed or awaited: a name or the map's search being typed, the save screen, "Really Quit?", the lander's report and the minerals' count-down, the intro, the game over and the ending. With no one else in the game it says so and doesn't open.
4. **Reading:** a message shows for 10 seconds, at most the newest 5 at once, above the message strip at the window's foot; the communication screen has its replies there, so there they show at the foot of the alien's picture. With the line open the last 10 show, however old. 100 are kept, by each player's own game; none are saved, and a player who joins doesn't get the earlier ones. They stay when the host loads a saved game, and so does a line being typed; what's written in the moment between the load and a guest's rejoining it (about a round trip) doesn't reach that guest, nor does theirs already on its way reach anyone.
5. **What a message may be:** 200 characters, on one line. Line breaks and other control characters become spaces; invisible format characters (which could turn a line round) are dropped, but for the two joiners some scripts and emoji need. The host cleans what it's sent whatever the sender's game did; an empty one goes nowhere. The writer's name is cleaned the same way.
6. **Not too fast:** a player's own game lets 5 go at once and one a second after that, the text kept in the line meanwhile. The host lets a guest send twice that and drops the rest, so a changed client can't flood the others.
7. **No sound** as a message comes. (The owner tried the story game's chat on 2026-12-30: "it seemed fine".)
8. **In Super Melee** the same, but for these. T opens the line anywhere in it, the game over too, where what's typed is no key of its own (it goes on at Enter or Esc, 10 seconds after another player's, or after 4 seconds with a computer on both sides, the line staying open); not where a team's name is typed or under "Really Quit?". While it's open no ship at that keyboard has keys, a second player's neither, and the pick's cursor stays. The messages show over the line at the picture's foot, or over the setup screen's green message while that's up; the line at the foot says the keys (Enter, Esc) meanwhile. A guest who watches reads and writes as the others do. A script's `chat:TEXT` step (`--melee-script`) writes too.

**On top of it since (protocol 66):** the host's commands, lines that start with `/` (`/kick`, `/ban`, `/bans`, `/unban`, `/allow`, `/set`, `/help`), completed as they're typed, in the story game and in Super Melee: `docs/plans/online-lobby.md`, "Kick and ban". They change readings 1 to 4 and 6: such a line isn't sent to anyone; `/bans`, `/help` and an `/allow` without a sign leave the line open; it opens for a host who's alone; the answers are lines with no writer, and a command's choices show above the line; commands aren't held to the messages' rate.

## Work

1. **The core and the network (S).** `Session/ChatMessage.cs` (a message, its cleaning, the rate), `Session/PlayerChat.cs` (a player's side: the line, the messages kept and shown, those to send), `HostSession` taking and relaying them, two calls on the wire (SendChat to the host, ShowChat from it; both reliable), protocol 64. A script's `chat:TEXT` step sends one. Tests; the network test's scenario `chat`.
2. **Typing and reading in the story game (S).** T and the line's keys; `ChatView`, its lines laid out by `Presentation/ChatLayout.cs`; giving on G everywhere T was named (the keys no control may have, F1's list, the debug text, the documents). `docs/how-to-try/chat.md`.
3. **Super Melee (S).** The same `PlayerChat` in a melee's session, on the setup screen, the picks, the battle and the game over; the melee's own line at the picture's foot and its key handling are its own. The host's side (`HostChat`) shared with the story game's. Protocol 65. With two at one keyboard, either types, under the first one's name.

## Progress

| Item | State | Where |
| --- | --- | --- |
| 1. The core and the network | Built | `src/Crateris.Core/Session/ChatMessage.cs` (`ChatMessage.Clean`, `ChatRate`), `PlayerChat.cs`, `PlayerSession.Chat.cs` (kept by `ForLoadedGame`), `HostSession.cs` (`GuestChat`, `OwnChat`, `TakeChat`; the relay itself in `HostChat.cs` since item 3), `InputScript.cs` (`chat:TEXT`), `Net/Protocol.cs` (64), `game/scripts/Main.cs` (`SendChat`, `ShowChat`). Tests: `ChatTests`; the network test's `chat` |
| 2. Typing and reading in the story game | Built | `PlayerSession.Chat.cs` (`OpenChat`, `ChatHasKey`, `PressChat`), `src/Crateris.Presentation/ChatLayout.cs`, `game/scripts/ChatView.cs`, `Main.cs` (T, the line's keys, G), `ClientSettings.cs` (`Reserved`). Tests: `ChatTests`, `ChatLayoutTests`. Driven with real key presses in windows, as a guest: in hyperspace, over the menu and the star map, in a talk and in a battle. `docs/how-to-try/chat.md` |
| 3. Super Melee | Built | `src/Crateris.Core/Session/HostChat.cs`, `IHosted` (`GuestPeers`, `GuestChat`, `OwnChat`, `TakeChat`), `src/Crateris.Core/Melee/MeleeSession.Chat.cs`, `MeleeHost.Guests.cs`, `MeleeScript.cs` (`chat:TEXT`), `Net/Protocol.cs` (65), `game/scripts/Main.cs` (`SendChats`, the line's keys), `MainMelee.cs` (T), `MeleeView.cs` (`ChatFoot`). Tests: `MeleeGuestTests.Chat.cs`; the network test's `melee-chat`. Driven with real key presses in a guest's window: on the setup screen, waiting for the host, in a pick, a battle and at the game over |
