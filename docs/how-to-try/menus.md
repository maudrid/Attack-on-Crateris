# How to try it: stage 6a, the menus

Stage 6a brings UQM's menus: the save slots, the save/load screen, the game menu, loading into a running game, the main menu, joining from it, Setup and the in-game Settings. The plan, with every decision, is `docs/plans/stage-6.md`. `docs/differences.md` lists what differs from UQM (rows 101 to 111, and 12, 13, 16 and 46 for the pause, the saves, quitting and the starbase).

All of it is built: the save slots and their summaries (item 1), the save/load screen (item 2), the game menu that opens it (item 3), loading into a running game (item 4), the main menu with the program's flow (item 5), its join and host screens (item 6), Setup with the settings file (item 7), the game menu's Settings, renaming the captain and the flagship (item 8), and the docs (item 9). What this stage leaves for later stages is listed near the end of this page.

**The keys at a glance:**

- **At the main menu:** Up, Down, Enter and Esc.
- **In a game,** Esc opens the flight or orbit menu. Its Game menu entry (third in hyperspace and a system, fourth in orbit) opens the game menu. So do the third choice on the host's encounter screen and the starbase's Save/Load.
- **F10** asks "Really Quit?" anywhere in a game, **F11** toggles fullscreen, and **F1** opens the about screen.
- **P** (or Pause) is the host's pause, **T** writes to the other players ([chat](chat.md)), and **G** opens the giving screen.
- **The flight and battle keys** can be changed in Setup. So can a second player's keys for Super Melee (**W S A D**, **V** the weapon, **B** the special).

## Set up

As for the content stage (`docs/how-to-try/content-stage.md`):

```
dotnet build game/Crateris.Game.csproj
godot --headless --import --path game
```

## Run the tests

```
CRATERIS_CONTENT=~/Downloads/uqm-0.8.0-content.uqm python3 tools/run_tests.py   # every topic
CRATERIS_CONTENT=~/Downloads/uqm-0.8.0-content.uqm python3 tools/test_network.py
```

What the tests cover:

- **The save/load screen.** Its drawing is checked call for call against UQM's own, in `SaveScreenDrawingTests` (topic `drawing`). The reference, `tests/golden/gameopt-screens.json`, was made by running UQM's `PickGame` and recording each drawing call; `python3 tools/extract/golden_uqm.py --uqm ../uqm-0.8.0/sc2 --content PATH --only gameopt` records it again. The screen's keys are in `SaveScreenTests`, `TextEntryTests`, `SaveScreenKeysTests` and `SaveScreenScriptTests` (topic `world`). The network test saves to a slot of a scratch `--saves` folder from the Save screen, reads the slot's summary back, and opens the Load screen on it. It also checks that a testing start without `--saves` can't save to a slot, with or without a `--save` file.
- **The game menu.** Its keys, "Really Quit?" and the solo host's hold are in `GameMenuTests` (topic `world`), its drawing in `OrbitScreenTextTests` (topic `content`). The network test opens the game menu in each of its five places, saves from it and reads each slot's place back. It also checks that a guest's Save and Load are refused, has a guest quit, and ends a game with the host's F10.
- **The main menu.** Its model (the title, the fades, the wrap, the idle timeout, the entries, New Game's choice) is in `MainMenuTests` (topic `world`), its drawing in `MainMenuDrawingTests` (topic `content`). The network test starts with no options and drives the menu with `--menu-script`: it hosts a new game, quits it and starts another in the same process, loads a game, chooses Quit, and waits for the idle credits. It also leaves a lost game's game over with a script's Select, and lets a guest's credits run on to the guest's menu after the host's end.
- **The join and host screens.** Their models are in `JoinScreenTests` and `HostScreenTests` (topic `world`, with the main menu's part in `MainMenuTests`), their drawing in `JoinScreenDrawingTests` (topic `content`). In the network test a fifth player joins a full game from the join screen, sees the refusal there, and returns to the menu with Select. Guest Z, whose version doesn't match, ends at its menu with a message about the mismatch. Each game hosted from the menu shows the host screen first.
- **The settings and Setup.** The settings file, a bad file and the key mapping are in `ClientSettingsTests`; Setup's keys and drawing are in `SetupScreenTests` (topic `world`, with the main menu's part in `MainMenuTests`). Every network test run has a settings file of its own (`--settings`). One run changes the keys, name, port and UPnP in Setup and then hosts on that port. Another hosts with that file and `--port`, `--name` and `--no-upnp`, which leave the file unchanged. The join screen's Connect saves the address and port.
- **The in-game Settings.** The menu, naming through `PlayerSession`, the host's acceptance and refusals, and a guest's rename reaching another client in full and delta snapshots are in `SettingsMenuTests` (topic `world`). The starbase's drawing of the new names is in `StarbaseTests`, the Settings menu's drawing in `OrbitScreenTextTests`. In the network test guest G names its captain in hyperspace through the Settings, and the name is checked in the host's log and save.

## The save/load screen (item 2)

Use a separate folder for the saves (`--saves DIR`), so that the game's own folder isn't touched:

```
godot --path game -- --host --skip-intro --start-docked --saves /tmp/crateris-saves --save-screen save
```

The Save screen opens over the space window after 48 frames (2 s). It lists the 50 slots, 5 a page, with the cursor on slot 0 (or, later in the same run of the program, on the slot you last used). Beside the list is the summary of the slot under the cursor, as UQM draws it: the status area, the devices, the cargo, the lander, the resource units, the credits, the date and the place.

- **Up and Down** move by one slot, wrapping between 0 and 49; **Left**, **Right**, **PageUp** and **PageDown** move by five, as in UQM.
- **Enter** (or **Space**) on a slot lets you name it in place: the line shows the game's date and the slot's old name, with the cursor after it. Type the name. It can have up to 63 bytes and be no wider than the line's box; a character that doesn't fit is refused. **Backspace**, **Delete**, **Home**, **End**, **Left** and **Right** edit it; **Up**, **Down**, **PageUp** and **PageDown** step a character through UQM's joystick alphabet. **Enter** saves: "Saving . . ." shows, the game is written to `slot-NN.json` in the saves' folder, and the screen closes. **Esc** discards the name and goes back to the list.
- **Esc** (or **Backspace**) in the list closes the screen.

Open it with `--save-screen load` for the Load screen. An empty slot can't be loaded (nothing happens). The autosaves in the folder are the first rows of the list, right above slot 0: A1 to A3, the newest first, called "Autosave".

- **Where the cursor starts:** on the slot you last used. If that was an autosave, the cursor starts on the autosave of the same game, wherever it is in the list by then. If you haven't used a slot since the program started, or that autosave is gone, the cursor starts at the top of the list (A1, the newest autosave).
- **Loading:** picking a save shows "Loading . . ." and loads the save into the running game (item 4, below). If the save can't be loaded (for example, its file has been damaged, or replaced by another version's save, since the list was read), you're back at the list with a notice of the reason, and the running game is unchanged.

A testing start (`--start-docked` here) without `--saves` can't save to a slot, even with a `--save` file (only the autosave goes to that file). If you try, the screen shows "Unable to save game!" until you press a key, then the list again.

In a headless run, `--save-screen-keys` supplies the keys, one a frame. For instance:

```
godot --headless --path game -- --host --no-lobby --skip-intro --start-docked --saves /tmp/crateris-saves \
  --save-screen save:30 --save-screen-keys "down,down,select,type:My first save,select" --quit-after 120
```

This saves to slot 2 under the name "My first save" (the log says so; `slot-02.json`'s `summary` holds the name). The keys are `up`, `down`, `left`, `right`, `pageup`, `pagedown`, `select`, `cancel`, `escape`, `home`, `end`, `delete`, `backspace` and `type:TEXT`.

Only the host can open this screen (a guest's game menu refuses it). When `--save-screen` opened it, the game runs on while it's open, but the host's ship ignores the keys. When a solo host opens it from the game menu, the game waits (see below).

## The game menu (item 3)

```
godot --path game -- --host --skip-intro --start-at 1752:1450 --saves /tmp/crateris-saves
```

Press **Esc** for the hyperspace menu, **Down** twice to Game menu and **Enter**. UQM's game menu opens over it, with Save, Load, Quit, Settings and Exit, and the cursor on Save. Up and Down, or Left and Right, move through the entries; **Esc** or Exit closes the menu. It opens the same way from the system menu, from the orbit menu (its fourth entry), from the host's encounter screen (its third choice, below Hail and Attack) and from Save/Load in the starbase's outfitting or shipyard (`--start-docked`).

- **Save** opens the Save screen (item 2). Once you've saved, the game menu closes and you're back at the menu or screen you opened it from. **Load** opens the Load screen, whether or not guests are in the game. Loading a save closes the game menu too (item 4, below).
- **Settings** opens the in-game Settings over the game menu (item 8, below). When you leave them, the cursor is back on Settings.
- **Quit** asks "Really Quit?" with No lit: **Left** and **Right** choose, **Enter** answers, **Esc** is No. Yes ends the game and returns to the main menu (since item 5, below). The host's game writes its autosave and disconnects the guests; a guest only leaves the game. **F10** opens the same question anywhere, with or without a menu open, except while you're typing a name (in the Settings or on the save screen) or the about screen is open.

While a host who is alone in the game has the menu, its Save or Load screen or "Really Quit?" open, the game waits (the status line says so). With a guest in the game, even one who is still watching the intro, the game runs on; a guest who joins ends the wait. Join as a guest (`--join 127.0.0.1`) and open the game menu there: its Save and Load show a message that only the host saves and loads.

In a headless run, a `--script` can open the game menu, and `--save-screen-keys` alone supplies the keys for the screen that opens. For instance, from the orbit menu:

```
godot --headless --path game -- --host --no-lobby --skip-intro --start-orbit 82:3 --saves /tmp/crateris-saves \
  --script "none:24,down:2,down:2,down:2,select:2,select:2" --save-screen-keys "select,type:In orbit,select" --quit-after 160
```

This saves to slot 0 in Earth's orbit. A script's `f10` step opens "Really Quit?" (`f10:2,menuleft:2,select:2` quits). The host's `guests:N` step waits until the game has exactly N guests (the network test's host opens its menu once its guests have joined).

## Loading in a session (item 4)

When the host chooses Load, the save replaces the running game and the server stays open. The game doesn't ask anyone for confirmation first. To try it, save a game with a guest in it, then load it in another game with guests in:

```
godot --path game -- --host --skip-intro --start-at 1752:1450 --saves /tmp/crateris-saves
godot --path game -- --join 127.0.0.1 --name A --id guest-a --skip-intro
```

Fly A a little, save to a slot from the host's game menu and quit both (each goes back to its main menu: choose Quit there, or close the windows). Start the host again (`--start-orbit 82:3`, the same `--saves`) and join as A again. Join as a second guest too, B (`--name B --id guest-b`, without `--skip-intro`: B's first join plays the intro, and Esc ends it). Then choose Load in the host's game menu and pick the slot:

- The host's screen shows the loaded game, without the intro, and a notice, "Loaded the saved game". From then on the autosave is written under the loaded game's id (the old game's autosave isn't written again).
- A, who is in the save, sees "The host loaded a saved game." and rejoins where the save has their ship ("Welcome back").
- B, who isn't in the save, joins the loaded game as a first join. The intro plays on B's screen again (if a player is watching their intro when the host loads, it starts over), and B's escort undocks from the host's flagship when the intro ends.
- Every screen of the old game closes for everyone: a talk, a battle, a menu, the giving screen, a report. Ships in a system move on smoothly from the loaded game's frames.
- A guest who joins after the load (`--name C --id guest-c`) joins the loaded game in the usual way.

Once the game is over (lost or won), the game menu's Load does nothing. The game ends back at the main menu, where Load Game loads a save (item 5, below).

To test this in a headless run, use the game menu's Load: the host's `--script` opens the game menu and chooses Load, and `--save-screen-keys` picks the save. The Load screen opens on the newest autosave when the folder has any, so these keys reach slot 0 from the end of the list, however many autosaves are above it (slot 49, nine times five back, four up):

```
godot --headless --path game -- --host --no-lobby --skip-intro --start-orbit 82:3 --saves /tmp/crateris-saves \
  --script "guests:2,none:24,down:2,down:2,down:2,select:2,down:2,select:2" --save-screen-keys up,left,left,left,left,left,left,left,left,left,up,up,up,up,select --quit-after-join 720
```

In a guest's script, the `intro:N` step presses no keys for N frames, and then waits until the intro plays on that guest's screen. For instance, `none:120,cancel:1,intro:24,none:48,cancel:1` ends whichever intro the guest sees, the one at the first join or the one after the load.

## The main menu and the program's flow (item 5)

Start the game with no options:

```
godot --path game
```

(If the content isn't there yet, the first-run content screen comes first, as before.) The title shows for 3 seconds, or until you press a key. Then the screen goes black for half a second and UQM's main menu fades in: New Game, Load Game, Super Melee, Setup and Quit, with "v0.8.0" in the tiny font at the bottom right. The entry under the cursor is lit (it shows its lit frame; UQM's flashing comes with the visual-fidelity pass).

- **Up and Down** move the cursor, wrapping round the five entries. Left and Right do nothing except count as a key press; Esc does nothing.
- **New Game** asks "Host or join?": Left, Right, Up or Down choose, Enter answers, Esc goes back. **Host** fades out and starts a new game: first the host screen (item 6, below), then the intro (Esc ends it). **Join** opens the list of open games, or the join screen if online codes and games are turned off (both in item 6, below).
- **Load Game** fades out to the Load screen (item 2), whose list begins with the autosaves. When you pick a save, you host it: the host screen comes first, and there's no intro. Esc goes back to the menu, with the cursor on New Game.
- **Super Melee** fades out to its host screen, whose Enter opens Super Melee's setup screen (`docs/how-to-try/super-melee.md`). **Setup** opens Setup (item 7, below).
- **Quit** fades to black and ends the program without asking for confirmation. Closing the window ends the program from anywhere.
- If you leave the menu alone for 20 seconds, it waits a second more, fades to black, shows the title and plays the credits (without the out-takes; Enter or Esc ends them at once). Then the menu returns, with the cursor on New Game.

**Every game ends back at the menu**, for each player when their own game ends:

- After the game-over text: press Enter or Esc.
- After a victory: when the ending's slides and the credits have finished.
- After the game menu's Quit or F10, when you answer "Really Quit?" with Yes. If you're the host, your game writes its autosave, closes the server and disconnects the guests.
- When a guest's host has gone: the guest sees "The host closed the game." in a box over the menu. If the host refuses a `--join`, the same kind of box shows the reason (a join from the join screen shows the reason there: item 6, below).
- A guest who is watching the game over or the credits when the host leaves can watch them to the end, and then returns to the menu.

If you press a mouse button on the menu, a box says that the mouse isn't supported, as in UQM; Enter or Space closes it.

A new game or a load from the menu starts afresh in the same program. To try it, host a new game, end the intro, and press F10, Left and Enter; at the menu choose Load Game and pick the autosave (A1) to carry on.

The command-line options skip the menu and start as before: `--host` (alone it loads the newest autosave), `--join ADDRESS`, `--load FILE`, `--save FILE`, `--melee` (Super Melee: `docs/how-to-try/super-melee.md`) and the testing options (`--start-at`, `--start-orbit` and so on). The game they start still ends at the menu.

In a headless run started with no options, scripts supply the keys:

- `--menu-script` supplies the menu's keys, one in each frame in which the menu takes keys: `up`, `down`, `left`, `right`, `select`, `cancel`, `key` for any key, `wait:N` for N frames. The script carries on where it left off at each return to the menu.
- `--script` drives each game that the run starts, from the script's beginning each time.
- `--save-screen-keys` drives the Load screen.

A headless run (or one with `--report`) ends when it is at the menu and `--menu-script` has no keys left, or at the menu's Load screen and `--save-screen-keys` has none left. Its exit code is the last game's (1 after a failure). A windowed `--quit-after` run continues to its frame limit, with the same exit code. Use a scratch folder for the saves and the user folder:

```
XDG_DATA_HOME=/tmp/crateris-xdg godot --headless --path game -- --no-lobby --saves /tmp/crateris-saves --skip-intro \
  --menu-script "key,select,select,select,down,select,select,up,select" --save-screen-keys "select" \
  --script "none:48,f10:1,menuleft:1,select:1" --quit-after 2400
```

This hosts a new game from the menu (a `select` closes the host screen, item 6), quits it back to the menu, loads its autosave from Load Game (another `select` closes that host screen), quits that game too and ends with Quit. `--credits-speed N` runs the credits N times as fast. It is for testing: with it, the network test's guest watches its credits run on after the host's end.

## The join and host screens (item 6)

**Join.** At the main menu choose New Game, then Join. You first see the list of open games (*The open games*, below), which comes from the public lobby server, or from your own if you've set one (Setup's Network page, or `--lobby ADDRESS`). "Enter a code or an address" in the list opens the join screen. If online codes and games are off (in Setup, or with `--no-lobby`), the join screen opens at once.

The join screen opens over the menu, in the look of UQM's Super Melee network dialog. Its lines are "Code or address" (the game's code or its host's address), Port, Name, "Connect to remote host" and "Cancel". When you first open it, they contain:

- **Code or address:** what you used for your last join (kept in the settings, item 7).
- **Port:** the `--port` option if you gave it, otherwise the port in the settings, 24642 by default.
- **Name:** the `--name` option if you gave it, otherwise the name in Setup, or else your system's user name.

After that, the lines keep what you last typed each time you open the screen. The keys and lines work like this:

- **Up and Down** move between the lines, wrapping. **Enter** on one of the first three lets you type in it: the text gets a lit box and a cursor at its end. Backspace, Delete, Home, End, Left and Right edit the text; Enter keeps it, and Esc restores what was there before. A line holds up to 48 bytes, the first one 217; a text too long for its box scrolls.
- **A code** is six letters and numbers (`K7M 2QX`; small letters, a space or a `-` don't matter). If the host uses a lobby server other than the public one, its address follows after an `@` (`K7M 2QX@lobby.example.org`). A code doesn't use the Port line. If the code's lobby server is neither the public one nor the one in your Setup, the game asks you before it connects to that server. `docs/plans/online-lobby.md` describes how codes work, and [hosting your own lobby server](lobby-server.md) how to run a lobby server.
- The first line also accepts `ADDRESS` or `ADDRESS:PORT` (an IPv6 address bare, or `[ADDRESS]:PORT`); a port given there replaces the Port line's.
- **Connect to remote host** checks what you typed (an address, a port from 1 to 65535, a name) and shows any problem in a box (Enter or Esc goes back). Then "Connecting to ADDRESS:PORT..." shows with "Press Esc to cancel.": Esc gives up the connection and returns to the lines. When the host accepts you, the screen closes at once and the game shows (with the intro first, if it's your first time in that game).
- If the join is refused or fails, a box on the join screen shows the reason: the game is full (with the host's number of players), the versions don't match, the player is already connected, the game is over, the name isn't allowed, or the host can't be reached or has gone. Enter or Esc goes back to the main menu, or to the list of open games.
- **Cancel**, or Esc on the lines, also goes back to the main menu or the list.

A name longer than a line holds (`--name` takes up to 64 characters) is shown cut, but the host receives it whole unless you change the line. Connect saves the name you typed in the settings, with the address and port (item 7), so the game uses it from then on. `--join ADDRESS[:PORT]` still joins at once, skipping the menu.

**The open games.** For each game the list shows its host's name, what's played (a story game with its year, or Super Melee), how many players there are, a rough ping and where the host is. A `*` marks a game with a password. A dimmed game is full or runs another version, and a line of text says which when you move the light to it. The games you can join come first and the dimmed ones last, each group with the nearest first, six to a page.

- **Up, Down, Page Up and Page Down** move the light; **Enter** joins the lit game. If the game has a password, you type it first. If the join is refused, a box shows the reason, and then you're back at the list. **Your name** is what the other players will see.
- The game requests the list again every 15 seconds, and at once when you choose **Refresh**. It stops after two minutes without a key press. If the lit game disappears from the list, the light goes to Refresh, so that you never join another game by mistake.
- If you use your own lobby server, its address is shown under the title. A lobby server run on a home computer ([how](lobby-server.md#at-home)) has no information about where anyone is, so pings and places are shown as `?`.

**Host.** Whenever you host from the main menu (New Game's Host, a save picked on Load Game, or Super Melee), the same host screen shows over black before the game. It has:

- **The game's code,** from the public lobby server, or from your own if you've set one (Setup's Network page, or `--lobby ADDRESS`; `--no-lobby` turns codes off for a run).
- **On your network:** up to three of this computer's addresses, which friends on your network use to join (`ADDRESS:PORT`).
- **On the internet:** the address that friends on the internet use to join, once the router has opened the port (UPnP). If there is none, the screen gives the reason: no router answered, the router refused, or the router's own address isn't on the internet. With `--no-upnp` it says that UPnP is off.
- **Notes under Play:** for example the port to forward by hand, why there's no code, or a warning that a code may no longer work.

You can choose:

- **Advertise** (Up from Play twice, Left and Right for No or Yes) puts your game in the list of open games once you choose Play. Anyone can then see it, and join it if it has no password. Advertising needs a code. If you've never chosen a name, the screen asks you for the one that others will see. The lines under Play explain what your two choices mean. Advertise is at No each time you host.
- **Password** (Up from Play, Enter to type in it): everyone who joins has to enter it, whether they join by code, by address or from the list. It needs at least 8 characters; leave it empty for no password. The password is readable while its line is lit, and shown as stars otherwise. It is empty each time you host.
- **Play** (Enter) lets friends in. The game has already started underneath, but a friend who joins before you choose Play sees "Waiting for the host to start..." and gets in automatically afterwards. While you're alone, the world waits, as under the game menu, and a new game's intro plays once the screen closes. Esc only moves the light to Play.
- **During the game** you can open the host screen again. In a story game choose **hosting** in the game menu's Settings (only the host has it); in Super Melee choose **Net...**, above Quit. The button is then "Back to the game", and Esc leaves the password as it was. A new password applies to those who join from then on.

`--host` skips the menu and the host screen; the status line shows the same information as before. `--password WORD` sets the game's password, and `--advertise` puts the game in the list (this needs a name you chose: `--name`, or one kept in the settings). Both work with `--melee` too.

**Joining a game with a password:** you type the password in a box on the join screen. If it's wrong, the box tells you so and keeps what you typed. With `--join`, give the password with `--password WORD`.

**Nobody else can take your ship:** the game makes a key for your player id (in `keys/`, beside the settings), and your ship in a host's save belongs to that key. If you join from another computer, or join a game saved before keys existed, you wait while a message in the chat asks the host to approve you. Meanwhile your screen shows your key's sign, twelve letters and numbers that identify the key. Send the sign to the host, who then types `/allow NAME SIGN` to let you have your ship. A stranger who knows only your id can't get it.

To try it, start the program twice, one copy to host from its menu and one to join from its join screen:

```
godot --path game -- --port 24901
godot --path game -- --port 24901 --name Gus
```

In the first copy choose New Game, Host, read the host screen and press Enter. In the second choose New Game, Join, Enter a code or an address, type `127.0.0.1` in "Code or address" and choose Connect to remote host. To see a refusal on the join screen ("That player is already connected."), start a third copy with the same `--name` and `--id` as the second (`--id guest-g` on both).

In a headless run, `--menu-script` supplies the join screen's keys too. For the text entries it also has `pageup`, `pagedown`, `home`, `end`, `delete`, `backspace` and `type:TEXT` (TEXT's characters, one a frame). While the join screen connects, the script waits for the host's answer, unless its next step is `cancel`, which gives up the connection (a `wait:N` before it still counts its frames). So `...,select,wait:30,cancel,select` connects, gives up half a second later and connects again. For instance, with a host started from the command line:

```
XDG_DATA_HOME=/tmp/crateris-xdg-h godot --headless --path game -- --host --no-upnp --no-lobby --port 24901 --skip-intro \
  --save /tmp/crateris-h.json --quit-after 600 &
XDG_DATA_HOME=/tmp/crateris-xdg-g godot --headless --path game -- --no-upnp --no-lobby --port 24901 --skip-intro --name Gus --id guest-g \
  --menu-script "key,select,right,select,select,type:127.0.0.1,select,down,down,select,backspace,backspace,type:ster,select,down,select,up,select" \
  --script "none:48,f10:1,menuleft:1,select:1" --report /tmp/crateris-g.json --quit-after 900
```

This joins as "Gster" (the name edited on the join screen), quits back to the menu and ends with Quit. With `--id host` (the host's own id) on the guest and `--menu-script "key,select,right,select,select,type:127.0.0.1,select,up,up,select,select"`, the host refuses the join, and the join screen shows the refusal. The script's last Select goes back to the menu, and the run ends there with code 1; the report's `menu.join_said` has the refusal. When a run hosts from the menu, the host screen shows, and a `select` closes it:

```
XDG_DATA_HOME=/tmp/crateris-xdg godot --headless --path game -- --no-upnp --no-lobby --port 24900 --skip-intro --saves /tmp/crateris-saves \
  --menu-script "key,select,select,select,up,select" --script "none:48,f10:1,menuleft:1,select:1" --quit-after 1200
```

This logs "The host screen: Hosting your game / Code: off (--no-lobby) / On your network: ADDRESS:24900 / On the internet: UPnP is off / Advertise: no / Password: none / Play / ..." and, as the host is alone, "The game waits while the host has the host screen up" until the script's `select`. A testing run (headless, or with `--report`) ends at the host screen if `--menu-script` has no keys left.

## Setup and the settings (item 7)

At the main menu choose **Setup**. It opens at once over the menu, with six lines: Display, Sound, Controls, Player, Network and Quit Setup. Up and Down move (wrapping), Enter opens a page, and Esc moves to Quit Setup and chooses it. When you leave Setup, the cursor is back on the menu's Setup. Each page ends with Done, which returns to the main page; Esc does the same.

- **Display**: windowed or fullscreen, the window's scale (100% to 200% of 960 by 720), and show FPS (the frame rate in the top right corner). The game fills the window, whatever its size, with black at the sides only where the window's shape differs. Left and Right move the highlight and Enter chooses it, as in UQM. **F11** toggles fullscreen anywhere, for the run only, as in UQM. Setup shows the window as it is, and if you leave Setup with a change, the window's current state is saved too. F11 alone doesn't count as a change; a Display choice made in Setup counts as long as it differs from what Setup opened with, whether or not you press F11 after it. When you leave Setup, the window is set to what the Display line shows, even if you changed nothing.
- **Sound** (stage 6c item 9): the volumes of the music, the effects and the speech (Left and Right, 5 at a time), positional sound, the 3DO music and speech. A line under them explains what the lit setting does and when you hear it. `docs/how-to-try/audio.md` has the details.
- **Controls**: thrust, down, turn left, turn right, weapon, special and escape, with three keys each (`-` is an empty one). Left and Right choose a key. Enter waits for the new key: the next one you press is taken, and removed from any control that had it. Delete clears the key. **Default keys** restores Up, Down, Left, Right, Enter Space Ctrl, Shift and Escape.
  - F1, F3, F10, F11, P, Pause, T and G are the game's own keys and are refused. So is a key whose name Godot can't read back (some layouts' letters, Ö or ß).
  - The keys apply in flight, on a planet and in battle; the menus keep their own keys.
  - Down is for picking ships in Super Melee, where thrust moves up. If your settings file was written before this control existed, Down gets the Down arrow, unless another control in the file has that key; then Down has no key until you give it one.
- **Player 2** (on the Controls page, stage 6d item 9): the name and keys of a second player at the same keyboard, for Super Melee alone. You change the keys in the same way as your own. They start as UQM's second set: W thrust, S down, A and D turn, V weapon, B special, Escape. **Default keys** on this page restores only these. A key can be in both players' sets, and then works for both; the line shows this ("(Up: player 1's too)"). If you leave the name empty, the player is called "Player 2". Done or Esc goes back to Controls.
- **Player**: the name (if empty, your system's user name) and the player id. Press Enter to type in them, as on the join screen.
- **Network**:
  - **The port** you host on, which is also the join screen's Port, and **UPnP**.
  - **Online codes and games:** with No, the game never contacts a lobby server.
  - **Lobby service:** the address of your own lobby server ([how to run one](lobby-server.md)); empty means the public lobby server. The game tests the address when you enter it, and the line shows "Works." or what's wrong. Use only a server run by someone you trust, because it sees the internet addresses of the players who use it. If the server runs on this computer, enter this computer's address on your network, as friends can't reach `localhost`.
  - **Network to use:** which of this computer's networks the game uses for hosting, and for joining by a code or from the list. Choose Automatic (any network, as the system decides) or a network that has an IPv4 address, by its name ([more](online.md#choosing-the-network)).

![Setup's Player 2 page: Down has the first player's Up as a second key](../screenshots/stage6d-setup-player2.png)

When you leave Setup, the game applies the changes and writes them to the settings file, `settings.json` in Godot's user folder (on Linux `~/.local/share/godot/app_userdata/Attack on Crateris/settings.json`; `--settings FILE` uses another, for testing). The file also keeps the player id (made at the first start; it used to be in `player-id.txt`), the join screen's last address and port, and Super Melee's last setup. The options `--name`, `--id`, `--port`, `--no-upnp`, `--lobby`, `--no-lobby`, `--network` and `--positional-sound` override the settings for one run and are never written to the file. Setup shows this beside the line ("--port 24714 holds for this run").

If the settings file can't be read (it isn't JSON, or a field is out of range), the game uses the defaults for the run. To see this, try `echo '{"port": 0}' > /tmp/crateris-bad.json` and `--settings /tmp/crateris-bad.json`:

- The log gives the reason, a box over the main menu says "The settings couldn't be read: the defaults are used. Setup says why.", and Setup shows the reason at the top.
- The game doesn't overwrite the file until you leave Setup with a change. Until then, the address and port from the join screen's Connect, and Sound and Music from the in-game Settings, are kept for the run only.
- When you do leave Setup with a change, the game keeps the bad file as `settings.json.STAMP.bad` in the same folder, and Setup stops showing the reason.

If only a key in the file is unusable (an unknown name, one of the game's own keys, a key given twice, or a key that another control has), the game leaves out that key and uses the rest of the file. The log reports it, and so does the top of Setup until Setup writes the settings. The next save writes the file without that key. A save happens when the player id is made at the first start, at a Connect, when you switch Sound or Music in the game, and when you leave Setup with a change.

In a headless run, `--menu-script` drives Setup with the same steps as the join screen, and `bind:NAME` supplies the key that a control waits for (by Godot's key names: `W`, `Kp 8`, `Ctrl`, `Space`). Set `CRATERIS_CONTENT`, because a scratch user folder has no content:

```
XDG_DATA_HOME=/tmp/crateris-xdg godot --headless --path game -- --no-lobby --settings /tmp/crateris-settings.json --saves /tmp/crateris-saves \
  --skip-intro --menu-script "key,down,down,down,select,down,down,select,select,bind:W,cancel,down,select,select,type:Tester,select,cancel,down,select,select,backspace,backspace,backspace,backspace,backspace,type:24713,select,down,left,select,cancel,cancel,down,select" \
  --report /tmp/crateris-setup.json
```

This sets thrust to W, the name to Tester, the port to 24713 and UPnP off. It logs each step ("Setup: Controls: > Thrust: W [slot 1] <  ..."), and on Quit Setup "Setup left: ..." and "Settings saved (Setup): /tmp/crateris-settings.json". Then it chooses Quit. The report's `settings` has the file, what was read and saved, and the name, id, port and UPnP that the run used. Host with that file:

```
XDG_DATA_HOME=/tmp/crateris-xdg godot --headless --path game -- --host --no-lobby --skip-intro --settings /tmp/crateris-settings.json \
  --save /tmp/crateris-setup-host.json --quit-after 48
```

This shows "Hosting on port 24713.", with Tester as the host's name. With `--port 24714 --name Cli` it hosts on 24714 as Cli, and the file stays unchanged.

## The in-game Settings (item 8)

Open the game menu (Esc, Down twice, Enter in hyperspace; or from the system or orbit menu, the host's encounter screen, or the starbase's Save/Load) and choose **Settings**, its fourth entry. UQM's Settings open in its place, with **sound**, **music**, **captain**, **flagship**, for the host **hosting** (the host screen again, item 6), and **exit menu** (UQM's PC words; there's no Cyborg). The cursor starts on sound; Up and Down (or Left and Right) move through the entries. The status message is "Enter name" while captain or flagship is lit, and "Sound ON", "Music OFF" and so on for sound and music, as in UQM. **Esc**, or Enter on exit menu, goes back to the game menu, with the cursor on Settings.

- **Enter** on sound or music turns it off or on for you alone (since stage 6c item 9: `docs/how-to-try/audio.md`).
- **Enter** on captain or flagship lets you rename it as in UQM. The box starts empty, and you type the new name (drawn in the status area's captain's or flagship's box, in UQM's colours with its cursor). A character that would make the name wider than its box (or longer than UQM's 15 bytes) isn't accepted. **Enter** keeps the name, even an empty one (as in UQM); **Esc** keeps the old name; both go back to the Settings. The arrows, Home, End, Delete and Backspace edit; Up, Down, PageUp and PageDown step through UQM's joystick alphabet at the cursor, as on the save screen.
- Your game sends the name to the host, which renames your own ship's captain or flagship wherever you are (hyperspace, a system, orbit, an encounter, the starbase). Every player sees the new name: the talks use it, and the battle's status shows it. At the starbase's outfitting or shipyard the status area's box shows the new name, and so does outfitting's title over the ship.
- You can't rename while the host has paused the game (P) or the story is paused (a time skip with no talk leaves the menus open). If you press Enter on a name then, the message strip at the foot of the window tells you that it was refused. If a pause starts while the name is on its way to the host, the host refuses it without a message, and the old name stays. A solo host can rename even though the game waits while their menu is open.
- The game menu, the Settings and the name you're typing all close, and nothing is sent, when a story talk is shown to everyone, when the ship leaves the place where you opened the game menu, or when the game ends.

F2 and F3 no longer rename at the starbase: UQM renames only through the Settings, so the port does too (F2 can be bound in Setup's Controls; F3 shows the debug text).

In a headless run, a `--script` step `type:TEXT` types into the name that is open in the Settings (TEXT can't contain commas or colons), and `select` keeps the name. For instance, a guest names its captain in hyperspace:

```
godot --headless --path game -- --join 127.0.0.1 --name G --id guest-g --skip-intro \
  --script "none:96,cancel:2,down:2,down:2,select:2,down:2,down:2,down:2,select:2,down:2,down:2,select:2,type:Gee,select:2,cancel:2,cancel:2" --quit-after 400
```

This logs `Naming the captain` and `The captain renamed "Gee"`, and the host logs `guest-g renamed: captain "Gee"`.

## Left for later

- **Sound:** the main menu's music fade is silent for now (the content has no `music.mainmenu`).
- **The look:** Setup is a plain panel, drawn like the content screens (row 110); its look is left for the visual-fidelity pass.

## Decided by the owner

- **Starmap** in the flight and orbit menus opens the star map (since stage 6b item 7: `docs/how-to-try/star-map.md`). The map uses UQM's `menu.key` keys, while these menus also accept Space as Select. The owner kept this difference on 2026-12-22 (`differences.md` row 130).
- **Empty names:** if you keep an empty name in the Settings, it stays empty, as in UQM's text entry. The owner kept this on 2026-12-19 (the stage 6 plan's item 8, reading (fb)).

## Super Melee

The main menu's **Super Melee** came with stage 6d and has a page of its own: `docs/how-to-try/super-melee.md` (starting one alone, two at one keyboard, with friends, the keys, the teams and their files, and the testing options).
