# How to try it: the builds players download

`tools/build_release.py` makes a zip for Linux and one for Windows (both x86_64) that need nothing installed (but on Linux the ICU library, `libicu`, which most desktops have): unpack, start the game, and click Download for UQM's content the first time.

## Set up (once)

The .NET 8 SDK and the Godot 4.7.2 .NET build, as for building the game (`sudo tools/setup-toolchain.sh`), then Godot's export templates for that version:

```
python3 tools/build_release.py --get-templates
```

This downloads 1.2 GB, checks it against Godot's published SHA-512, keeps only the four files the builds use (about 360 MB, in Godot's `export_templates` folder), and goes on to make the builds. If you have `Godot_v4.7.2-stable_mono_export_templates.tpz` already, name it after `--get-templates` (only its checksum is then fetched). The first build also downloads the .NET runtimes for Linux and Windows from NuGet.

Both builds are made on Linux; on Windows the script only checks one (`--check`, below).

## Make the builds

```
CRATERIS_CONTENT=~/Downloads/uqm-0.8.0-content.uqm python3 tools/build_release.py --version 0.1
```

The zips go into `dist/` (not in the repository): `crateris-0.1-linux-x86_64.zip` and `crateris-0.1-windows-x86_64.zip`. Without `--version` they carry the commit's short hash. `--only linux` or `--only windows` makes one, `--out DIR` puts them elsewhere (in a folder whose path has none of `% ; , ' "`, which .NET trips on; nor may the repository's have `% ; , = "`).

Each holds one folder, `Crateris`: the game (`Crateris.x86_64` or `Crateris.exe`, and `Crateris.pck`), its C# code with the .NET runtime (`data_Crateris.Game_...`), the game's own data (`data/`), `README.txt` for players, `COPYING.txt`, and the licenses of Godot and .NET (`licenses/`). UQM's content is never in it.

`README.txt` names the commit as the build's source, which the GPL asks for. So **commit and push before making a build to give out**; the script warns if you haven't.

## What it checks

Each zip is unpacked into a scratch folder and started there, with no window, no .NET or Godot on the path and a user folder of its own. It must find its data and say the content is missing; then, with `CRATERIS_CONTENT` set, it must host a game. A build that fails isn't put in `dist/`, nor is one that holds UQM's content or whose code names a folder of this computer. The Windows build is only started with `--wine`, which needs Wine and about 1.2 GB of disk while it runs. Wine isn't Windows, so try the zip on a Windows computer before giving it out.

`python3 tools/build_release.py --check ZIP` checks a zip made earlier in the same way and builds nothing. It runs on Windows too (`python` there), for the Windows zip.

What the script can't see is the window, the sound, the download on first start and joining over a network. Try those by hand:

1. Unpack the zip somewhere outside the repository and start the game from the file manager.
2. The title and main menu come up, or the content screen if this computer has no content yet. A build uses the same user folder as the game run from the repository, so your saves, settings and content are shared.
3. New Game, Host; then join from another computer with the same version.

## On GitHub, and a release

`.github/workflows/builds.yml` does all this on GitHub: it makes both zips, starts the Linux one, then starts the Windows one on a Windows computer, without a window. It runs when a push to `main` changes the game or how it's built (or by hand, from the repository's Actions page: *Builds*, *Run workflow*). The zips are kept for two weeks with the run, for those logged in to GitHub.

To release a version:

1. Write its notes, `docs/releases/vVERSION.md` (such as `v0.1.0-alpha.1.md`), commit and push them.
2. Tag that commit and push the tag: `git tag v0.1.0-alpha.1 && git push origin v0.1.0-alpha.1`.

If both builds pass, the release appears with the zips and the notes on the repository's [Releases page](https://github.com/maudrid/Attack-on-Crateris/releases). A version with a dash in it (`-alpha.1`) is marked as a pre-release. If something fails, nothing is released: fix it and release the next version.

## If it doesn't start

- **Nothing happens on Linux:** start it from a terminal. "Couldn't find a valid ICU package" means `libicu` isn't installed.
- **"The game's own data (...) couldn't be read":** `data/` isn't beside the executable. Unpack the whole zip and keep its files together. An export made from Godot's editor lacks `data/`; use the script.
- **Windows says it protected your PC:** the game isn't signed. More info, then Run anyway.
- **Relative paths on the command line** (`--save`, `--content` and the like) count from the game's own folder in a build, not from the terminal's: give whole paths.
