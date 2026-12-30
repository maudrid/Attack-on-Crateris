# The screenshots

Pictures of Attack on Crateris for the documents in `docs/how-to-try/`, all of the game as it was on 2026-12-29 (those with a guest, 2026-12-30, since the escort is smaller), whichever stage the document is about, and for the README (`readme-*`, 2026-12-30, and some of the others).

They show content from The Ur-Quan Masters (graphics, fonts and dialogue), copyright © 1992, 1993, 2002 Toys for Bob, Inc. or its respective creators. The game was created by Paul Reiche III and Fred Ford. The content, and so these pictures, are licensed under the Creative Commons Attribution-NonCommercial-ShareAlike 2.5 license (https://creativecommons.org/licenses/by-nc-sa/2.5/), not the GPL the engine is under. Attack on Crateris is not made or endorsed by them or by The Ur-Quan Masters project.

To take them again after the game's look changes:

```
dotnet build game/Crateris.Game.csproj
CRATERIS_CONTENT=... CRATERIS_VOICE=... CRATERIS_MUSIC=... python3 tools/screenshots.py
```

`--only NAME` takes those whose names start so, `--list` names them, and `--out DIR` puts them elsewhere. Look at each before committing it: a script that no longer reaches its place still takes a picture. The battles, the melees and the pictures with a guest differ a little from run to run.

`readme-landing.gif` isn't among them: it was recorded by hand, from one of four windows on a hidden display (Xvfb, `ffmpeg -f x11grab -draw_mouse 0`), and cut to five seconds at 12 frames a second. The host ran with `--start-orbit 239:1 --guests-in-orbit`, the three guests joined, and each `--script` scanned, dispatched a lander and drove it in small circles, firing (the host's began with `guests:3`, so all four landed together). Four games at once take about 2 GB of memory.
