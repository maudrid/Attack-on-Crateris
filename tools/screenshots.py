#!/usr/bin/env python3
# Attack on Crateris: retake the documents' screenshots.
#
# Copyright (C) 2026 Attack on Crateris contributors.
#
# This program is free software; you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation; either version 2 of the License, or
# (at your option) any later version.
"""Retake docs/screenshots by playing the game to each place.

    python3 tools/screenshots.py                    every picture
    python3 tools/screenshots.py --only stage4b     those whose names start so (commas between several)
    python3 tools/screenshots.py --list             their names
    python3 tools/screenshots.py --out DIR          into DIR, not docs/screenshots
    python3 tools/screenshots.py --jobs N           N pictures at a time (2; one with a guest is two games, about 1 GB)

Build the game first (dotnet build game/Crateris.Game.csproj). GODOT names
the Godot .NET build (godot-mono if unset). CRATERIS_CONTENT is the UQM
content package, and CRATERIS_MUSIC and CRATERIS_VOICE the 3DO music and
voices, each a file or its folder; the last two are needed only for the about
screen's and Setup's pictures. It needs Xvfb, libXtst for the about screen's,
and Pillow and ImageMagick's import for the host and guest side by side.

The windows open on a hidden display (Xvfb) with no sound. Each game has a
scratch user folder, settings and save, so the player's own aren't touched.
The pictures show UQM's content, under CC BY-NC-SA 2.5: see
docs/screenshots/README.md. Look at them before committing: a script that
no longer reaches its place still takes a picture.
"""
import argparse
import concurrent.futures
import contextlib
import ctypes
import hashlib
import importlib.util
import json
import os
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import threading
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GODOT = os.environ.get("GODOT", "godot-mono")
USER_FOLDER = os.path.join("godot", "app_userdata", "Attack on Crateris")   # in XDG_DATA_HOME: Godot's user://
PACKAGES = {"CONTENT": "uqm-0.8.0-content.uqm", "MUSIC": "uqm-0.8.0-3domusic.uqm", "VOICE": "uqm-0.8.0-voice.uqm"}
SHA256 = {   # as ContentPackage.cs and OfficialPackages.cs pin them
    "CONTENT": "77d75ac25e6fb755a33c4ba3b38a7b7bc41fcbc02896891b0cc9ac9214b72eef",
    "MUSIC": "44cd3cec7e9569b4117adb4d77f1522890972566267391ae09631485d231d8b9",
    "VOICE": "9edbf51d77d8b533399c5f3afb549314a8210d7aab71ca2c51b4f24832337a45",
}
STOP = threading.Event()   # interrupted: no more games
RUNNING = set()            # the games started and not yet ended
LOCK = threading.Lock()

LUNA = ["--start-orbit", "82:2:1"]
FLEET = "spathi:5,arilou,urquan:20"


def script(*steps):
    return ["--script", ",".join(steps)]


def shot(*host, quit, guest=None, guest_quit=None, **more):
    """A picture: the host's options and its last frame; with guest options, the guest's window is the one taken."""
    return dict(host=list(host), quit=quit, guest=guest, guest_quit=guest_quit, **more)


def melee(top, bottom):
    def side(control, name, ships):
        return {"control": control, "name": name, "ships": ships + [None] * (14 - len(ships))}
    return {"top": side(*top), "bottom": side(*bottom)}


# The orbit menu takes keys once the world has come in: none:100 first.
# Its rows: Scan, Starmap, Manifest, Game, Navigate; Scan's: Mineral, Energy,
# Biological, Auto scan, Dispatch, Exit; Manifest's: Cargo, Devices, Roster, Exit.
IN = "none:100"
MANIFEST = [IN, "down:1", "none:3", "down:1", "none:3", "select:1", "none:6"]
AUTOSCAN = [IN, "select:1", "none:6", "select:1"]
NAVIGATE = [IN, "up:1", "none:3", "select:1"]
DEPART = ["none:12", "up:1", "none:6", "select:1"]   # from --start-docked: the drone comes a second or two later
SHIPYARD = ["none:12", "down:1", "none:3", "down:1", "none:6", "select:1", "none:12"]

SHOTS = {
    "content-first-run": shot(quit=60, content=False, menu=True),
    "content-about-addons": shot("--show-about", quit=130, addons=["MUSIC"], menu=True, scroll=True, real_time=True),
    "content-names-orbit": shot(*LUNA, *script(*AUTOSCAN, "none:400"), quit=330),
    "content-names-inner": shot("--start-orbit", "0:2:1", *script(*NAVIGATE, "none:200"), quit=190),
    "content-orbit-menu": shot("--start-orbit", "0:2:1", quit=130),
    "content-scan-words": shot(*LUNA, *script(*AUTOSCAN, "none:300"), quit=160),
    "content-surface-earth": shot("--start-orbit", "82:2", quit=130),
    "content-planet-jupiter": shot("--start-orbit", "82:4", quit=130),
    "content-sprites-hyperspace": shot("--start-at", "1784:1515", *script("none:5", "right:3", "none:60"), quit=50),
    "content-sprites-outer": shot("--start-orbit", "82:3", *script(*NAVIGATE, "none:20", "thrust:330", "none:100"), quit=440),
    "content-sprites-inner": shot("--start-docked", *script(*DEPART, "none:200"), quit=36),
    "content-star-entry": shot("--start-at", "1752:1430", *script("none:5", "thrust:200"), quit=49),

    "stage-2b-picking": shot(*LUNA, *script(*AUTOSCAN, "none:220", "select:1", "none:200"), quit=370),
    "stage-2b-landed": shot(*LUNA, *script(*AUTOSCAN, "none:220", "select:1", "none:20", "select:1",
                                           "none:100", "thrust:40", "right:6", "thrust+fire:30", "none:100"), quit=510),
    "stage-2b-cargo": shot(*LUNA, "--start-minerals", "12,8,40,25,6,12,4,3", *script(*MANIFEST, "select:1", "none:6",
                                                                                   "down:1", "none:3", "down:1", "none:100"), quit=160),

    "stage-3a-comm-talking": shot("--start-visit", quit=70),
    "stage-3a-comm-watching": shot("--start-visit", *script("none:300", "select:1", "none:900"), quit=1200,
                                   guest=[], guest_quit=330),
    "stage-3a-lander-report": shot(*LUNA, "--show-report", "text.moonbase", quit=460, real_time=True),
    "stage-3a-starbase-menu": shot("--start-docked", quit=60),
    "stage-3a-starbase-outfit": shot("--start-docked", "--start-units", "1000",
                                     *script("none:12", "down:1", "none:6", "select:1", "none:100"), quit=70),
    "stage-3a-starbase-shipyard": shot("--start-docked", *script(*SHIPYARD, "none:100"), quit=80),
    "stage-3a-selling-minerals": shot("--start-docked", "--start-minerals", "0,0,0,0,0,20,8,3",
                                      *script("none:12", "select:1", "none:150", "select:1", "none:900"), quit=215, real_time=True),
    "stage-3a-giving": shot(*LUNA, "--guests-in-orbit", "--start-units", "2500", "--start-minerals", "0,0,40,25,0,12,0,3",
                            *script("none:260", "give:1", "none:5", "pageup:1", "none:3", "pageup:1", "none:3", "pageup:1",
                                    "none:3", *["down:1", "none:3"] * 5, "pageup:1", "none:300"),
                            quit=340, guest=[], guest_quit=900, take="host"),
    "stage-3a-devices": shot(*LUNA, "--start-devices",
                             "TALKING_PET_DEVICE,ROSY_SPHERE_DEVICE,AQUA_HELIX_DEVICE,ULTRON_0_DEVICE,EGG_CASING0_DEVICE",
                             *script(*MANIFEST, "down:1", "none:3", "select:1", "none:6", "down:1", "none:3", "down:1", "none:100"),
                             quit=160),

    "stage1-guest": shot("--start-at", "1714:1569", quit=1200, guest=script("none:75", "right:4", "thrust:26", "none:200"), guest_quit=125),
    "stage2-orbit-scan": shot(*LUNA, *script(*AUTOSCAN, "none:400"), quit=300),
    "stage2-scan-sweep": shot(*LUNA, *script(IN, "select:1", "none:6", "up:1", "none:3", "up:1", "none:3", "select:1", "none:200"),
                              quit=140),
    "stage2-inner-system": shot("--start-docked", *script(*DEPART, "none:900"), quit=1200,
                                guest=script("none:75", "right:4", "thrust:30", "none:200"), guest_quit=125),
    "stage2-outer-system": shot("--start-orbit", "82:7", quit=1500,
                                guest=script("none:70", "thrust:200", "none:300"), guest_quit=420),

    "stage3b1-encounter": shot("--start-at", "5800:6100", "--start-encounter", "spathi:3", quit=400),
    "stage3b1-drone": shot("--start-orbit", "82:2", *script(*NAVIGATE, "none:1500"), quit=260),
    "stage3b1-hyperspace": shot("--start-at", "5800:6100", "--start-encounter", "spathi:3", quit=60),

    "stage3c-hyperspace-devices": shot("--start-at", "1752:1430", "--start-devices", "ROSY_SPHERE_DEVICE,UMGAH_HYPERWAVE_DEVICE",
                                       *script("none:20", "cancel:1", "none:6", "down:1", "none:3", "select:1", "none:6", "down:1",
                                               "none:3", "select:1", "none:6", "down:1", "none:100"), quit=90),
    "stage3c-system-menu": shot("--start-orbit", "82:3",
                                *script(*NAVIGATE, "none:60", "cancel:1", "none:100"), quit=200),
    "stage3c-quasispace": shot("--start-date", "2155-03-17", "--start-quasispace", "4995:4985", quit=50),
    "stage3c-arilou-portal": shot("--start-date", "2155-03-17", "--start-at", "450:6355", quit=50),
    "stage3c-hypnosis-log": shot("--start-orbit", "316:0", "--start-state", "UMGAH_ZOMBIE_BLOBBIES=1", "--meeting-replies", "2,4",
                                 quit=910, day=3, real_time=True),

    "stage4a-battle-host": shot("--start-fleet", "", "--start-battle", "ilwrath", *script("none:60", "right:6", "thrust:40", "none:60"),
                                quit=130),
    "stage4a-battle-guest": shot("--start-fleet", "", "--start-battle", "ilwrath", "--guests-in-battle", quit=1200,
                                 guest=script("none:60", "right:4", "thrust:20", "none:200"), guest_quit=120),
    "stage4b-pick": shot("--start-fleet", FLEET + ",vux", "--start-battle", "ilwrath",
                         *script("none:20", "menuleft:1", "none:100"), quit=40),
    "stage4b-orz": shot("--start-fleet", "", "--start-battle", "orz", quit=300),
    "stage4b-shipyard": shot("--start-docked", "--start-allied", "spathi,arilou", "--start-fleet", FLEET, "--start-units", "5000",
                             *script(*SHIPYARD, "select:1", "none:30", "down:1", "none:3", "menuright:1", "none:3", "menuright:1",
                                     "none:3", "menuright:1", "none:6", "select:1", "none:6", "menuright:1", "none:6", "select:1",
                                     "none:30", "up:1", "none:3", "up:1", "none:6", "select:1", "none:6", "menuleft:1", "none:3",
                                     "menuleft:1", "none:3", "menuleft:1", "none:6", "select:1", "none:6", "down:1", "none:3",
                                     "down:1", "none:3", "down:1", "none:3", "down:1", "none:3", "down:1", "none:200"), quit=230),
    "stage4b-roster": shot(*LUNA, "--start-fleet", "spathi:5,arilou:6,urquan:20,vux",
                           *script(*MANIFEST, "down:1", "none:3", "down:1", "none:3", "select:1", "none:10", "select:1", "none:5",
                                   "up:1", "none:3", "up:1", "none:3", "up:1", "none:200"), quit=180),

    "stage6c-setup-sound": shot("--menu-script", "wait:20,key,wait:30,down,down,down,select,down,select,right,right,down,left,left,left,"
                                "down,down,down,down,left,select", quit=260, menu=True, addons=["MUSIC", "VOICE"]),
    "stage6d-setup-player2": shot("--menu-script", "wait:20,key,wait:30,down,down,down,select,down,down,select,up,up,select,"
                                  "down,down,right,select,bind:Up", quit=260, menu=True),
    "stage6d-melee-setup": shot("--melee", "--melee-script", "until:setup,none:30,menuleft,none:6,select,none:300", quit=120, menu=True,
                                melee=melee(("standard", "The Old Guard", ["shofixti", "spathi"]),
                                            ("human", "New Alliance", ["vux", "orz", "spathi"]))),
    "stage6d-melee-battle": shot("--melee", "--melee-script", "select,until:pick,none:5,fire,until:battle,thrust:300",
                                 quit=105, menu=True,
                                 melee=melee(("awesome", "The Old Guard", ["vux"]), ("human", "New Alliance", ["human"]))),
    "stage6d-melee-over": shot("--melee", "--melee-script", "select,until:pick,none:5,fire,until:battle,none:60,special,none:4,special,none:4,special,none:900",
                               quit=600, menu=True,
                               melee=melee(("awesome", "The Old Guard", ["vux", "spathi"]), ("human", "New Alliance", ["shofixti"]))),
    "stage6d-melee-guests": shot("--melee", "--melee-script", "until:ready,none:192,select,until:pick,none:192,fire,none:2000", quit=4000,
                                 menu=True, melee=melee(("standard", "Scouts", ["shofixti"]), ("human", "Dreads", ["urquan", "orz", "yehat"])),
                                 guest=["--melee-script", "up,up,up,select,down,down,down,until:playing,none:12,select,until:pick,none:192,fire,"
                                        "until:battle,thrust:140,special:6,none:10,special:6,none:10,special:6,none:10,special:6,none:2000"],
                                 guest_melee=melee(("human", "Scouts", ["shofixti"]), ("standard", "Dreads", ["urquan"])),
                                 guest_quit=4000, names=("Hal", "Ann"), moments=[9, 18, 26, 50]),

    # The README's own; its others are above, and docs/screenshots/README.md says how readme-landing.gif was made.
    "readme-star-map": shot("--start-at", "1752:1470", "--start-tracked",
                            "spathi,urquan,blackurq,ilwrath,vux,yehat,pkunk,orz,mycon,druuge,utwig,supox,thradd,umgah,zoqfot,arilou",
                            "--start-autopilot", "2400:3700", *script("none:30", "cancel:1", "none:10", "select:1", "none:2000"),
                            quit=270, real_time=True),
    "readme-talk": shot("--start-at", "5800:6100", "--start-encounter", "zoqfot:2", "--encounter-choice", "hail",
                        *script("none:200", *["select:1", "none:12"] * 40, "none:900"), quit=900),
}


class Stopped(Exception):
    pass


def spawn(command, game=False, **options):
    """A program in a session of its own, so a terminal's Ctrl-C reaches this script alone, which ends it."""
    with LOCK:
        if STOP.is_set():
            raise Stopped("interrupted")
        process = subprocess.Popen(command, start_new_session=True, **options)
        if game:
            RUNNING.add(process)
    return process


def end_game(process):
    process.kill()   # its .NET runtime sits on a SIGTERM; what it would save is scratch
    process.wait()
    with LOCK:
        RUNNING.discard(process)


def free_port():
    """A UDP port nobody has, so runs side by side don't meet."""
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
        s.bind(("", 0))
        return s.getsockname()[1]


def pause(seconds):
    if STOP.wait(max(0, seconds)):
        raise Stopped("interrupted")


def package(name):
    """A package's file, from its variable: the file or its folder (absolute: Godot runs from the project's)."""
    path = os.environ.get("CRATERIS_" + name, "")
    if os.path.isdir(path):
        path = os.path.join(path, PACKAGES[name])
    return os.path.abspath(path) if path else ""


def official(name):
    """Whether a package is the official one: with another the game shows its download screen, and that's the picture."""
    with open(package(name), "rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest() == SHA256[name]


def environment(folder, content=True, addons=()):
    """The run's own user folder, with the content by name (or none, for the first-run screen)."""
    env = dict(os.environ, XDG_DATA_HOME=folder)
    env.pop("CRATERIS_CONTENT", None)
    if content:
        env["CRATERIS_CONTENT"] = package("CONTENT")
    for addon in addons:
        there = os.path.join(folder, USER_FOLDER, "content")
        os.makedirs(there, exist_ok=True)
        shutil.copyfile(package(addon), os.path.join(there, PACKAGES[addon]))   # a link isn't its size
    return env


@contextlib.contextmanager
def hidden_display():
    """An Xvfb of a picture's own: its name, wide enough for two windows."""
    read, write = os.pipe()
    with os.fdopen(read) as f:
        try:
            xvfb = spawn(["Xvfb", "-displayfd", str(write), "-screen", "0", "1920x720x24", "-nolisten", "tcp"],
                         pass_fds=[write], stderr=subprocess.DEVNULL)
        finally:
            os.close(write)
        try:
            number = f.readline().strip()
            if not number:
                raise RuntimeError("Xvfb didn't start")
            yield ":" + number
        finally:
            xvfb.terminate()
            xvfb.wait()


def scroll_down(display, game):
    """The mouse wheel turned over the window until the game quits, so its text is at the end."""
    x11, xtst = ctypes.CDLL("libX11.so.6"), ctypes.CDLL("libXtst.so.6")
    x11.XOpenDisplay.restype = ctypes.c_void_p
    connection = ctypes.c_void_p(x11.XOpenDisplay(display.encode()))
    xtst.XTestFakeMotionEvent(connection, -1, 960, 360, ctypes.c_ulong(0))
    while game.poll() is None:
        for down in (1, 0):
            xtst.XTestFakeButtonEvent(connection, 5, down, ctypes.c_ulong(0))
        x11.XFlush(connection)
        time.sleep(0.05)
    x11.XCloseDisplay(connection)


def start(folder, who, options, frames, port, recipe, display):
    home = os.path.join(folder, who)
    os.makedirs(home)
    picture = os.path.join(folder, who + ".png")
    settings = os.path.join(home, "settings.json")
    fast = ["--fixed-fps", "24", "--disable-vsync"] if recipe["guest"] is None and not recipe.get("real_time") else []   # a game alone goes as quickly as it can
    name = recipe.get("names", ("Host", "Guest"))[who == "guest"]
    at = ["--position", "960,0" if who == "guest" else "0,0"] if recipe.get("moments") else []   # side by side
    command = [GODOT, "--audio-driver", "Dummy", *fast, *at, "--path", os.path.join(ROOT, "game"), "--",
               *options, "--no-upnp", "--no-lobby", "--port" if who == "host" else "--id", str(port) if who == "host" else "guest-1",
               "--name", name, "--settings", settings,
               "--quit-after", str(frames), "--screenshot", picture]
    teams = recipe.get("melee" if who == "host" else "guest_melee")
    if teams:
        setup = os.path.join(home, "melee.json")
        with open(setup, "w") as f:
            json.dump(teams, f)
        command += ["--melee-setup", setup]
    env = dict(environment(home, recipe.get("content", True), recipe.get("addons", ())), DISPLAY=display,
               DOTNET_EnableDiagnostics="0")   # else a game killed leaves its debugger's pipes in the temporary folder
    with open(os.path.join(folder, who + ".log"), "w") as log:
        return spawn(command, game=True, env=env, stdout=log, stderr=subprocess.STDOUT), picture


def both_windows(display, moments, folder):
    """The two windows at each of the moments (seconds from now), one row under another, at two thirds of their size."""
    from PIL import Image
    began, rows = time.monotonic(), []
    for i, moment in enumerate(moments):
        pause(began + moment - time.monotonic())
        file = os.path.join(folder, f"moment-{i}.png")
        subprocess.run(["import", "-display", display, "-window", "root", file], check=True)
        rows.append(Image.open(file).convert("RGB"))
    width, height, gap = 640, 480, 8
    sheet = Image.new("RGB", (2 * width + gap, len(rows) * (height + gap) - gap), (96, 96, 96))
    for i, row in enumerate(rows):
        for side in (0, 1):
            window = row.crop((960 * side, 0, 960 * side + 960, 720)).resize((width, height), Image.Resampling.LANCZOS)
            sheet.paste(window, (side * (width + gap), i * (height + gap)))
    picture = os.path.join(folder, "both.png")
    sheet.save(picture, optimize=True)
    return picture


def take(name, recipe, out, keep):
    try:
        with hidden_display() as display:
            return take_on(display, name, recipe, out, keep)
    except (OSError, RuntimeError, Stopped, subprocess.CalledProcessError) as e:
        return f"FAILED {name}: {e}"


def take_on(display, name, recipe, out, keep):
    folder = os.path.join(keep, name)
    os.makedirs(folder)
    port = free_port()
    options = list(recipe["host"])
    if not recipe.get("menu"):
        options = ["--host", "--no-lobby", "--id", "host", "--skip-intro", "--save", os.path.join(folder, "save.json"),
                   "--seconds-per-day", str(recipe.get("day", 45)), *options]
    began = time.monotonic()
    running = []
    try:
        host, picture = start(folder, "host", options, recipe["quit"], port, recipe, display)
        running.append(host)
        last = host
        if recipe.get("scroll"):
            scroll_down(display, host)
        if recipe["guest"] is not None:
            pause(4)   # the host's game is up
            last, guests = start(folder, "guest", ["--join", f"127.0.0.1:{port}", "--skip-intro", *recipe["guest"]],
                                 recipe["guest_quit"], port, recipe, display)
            running.append(last)
            if recipe.get("take") == "host":
                last = host
            else:
                picture = guests
        if recipe.get("moments"):
            picture = both_windows(display, recipe["moments"], folder)
            code = "ended early" if any(process.poll() is not None for process in running) else 0
        else:
            code = last.wait(timeout=150)
            if any(process.poll() is not None for process in running if process is not last):
                code = "the other game ended early"
    except subprocess.TimeoutExpired:
        code = "timed out"
    finally:
        for process in running:
            end_game(process)
        for who in ("host", "guest"):   # the user folders are large; the logs and the pictures stay
            shutil.rmtree(os.path.join(folder, who), ignore_errors=True)
    if STOP.is_set() or code != 0 or not os.path.exists(picture):
        return f"FAILED {name}: exit {code}, see {folder}"
    shutil.copyfile(picture, os.path.join(out, name + ".png"))
    return f"{name}: {time.monotonic() - began:.0f} s"


def main():
    parser = argparse.ArgumentParser(description="Retake the documents' screenshots.")
    parser.add_argument("--only", help="the pictures whose names start with these, commas between them")
    parser.add_argument("--list", action="store_true", help="the pictures' names")
    parser.add_argument("--out", default=os.path.join(ROOT, "docs", "screenshots"), help="the folder they go to")
    parser.add_argument("--jobs", type=int, default=2, help="pictures at a time (2)")
    args = parser.parse_args()
    names = list(SHOTS)
    if args.only is not None:
        starts = [w.strip() for w in args.only.split(",") if w.strip()]
        unknown = [w for w in starts if not any(n.startswith(w) for n in SHOTS)]
        if unknown or not starts:
            parser.error(f"no picture's name starts with {', '.join(unknown) or 'nothing'}: --list has them")
        names = [n for n in SHOTS if n.startswith(tuple(starts))]
    if args.list:
        print("\n".join(names))
        return 0
    if args.jobs < 1:
        parser.error("--jobs takes 1 or more")
    tools = ["Xvfb", GODOT] + (["import"] if any(SHOTS[n].get("moments") for n in names) else [])
    for tool in tools:
        if shutil.which(tool) is None:
            parser.error(f"{tool} isn't here" + (": set GODOT to the Godot .NET build" if tool == GODOT else ""))
    if "import" in tools and importlib.util.find_spec("PIL") is None:
        parser.error("Pillow isn't here (python3 -m pip install pillow)")
    needs = {a for n in names for a in SHOTS[n].get("addons", ())}
    if any(SHOTS[n].get("content", True) for n in names):
        needs.add("CONTENT")
    for name in sorted(needs):
        if not os.path.isfile(package(name)):
            parser.error(f"set CRATERIS_{name} to {PACKAGES[name]} or its folder (docs/how-to-try/content-stage.md)")
        if not official(name):
            parser.error(f"CRATERIS_{name} isn't the official {PACKAGES[name]}")
    os.makedirs(args.out, exist_ok=True)
    for number in (signal.SIGTERM, signal.SIGHUP):
        if signal.getsignal(number) != signal.SIG_IGN:   # nohup's stays
            signal.signal(number, lambda *_: sys.exit(1))   # through the finally below
    keep = tempfile.mkdtemp(prefix="crateris-screenshots-")
    lines, finished = [], False
    pool = concurrent.futures.ThreadPoolExecutor(args.jobs)
    try:
        for done in concurrent.futures.as_completed([pool.submit(take, n, SHOTS[n], args.out, keep) for n in names]):
            lines.append(done.result())
            print(lines[-1], flush=True)
        finished = True
    except KeyboardInterrupt:
        print("Interrupted.")
        return 1
    finally:
        if not finished:
            for number in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
                signal.signal(number, signal.SIG_IGN)   # one is enough: the cleaning up isn't cut short
            with LOCK:
                STOP.set()   # the games end, and each picture's thread then ends its display
                started = list(RUNNING)
            for process in started:
                process.kill()
        pool.shutdown(cancel_futures=True)
        if not finished:
            shutil.rmtree(keep, ignore_errors=True)
    failed = sum(line.startswith("FAILED") for line in lines)
    if failed:
        print(f"{failed} failed; the logs are in {keep}")
        return 1
    shutil.rmtree(keep, ignore_errors=True)
    print(f"{len(lines)} taken, in {args.out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
