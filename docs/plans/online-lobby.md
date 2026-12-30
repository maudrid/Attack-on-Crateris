# Online lobby: join codes, then a list of open games

**Status:** a plan, waiting for the owner's answers (see "Questions for the owner"). Nothing is built. The owner chose on 2026-12-30: codes through a Cloudflare Durable Object, the game staying on ENet; and asked for a list of open games from the same service, with two choices for the host: advertise the game or not, protect it with a password or not; and for the host to kick or ban a player, with `/kick` and `/ban` in the chat, a ban for good or for a time. They have a Cloudflare account for it.

## Goal

- **Codes.** The host gets a short code; a friend types it on the join screen and is connected, with no address to look up and, on most home routers, no port to forward.
- **Open games.** A host may advertise their game in a list that anyone with the game can see and join from.
- **A password.** A host may set one, advertised or not; whoever joins must then type it.

Joining by address stays, and needs no service.

## The host's two choices

Made on the host screen ("The screens"), which shows whenever a game is hosted from the main menu: New Game's Host, a save picked on Load Game, and Super Melee (only the password there, until it has chat to kick and ban with: see "Kick and ban").

| | No password | Password |
| --- | --- | --- |
| **Not advertised** (as it starts) | Friends with the code or the address get in. As today | The same, and they type the password |
| **Advertised** | Anyone gets in, without the host being asked | Anyone sees it, with a mark that it has a password; those who know it get in |

- **The password is for every way in**: the list, the code and the address. It's asked for again at each join, but not when the host loads a save with players connected.
- **The host can change both during a game**: on the same screen, opened again. A new password holds for those who join from then on; it puts no one out.
- **Neither is remembered**: each hosting starts not advertised and without a password, so no game is opened to strangers by an old choice.
- **The password is checked by the host's game**, and is never sent, to the host or to the service. Each join starts with its token from the service; the host's game sends a random number, and the guest's answers with a slow hash (PBKDF2) of the password, that number and the token. From the list or by code this goes through the service before any address is given out. The host takes only tokens given out for its own game, so an answer drawn out by a lookalike game is no use at the real one; by address, where there's no token, a dishonest host could still pass one on live.
- **A short password can be guessed** by whoever runs the service or a lookalike game a player answers: they have the number and the answer, and can try words at leisure. The slow hash makes that costly, not impossible, so the game asks for at least 8 characters and says not to use a password from elsewhere.
- **Wrong tries:** the service limits them by the guest's address, the host's game by address for those who connect to it. Many wrong tries in all only slow the answers down, so a stranger can't lock friends out.

## The screens

All in the look of the join screen (UQM's grey dialog box and fonts), and worked with the keys as every menu here: Up and Down a line, Left and Right a choice, Enter, Esc. The pictures are sketches.

### Hosting: the host screen

It's today's host screen with lines to choose on, so hosting takes no more key presses than now: it opens with the light on Play.

```
+----------------------------------------------+
|              HOSTING YOUR GAME               |
|                                              |
|   Code              K7M 2QX                  |
|   On your network   192.168.1.20:24642       |
|   On the internet   203.0.113.9:24642        |
|                                              |
|   Advertise         No  [Yes]                |
|   Password          ********                 |
|                                              |
|                    PLAY                      |
|                                              |
|   Anyone can see your game. Only those who   |
|   know the password can join.                |
+----------------------------------------------+
```

- **The last lines say what the two choices come to**, as they're changed: "Only friends with the code or your address can join."; "Anyone can see and join your game, and those who do can learn your internet address."; and so on for the four.
- **The choices take effect with Play** (or "Back to the game"), both at once, so a game is never in the list before its password holds. During a game Esc leaves them as they were.
- **No one joins before the first Play.** The game listens under the screen, as today, so a friend may already have the code; until Play they're told "Waiting for the host to start...", and their game tries again by itself till the host has, or they press Esc. So no one slips in while a password is being typed. Esc on this first showing only moves the light to Play (today it starts the game), so nothing chosen is lost.
- **On the internet** is the address the router said, once it opened the port; else the line says what the router answered, as today's screen does.
- **The port couldn't be opened:** as today, that friends can't join and the game is played alone; no code, Advertise or Password then.
- **Password:** Enter types in it, an empty one is none. While it's typed the last lines say "At least 8 characters. Don't use one you use elsewhere."; a shorter one is refused, the line still open. It's shown in full while its line is lit, so the host can read it out, and as stars otherwise.
- **Turning Advertise on for the first time** asks for the name others will see, if the player never chose one.
- **No service** (offline, the allowance used up, or turned off in Setup): Code says why, and Advertise can't be turned on.
- **During a story game** it opens from the game menu's Settings, as "Hosting" (a guest's Settings hasn't it), Play then saying "Back to the game". The world goes on under it but for a host who's alone, as under the game menu. **In Super Melee** a "Hosting" button on the host's setup screen, over Quit; its Advertise line comes once Super Melee has chat.

### Joining: Join a game

New Game, then Join, opens this first. It has both ways in: a code or address at the top, where the light starts, and the open games under it.

```
+----------------------------------------------------+
|                    JOIN A GAME                     |
|   Enter a code or an address                       |
|   Your name     Gus                                |
|                                                    |
|   Host         Game          Players  From         |
|   Hayes        Story, 2155   1 of 4   N. America   |
|   Zelnick      Story, 2156   2 of 4   Europe     * |
|   Burton       Story, 2158   1 of 4   Asia         |
|   Talana       Story, 2155   4 of 4   Europe       |
|   * needs a password                               |
|               REFRESH      CANCEL                  |
+----------------------------------------------------+
```

Burton's (another version) and Talana's (full) are dimmed.

- **Enter a code or an address** opens today's join screen, its Host line called "Code or address"; Port is only for an address.
- **Room:** the join screen's lines, 16 pixels apart, would be too tall for UQM's 240, so the list's are 10 apart, in a wider box; a long name is cut to its column, and shown whole in the last line while it's lit.
- **The list** has six games to a page, moving on with the light. Those that can be joined come first, by the host's name; full ones and those of another version come after, dimmed, and Enter on one says why it can't be joined. From is the host's continent (question 7). A story game shows its year in the game, so one can see how far it is.
- **It's fetched as the screen opens and every 15 seconds while it's up**, or at once with Refresh; after 2 minutes without a key it stops until the next one, so a screen left open doesn't use up the service's requests for the day; the light stays on its game.
- **Empty:** "No open games right now." **Not reached:** "Couldn't get the list. A code or an address may still work."
- **Enter on a game** joins it: the password's box if it has one, then "Joining Zelnick's game..." with Esc giving it up, then the game, as a join by address shows it.

```
+--------------------------------------+
|   Zelnick's game has a password.     |
|   Password     swordfi|              |
|          JOIN        CANCEL          |
+--------------------------------------+
```

- **What can go wrong** is said in a box, and then it's back to the list: "Wrong password." (back in its box, the text kept); "The game is full."; "You're banned from this host's games until 3 January, 18:00."; "Couldn't connect: your router or the host's won't allow it. Try with another of you hosting, or over Tailscale or ZeroTier."; "The game has closed."
- **The same boxes** serve a join by code or address.

## Kick and ban

Typed by the host in the chat line (T; `docs/plans/chat.md`):

| Command | What it does |
| --- | --- |
| `/kick NAME` | Puts the player out of the game. They may join again at once |
| `/ban NAME` | Puts them out and keeps them out for good |
| `/ban NAME 2h` | The same for a time: minutes, hours or days (`30m`, `2h`, `7d`), by the clock on the wall, whether or not the game runs |
| `/bans` | Lists who's banned, and until when |
| `/unban NAME` | Lets them back in |
| `/help` | Lists the commands, each with what it does; `/help ban` says how one is written, with an example. For guests too, listing those they may use |

- **Only the host's work,** but for `/help`. A line that starts with `/` is a command and never a message, so a mistyped one isn't read by all. The chat as built sends such a line to everyone, so the player's own game has to take it out before it's sent (in `PlayerChat.Say`, which a script's `chat:TEXT` uses too, and once the text is cleaned, as spaces before the `/` go then), and the host's game passes none on from a guest. A guest who tries another is told it's the host's.
- **The answer** ("No player called...", "Banned until...") shows among the messages, to whoever typed the command alone, with no writer's name. The chat has only messages with a writer so far (`ChatMessage`), so this is a new kind of line; "NAME was removed by the host." is one too, sent to everyone.
- **Enter closes the line** after a command as after a message, so the host has their ship back at once, but `/bans` and `/help` leave it open, empty: closed, only the newest few messages show, and for 10 seconds. A long list comes in parts (`/bans 2`).
- **No waiting:** the limit on how fast messages go doesn't count commands.
- **NAME** is the player's name as the chat shows it, in any case, or as much of its start as only one player has. `/ban` takes those who've left since the host started the game too, so quitting first doesn't save anyone from it. A name may have spaces ("Big Bob"): the longest name known that the line has there is the one meant, and what follows it is the time. Two of the same name each get a number (`Bob #1`, `Bob #2`), which the choices show and Tab puts in.
- **Completing as Minecraft does** (the owner), in a line that starts with `/`:
  - **The choices show as it's typed**, between the messages and the line, without a key pressed: those that fit what's typed so far, at most 8 at once, one of them lit, the first to begin with. `/` alone shows every command the player may use.
  - **Tab** puts the lit choice in the line, and again goes on to the next; Shift+Tab goes back. Up and Down move the light without changing the line. Any other key keeps what's there. Enter sends the line as it's typed, never a choice not taken.
  - **What's still to come** shows after the cursor, dimmed: `/ban ` is followed by `NAME [TIME]`. A word that can't be right (no such command, player, setting or value) is red before Enter is pressed.
  - **Each word has its own choices:** the command; the player to act on, for `/kick` those in the game or watching the intro before they join it, for `/ban` those and then those who've left, for `/unban` those banned; a ban's time, 30m, 2h, 1d and 7d, though any other can be typed; for `/help` a command; for `/set` the setting, then its values.
  - In any other line Tab does nothing, as now. The chat's line gets the keys of UQM's text entry, which has no Tab, so it's a key of the chat's own; Up and Down it has, and they do nothing there today.
- **What the player sees:** back at the main menu, that the host removed them, or banned them and until when. The others are told "NAME was removed by the host."
- **Their ship** goes as at a disconnect: out of a battle as a retreat, a story talk's replies passed on, any other talk dropped; and it waits in the save (a wreck stays where it is). It's there again if they're let back in.
- **A ban holds in every game this host hosts**, not only the one it was made in. It's kept in a file beside the settings.
- **What's banned** is the player's id (and their key, from item 5) and, for 7 days at most, their internet address, as addresses pass to other people. An address on the host's own network is never banned. Others behind the same internet address are kept out with them meanwhile.
- **It isn't watertight:** someone with a new id and another address counts as a new player. So a ban also changes the game's code, the new one said in the command's answer, and if there's a password asks the host for a new one. A kick changes neither.
- **By code or from the list,** a banned player is refused before the host's address is given to them ("How it works", step 3).
- **T opens the line for a host who's alone** too, for the commands: today it says there's no one to write to, and Enter on an ordinary message then says that instead. So does a host whose only guest is still watching the intro, whom `/kick` and `/ban` can name though they aren't in the chat yet.
- **Where T doesn't open the chat** (the save screen, "Really Quit?", the intro, the lander's report and so on) there are no commands either.
- **Super Melee** has no chat yet (`chat.md`'s item 3, which waits for a yes); the commands come to it with that, and until then a Super Melee can't be advertised, as the host couldn't put a stranger out.

**Later commands (the owner, 2026-12-30): `/set SETTING VALUES`**, the host changing a setting of the game from the chat. Not part of item 0, but item 0 is built for it: each command is an entry in one table (its name, who may use it, what each of its words may be, what it does), and the completing, `/help`, the answers and the refusals work from that table, so a command added later has them all.

- **Completing it:** `/set ` shows the settings, each with its value now and what it does (the password only as "set" or "none", there and in every list); after one, its values: `on` and `off`, or for a number the range it may have and the value it starts with. `/help set` lists them too.
- **First settings that fit:** `advertise on` or `off`, `password WORD` or `none` (another way to what the host screen does, from items 5 and 6; a password shows as it's typed), `players 3`, `day 60` (the seconds a game day takes). `/set` alone would list the settings with their values.
- **What it needs:** the game's settings (`GameSettings`) are fixed today once a game starts, so each one offered has to be made safe to change while playing: the number of players sets how many connections ENet takes, and the input delay is agreed with each guest as they join. Those kept in the save stay changed.

UQM has nothing like this, so nothing here is ported. The background is `docs/research-lobbies.md`.

## How it works

The service only introduces players to each other. The game's traffic never goes through it.

1. The host's game finds its public address and port by asking a STUN server (`stun.cloudflare.com`, free) from the game's own UDP port, before ENet takes that port. It keeps the router's opening alive with a small packet every 20 seconds or so (`ENetConnection.SocketSend`). This is over IPv4 on both sides, so the two addresses can reach each other; an IPv6 address is an extra one to try. ENet gives no way to ask STUN again while it has the port, so if the router restarts mid-game the code would lead nowhere: the WebSocket goes over IPv4 too, and each time it connects the service tells the host's game the address it sees; the game compares it with the last one and, if it changed, tells the host to host again; after any other break the host screen says the code may no longer work.
2. It opens a WebSocket to the service and is given a code. The code lasts as long as the host is connected; after a short break the host takes the same code back with a secret it was given.
3. A guest's game sends the code to the service (or picks a game from the list) and is given a token, good for one join, which the host's game is sent too, with a hash of the player's id and that token (and of their key, from item 5): the host's game makes the same from each banned one, and a match is refused here. The id itself isn't sent through the service, as until item 5 it's all it takes to claim a ship. If there's a password, it's asked for and checked next. Only then does the guest's game ask STUN for its own public address, so its router's opening is fresh. The service then gives the guest's address to the host's game, and the host's to the guest only once the host's game has answered that it isn't a banned one.
4. The host sends a small packet to the guest's address several times a second, which opens the host's router for it (hole punching), until the guest's hello arrives or 30 seconds pass. The guest connects with ENet from the same local port (`CreateClient`'s `localPort`), trying in turn, about 4 seconds each (ENet's own limit is 30): the host's home-network address if both have the same public address, the STUN address, then the UPnP port if the router opened one.
5. From then on it's a join as today, the hello carrying the token as well. The host's game checks it itself: the service introduces players, but doesn't decide who gets in.

**What it can't do:** there's no relay. Where the routers' port numbers can't be known beforehand (symmetric NAT: some mobile and shared provider connections) and UPnP doesn't help, the join fails, and the game says so and names the ways round it (another player hosting, Tailscale or ZeroTier). If that turns out to be common, WebRTC with Cloudflare's TURN relay is the next step, and this service would be kept for it.

## The service

- A Cloudflare Worker with one Durable Object, in `server/lobby/` (TypeScript), under the project's licence. The game's address for it is a setting, so anyone can run their own.
- **The list looks after itself.** Each host's entry is kept with its WebSocket and goes when that closes. A host that crashes may never close it, so each host pings every 30 seconds and one silent for 90 is hidden; the Durable Object answers pings without waking (`setWebSocketAutoResponse`). A host taking its code back replaces its old connection. Durable Objects sleep between messages (WebSocket hibernation), so an idle host costs next to nothing.
- **Cost:** nothing expected. The free plan has 100,000 requests a day; a join takes a handful and each look at the list takes one. If the allowance runs out, codes and the list stop until the next day and joining by address goes on working.
- **What it sees:** players' internet addresses, while a host is connected or a join is being made. It passes on hashed ids, which it can't turn back (unless the player typed a short id of their own in Setup, which can be guessed), and stores neither: only a code and its secret's hash, until an hour after the host's connection ends. Limits on tries per address stop codes being guessed. The README says all this.

## What an open list changes

The game has been built for friends: `docs/design.md` has clients trusted, with no anti-cheat. Four things matter once strangers can join:

1. **The host can't remove a player** today. Kick and ban (above) come first.
2. **A player's id is all that proves who they are.** It's the same in every game they join, and it goes to the host and to every other guest (`ShipSnapshot.Id` and other messages). So a stranger, as a guest or as the host of a listed game, could learn a friend's id and take their ship in another game while they're away. Hiding ids from guests isn't enough, as the host still sees them. Instead each player's game makes a key pair once and keeps the private half to itself: the host's game sends a random number, the joining game signs it with the host's game's id and its join token (or that it has none, joining by address), and the host checks it against the public key kept with the ship since its first join. A host takes only tokens given out for its own game, so a dishonest host can't pass a friend's signature on to another game's code. With no token it still could, live, while the friend joins it: what's left open for joins by address.
3. **A guest matters.** Any player can start story talks, whose choices hold for everyone, and each one's ship stays in the host's save.
4. **The player's name is their computer's user name unless they change it** (`MainSettings.cs`). The list would publish it.

So, with the password as the way to choose who gets in:

- **The host can kick and ban** (above). In a game without a password a banned player can come back as someone new, and the game says so as a ban is made.
- **Ships are safe from strangers** by the signatures above, password or not.
- **A name is asked for** before a game is first advertised, if the player never chose one.
- **Advertising without a password gives the host's internet address to anyone who joins from the list.** The host is told so as they choose it. The list itself never shows an address: it shows the host's name and continent, story game (and its year) or Super Melee, players and seats, whether there's a password, and whether the version matches yours.

## Work, in order

Codes first (items 1 to 4), then the list (5 and 6), then `/set` and the documents. Item 0 needs none of the others and is of use as the game is now; it needs question 3 answered.

0. **Kick and ban in the story game (M).** The table of commands (made for `/set` to join later), the commands and `/help`, completing them, their answers, the list of bans and its file, the refusal at the hello and what the player's told (a protocol change). By id and address; the key, the code and the password join them in items 4 and 5. Tests; a scenario in the network test.

1. **A trial between two real networks (S).** Hole punching with Godot's ENet, addresses swapped by hand, no service: does ENet take the port STUN used, does the opening stay alive for 10 minutes, does a guest get in with UPnP off? Needs a second connection, such as a phone's hotspot, and tells us whether the rest is worth building.
2. **The service, codes only (M).** Codes, taking one back, changing one, a guest's hashed id and address to the host's game first and its yes or no, swapping addresses, limits, its version. Tests run on this computer without Cloudflare.
3. **The game's side, without screens (M).** In `src/Crateris.Core/Net/`: a STUN client, a lobby client, the order addresses are tried in. Tests against a local stand-in.
4. **Codes in the game (M).** The host screen shows the code, which a ban changes; the join screen's Host line takes a code or an address; Setup's Network page can turn it off, and so can `--no-lobby`. The host screen warns when the router's own address isn't a public one (the provider shares it, so a forwarded port won't work); today it says the port is open. The README gets the Tailscale way. **Then stop for the owner to try it with friends.**
5. **The password, and who's who (M).** The host screen with its lines and the password, opened again during a game (the game menu's Settings; Super Melee's setup screen); the service passing the password's number and answer on before addresses, and limiting wrong tries; the password's box for whoever joins by code or address; bans by key too, with a new password asked for; ids no longer enough to take someone's ship. The checks are the host's game's. It must also settle:
   - **Joining by address with a password.** A connection not in the game is closed after 10 seconds (`HostConnections`), so a guest told "password needed" leaves, types it and connects again; in Super Melee (`MeleeHost`) too.
   - **A ship with no key yet, or a new key** (an existing save; a player's new computer): the host is asked before the key is set or changed, so nobody claims a ship by its id alone. The guest is told, and tries again after the host's yes.
   - **Loading a save** makes every guest say hello again on the same connection: once let in, a player stays let in for the session, their token used or not.
6. **Advertising and the list (M).** The host screen's Advertise line, for a Super Melee only once it has chat and its commands (`chat.md`'s item 3); the service's list; the Join a game screen with the list, before today's join screen.
7. **`/set` (S to M).** After item 6; which settings, the owner says then.
8. **Documents (S).** `docs/how-to-try/online.md`, the design's network rows, the README, the release notes.

## Questions for the owner

Answered (2026-12-30): the host chooses whether to advertise and whether to set a password, which replaces the host saying yes to each stranger; the host kicks and bans from the chat; the owner has a Cloudflare account.

1. **The trial (item 1)** needs the owner for a few minutes, with a second internet connection.
2. **Codes for every hosted game?** Recommended: yes, with a setting to turn them off. It means the game contacts Cloudflare whenever you host.
3. **Bans in every game you host, and by internet address too** (for 7 days at most)? Recommended: yes to both, as an id alone is easily changed.
4. **Names strangers see.** Recommended: no filter or reporting to begin with, only cleaned as chat's are and kept short; whoever runs the service can hide an entry.
5. **Going public.** `design.md`'s open items want the UQM community and a lawyer asked before a public release. Does advertising wait for them? Recommended: yes, but not codes between friends.
6. **Chat in Super Melee** (`chat.md`'s item 3) brings the commands there. Needed only before a Super Melee can be advertised.
7. **Where a game is hosted from.** The further away the host, the more a battle lags. The list could show the host's part of the world ("Europe"), which Cloudflare tells the service. Recommended: yes, the continent only.

For item 4, not before: the owner signs in to Cloudflare on this computer and says yes to the deploy. The service's address is a free `workers.dev` one, which shows the account's subdomain to anyone who looks, unless a domain is wanted.
