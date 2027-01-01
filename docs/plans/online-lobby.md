# Online lobby: join codes, then a list of open games

**Status:** built (items 0 to 9, 2026-12-31), and the service is on the owner's Cloudflare account since that day, at `crateris-lobby.maudrid.workers.dev`, the game's default. What's left is the owner trying it with friends. The trial (item 1) is done and works. The owner chose on 2026-12-30: codes through a Cloudflare Durable Object, the game staying on ENet; and asked for a list of open games from the same service, with two choices for the host: advertise the game or not, protect it with a password or not; and for the host to kick or ban a player, with `/kick` and `/ban` in the chat, a ban for good or for a time. They have a Cloudflare account for it. The same day they added: the service's address can be set by the player, the list shows a ping, and advertising doesn't wait for the UQM community or a lawyer.

## Goal

- **Codes.** The host gets a short code; a friend types it on the join screen and is connected, with no address to look up and, on most home routers, no port to forward.
- **Open games.** A host may advertise their game in a list that anyone with the game can see and join from.
- **A password.** A host may set one, advertised or not; whoever joins must then type it.

Joining by address stays, and needs no service.

## The host's two choices

Made on the host screen ("The screens"), which shows whenever a game is hosted from the main menu: New Game's Host, a save picked on Load Game, and Super Melee.

| | No password | Password |
| --- | --- | --- |
| **Not advertised** (as it starts) | Friends with the code or the address get in. As today | The same, and they type the password |
| **Advertised** | Anyone gets in, without the host being asked | Anyone sees it, with a mark that it has a password; those who know it get in |

- **The password is for every way in**: the list, the code and the address. It's asked for again at each join, but not when the host loads a save with players connected.
- **The host can change both during a game**: on the same screen, opened again. A new password holds for those who join from then on; it puts no one out.
- **Neither is remembered**: each hosting starts not advertised and without a password, so no game is opened to strangers by an old choice.
- **The password is checked by the host's game**, and is never sent, to the host or to the service. Each join starts with its token from the service; the host's game sends a random number and the password's salt, and the guest's answers with a hash of that number, the token, the address of the service it came from (joining by address: that there's neither) and the player's hashed id, keyed with a slow hash of the password (PBKDF2, 600,000 rounds). From the list or by code this goes through the service before any address is given out. The host takes only tokens given out for its own game, and only answers made for its own service, so an answer drawn out by a lookalike game, on this service or another, is no use at the real one; by address, where there's no token, a dishonest host could still pass one on live.
- **A short password can be guessed** by whoever runs the service or a lookalike game a player answers: they have the number and the answer, and can try words at leisure. The slow hash makes that costly, not impossible, so the game asks for at least 8 characters and says not to use a password from elsewhere.
- **Wrong tries** are limited by the host's game, whichever way they come: 10 in 10 minutes from one internet address. There's no limit on them all together, so a stranger can't lock friends out.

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
- **With a lobby service of one's own** ("The service's address") the code has it too: `K7M 2QX@lobby.example.org`.
- **On the internet** is the address the router said, once it opened the port; else the line says what the router answered, as today's screen does.
- **The port couldn't be opened:** as today, that friends can't join and the game is played alone; no code, Advertise or Password then.
- **Password:** Enter types in it, an empty one is none. While it's typed the last lines say "At least 8 characters. Don't use one you use elsewhere."; a shorter one is refused, the line still open. It's shown in full while its line is lit, so the host can read it out, and as stars otherwise.
- **Turning Advertise on for the first time** asks for the name others will see, if the player never chose one.
- **No service** (offline, the allowance used up, or turned off in Setup): Code says why, and Advertise can't be turned on.
- **During a story game** it opens from the game menu's Settings, as "Hosting" (a guest's Settings hasn't it), Play then saying "Back to the game". The world goes on under it but for a host who's alone, as under the game menu. **In Super Melee** UQM's own "Net..." button, over Quit on the host's setup screen; its Advertise line comes once Super Melee's chat has the commands.

### Joining: Join a game

New Game, then Join, opens this first. It has both ways in: a code or address at the top, where the light starts, and the open games under it.

```
+----------------------------------------------------+
|                    JOIN A GAME                     |
|   Enter a code or an address                       |
|   Your name     Gus                                |
|                                                    |
|   Host      Game         Players  Ping  From       |
|   Zelnick   Story, 2156  2 of 4   ~30   Europe    *|
|   Hayes     Story, 2155  1 of 4   ~110  N. America |
|   Talana    Story, 2155  4 of 4   ~40   Europe     |
|   Burton    Story, 2158  1 of 4   ~210  Asia       |
|   Zelnick, about 30 ms away.    * needs a password |
|               REFRESH      CANCEL                  |
+----------------------------------------------------+
```

Talana's (full) and Burton's (another version) are dimmed.

- **Enter a code or an address** opens today's join screen, its Host line called "Code or address"; Port is only for an address. A code with `@` and a service's address after it is looked up there, the game asking first if it's neither the default nor the player's own ("The service's address").
- **Room:** the join screen's lines, 16 pixels apart, would be too tall for UQM's 240, so the list's are 10 apart, in a wider box; a long name is cut to its column. Under the list a line tells of the lit game: its host's whole name, and how far away it is.
- **The list** has six games to a page, moving on with the light. Those that can be joined come first, the lowest ping at the top; full ones and those of another version come after, dimmed, and Enter on one says why it can't be joined. From is the host's continent (question 7). A story game shows its year in the game, so one can see how far it is.
- **Ping** is an estimate of the round trip to the host, in milliseconds, to the nearest 10 ("Ping in the list"); `?` where the service can't tell. The line under the list says "Hayes, about 110 ms away." and, from 150 up, that battles will lag.
- **With a lobby service of the player's own** its address is under the title, so it's plain whose list this is.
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
| `/allow NAME SIGN` | Gives someone who joins from another computer than before their ship (item 5) |
| `/set SETTING VALUE` | Changes a setting of the game (item 7, "Later commands" below) |
| `/help` | Lists the commands, each with what it does; `/help ban` says how one is written, with an example. For guests too, listing those they may use |

- **Only the host's work,** but for `/help`. A line that starts with `/` is a command and never a message, so a mistyped one isn't read by all. The chat as built sends such a line to everyone, so the player's own game has to take it out before it's sent (in `PlayerChat.Say`, which a script's `chat:TEXT` uses too, and once the text is cleaned, as spaces before the `/` go then), and the host's game passes none on from a guest. A guest who tries another is told it's the host's.
- **The answer** ("No player called...", "Banned until...") shows among the messages, to whoever typed the command alone, with no writer's name. The chat has only messages with a writer so far (`ChatMessage`), so this is a new kind of line; "NAME was removed by the host." is one too, sent to everyone.
- **Enter closes the line** after a command as after a message, so the host has their ship back at once, but `/bans`, `/help` and an `/allow` without a sign (it lists them) leave it open, empty: closed, only the newest few messages show, and for 10 seconds. A long list comes in parts (`/bans 2`).
- **No waiting:** the limit on how fast messages go doesn't count commands.
- **NAME** is the player's name as the chat shows it, in any case, or as much of its start as only one player has. `/ban` takes those who've left since the host started the game too, so quitting first doesn't save anyone from it. A name may have spaces ("Big Bob"): the longest name known that the line has there is the one meant, and what follows it is the time. Two of the same name each get a number (`Bob #1`, `Bob #2`), which the choices show and Tab puts in; `/bans` calls them the same. A whole name typed never comes to mean another player: a number stays its player's, and a name that has been more than one player's, or that of one who came back under another, is answered with who they are now, not taken for the start of a third's (`/kick Bob` doesn't take Bobby as Bob has just left). A name that itself ends as a number or a ban's time does (`Bob 2h`) is always numbered, and `/ban Bob 2h` is Bob's ban for two hours. As much of its start is only as sure as who's there at the time.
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
- **Super Melee** has chat since 2026-12-30 (`chat.md`'s item 3), and since item 6 its host has the commands too, but `/allow`, as no one's ships are kept there.

**Later commands (the owner, 2026-12-30): `/set SETTING VALUES`**, the host changing a setting of the game from the chat. Not part of item 0, but item 0 is built for it: each command is an entry in one table (its name, who may use it, what each of its words may be, what it does), and the completing, `/help`, the answers and the refusals work from that table, so a command added later has them all.

- **Completing it:** `/set ` shows the settings, each with its value now and what it does (the password only as "set" or "none", there and in every list); after one, its values: `on` and `off`, or for a number the range it may have and the value it starts with. `/help set` lists them too.
- **First settings that fit:** `advertise on` or `off`, `password WORD` or `none` (another way to what the host screen does, from items 5 and 6; a password shows as it's typed), `players 3`, `day 60` (the seconds a game day takes). `/set` alone would list the settings with their values.
- **What it needs:** the game's settings (`GameSettings`) are fixed today once a game starts, so each one offered has to be made safe to change while playing: the number of players sets how many connections ENet takes, and the input delay is agreed with each guest as they join. Those kept in the save stay changed; a game for fewer than four says so on the host screen and as it's loaded, and puts out no one who was in it.

UQM has nothing like this, so nothing here is ported. The background is `docs/research-lobbies.md`.

## How it works

The service only introduces players to each other. The game's traffic never goes through it.

1. The host's game asks the service for its greeting, which names the STUN server, waiting 2 seconds at most: with no answer the game is hosted without a code, and the host screen says so. It then finds its public address and port by asking that STUN server (`stun.cloudflare.com` by default, free) from the game's own UDP port, before ENet takes that port. It keeps the router's opening alive with a small packet every 20 seconds or so (`ENetConnection.SocketSend`). This is over IPv4 on both sides, so the two addresses can reach each other; an IPv6 address is an extra one to try. ENet gives no way to ask STUN again while it has the port, so if the router restarts mid-game the code would lead nowhere: the WebSocket goes over IPv4 too, and each time it connects the service tells the host's game the address it sees; the game compares it with the last one and, if it changed, tells the host to host again; after any other break the host screen says the code may no longer work.
2. It opens a WebSocket to the service and is given a code. The code lasts as long as the host is connected; after a short break the host takes the same code back with a secret it was given.
3. A guest's game first asks the service the code or the list belongs to for its greeting, as the host's did: its version, and the STUN server to use (no answer in 2 seconds: "The lobby service doesn't answer."). It sends the code (or picks a game from the list) and is given a token, good for one join, which the host's game is sent too, with a hash of the player's id and that token (and of their key, from item 5): the host's game makes the same from each banned one, and a match is refused here, and so is one at a banned internet address, which the service says too. The id itself isn't sent through the service, as until item 5 it's all it takes to claim a ship. If there's a password, it's asked for and checked next. Only then does the guest's game ask that STUN server for its own public address, so its router's opening is fresh. The service then gives each the other's address and port; the host's is given out only once the host's game has said yes.
4. The host sends a small packet to the guest's address several times a second, which opens the host's router for it (hole punching), until the guest's hello arrives or 30 seconds pass. The guest connects with ENet from the same local port (`CreateClient`'s `localPort`), trying in turn, about 4 seconds each (ENet's own limit is 30), 2 on the home network: the host's home-network addresses if both have the same public address (2 at most, one on the guest's own network first), the STUN address, the UPnP port if the router opened another there, then the STUN address again.
5. From then on it's a join as today, the hello carrying the token as well. One with a token that isn't this game's is refused (another host may be at that address on the guest's own network), and the guest's game tries the next way. The host's game checks it itself: the service introduces players, but doesn't decide who gets in.

**What it can't do:** there's no relay. Where the routers' port numbers can't be known beforehand (symmetric NAT: some mobile and shared provider connections) and UPnP doesn't help, the join fails, and the game says so and names the ways round it (another player hosting, Tailscale or ZeroTier). If that turns out to be common, WebRTC with Cloudflare's TURN relay is the next step, and this service would be kept for it.

## The service's address

The default is the project's own service; whoever runs their own puts its address in instead.

- **In Setup, on the Network page**, two lines: "Online codes and games" (Yes or No) and "Lobby service", a text entry like the Port's. Empty is the default, shown as "the game's own"; only an address the player typed is kept in the settings, so a later version can bring another default. For one run: `--lobby ADDRESS`, or `--no-lobby`.
- **What's typed** is a name, with a port or path if need be (`lobby.example.org`), reached over https. Plain `http://` is taken only for this computer or the home network, for trying one out; anywhere else, someone on the way could swap the players' addresses.
- **It's tried as it's typed in:** the game asks the service who it is, and the line says "Works.", "Nothing answers there.", "That isn't a lobby service." or "That service is for another version of the game." It's kept either way, as it may only be down.
- **One form of each address,** in the settings, the codes and what's hashed or signed: the name in small letters (a path as typed), no `https://` (an `http://` stays), no port 443 (or 80 after `http://`), no `/` at the end. Two names of one service count as two services, and the game never takes a service's own word for its name, as a dishonest one could give another's. So if the default ever gets a new name, releases before and after it don't meet.
- **Players meet only on the same service.** A list shows one service's games. For a code it needs no setting: the host screen shows it with the service's address (`K7M 2QX@lobby.example.org`), and a friend types it whole. A code without `@` is always the default service's, whatever the player's own setting, and any other service's is always shown with it. The join screen's line holds 48 characters today, starts what's typed 90 pixels in and neither cuts nor scrolls it, so it's made longer, and scrolls.
- **A code can name any service, so the game asks first** when it's neither the default nor the player's own: "This code uses the lobby service at lobby.example.org, which will see your internet address. Go on?", the light on No. With online codes and games turned off, or `--no-lobby`, no service is contacted, by a code either; the game says they're off.
- **A plain `http://` service** shows it in the code (`K7M 2QX@http://192.168.1.5:8787`), as the friend's game would try https otherwise. "Home network" is judged by the address actually connected to (a private one, or this computer's), not by the name. One typed as `localhost` can't be reached by others: the host screen shows no code, and says to put this computer's address on the home network in Setup instead.
- **Setup opens from the main menu only**, so the address never changes under a game being hosted.
- **The one address is enough:** the service's greeting names the STUN server to ask (Cloudflare's, unless its owner sets another).
- **Trust:** whoever runs a service sees what "The service" says it sees, and could pass on a password's answer or a signature made for a game on it. So the setting's note says to use one run by someone you trust. It can't be done to a game on another service, as both have the service's address in them.
- **Running one:** `docs/how-to-try/lobby-server.md` says how, in the owner's own Cloudflare account (free) or, for a home network, on a computer with Cloudflare's own tools (`npm run home`, their `wrangler dev`), with ping and continent turned off by a setting of the service's: those tools give every player the same made-up place, so the list would show false ones. It then shows `?`.

## Ping in the list

**An estimate, not a measurement.** To measure it, the game of everyone looking at the list would have to exchange packets with every host's, so each host's internet address would go to anyone who looks, joined or not, and each host's router would have to be opened for each of them. The list never shows an address, and this would undo it.

- **How:** Cloudflare tells the service, with each connection, roughly where it's from (latitude and longitude) and how long its round trip to Cloudflare takes (`request.cf`, on every plan). The service adds the host's round trip, the looker's, and the time for the distance between them (to begin with 1 ms for each 60 km, there and back), and sends only the sum, rounded to 10.
- **How good:** enough to tell near from far, which is what it's for. It's wrong for someone on a VPN or whose place Cloudflare has wrong, and it can't see a bad Wi-Fi link that comes and goes. Hence the `~`.
- **Checked against the real thing:** once connected, ENet measures the round trip itself. The game writes both in its log from item 6 on, and the 60 km is put right from those.
- **What it gives away:** how far off a host is, about as much as the continent already says; someone asking from many places could narrow it to a region. The places themselves stay in the service, the host's kept while it's connected, a looker's not at all.
- **Refreshing it** costs nothing extra: it comes with the list. The service sends the games already in order, by the sum before it's rounded (those with `?` last, by name), so the order doesn't jump about: a change in the looker's own part moves every game's alike.

## The service

- A Cloudflare Worker with one Durable Object, in `server/lobby/` (TypeScript), under the project's licence. Anyone can run their own ("The service's address").
- **The list looks after itself.** Each host's entry is kept with its WebSocket and goes when that closes. A host that crashes may never close it, so each host pings every 30 seconds and one silent for 90 is hidden; the Durable Object answers pings without waking (`setWebSocketAutoResponse`). A host taking its code back replaces its old connection. Durable Objects sleep between messages (WebSocket hibernation), so an idle host costs next to nothing.
- **Cost:** nothing expected. The free plan has 100,000 requests a day; a join takes a handful and each look at the list takes one. If the allowance runs out, codes and the list stop until the next day and joining by address goes on working.
- **What it sees:** players' internet addresses and rough places, while a host is connected or a join is being made. It passes on hashed ids, which don't tell it the id, though it can tell whether it's one it knows from elsewhere (or a short one a player typed in Setup, which can be guessed), and stores neither: only a code, its secret's hash and the id its game has in the list, until an hour after the host's connection ends. Limits on tries per address stop codes being guessed. The README says all this.

## What an open list changes

The game has been built for friends: `docs/design.md` has clients trusted, with no anti-cheat. Four things matter once strangers can join:

1. **The host can't remove a player** today. Kick and ban (above) come first.
2. **A player's id is all that proves who they are.** It's the same in every game they join, and it goes to the host and to every other guest (`ShipSnapshot.Id` and other messages). So a stranger, as a guest or as the host of a listed game, could learn a friend's id and take their ship in another game while they're away. Hiding ids from guests isn't enough, as the host still sees them. Instead each player's game makes a key pair once and keeps the private half to itself: the host's game sends a random number, the joining game signs it with its join token, the service's address (or that it has neither, joining by address) and its id, and the host checks it against the public key kept with the ship since its first join. A host takes only tokens given out for its own game, and only signatures made for its own service, so a dishonest host can't pass a friend's signature on to another game's code, not even with a service of their own. With no token it still could, live, while the friend joins it: what's left open for joins by address.
3. **A guest matters.** Any player can start story talks, whose choices hold for everyone, and each one's ship stays in the host's save.
4. **The player's name is their computer's user name unless they change it** (`MainSettings.cs`). The list would publish it.

So, with the password as the way to choose who gets in:

- **The host can kick and ban** (above). In a game without a password a banned player can come back as someone new, and the game says so as a ban is made.
- **Ships are safe from strangers** by the signatures above, password or not.
- **A name is asked for** before a game is first advertised, if the player never chose one.
- **Advertising without a password gives the host's internet address to anyone who joins from the list.** The host is told so as they choose it. The list itself never shows an address: it shows the host's name, continent and estimated ping, story game (and its year) or Super Melee, players and seats, whether there's a password, and whether the version matches yours.

## Work, in order

Codes first (items 1 to 4), then the list (5 and 6), then `/set` and the documents. Item 0 needs none of the others and is of use as the game is now.

0. **Kick and ban in the story game (M).** Built (2026-12-30, the owner's go-ahead). By id and address; the key, the code and the password join them in items 4 and 5. Where:
   - The table of commands, what completes them and their answers: `src/Crateris.Core/Session/ChatCommands.cs`; the line's keys: `PlayerChat.cs` (`Complete`, `Look`, `Press`); how it's drawn: `ChatLayout.cs`, `ChatView.cs`.
   - The bans, their file (`bans.json`, beside the settings) and what's said of them: `Bans.cs`. What the commands do to the game: `HostSession.Commands.cs`. The refusal at the hello, a melee's too: `HostConnections.RefuseBanned`.
   - The wire (protocol 66): `PutOut`, `JoinResult.Banned` and `AddressBanned`, a ban's end as a time the guest's game says by its own clock.
   - Tests: `CommandTests`, `ChatLayoutTests`, `MeleeGuestTests.Chat`; the network test's `kick`. Looked at in a window with real key presses. `docs/how-to-try/chat.md`.
   - Read so: `/ban` can still name the latest 100 who've left; unbanning one whose address another's ban still holds says so; an IPv6 address is banned by its first 64 bits, as a computer changes the rest itself; an address ban keeps out those who join from then on, not one there already; for a banned player who isn't in the game nothing is said to the others.

1. **A trial between two real networks (S).** Done on 2026-12-30: it works, so the rest is worth building. Results below.
2. **The service, codes only (M).** Built (2026-12-30, the owner's go-ahead), in `server/lobby/`; it runs on this computer, and on Cloudflare since item 4. Codes, taking one back, changing one, a guest's hashed id and address to the host's game first and its yes or no, swapping addresses, limits, its greeting, the guide to running one's own. Where:
   - The messages on the WebSockets, for item 3's game side: `server/lobby/README.md`, "Protocol"; their validation: `src/messages.ts`. The lobby itself: `src/lobby.ts`; the way in, with the limits before it: `src/index.ts`, `wrangler.jsonc`.
   - Tests: `npm test` there, in half a minute and without Cloudflare: inside its runtime, and the service under `wrangler dev` with a host and guests over real sockets.
   - Read so: a code is 6 of 28 letters and digits, no vowels and none that looks like another; a host's refusal is a word of the game's own ("banned", "starting"), passed on as it is; a game's public address has to be the one the service sees it at, so that no one can turn others' games on a stranger's address (a player whose games' traffic leaves by another address than their web traffic, as with some VPNs, can't use codes); the host's game is told the guest's address with the question whether to let them in, so an address ban holds before the host's is given out; the places on the home network are told only to two seen at one address, or both on the service's own home network; a web page can't use it (an `Origin` is refused); addresses are IPv4 (another form can be added beside).

3. **The game's side, without screens (M).** Built (2026-12-31). A STUN client, a lobby client for whatever service address it's given (http only close to home; the one form of an address), the greeting before STUN for host and guest, the order addresses are tried in; and in the game itself, from the command line: `--lobby ADDRESS` for a host, `--join CODE@ADDRESS` for a guest. Where:
   - `src/Crateris.Core/Net/`: `LobbyAddress.cs` (an address, a code), `Stun.cs`, `LobbyLine.cs` (the greeting and the WebSocket), `LobbyHost.cs`, `LobbyJoin.cs`, `LobbyMessages.cs`, `NetPlaces.cs`. In the game: `game/scripts/MainLobby.cs`. The bans and the tokens at the host: `HostConnections.Judge` and `RefuseToken`. Protocol 67: the hello's token.
   - Tests: `LobbyTests`, against a stand-in; and `tools/test_codes.py`, headless games on two simulated home networks with the real service between them: two homes, one home, one computer, a banned guest, a wrong code, the service restarting, Super Melee, and that it fails, saying so, with routers that can't be known beforehand or without the punching packets.
   - Read so: the router's port is said to the service only if the router's own address is the public one, by taking the code back on a new connection, as it's known after the code; the game goes past any proxy, as the address the service sees has to be the game's; ENet gets the port a moment after the host starts, once the address is known.
4. **Codes in the game (M).** Built (2026-12-31). The host screen shows the code, which a ban changes; the join screen's first line, "Code or address", longer and scrolling; Setup's Network page with "Online codes and games" and "Lobby service"; `--lobby` and `--no-lobby`; a stranger's service asked about first; the router whose own address isn't a public one said; the README's Tailscale way. **Then the owner tries it with friends.** Where:
   - `HostScreen` and `HostScreenDrawing` (the rows and, under Play, the notes; items 5 and 6 add their lines), `JoinScreen` (`JoinState.Asking`), `SetupScreen` (`AskLobby`), `LobbyUse` (which service is used, or why none), `LobbyTry`, `LobbyAddress.Default` (**the one place the project's service goes**).
   - Found once the service was on Cloudflare (2026-12-31): a guest on the host's own computer couldn't get in by a code if that computer had two containers' networks (Docker's), as only two of its addresses are tried, and those came first. The address a computer goes out with is said first now, and tried before any but one on the guest's own network (`Stun.From`, `LobbyPlace.Of`, `LobbyJoin.Routes`).
   - The new code a ban brings comes a moment after the command's answer, so the answer says it follows and the host is told it in the chat, alone. If the connection is down it's asked for once it's back.
   - Read so: a bare six characters that could be a code are one, so a computer with such a name is reached with its port after it; a yes to a stranger's service holds for that join.
   - Tests: `HostScreenTests`, `JoinScreenTests`, `JoinScreenDrawingTests`, `SetupScreenTests`, `LobbyTests`; `tools/test_codes.py`'s `screens` (all from the menus, with a ban) and `other-game-first`.
5. **The password, and who's who (M).** Built (2026-12-31, protocol 67 still). The host screen with a password, opened again during a game (the game menu's Settings, "hosting"; Super Melee's "Net..."); the service passing the password's number and answer on before addresses; the password's box for whoever joins by code or address, and `--password WORD` for `--host`, `--melee` and `--join`; bans by key too, with a new password asked for; ids no longer enough to take someone's ship. The checks are the host's game's. Where:
   - `src/Crateris.Core/Net/PlayerKey.cs` (a key pair for each player id, `keys/` beside the settings, for its owner alone; ECDSA P-256), `JoinProof.cs` (what's signed and hashed), `Session/HostDoor.cs` (the password, the wrong tries, whether the host has started), `HostConnections.Door.cs` (a hello's proof), `LobbyMessages.cs` (the same by code). In the game: `HostScreenView.cs`, `MainLobby.cs`, `MainMenuFlow.cs`.
   - **Joining by address:** the hello is answered with what the host asks (a number, and a password's salt if there's one), and said again with the signature and the answer; a guest told "password needed" leaves, types it and connects again, in Super Melee too.
   - **Before the first Play** the guest's game waits and tries again by itself: every 5 seconds by address; by code every 10 in the first minute, then every 30.
   - **A ship with no key yet, or another key** (an existing save; a player's new computer): the guest is told the host has been asked, and tries again by itself; the host is told in the chat and answers with `/allow NAME SIGN`: each key has a sign, twelve letters and numbers, which the guest's own screen shows, as someone else could be asking for the same ship. It holds for that key as long as the game is hosted, or till another is given the ship, whatever save is loaded. The key is kept with the ship in the save, which stays version 22.
   - **Loading a save:** a connection that has proved itself once isn't asked again.
   - Tests: `DoorTests`, `HostScreenTests`, `JoinScreenTests`, `JoinScreenDrawingTests`, `LobbyTests`; `tools/test_codes.py`'s `password`, `before-play` (all from the menus) and `another-key`.
   - Read so: a password is 8 characters to 64 bytes; it's logged only as "set" or "none"; a ship's key is asked about in a story game alone, as Super Melee keeps no one's ship.
6. **Advertising and the list (M).** Built (2026-12-31, protocol 67 still, the service's version 1). The host screen's Advertise line, with the name asked for; `--advertise` for `--host` and `--melee`; the service's list with the estimated ping and the continent (`PLACES`, `HIDE` and `LIST_LIMIT` in its settings); the list of open games before the join screen; the commands in Super Melee's chat; the real round trip logged beside the estimate, 10 seconds after joining. Where:
   - `src/Crateris.Core/Net/LobbyList.cs` (a listed game, and asking for the list), `LobbyHost.cs` (`List`, `Listing`), `Session/GameList.cs` (the list's lines, keys and words; when it's asked for) in `JoinScreen.cs` (`JoinState.List`), `Session/HostRoster.cs` (who's known, kicked and banned, for both kinds of host), `HostScreen.cs`; `GameListDrawing.cs`; in the game `MainLobby.cs` and `MainMenuFlow.cs`.
   - Read so: without a service to ask, Join opens the join screen as before. The game lit going from the list, the light goes to Refresh, never on to another game. A name is one the player chose if it's typed, in Setup, or from `--name`; the system's user name isn't. A melee's host has every command but `/allow`.
   - Tests: `GameListTests`, `HostScreenTests`, `LobbyTests`, `MeleeGuestTests`, `CommandTests`, the service's own; `tools/test_codes.py`'s `list` (advertised, joined from the menu with a password, gone with its host).
7. **`/set` (S to M).** Built (2026-12-31), with the four settings above. `Session/HostSetting.cs` (a setting: its values, what's offered, what it answers), `HostScreen.Settings` (advertise and the password, the screen's two choices), `HostSession.Settings` and `MeleeHost.Settings` (the players; the day in a story game alone), `ChatCommands` (`SettingWord`, `ValueWord`). Fewer players than there are puts no one out: one with a ship who comes back while the host still has their old connection keeps their place, and so does everyone in the game as the host loads another; one already gone (let go after 5 s of silence, too), or whose connection died while they watched the intro, needs a free place, as anyone.
   - Read so: `players` goes from 1 to the 4 a game is made for, and fewer than there are puts no one out; `day` from 5 to 3600 whole seconds. Both are kept in the save, the other two aren't, as on the host screen. A player who never chose a name turns advertising on from the host screen, which asks for one. The input delay isn't offered: it's agreed with each guest as they join.
   - Tests: `CommandTests`, `DoorTests`, `MeleeGuestTests`; `tools/test_codes.py`'s `set`.
8. **Documents (S).** Built (2026-12-31): `docs/how-to-try/online.md`, the design's network rows, the README. Once the project's service was up (the same day) the README, `online.md`, `menus.md` and the zips' `README.txt` said that codes just work. The guide to running a service came after (the owner's, the same day): `docs/how-to-try/lobby-server.md`, with `npm run home` for one at home. Left: the next release's notes (a release needs them, and is the owner's to call).
9. **Choosing the network (S).** Built (2026-12-31; the owner's, after the fault with Docker's networks in item 4): Setup's Network page has "Network to use", Automatic or one of the computer's networks with an IPv4 address, by its name (addresses change); `--network NAME` for one run.
   - Hosting binds everything to its address: ENet's port, the STUN question, the connection to the service (which has to see the same address), the router's port (UPnP), and it's the only one friends are told. A join by a code or from the list does the same; one by an address is left to the system, which finds the way by it.
   - One that isn't there as a game is hosted or joined: any is used, and it's said. A failure it may be behind (the service or the STUN server not answering, the service seeing another address than friends would, no way to the host) says that only that one is used.
   - The router is told to lead to its address, which a computer on the home network twice (cable and Wi-Fi) would else get wrong: the system asks the router from the card it likes best. A router that opens ports only for the address that asks then refuses, and that's said.
   - Not done: sending past the system's routes (on Linux it needs a socket option ENet doesn't give). Bound to the cable with a VPN that takes everything, there's no code, and why is said.
   - `NetworkUse` and `NetworkCard` (which is used), `SetupLine.Card`, `Main.Network`; `test_codes.py`'s `network-chosen` and `two-cards`.
   - Reviewed: eight findings (the router's port led to the wrong card, above; the rest what's said, and when), two, then only the tests' and the plan's words.
10. **The world's rules in `/set` (S to M).** Built (2027-01-01, the owner: "all the `/set` commands"): `encounters`, `groups`, `journey`, `portal`, `arena`, `reach`, and two with parts, `kit` (a new escort's) and `caps` (what an escort may buy), in a story game. `HostSession.Settings.cs` (the settings), `HostSetting.Decimal` and `HostSetting.Group` (a setting with parts, `/set kit crew 30`), `GameWorld.Change` (checks all of the settings, and passes the two that are kept elsewhere on: the cap on groups, and the caps of an outfitting screen that is open).
   - The Talking Pet's journey was a constant and is now a setting (`GameSettings.JourneyDays`). The save stays version 22: a save without it has the 5 days.
   - A save may hold more groups than its cap, as the host can lower the cap with the groups there. Before, such a save was refused.
   - A change applies to a journey under way, whose captain's log is spread over its length (entries already shown stay), but not to a battle or a portal that is already closing. A ship that a longer `reach` takes in doesn't join a battle, stop at a wreck or take a container's devices by it: it has to fly out and come back. One that was already waiting inside still joins, unless the longer reach puts a wreck in the same place: then the ship's player is asked what to go to, the battle among the choices.
   - `/set` alone lists the settings' names and values in a few lines, because the chat shows only ten messages; `/set NAME`, or `/set kit PART`, says what one is.
   - Not offered: the input delay (agreed with each guest as they join), the most objects in a battle (a technical limit), and a new escort's name (its player can change it).
   - Tests: `WorldSettingTests`, `CommandTests`, `DoorTests`, `StarbaseTests`, `HyperEncounterTests`, `HypnosisJourneyTests`, `WorldBattleTests`, `QuasiSpaceTests`, `ShipDevicesTests`.

## The trial's results (item 1, 2026-12-30)

Between the owner's desktop behind their home router and a laptop on a phone's hotspot (mobile data), with a small Godot 4.7.2 program doing what "How it works" says; the addresses were swapped over ssh, and the router wasn't asked to open a port.

| Run | Host behind the router | Host on the phone |
| --- | --- | --- |
| Hole punching, the guest joining at once | In on the first try, 0.12 s | In on the first try, 0.07 s |
| The same without the host's punching packets | Never in, 3 tries of 4 s | Never in, 3 tries of 4 s |
| The host waiting 10 minutes first, a keepalive every 20 s | In, 0.05 s | In, 0.08 s |
| The host waiting 10 minutes first, no keepalive | In, 0.06 s | In, 0.09 s |

- **ENet takes the port STUN used**, once the STUN socket is closed, as host (`CreateServer`) and as guest (`localPort`).
- **The traffic** (200 bytes 24 times a second each way, 15 or 20 s a run): 1 of 2,418 packets lost; the round trip 48 to 49 ms in the middle, 95% under 76 to 90 ms but for one run's 214.
- **Both networks were of the easy kind:** each kept the game's port number, and gave two STUN servers the same address. So it says nothing of networks that give each destination another port, where the plan has the join fail and say so.
- **The keepalive wasn't shown to be needed here:** the guest got in after 10 minutes without it. Either the opening lasted, or the punching packets made it again on the same port; the trial can't tell which. It stays in the plan for routers that wouldn't.
- **Not tried:** whether an opening itself stays alive for 10 minutes (above), two home routers (item 4's stop, with friends, does that), IPv6, a host's router restarting.

## Questions for the owner

Answered (2026-12-30): the host chooses whether to advertise and whether to set a password, which replaces the host saying yes to each stranger; the host kicks and bans from the chat; the owner has a Cloudflare account; the service's address is a setting; the list shows a ping; and advertising doesn't wait for the UQM community and a lawyer to be asked (question 5), which stay in `design.md`'s open items.

1. **The trial (item 1).** Done, on 2026-12-30.
2. **Codes for every hosted game?** As recommended ("finish the whole feature", 2026-12-30): yes, with a setting to turn them off. It means the game contacts Cloudflare whenever you host.
3. **Bans in every game you host, and by internet address too** (for 7 days at most)? Answered: yes to both (2026-12-30).
4. **Names strangers see.** As recommended (the same): no filter or reporting to begin with, only cleaned as chat's are and kept short; whoever runs the service can hide an entry.
5. **Going public.** Answered: advertising doesn't wait.
6. **The commands in Super Melee's chat** (`chat.md`'s item 3, built). Needed only before a Super Melee can be advertised.
7. **Where a game is hosted from.** The further away the host, the more a battle lags. The list could show the host's part of the world ("Europe"), which Cloudflare tells the service. As recommended (the same): yes, the continent only, beside the ping: there's room for both, and it shows when an estimate is off.

For item 4, not before: the owner signs in to Cloudflare on this computer and says yes to the deploy. The service's address is a free `workers.dev` one, which shows the account's subdomain to anyone who looks, unless a domain is wanted. The default is built into each release, so a domain, which can be pointed elsewhere later, is the safer one if the service may ever move. The owner, 2026-12-31: the `workers.dev` address stays for now.
