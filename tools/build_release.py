#!/usr/bin/env python3
# Attack on Crateris: make the builds players download.
#
# Copyright (C) 2026 Attack on Crateris contributors.
#
# This program is free software; you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation; either version 2 of the License, or
# (at your option) any later version.
"""Make the Linux and Windows builds, each a zip to unpack and play.

    python3 tools/build_release.py                      both, into dist/
    python3 tools/build_release.py --only windows       just that one
    python3 tools/build_release.py --version 0.1        name it so (else the commit's short hash)
    python3 tools/build_release.py --get-templates      first download Godot's export templates (1.2 GB, once)
    python3 tools/build_release.py --get-templates TPZ  or take them from a file you have (its checksum is still fetched)
    python3 tools/build_release.py --wine               also start the Windows build, under Wine
    python3 tools/build_release.py --check ZIP          build nothing: check a zip made earlier (on Windows, its own)

Runs on Linux and makes both; only --check runs on Windows too. It needs the .NET 8 SDK, the Godot .NET build
(GODOT names it; godot-mono if unset, else godot) and that version's .NET
export templates, of which --get-templates installs the four files used. The
first build downloads the .NET runtimes for both systems from NuGet.

A zip holds one folder: the game, the .NET runtime, data/, a README.txt for
players, COPYING and the licenses of Godot and .NET. It never holds UQM's
content: the game downloads that itself on its first start.

Each build is then unpacked into a scratch folder (inside the output one) and started there, without
a window and with a scratch user folder, to see that it runs by itself
(the Windows one only with --wine). With CRATERIS_CONTENT set (the UQM content
package or its folder) it hosts a game for a moment; without, it can only be
seen to find its own data and ask for the content.
"""
import argparse
import hashlib
import http.client
import json
import os
import re
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.request
import zipfile
from concurrent.futures import ThreadPoolExecutor, wait

ROOT = os.path.dirname(os.path.dirname(os.path.realpath(__file__)))   # not through a link: the compiler names the real place
GAME = os.path.join(ROOT, "game")
SOURCE = "https://github.com/maudrid/Attack-on-Crateris"
DOWNLOADS = "https://github.com/godotengine/godot-builds/releases/download"
CONTENT = "uqm-0.8.0-content.uqm"
MAPPED = "/crateris"   # what the assemblies call the repository's folder
ON_WINDOWS = os.name == "nt"
ENDINGS = [getattr(signal, name) for name in ("SIGINT", "SIGTERM", "SIGHUP") if hasattr(signal, name)]   # Windows has no SIGHUP
STOPPED = threading.Event()   # the script was told to stop
NO_CONTENT = 3   # the game's exit code without the content package (docs/how-to-try/content-stage.md)

# preset: its name in game/export_presets.cfg; runtime: .NET's name for the system; templates: those Godot asks for
BUILDS = {
    "linux": dict(preset="Linux", executable="Crateris.x86_64", runtime="linux-x64",
                  templates=["linux_debug.x86_64", "linux_release.x86_64"]),
    "windows": dict(preset="Windows", executable="Crateris.exe", runtime="win-x64",
                    templates=["windows_debug_x86_64.exe", "windows_release_x86_64.exe"]),
}

README = """Attack on Crateris {version}

A free engine for drop-in co-op play of The Ur-Quan Masters content, for up
to 4 players. In development.

Attack on Crateris is not The Ur-Quan Masters and is not made or endorsed by
Toys for Bob, Paul Reiche III, Fred Ford or The Ur-Quan Masters project. It
is compatible with The Ur-Quan Masters 0.8.0 content, which the game
downloads separately on first run.

START

{start}

The first time, click Download: the game downloads The Ur-Quan Masters'
official content (11.5 MB) and stores it. Keep everything in this folder
together; the game needs the files beside it.

PLAY WITH FRIENDS

Everyone needs the same version of the game.

One player hosts: New Game, then Host. The host screen shows a code to give
the others. They choose New Game, then Join, then "Enter a code or an
address", and enter it. A host can also put the game in the list of open
games that Join shows, with or without a password.

Codes and the list need a lobby server. A public one, hosted by the
maintainers, is used by default. It only introduces players to each other;
the game itself runs directly between your computers. The server sees the
internet address and rough location of the host for as long as the game is
hosted, and of anyone who opens the list or joins, while they do. In Setup,
Network you can turn it off, or enter the address of a server of your own.
How to host one:
{guide}

Without a code, the others enter the address and port that the host
screen shows.
Over the internet, the host's router must then let UDP port {port} through.
The game requests this from the router (UPnP), and the host screen shows
whether it worked. If it didn't, forward the port by hand. If the screen
shows no address for friends on the internet, give them your public one (a
"what is my IP" website shows it): the address for friends on your network
only works there.

KEYS

Arrows turn and thrust, Enter selects, Space fires, Shift is the special
weapon, Esc opens the menu or goes back (in a battle it retreats, where
that's allowed). T opens the chat, G gives something to another player, and P
pauses the game (the host). F1 shows more keys, F11 is fullscreen, F10 quits.

LICENSE

The game is free software under the GNU General Public License, version 2 or
(at your option) any later version: see COPYING.txt. Its source code, for
this very build:
{source}
It is built with Godot and .NET, whose licenses are in the licenses folder.
The Ur-Quan Masters content is under CC BY-NC-SA 2.5 and isn't included.
"""
START = {
    "linux": "Run {executable}: double-click it, or ./{executable} in a terminal.\n"
             "If nothing happens, your system may lack the ICU library: install libicu\n"
             "with its package manager.",
    "windows": "Run {executable}. Unpack the zip first: the game doesn't start from inside it.\n"
               "Windows may say it protected your PC, as the game isn't signed: choose More\n"
               "info, then Run anyway. If its firewall asks, allow the game, or friends\n"
               "can't join.",
}

LICENSES_SCRIPT = """extends SceneTree
func _init():
    var out = FileAccess.open(OS.get_cmdline_user_args()[0], FileAccess.WRITE)
    out.store_string(Engine.get_license_text() + "\\n\\nGodot includes these components:\\n")
    for component in Engine.get_copyright_info():
        out.store_string("\\n" + component.name + "\\n")
        for part in component.parts:
            for line in part.copyright:
                out.store_string("    Copyright " + line + "\\n")
            out.store_string("    License: " + part.license + "\\n")
    var licenses = Engine.get_license_info()
    for name in licenses:
        out.store_string("\\n\\n" + name + "\\n\\n" + licenses[name] + "\\n")
    out.close()
    quit()
"""


def stop(*_):
    """Ctrl-C, a kill or a closed terminal: ends what the script started, then the script, its scratch folders removed."""
    for ending in ENDINGS:
        signal.signal(ending, signal.SIG_IGN)   # one is enough
    STOPPED.set()
    sys.exit("build_release: stopped")


class Failed(Exception):
    """The build can't be made, or doesn't work; the message says why."""


def godot():
    for name in [os.environ["GODOT"]] if os.environ.get("GODOT") else ["godot-mono", "godot"]:
        if found := shutil.which(name):
            return found
    raise Failed("Godot isn't here: set GODOT to the Godot .NET build")


def godot_version(program):
    """Such as 4.7.2.stable.mono, the name of its templates' folder."""
    said = subprocess.run([program, "--headless", "--version"], capture_output=True, text=True).stdout.strip()
    version = re.match(r"(\d+(?:\.\d+)+\.[a-z]+\d*\.mono)\.", said)
    if not version:
        raise Failed(f"{program} isn't Godot's .NET build (it says it's {said or 'nothing'}): set GODOT to one")
    return version[1]


def project_godot_version():
    with open(os.path.join(GAME, "Crateris.Game.csproj"), encoding="utf-8") as f:
        return re.search(r'Godot\.NET\.Sdk/([\d.]+)"', f.read())[1]


def templates_folder(version):
    data = os.environ.get("XDG_DATA_HOME") or os.path.expanduser("~/.local/share")
    return os.path.join(data, "godot", "export_templates", version)


def sha512(path):
    digest = hashlib.sha512()
    with open(path, "rb") as f:
        while block := f.read(1 << 20):
            digest.update(block)
    return digest.hexdigest()


def get_templates(version, tpz):
    """Installs the templates the builds use, from a templates package given or downloaded, checked either way."""
    release = version.removesuffix(".mono")   # 4.7.2.stable
    release = "-".join(release.rsplit(".", 1))
    name = f"Godot_v{release}_mono_export_templates.tpz"
    folder = templates_folder(version)
    if tpz and not os.path.isfile(tpz):
        raise Failed(f"--get-templates names {tpz}, which doesn't exist")
    os.makedirs(folder, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".downloading-", dir=folder) as scratch:   # not /tmp, which may be in memory
        with urllib.request.urlopen(f"{DOWNLOADS}/{release}/SHA512-SUMS.txt") as answer:
            sums = dict(reversed(line.split()) for line in answer.read().decode().splitlines() if line.strip())
        if not tpz:
            tpz = os.path.join(scratch, name)
            print(f"Downloading {name} (1.2 GB)...", flush=True)
            with urllib.request.urlopen(f"{DOWNLOADS}/{release}/{name}") as answer, open(tpz, "wb") as f:
                shutil.copyfileobj(answer, f, 1 << 20)
                if answer.length:   # what was still to come
                    raise Failed(f"the download of {name} was cut short: try again")
        if sha512(tpz) != sums.get(name):
            raise Failed(f"{tpz} isn't the official {name} (its SHA-512 differs)")
        with zipfile.ZipFile(tpz) as package:
            for file in ["version.txt"] + [t for build in BUILDS.values() for t in build["templates"]]:
                part = os.path.join(scratch, file)
                with package.open(f"templates/{file}") as source, open(part, "wb") as f:
                    shutil.copyfileobj(source, f)
                os.chmod(part, 0o644 if file == "version.txt" else 0o755)
                os.replace(part, os.path.join(folder, file))   # there whole or not at all
    print(f"The export templates are in {folder}")


def git(*command):
    return subprocess.run(["git", "-C", ROOT, *command], capture_output=True, text=True, check=True).stdout.strip()


def run(command, what, **options):
    """Runs a step, showing its output only if it fails. If this script is stopped, so is all the step started."""
    process = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace",
                               start_new_session=True, **options)
    try:
        said, _ = process.communicate()
    except BaseException:
        os.killpg(process.pid, signal.SIGKILL)   # Godot's dotnet too, which would go on by itself
        process.wait()
        raise
    if process.returncode:
        raise Failed(f"{what} failed (exit code {process.returncode}):\n{said[-6000:]}")
    return said


def write(path, text, windows):
    with open(path, "w", encoding="utf-8", newline="\r\n" if windows else "\n") as f:
        f.write(text)


def dotnet_licenses(folder, build, out):
    """The licenses of the .NET runtime Godot put in the build, from the NuGet package it came from."""
    deps = [os.path.join(where, f) for where, _, files in os.walk(folder) for f in files if f == "Crateris.Game.deps.json"]
    if not deps:
        raise Failed("Godot exported no C# assemblies")
    with open(deps[0], encoding="utf-8") as f:
        libraries = json.load(f)["libraries"]
    package = f"Microsoft.NETCore.App.Runtime.{build['runtime']}"
    version = next((name.split("/")[1] for name in libraries if name.startswith(f"runtimepack.{package}/")), None)
    if not version:
        raise Failed(f"the build doesn't hold the .NET runtime ({package})")
    packages = os.environ.get("NUGET_PACKAGES") or os.path.expanduser("~/.nuget/packages")
    for file in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
        shutil.copyfile(os.path.join(packages, package.lower(), version, file), os.path.join(out, f"dotnet-{file.lower()}"))


def forget_old_builds():
    """Removes what earlier exports compiled: the compiler would use it again, made with other settings or not."""
    for place in [os.path.join(GAME, ".godot", "mono", "temp", part) for part in ("bin", "obj")] + [
            os.path.join(ROOT, "src", project, part) for project in ("Crateris.Core", "Crateris.Presentation") for part in ("bin", "obj")]:
        shutil.rmtree(os.path.join(place, "ExportRelease"), ignore_errors=True)


def export(program, name, version, scratch):
    """Exports one build into a folder ready to be zipped; the folder's path."""
    build, windows = BUILDS[name], name == "windows"
    folder = os.path.join(scratch, name, "Crateris")
    os.makedirs(folder)
    # PathMap (MSBuild reads properties from the environment): the assemblies name their sources by the path in the
    # repository, not by where it is on this computer. Source Link would put that place in the debug symbols all the
    # same. The reused build servers would outlive the run. Godot has the C# code built in TMPDIR.
    env = os.environ | {"PathMap": f"{ROOT}={MAPPED}", "EnableSourceLink": "false",
                        "MSBUILDDISABLENODEREUSE": "1", "UseSharedCompilation": "false", "TMPDIR": scratch}
    said = run([program, "--headless", "--path", GAME, "--export-release", build["preset"], os.path.join(folder, build["executable"])],
               f"Exporting for {build['preset']}", env=env)
    if not os.path.exists(os.path.join(folder, build["executable"])):   # Godot can fail and still exit with 0
        raise Failed(f"Godot exported nothing for {build['preset']}:\n{said[-6000:]}")

    os.makedirs(os.path.join(folder, "data"))
    for file in sorted(os.listdir(os.path.join(ROOT, "data"))):
        if file.endswith(".json"):
            shutil.copyfile(os.path.join(ROOT, "data", file), os.path.join(folder, "data", file))
    with open(os.path.join(ROOT, "src", "Crateris.Core", "Net", "Protocol.cs"), encoding="utf-8") as f:
        port = re.search(r"const int DefaultPort = (\d+);", f.read())[1]
    write(os.path.join(folder, "README.txt"), README.format(
        version=version, port=port, source=f"{SOURCE}/tree/{git('rev-parse', 'HEAD')}",
        guide=f"{SOURCE}/blob/main/docs/how-to-try/lobby-server.md",
        start=START[name].format(executable=build["executable"])), windows)
    with open(os.path.join(ROOT, "COPYING"), encoding="utf-8") as f:
        write(os.path.join(folder, "COPYING.txt"), f.read(), windows)
    licenses = os.path.join(folder, "licenses")
    os.makedirs(licenses)
    dotnet_licenses(folder, build, licenses)
    script = os.path.join(scratch, "licenses.gd")
    write(script, LICENSES_SCRIPT, False)
    run([program, "--headless", "--path", scratch, "--script", script, "--", os.path.join(licenses, "godot.txt")],
        "Asking Godot for its licenses")
    return folder


def pack(folder, path):
    """Zips a build's folder, keeping what may be run runnable; first makes sure nothing is in it that mustn't be."""
    # Only the game's own code is searched for this computer's folders: Godot's and .NET's files name those of the
    # computers they were made on (/root, /home/runner). The debug symbols keep a path in pieces, which this can't
    # see, but the same compiler run writes the assembly, which holds it whole.
    home = os.path.expanduser("~")
    private = {f"{ROOT}/src/", f"{ROOT}/game/"} - {f"{MAPPED}/src/", f"{MAPPED}/game/"}
    private |= {f"{place}/" for place in (home, os.path.realpath(home))
                if place.strip("/").count("/")}   # one such as /root or /src is a container's: it names nobody
    for where, _, files in os.walk(folder):
        for file in files:
            if file.endswith(".uqm"):
                raise Failed(f"the build holds UQM's content ({file}), which must never be in one")
            if not re.fullmatch(r"Crateris\..*(dll|pdb|pck)", file):
                continue
            with open(os.path.join(where, file), "rb") as f:
                held = f.read()
            if file.endswith(".pck") and b".uqm" in held:
                raise Failed(f"the build holds UQM's content (in {file}), which must never be in one")
            if named := [text for text in sorted(private) if text.encode() in held or text.encode("utf-16-le") in held]:
                raise Failed(f"{file} in the build names a folder of this computer ({named[0]})")
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as package:
        for where, folders, files in os.walk(folder):
            folders.sort()
            for file in sorted(files):
                full = os.path.join(where, file)
                package.write(full, os.path.relpath(full, os.path.dirname(folder)))


def unpack(path, folder):
    with zipfile.ZipFile(path) as package:
        for entry in package.infolist():
            os.chmod(package.extract(entry, folder), entry.external_attr >> 16)


def content_package():
    given = os.environ.get("CRATERIS_CONTENT")
    if not given:
        return None
    path = os.path.join(given, CONTENT) if os.path.isdir(given) else given
    if not os.path.isfile(path):
        raise Failed(f"CRATERIS_CONTENT names {path}, which doesn't exist")
    return os.path.abspath(path)


def end_wine(prefix):
    """Ends what still runs in a Wine folder of the script's own: the server and services outlive the game."""
    ours = os.fsencode(f"WINEPREFIX={prefix}")
    for _ in range(50):
        found = False
        for pid in filter(str.isdigit, os.listdir("/proc")):
            try:
                with open(f"/proc/{pid}/environ", "rb") as f:
                    if ours in f.read().split(b"\0"):
                        os.kill(int(pid), signal.SIGKILL)
                        found = True
            except OSError:   # ended since, or someone else's
                pass
        if not found:
            return
        time.sleep(0.1)


def build_of(path):
    """Which build a zip is, by its name, and whether this computer can start it."""
    name = next((name for name in BUILDS if os.path.basename(path).endswith(f"-{name}-x86_64.zip")), None)
    if not name:
        raise Failed(f"--check: {path} isn't named as a build is (crateris-VERSION-linux-x86_64.zip or -windows-)")
    if not os.path.isfile(path):
        raise Failed(f"--check names {path}, which doesn't exist")
    if ON_WINDOWS and name != "windows":
        raise Failed(f"--check: the {name} build can't be started on Windows")
    if name == "windows" and not ON_WINDOWS and not shutil.which("wine"):
        raise Failed("--check: the Windows build needs Windows, or Wine, which isn't installed")
    return name


def check(path, name, scratch, content):
    """Starts a packed build in a folder of its own, as a player's computer would have it; what it could do."""
    wine = name == "windows" and not ON_WINDOWS
    place = os.path.join(scratch, f"check-{name}")
    unpack(path, place)
    home = os.path.join(place, "home")
    os.makedirs(home)
    command = [os.path.join(place, "Crateris", BUILDS[name]["executable"])]
    # Nothing of this computer's: no .NET or Godot on the path, none of the game's variables, no display.
    env = {"PATH": "/usr/bin:/bin", "HOME": home, "XDG_DATA_HOME": os.path.join(home, "data")}
    if ON_WINDOWS:
        system = os.environ["SystemRoot"]
        env = {"SystemRoot": system, "PATH": os.path.join(system, "System32"), "USERPROFILE": home,
               "APPDATA": home, "LOCALAPPDATA": home, "TEMP": home, "TMP": home}
    if wine:
        command.insert(0, shutil.which("wine"))
        env |= {"WINEPREFIX": os.path.join(home, "wine"), "WINEDEBUG": "-all", "WINEDLLOVERRIDES": "mshtml="}   # no Gecko; .NET needs mscoree

    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as free:   # not the game's own port: one may be running
        free.bind(("", 0))
        port = str(free.getsockname()[1])

    def at(file):
        """A file in the scratch folder as the game takes it: whole, as an exported game works in its own folder."""
        return ("Z:" if wine else "") + os.path.join(place, file)

    def play(*args):
        # Into a file: Wine's services would hold a pipe open after the game.
        with open(os.path.join(place, "said.txt"), "w+b") as out:
            process = subprocess.Popen([*command, "--headless", "--", "--host", "--no-upnp", "--no-lobby", "--id", "host", "--name", "Host",
                                        "--port", port, "--save", at("save.json"), *args],
                                       cwd=place, env=env, stdout=out, stderr=subprocess.STDOUT, start_new_session=True)
            until, late = time.monotonic() + 180, False
            while process.poll() is None and not late:
                late = STOPPED.wait(0.1) or time.monotonic() > until
            if late:
                process.kill() if ON_WINDOWS else os.killpg(process.pid, signal.SIGKILL)
                process.wait()
            out.seek(0)
            said = out.read().decode(errors="replace")
        if late:
            raise Failed(f"the {name} build " + ("was stopped" if STOPPED.is_set() else f"didn't end by itself:\n{said[-3000:]}"))
        return process.returncode, said

    try:
        code, said = play()
        if code != NO_CONTENT:
            raise Failed(f"the {name} build, without the content, ended with code {code}, not {NO_CONTENT}:\n{said[-3000:]}")
        if not content:
            return "starts and finds its data (set CRATERIS_CONTENT to have it host a game too)"
        shutil.copyfile(content, os.path.join(place, CONTENT))
        code, said = play("--content", at(CONTENT), "--report", at("report.json"), "--quit-after", "120")
        if code:
            raise Failed(f"the {name} build couldn't host a game (exit code {code}):\n{said[-3000:]}")
        with open(os.path.join(place, "report.json"), encoding="utf-8") as f:
            report = json.load(f)
        if report["mode"] != "host" or not report["snapshot"]:
            raise Failed(f"the {name} build started but hosted no game:\n{said[-3000:]}")
        return "starts and hosts a game"
    finally:
        if wine:
            end_wine(env["WINEPREFIX"])


def main():
    parser = argparse.ArgumentParser(description="Make the Linux and Windows builds.", epilog="See the top of this file.")
    parser.add_argument("--only", choices=BUILDS)
    parser.add_argument("--version")
    parser.add_argument("--out", default=os.path.join(ROOT, "dist"), type=os.path.abspath)
    parser.add_argument("--get-templates", nargs="?", const="", metavar="TPZ")
    parser.add_argument("--wine", action="store_true")
    parser.add_argument("--check", metavar="ZIP")
    args = parser.parse_args()
    if args.version and not re.fullmatch(r"[\w.+-]+", args.version):
        parser.error("--version is letters, digits, dots, pluses and dashes: it's part of the files' names")

    if args.check:
        name = build_of(args.check)
        content = content_package()
        os.makedirs(args.out, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix=".checking-", dir=args.out, ignore_cleanup_errors=True) as scratch:
            print(f"{BUILDS[name]['preset']}: {args.check}: {check(args.check, name, scratch, content)}")
        return
    if ON_WINDOWS:
        parser.error("the builds are made on Linux; on Windows this only checks one (--check ZIP)")

    # .NET builds in the output folder, and reads the repository's place in PathMap (a list of a=b).
    if odd := re.search(r"""[%;,'"]""", args.out):
        parser.error(f"the builds can't be made in {args.out}: .NET can't build in a folder with {odd[0]} in its path (see --out)")
    if odd := re.search(r"""[%;,="]""", ROOT):
        parser.error(f"the game can't be built from {ROOT}: .NET can't with {odd[0]} in its path; move the repository")

    program = godot()
    templates_version = godot_version(program)
    if not templates_version.startswith(project_godot_version() + "."):
        raise Failed(f"{program} is {templates_version}; the game is made for Godot {project_godot_version()}")
    if args.get_templates is not None:
        try:
            get_templates(templates_version, args.get_templates)
        except (OSError, http.client.HTTPException, zipfile.BadZipFile) as e:   # URLError is an OSError
            raise Failed(f"Godot's export templates couldn't be installed: {e}") from e
    names = [args.only] if args.only else list(BUILDS)
    folder = templates_folder(templates_version)
    if missing := [t for name in names for t in BUILDS[name]["templates"] if not os.path.exists(os.path.join(folder, t))]:
        raise Failed(f"Godot's export templates aren't in {folder} ({', '.join(missing)}): run this with --get-templates")
    if args.wine and "windows" in names and not shutil.which("wine"):
        raise Failed("--wine: Wine isn't installed")
    content = content_package()

    changed = bool(git("status", "--porcelain"))
    version = args.version or git("rev-parse", "--short", "HEAD") + ("-changed" if changed else "")
    if changed:
        print("Warning: there are uncommitted changes, so the source the README names isn't quite this build's. Don't give it out.")
    elif not git("branch", "--remotes", "--contains", "HEAD"):
        print("Warning: this commit isn't pushed, so the source the README names can't be fetched yet. Push it before giving the build out.")

    os.makedirs(args.out, exist_ok=True)
    # Beside the builds, not in /tmp, which may be in memory: Wine's folder alone takes 1.2 GB.
    with tempfile.TemporaryDirectory(prefix=".building-", dir=args.out, ignore_cleanup_errors=True) as scratch:
        def finish(name, made):
            path = os.path.join(scratch, f"crateris-{version}-{name}-x86_64.zip")
            pack(made, path)
            if name == "windows" and not args.wine:
                result = "not started (--wine does): try it on Windows"
            else:
                result = check(path, name, scratch, content)
            if STOPPED.is_set():
                raise Failed(f"the {name} build was stopped")
            final = os.path.join(args.out, os.path.basename(path))   # only a build that passed
            shutil.move(path, final)
            print(f"{BUILDS[name]['preset']}: {final} ({os.path.getsize(final) / 1e6:.0f} MB): {result}", flush=True)

        # The exports share the project's .godot and obj folders, so they go one by one; each build is packed and
        # checked while the next one is exported.
        finishing = []
        with ThreadPoolExecutor() as pool:   # its end waits for the checks, which a stop ends too
            forget_old_builds()
            for name in names:
                print(f"{BUILDS[name]['preset']}: exporting...", flush=True)
                finishing.append(pool.submit(finish, name, export(program, name, version, scratch)))
            wait(finishing)   # here, so a stop meanwhile still has the pool's end to wait at
        if failures := [str(e) for e in (done.exception() for done in finishing) if isinstance(e, Failed)]:
            raise Failed("\n".join(failures))
        for done in finishing:
            done.result()   # anything else that went wrong


if __name__ == "__main__":
    for ending in ENDINGS:
        if signal.getsignal(ending) != signal.SIG_IGN:   # nohup's: the build goes on without its terminal
            signal.signal(ending, stop)
    try:
        main()
    except Failed as e:
        sys.exit(f"build_release: {e}")
