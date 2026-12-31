# How to try it: the builds players download

`tools/build_release.py` makes a zip for Linux and one for Windows (both x86_64). Players don't have to install anything else, except the ICU library on Linux (`libicu`, which most desktops have). They unpack the zip, start the game, and click Download to get UQM's content the first time.

## Set up (once)

You need the .NET 8 SDK and the Godot 4.7.2 .NET build, as for building the game (`sudo tools/setup-toolchain.sh`). Then download Godot's export templates for that version:

```
python3 tools/build_release.py --get-templates
```

This downloads 1.2 GB, checks it against Godot's published SHA-512, keeps only the four files the builds use (about 360 MB, in Godot's `export_templates` folder), and goes on to make the builds. If you have `Godot_v4.7.2-stable_mono_export_templates.tpz` already, give its path after `--get-templates` (the script then downloads only the checksum). The first build also downloads the .NET runtimes for Linux and Windows from NuGet.

The script makes both builds on Linux. On Windows it can only check a build (`--check`, below).

## Make the builds

```
CRATERIS_CONTENT=~/Downloads/uqm-0.8.0-content.uqm python3 tools/build_release.py --version 0.1
```

The zips go into `dist/` (not in the repository): `crateris-0.1-linux-x86_64.zip` and `crateris-0.1-windows-x86_64.zip`. Without `--version`, their names contain the commit's short hash. `--only linux` or `--only windows` makes only that zip, and `--out DIR` puts the zips in another folder. The path of that folder must not contain any of `% ; , ' "`, and the path of the repository must not contain any of `% ; , = "`, because .NET can't handle them.

Each zip contains one folder, `Crateris`: the game (`Crateris.x86_64` or `Crateris.exe`, and `Crateris.pck`), its C# code with the .NET runtime (`data_Crateris.Game_...`), the game's own data (`data/`), `README.txt` for players, `COPYING.txt`, and the licenses of Godot and .NET (`licenses/`). It never contains UQM's content.

`README.txt` names the commit as the build's source, which the GPL asks for. So **commit and push before making a build to give out**; the script warns if you haven't.

## What it checks

Each zip is unpacked into a scratch folder and started there, with no window, no .NET or Godot on the path and a user folder of its own. The build must find its data and report that the content is missing. Then, with `CRATERIS_CONTENT` set, it must host a game. The script doesn't put a build in `dist/` if it fails, if it contains UQM's content, or if its code contains the path of a folder on this computer. The Windows build is only started with `--wine`, which needs Wine and about 1.2 GB of disk while it runs. Wine isn't Windows, so try the zip on a Windows computer before giving it out.

`python3 tools/build_release.py --check ZIP` runs the same checks on an existing zip and builds nothing. It runs on Windows too (`python` there), for the Windows zip.

The script can't check the window, the sound, the download at the first start, or joining over a network. Test those by hand:

1. Unpack the zip somewhere outside the repository and start the game from the file manager.
2. The title and main menu come up, or the content screen if this computer has no content yet. A build uses the same user folder as the game run from the repository, so your saves, settings and content are shared.
3. New Game, Host; then join from another computer with the same version.

## On GitHub, and a release

`.github/workflows/builds.yml` does all this on GitHub. It makes both zips, starts the Linux one, and then starts the Windows one on a Windows computer, both without a window. The workflow runs when a push to `main` changes the game or the way it's built. You can also start it by hand from the repository's Actions page (*Builds*, *Run workflow*). GitHub keeps the zips with the run for two weeks, for users who are logged in.

To release a version:

1. Write its notes, `docs/releases/vVERSION.md` (such as `v0.1.0-alpha.1.md`), commit and push them.
2. Tag that commit and push the tag: `git tag v0.1.0-alpha.1 && git push origin v0.1.0-alpha.1`.

If both builds pass, the release appears with the zips and the notes on the repository's [Releases page](https://github.com/maudrid/Attack-on-Crateris/releases). A version with a dash in it (`-alpha.1`) is marked as a pre-release. If something fails, nothing is released: fix it and release the next version.

## If it doesn't start

- **Nothing happens on Linux:** start it from a terminal. "Couldn't find a valid ICU package" means `libicu` isn't installed.
- **"The game's own data (...) couldn't be read":** the `data/` folder isn't next to the executable. Unpack the whole zip and keep its files together. An export made from Godot's editor doesn't include `data/`; use the script.
- **Windows shows that it protected your PC:** the game isn't signed. Choose More info, then Run anyway.
- **Relative paths on the command line** (`--save`, `--content` and the like) are relative to the game's own folder in a build, not to the terminal's current folder: use absolute paths.
