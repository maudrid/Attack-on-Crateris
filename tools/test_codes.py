#!/usr/bin/env python3
"""Join codes tried for real (docs/plans/online-lobby.md): headless games on
two simulated home networks, each behind a router of its own that lets in only
what was asked for, and between them an internet with the lobby service
(server/lobby, under `wrangler dev`) and a STUN server.

    (cd server/lobby && npm ci)
    dotnet build game/Crateris.Game.csproj && godot --headless --import --path game
    CRATERIS_CONTENT=.../uqm-0.8.0-content.uqm python3 tools/test_codes.py [CASE ...]

Linux only: each case makes its networks in namespaces of its own (unshare,
ip and nft, as an ordinary user), so nothing of this computer's network is
touched or used, and they run side by side (--jobs). GODOT is the engine's
command (godot). A case's files stay in --out.
"""

import argparse
import base64
import hashlib
import json
import os
import re
import shutil
import signal
import socket
import struct
import subprocess
import sys
import tempfile
import threading
import time
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GODOT = os.environ.get("GODOT", "godot")
LOBBY = "http://10.99.0.1:8787"

# Home 1 has the computers h1 (192.168.1.20), h3 (.40) and h4 (.50), home 2 h2 (.30); their routers are 203.0.113.1 and .2 outside.
# The service is on a private address, as one without https has to be, but sees the routers' public ones.
NETWORK = """
set -e
mount -t tmpfs none /run; mkdir -p /run/netns; ip link set lo up
ip link add br0 type bridge; ip addr add 203.0.113.100/24 dev br0; ip addr add 10.99.0.1/32 dev br0; ip link set br0 up
computer() {  # router, name, last number
  ip netns add $2; ip -n r$1 link add $2 type veth peer name eth netns $2; ip -n r$1 link set $2 master lan up
  ip -n $2 link set lo up; ip -n $2 addr add 192.168.1.$3/24 dev eth; ip -n $2 link set eth up; ip -n $2 route add default via 192.168.1.1
}
for n in 1 2; do
  ip netns add r$n; ip link add w$n type veth peer name wan netns r$n; ip link set w$n master br0 up
  ip -n r$n link set lo up; ip -n r$n addr add 203.0.113.$n/24 dev wan; ip -n r$n link set wan up
  ip -n r$n link add lan type bridge; ip -n r$n addr add 192.168.1.1/24 dev lan; ip -n r$n link set lan up
  ip -n r$n route add default via 203.0.113.100
  ip netns exec r$n sh -c "echo 1 > /proc/sys/net/ipv4/ip_forward"
  # nopunch: home 1's router loses the packets that open the way (one byte each); symmetric: another port to each destination.
  LOSE=""; [ $KIND = nopunch ] && [ $n = 1 ] && LOSE="udp length 9 drop;"
  PORTS=""; [ $KIND = symmetric ] && PORTS=random
  ip netns exec r$n nft -f - <<N
table ip t {
  chain f { type filter hook forward priority 0; policy drop; $LOSE iifname lan accept; ct state established,related accept; }
  chain i { type filter hook input priority 0; policy drop; iifname != wan accept; ct state established,related accept; }
  chain p { type nat hook postrouting priority 100; oifname wan masquerade $PORTS; }
}
N
done
computer 1 h1 20; computer 2 h2 30; computer 1 h3 40; computer 1 h4 50
"""

CASES = {}


def case(kind="usual"):
    def add(run):
        CASES[run.__name__.removeprefix("case_").replace("_", "-")] = (kind, run)
        return run
    return add


class Lab:
    """A case's networks and what runs in them (inside its namespaces)."""

    def __init__(self, out):
        self.out, self.processes, self.failed = out, [], False

    def path(self, name):
        return os.path.join(self.out, name)

    def check(self, cond, what):
        print(("ok   " if cond else "FAIL ") + what)
        self.failed |= not cond

    def start(self, name, command, **options):
        with open(self.path(name + ".log"), "w") as log:
            p = subprocess.Popen(command, stdout=log, stderr=subprocess.STDOUT, start_new_session=True, **options)
        self.processes.append(p)
        return p

    def stop(self, process):
        try:
            os.killpg(process.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass

    def said(self, name, pattern, timeout=40):
        """What NAME's output says that fits PATTERN, once it does; None if it doesn't in time."""
        end = time.time() + timeout
        while time.time() < end:
            with open(self.path(name + ".log"), errors="replace") as f:
                if found := re.search(pattern, f.read()):
                    return found
            time.sleep(0.1)
        return None

    def lobby(self, name="lobby"):
        env = dict(os.environ, WRANGLER_SEND_METRICS="false", CI="1", HOME=self.out)
        p = self.start(name, [os.path.join(REPO, "server/lobby/node_modules/.bin/wrangler"), "dev", "--ip", "10.99.0.1", "--port", "8787",
                              "--inspector-port", "0", "--var", "STUN:203.0.113.100:3478", "--persist-to", self.path("state")],
                       cwd=os.path.join(REPO, "server/lobby"), env=env)
        if not self.said(name, "Ready on"):
            raise RuntimeError("the lobby service didn't start")
        return p

    def game(self, name, computer, *args):
        """NAME's game on COMPUTER; with "--upnp" among ARGS it may ask the router for its port."""
        upnp, args = "--upnp" in args, [a for a in args if a != "--upnp"]
        env = dict(os.environ, XDG_DATA_HOME=self.path("user-" + name))
        folder = self.path(name)
        os.makedirs(folder, exist_ok=True)
        return self.start(name, ["ip", "netns", "exec", computer, GODOT, "--headless", "--path", os.path.join(REPO, "game"), "--", *args,
                                 "--content", os.environ["CRATERIS_CONTENT"], "--skip-intro", *([] if upnp else ["--no-upnp"]),
                                 "--settings", os.path.join(folder, "settings.json"), "--report", self.path(name + ".json")], env=env)

    def host(self, frames, *args, computer="h1"):
        """A game hosted at home 1, and its code."""
        story = [] if "--melee" in args else ["--host", "--save", self.path("save.json"), "--start-at", "1752:1450"]
        p = self.game("host", computer, *story, *args, "--lobby", LOBBY, "--name", "Host", "--id", "host", "--quit-after", str(frames))
        code = self.said("host", r"this game's code is (\w{3} \w{3})@")
        self.check(code is not None, "the host has a code")
        return p, code[1] if code else "BBB BBB"

    def guest(self, code, frames=60, *args, computer="h2", name="guest", player="guest-1"):
        """A guest that joins by CODE and has quit: its report."""
        p = self.game(name, computer, *args, "--join", code if "." in code else f"{code}@{LOBBY}", "--name", name.title(), "--id", player, "--quit-after", str(frames))
        p.wait(timeout=90)
        return self.report(name)

    def report(self, name):
        with open(self.path(name + ".json")) as f:
            return json.load(f)

    def log(self, name):
        """What NAME's game has said so far."""
        with open(self.path(name + ".log"), errors="replace") as f:
            return f.read().splitlines()

    def joined(self, report, tries=1, what="the guest is in the game"):
        self.check(report["welcome"] == "Joined" and report["lobby"] == {"tries": tries}, f"{what}, by way {tries} ({report['welcome']}, {report['lobby']}, {report['status']})")


WORD = "correct horse"
NO_WAY = "Couldn't connect: your router or the host's won't allow it."


@case()
def case_two_homes(lab):
    host, code = lab.host(420)
    lab.joined(lab.guest(code))
    host.wait(timeout=60)
    lab.check(any(l.endswith("Guest (guest-1): Joined") for l in lab.report("host")["log"]), "the host has the guest")


def containers(computer):
    """Gives it two containers' networks and Docker's rule for them."""
    for name, address in (("br-1", "192.168.49.1/24"), ("docker0", "172.17.0.1/16")):
        subprocess.run(f"ip -n {computer} link add {name} type bridge && ip -n {computer} addr add {address} dev {name} && ip -n {computer} link set {name} up", shell=True, check=True)
    subprocess.run(["ip", "netns", "exec", computer, "nft", "-f", "-"], input="table ip docker { chain p { type nat hook postrouting priority 100; "
                   "ip saddr { 192.168.49.0/24, 172.17.0.0/16 } oifname != { br-1, docker0 } masquerade\n}\n}\n", text=True, check=True)


# Home 1's network wider than a /24, with h3 at 192.168.2.40.
WIDE = ("ip -n h1 route add 192.168.2.0/24 dev eth && ip -n r1 route add 192.168.2.0/24 dev lan && ip -n h3 addr flush dev eth"
        " && ip -n h3 addr add 192.168.2.40/16 dev eth && ip -n h3 route add default via 192.168.1.1")


@case()
def case_wide_home(lab):
    # Both computers with the same containers' networks, and addresses that aren't alike: the host's real one is tried all the same.
    subprocess.run(WIDE, shell=True, check=True)
    for computer in ("h1", "h3"):
        containers(computer)
    _, code = lab.host(700)
    lab.joined(lab.guest(code, frames=300, computer="h3"))


@case()
def case_one_home(lab):
    # The host's computer has containers' networks too, whose rules (Docker's) have what it sends to itself there come from its
    # real address, so that no answer fits: that one is tried before them.
    containers("h1")
    _, code = lab.host(900)
    guest = lab.guest(code, computer="h3")
    lab.joined(guest)
    lab.check(any("on the home network" in l for l in guest["log"]), "over the home network")
    lab.joined(lab.guest(code, computer="h1", name="same", player="guest-2"), what="one on the host's own computer is in the game")


@case()
def case_network_chosen(lab):
    # One of the computer's networks chosen, at both ends: the game is there alone, and is joined from home and from outside.
    for computer in ("h1", "h2"):
        containers(computer)
    _, code = lab.host(900, "--network", "eth")
    lab.check(lab.said("host", r"Hosting on the network eth \(192\.168\.1\.20\) alone") is not None, "the host uses the network chosen")
    ports = subprocess.run(["ip", "netns", "exec", "h1", "ss", "-uln"], capture_output=True, text=True).stdout
    lab.check("192.168.1.20]:24642" in ports and "*:24642" not in ports, "and listens there alone")
    lab.joined(lab.guest(code, 60, "--network", "eth"))
    lab.check(lab.said("guest", r"Joining over the network eth \(192\.168\.1\.30\)") is not None, "over the network chosen")
    lab.joined(lab.guest(code, computer="h3", name="near", player="guest-2"), what="one at home is in the game")
    # One that isn't there: any is used, and it's said. One that leads nowhere: no code, and why is said.
    subprocess.run("ip -n h4 link add spare type dummy && ip -n h4 addr add 10.5.5.5/24 dev spare && ip -n h4 link set spare up", shell=True, check=True)
    for name, network, wanted in (("gone", "wlan9", r"The network given with --network, wlan9, isn't there now: any is used\.[\s\S]*this game's code is"),
                                  ("nowhere", "spare", r"The lobby: no code for this game\. .*Only the network spare is used, as --network says\.")):
        p = lab.game(name, "h4", "--host", "--save", lab.path(name + "-save.json"), "--start-at", "1752:1450", "--lobby", LOBBY, "--network", network, "--id", name, "--quit-after", "1500")
        lab.check(lab.said(name, wanted) is not None, f"{name}: {wanted}")
        lab.stop(p)


@case()
def case_two_cards(lab):
    # A computer on its home network twice, by cable and by Wi-Fi, with Wi-Fi chosen: the router is told to lead to Wi-Fi's address,
    # though the system asks it from the cable's.
    subprocess.run("ip -n r1 link add wifi type veth peer name wlan0 netns h1 && ip -n r1 link set wifi master lan up && ip -n h1 link set wlan0 up"
                   " && ip -n h1 addr add 192.168.1.21/24 dev wlan0 metric 600", shell=True, check=True)
    lab.start("router", ["ip", "netns", "exec", "r1", sys.executable, os.path.abspath(__file__), "--router"])
    lab.said("router", "ready")
    _, code = lab.host(700, "--network", "wlan0", "--upnp")
    asked = lab.said("router", r"AddPortMapping (\S+)", 8)
    lab.check(asked is not None and asked[1] == "192.168.1.21", f"the router's port leads to the network chosen ({asked and asked[1]})")
    lab.joined(lab.guest(code))


@case()
def case_other_game_first(lab):
    # The host names an address of its own (a container's network, say) that's another computer's at the guest's home, one with
    # another game, of another version even: the guest goes on to the next way. (It's the first tried, as it's likest the guest's own.)
    subprocess.run("ip -n h1 link add more type dummy && ip -n h1 addr add 192.168.2.50/32 dev more && ip -n h1 link set more up"
                   " && ip -n h4 addr add 192.168.2.50/16 dev eth && " + WIDE, shell=True, check=True)
    _, code = lab.host(1500)
    other = lab.game("other", "h4", "--host", "--no-lobby", "--id", "other", "--save", lab.path("other-save.json"), "--quit-after", "1500")
    lab.said("other", "Hosting on port")
    first = lab.guest(code, computer="h3")
    lab.check(first["welcome"] == "Joined" and any(l.endswith("That isn't the game the code is for.") for l in first["log"]), f"the guest passes another's game by ({first['welcome']}, {first['lobby']}, {first['status']})")
    lab.stop(other)
    lab.game("older", "h4", "--host", "--no-lobby", "--id", "older", "--hello-version", "1", "--save", lab.path("older-save.json"), "--quit-after", "1500")
    lab.said("older", "Hosting on port")
    second = lab.guest(code, computer="h3", name="second", player="guest-2")
    lab.check(second["welcome"] == "Joined" and any("leads to another game: Version mismatch" in l for l in second["log"]), f"and one of another version ({second['welcome']}, {second['lobby']}, {second['status']})")


@case()
def case_screens(lab):
    # All from the screens: the service set in Setup's file, the code on the host screen, typed on the join screen, past the list (a stranger's
    # service there, so asked about), and a ban changing it.
    for name, settings in (("host", {"lobby": LOBBY}), ("guest", {})):
        os.makedirs(lab.path(name))
        with open(lab.path(name + "/settings.json"), "w") as f:
            json.dump(settings, f)
    lab.game("host", "h1", "--menu-script", "key,select,select,wait:240,select", "--name", "Host", "--id", "host", "--saves", lab.path("saves"), "--quit-after", "2400",
             "--script", "guests:1,none:96,chat:/ban Guest,none:900")
    code = lab.said("host", r"The host screen's code: (\w{3} \w{3})@http://10\.99\.0\.1:8787")
    lab.check(code is not None, "the host screen shows the code")
    with open(lab.path("guest/settings.json"), "w") as f:
        json.dump({"join_address": f"{code[1]}@{LOBBY}"}, f)
    guest = lab.game("guest", "h2", "--menu-script", "key,select,right,select,select,up,up,select,left,select", "--name", "Guest", "--id", "guest-1", "--quit-after", "600")
    guest.wait(timeout=60)
    said = lab.report("guest")
    lab.check(any("will see your internet address. Go on?" in l for l in said["log"]), "the guest is asked before a stranger's service")
    lab.check(said["welcome"] == "Joined", f"a yes, and they're in the game ({said['welcome']}, {said['status']})")
    lab.check(said["status"].startswith("The host banned you"), f"banned, they're told so ({said['status']})")
    new = lab.said("host", r"Chat: This game's code is now (\w{3} \w{3})@")
    lab.check(new is not None and new[1] != code[1], f"and the host is told the code that's come with it ({new and new[0]})")


@case()
def case_list(lab):
    # A game advertised, seen in the join screen's list and joined from there, its password asked for first; then gone from the list.
    os.makedirs(lab.path("guest"))
    os.makedirs(lab.path("late"))
    for name in ("guest", "late"):
        with open(lab.path(name + "/settings.json"), "w") as f:
            json.dump({"lobby": LOBBY}, f)
    host, _ = lab.host(3600, "--advertise", "--password", WORD)
    guest = lab.game("guest", "h2", "--menu-script", f"key,select,right,select,wait:240,down,down,select,type:{WORD},select", "--name", "Guest", "--id", "guest-1", "--quit-after", "900")
    guest.wait(timeout=90)
    said = lab.report("guest")
    listed = [l for l in said["log"] if re.search(r"The join screen: Join a game .*Host Story, 2155 1 of \d+ \S+ \S.* \*", l)]
    lab.check(bool(listed), f"the guest sees the game in the list ({listed[:1] or [l for l in said['log'] if 'The join screen' in l][:4]})")
    lab.check(any("The join screen: Host's game has a password." in l for l in said["log"]), "is asked for its password before it's joined")
    lab.check(said["welcome"] == "Joined" and said["status"] == "Playing in Host's game.", f"and is in it ({said['welcome']}, {said['status']})")
    lab.check(any("The round trip to the host: " in l for l in said["log"]), f"how far the host really is is logged ({[l for l in said['log'] if 'round trip' in l]})")
    lab.stop(host)
    time.sleep(2)
    late = lab.game("late", "h2", "--menu-script", "key,select,right,select,wait:300,cancel", "--name", "Late", "--id", "guest-2", "--quit-after", "600")
    late.wait(timeout=60)
    lab.check(any("No open games right now." in l for l in lab.report("late")["log"]), "once its host has gone it's in the list no more")


@case()
def case_password(lab):
    # By code through the service and by address straight to the host, each without the password, with a wrong one and with it.
    _, code = lab.host(2400, "--password", WORD)
    lab.joined(lab.guest(code, 60, "--password", WORD))
    for name, words, why in (("none", [], "The game has a password. Give it with --password WORD."), ("wrong", ["--password", "wrong horse"], "Wrong password. Give it with --password WORD.")):
        said = lab.guest(code, 60, *words, name=name, player="guest-2")
        lab.check(said["status"] == why and said["lobby"] == {"tries": 0}, f"{name}: told so before any address ({said['status']}, {said['lobby']})")
        near = lab.guest("192.168.1.20", 60, *words, computer="h3", name=name + "-near", player="guest-3")
        lab.check(near["status"] == why, f"{name}, by address: told so ({near['status']})")
    near = lab.guest("192.168.1.20", 60, "--password", WORD, computer="h3", name="near", player="guest-3")
    lab.check(near["welcome"] == "Joined", f"by address with it: in the game ({near['welcome']}, {near['status']})")
    lab.check(not any(WORD in l for l in lab.log("host")), "the host's log hasn't the password")


@case()
def case_set(lab):
    # The host's /set from the chat, each looked at by a guest who joins after it.
    steps = ["none:120", f"chat:/set password {WORD}", "chat:/set advertise on", "chat:/set day 20", "none:400", "chat:/set players 1"] + ["none:120"] * 14
    _, code = lab.host(2400, "--script", ",".join(steps))
    lab.said("host", "Chat: A day in the game takes 20 seconds now.")
    lab.check(lab.said("host", "Chat: Anyone can see your game. Only those who know the password can join.") is not None, "the host is told what advertising it with a password comes to")
    lab.check(lab.said("host", "in the list: Listed") is not None, "the game's in the list")
    without = lab.guest(code, 60)
    lab.check(without["status"].startswith("The game has a password."), f"a guest needs the password set ({without['status']})")
    lab.joined(lab.guest(code, 60, "--password", WORD, name="with", player="guest-2"))
    lab.said("host", "Chat: Up to 1 may be in the game now.")
    late = lab.guest(code, 60, "--password", WORD, name="late", player="guest-3")
    lab.check("full" in late["status"], f"and once only one may play it's full ({late['status']})")
    lab.check(not any(WORD in l for l in lab.log("host")), "the host's log hasn't the password")


@case()
def case_before_play(lab):
    # From the screens: the host still typing the password as a guest joins, who waits, is asked for it once Play is chosen, and gets in.
    for name, settings in (("host", {"lobby": LOBBY}), ("guest", {"lobby": LOBBY})):
        os.makedirs(lab.path(name))
        with open(lab.path(name + "/settings.json"), "w") as f:
            json.dump(settings, f)
    lab.game("host", "h1", "--menu-script", f"key,select,select,up,select,type:{WORD},select,wait:480,down,select", "--name", "Host", "--id", "host", "--saves", lab.path("saves"),
             "--quit-after", "3000", "--script", "none:2000")
    code = lab.said("host", r"The host screen's code: (\w{3} \w{3})@")
    guest = lab.game("guest", "h2", "--menu-script", f"key,select,right,select,select,select,type:{code[1]}@{LOBBY},select,up,up,select,type:wrong horse,select,home,delete,delete,delete,delete,delete,type:correct,select",
                     "--name", "Guest", "--id", "guest-1", "--quit-after", "1500")
    guest.wait(timeout=90)
    said = lab.report("guest")
    lab.check(any(l.endswith("Waiting for the host to start...") for l in said["log"]), "the guest waits for the host")
    asked = [l.split("The join screen: ", 1)[1] for l in said["log"] if "The join screen: The game has" in l or "The join screen: Wrong" in l]
    lab.check(asked == ["The game has a password.", "Wrong password."], f"is asked for the password, and told of a wrong one ({asked})")
    lab.check(said["welcome"] == "Joined", f"and is in the game with it ({said['welcome']}, {said['status']})")
    lab.check(not any(w in l for w in (WORD, "wrong horse") for l in said["log"] + lab.log("host")), "neither log has the password")


@case()
def case_another_key(lab):
    # The same player from another computer: their ship isn't given out till the host has said yes to its key's sign.
    key = lab.path("another.pem")
    subprocess.run(["openssl", "genpkey", "-algorithm", "EC", "-pkeyopt", "ec_paramgen_curve:P-256", "-out", key], check=True, capture_output=True)
    public = base64.b64encode(subprocess.run(["openssl", "pkey", "-in", key, "-pubout", "-outform", "DER"], check=True, capture_output=True).stdout)
    letters = "23456789BCDFGHJKMNPQRSTVWXYZ"
    sign = "".join(letters[b % len(letters)] for b in hashlib.sha256(b"Attack on Crateris: a key's sign\n" + public).digest()[:12])
    sign = "-".join(sign[i:i + 4] for i in (0, 4, 8))
    _, code = lab.host(2400, "--script", ",".join([f"none:120,chat:/allow Guest {sign}"] * 18))
    lab.joined(lab.guest(code))
    [mine] = os.listdir(lab.path("guest/keys"))
    shutil.copy(key, lab.path("guest/keys/" + mine))
    again = lab.guest(code, 720)
    lab.check(any("Waiting for the host to say it's you" in l and sign in l for l in again["log"]), "with another key they wait for the host, their sign shown")
    lab.check(again["welcome"] == "Rejoined", f"and have their ship after the host's yes ({again['welcome']}, {again['status']})")
    lab.check(any("may have their ship" in l for l in lab.log("host")), "which the host gave in the chat")
    lab.check(not any("disconnect_peer" in l for l in lab.log("host")), "the host lets no one go who has left already")


@case("nopunch")
def case_no_punching(lab):
    # What the packets the host sends are for: without them no one gets in.
    _, code = lab.host(900)
    lab.check(lab.guest(code, 400)["status"].startswith(NO_WAY), "without the host's packets the guest can't get in, and is told so")


@case("symmetric")
def case_symmetric_routers(lab):
    _, code = lab.host(900)
    lab.check(lab.guest(code, 400)["status"].startswith(NO_WAY), "routers that can't be known beforehand: the guest is told so")


@case()
def case_service_restarts(lab):
    # The service goes away and comes back: the host has the same code, and a guest gets in by it.
    _, code = lab.host(1200)
    lab.stop(lab.processes[0])
    lab.check(lab.said("host", "the connection broke") is not None, "the host sees the service go")
    lab.lobby("lobby-again")
    lab.check(lab.said("host", "connected again, the code as it was") is not None, "it has its code again")
    lab.joined(lab.guest(code))


@case()
def case_refused(lab):
    os.makedirs(lab.path("host"))
    with open(lab.path("host/bans.json"), "w") as f:
        json.dump({"Version": 1, "Bans": [{"Id": "guest-1", "Name": "Guest"}]}, f)
    host, code = lab.host(900)
    guest = lab.guest(code)
    lab.check(guest["status"] == "You're banned from this host's games." and guest["lobby"] == {"tries": 0}, f"a banned guest is told so, and not where the host is ({guest['status']}, {guest['lobby']})")
    wrong = lab.guest("222 222", name="wrong", player="guest-2")
    lab.check(wrong["status"] == "No game has that code.", f"a wrong code is said to be one ({wrong['status']})")
    lab.joined(lab.guest(code, name="other", player="guest-3"), what="another at the banned one's home is in the game")


@case()
def case_melee(lab):
    _, code = lab.host(700, "--melee")
    guest = lab.guest(code)
    lab.check(guest["mode"] == "melee" and guest["lobby"] == {"tries": 1}, f"a guest is in the Super Melee ({guest['mode']}, {guest['status']})")


def stun():
    """A STUN server on the internet between the homes."""
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    s.bind(("203.0.113.100", 3478))
    while True:
        asked, (ip, port) = s.recvfrom(1500)
        if len(asked) == 20 and asked[:2] == b"\0\1":
            seen = bytes(a ^ b for a, b in zip(socket.inet_aton(ip), asked[4:8]))
            s.sendto(b"\1\1\0\x0c" + asked[4:20] + struct.pack(">HHBBH", 0x20, 8, 0, 1, port ^ 0x2112) + seen, (ip, port))


def router():
    """A home router's UPnP, as much of it as the game asks for: what it's told is said."""
    kind = "urn:schemas-upnp-org:service:WANIPConnection:1"
    page = f"""<?xml version="1.0"?><root xmlns="urn:schemas-upnp-org:device-1-0"><specVersion><major>1</major><minor>0</minor></specVersion>
<device><deviceType>urn:schemas-upnp-org:device:InternetGatewayDevice:1</deviceType><friendlyName>r1</friendlyName><UDN>uuid:1</UDN><deviceList>
<device><deviceType>urn:schemas-upnp-org:device:WANDevice:1</deviceType><UDN>uuid:2</UDN><serviceList><service>
<serviceType>urn:schemas-upnp-org:service:WANCommonInterfaceConfig:1</serviceType><serviceId>urn:upnp-org:serviceId:WANCommonIFC1</serviceId>
<controlURL>/common</controlURL><eventSubURL>/events</eventSubURL><SCPDURL>/scpd.xml</SCPDURL></service></serviceList><deviceList>
<device><deviceType>urn:schemas-upnp-org:device:WANConnectionDevice:1</deviceType><UDN>uuid:3</UDN><serviceList><service>
<serviceType>{kind}</serviceType><serviceId>urn:upnp-org:serviceId:WANIPConn1</serviceId><controlURL>/control</controlURL>
<eventSubURL>/events</eventSubURL><SCPDURL>/scpd.xml</SCPDURL></service></serviceList></device></deviceList></device></deviceList></device></root>"""
    answers = {"GetStatusInfo": "<NewConnectionStatus>Connected</NewConnectionStatus><NewLastConnectionError>ERROR_NONE</NewLastConnectionError><NewUptime>9</NewUptime>",
               "GetExternalIPAddress": "<NewExternalIPAddress>1.2.3.4</NewExternalIPAddress>"}   # (one for examples isn't taken for a router's)

    class Page(BaseHTTPRequestHandler):
        def say(self, text):
            self.send_response(200)
            self.send_header("Content-Type", "text/xml")
            self.send_header("Content-Length", str(len(text)))
            self.end_headers()
            self.wfile.write(text.encode())

        def do_GET(self):
            self.say(page)

        def do_POST(self):
            asked = self.rfile.read(int(self.headers["Content-Length"])).decode()
            action = self.headers["SOAPAction"].strip('"').split("#")[1]
            to = re.search(r"<NewInternalClient>(.*?)<", asked)
            print(action, to[1] if to else "-", flush=True)
            self.say(f'<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">'
                     f'<s:Body><u:{action}Response xmlns:u="{kind}">{answers.get(action, "")}</u:{action}Response></s:Body></s:Envelope>')

        def log_message(self, *_):
            pass

    threading.Thread(target=ThreadingHTTPServer(("192.168.1.1", 5000), Page).serve_forever, daemon=True).start()
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    s.bind(("", 1900))
    s.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP, socket.inet_aton("239.255.255.250") + socket.inet_aton("192.168.1.1"))
    print("ready", flush=True)
    while True:
        asked, who = s.recvfrom(1500)
        if asked.startswith(b"M-SEARCH") and (what := re.search(rb"(?mi)^ST: *(\S+)", asked)):
            s.sendto(f"HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=99\r\nEXT:\r\nLOCATION: http://192.168.1.1:5000/\r\nST: {what[1].decode()}\r\nUSN: uuid:1::{what[1].decode()}\r\n\r\n".encode(), who)


def inside(name, out):
    """A case, in its own namespaces."""
    kind, run = CASES[name]
    subprocess.run(["bash", "-c", NETWORK], check=True, env=dict(os.environ, KIND=kind))
    threading.Thread(target=stun, daemon=True).start()
    lab = Lab(out)
    try:
        lab.lobby()
        run(lab)
    except Exception as e:
        lab.check(False, f"stopped short: {type(e).__name__}: {e}")
    finally:
        for p in lab.processes:
            lab.stop(p)
    return 1 if lab.failed else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("cases", nargs="*", metavar="CASE", help=", ".join(CASES))
    parser.add_argument("--out", help="the folder for the files (one of its own in the temporary folder)")
    parser.add_argument("--jobs", type=int, default=max(2, (os.cpu_count() or 4) // 4), help="how many cases at once")
    parser.add_argument("--inside", help=argparse.SUPPRESS)
    parser.add_argument("--router", action="store_true", help=argparse.SUPPRESS)
    args = parser.parse_args()
    if args.router:
        router()
    if args.inside:
        sys.exit(inside(args.inside, args.out))
    if unknown := [c for c in args.cases if c not in CASES]:
        parser.error(f"no such case: {', '.join(unknown)} (there are {', '.join(CASES)})")
    if not os.path.isfile(os.environ.get("CRATERIS_CONTENT", "")):
        sys.exit("CRATERIS_CONTENT has to name the UQM content package.")
    if not os.path.isdir(os.path.join(REPO, "server/lobby/node_modules")):
        sys.exit("The lobby service isn't installed: (cd server/lobby && npm ci)")
    if missing := [t for t in ("unshare", "ip", "nft") if not shutil.which(t)]:
        sys.exit(f"Needs {', '.join(missing)}.")
    out = args.out or tempfile.mkdtemp(prefix="crateris-codes-")

    def play(name):
        folder = os.path.join(out, name)
        shutil.rmtree(folder, ignore_errors=True)
        os.makedirs(folder)
        began = time.time()
        try:
            done = subprocess.run(["unshare", "-Urnm", "--kill-child", sys.executable, os.path.abspath(__file__), "--inside", name, "--out", folder],
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=180)
            code, said = done.returncode, done.stdout
        except subprocess.TimeoutExpired as e:
            code, said = 1, f"{(e.stdout or b'').decode()}FAIL not done in 180 s\n"
        print(f"== {name} ({time.time() - began:.0f} s)\n{said}", end="", flush=True)
        return code

    with ThreadPoolExecutor(args.jobs) as pool:
        failed = [n for n, code in zip(args.cases or CASES, pool.map(play, args.cases or CASES)) if code]
    print(f"{'FAILED: ' + ', '.join(failed) if failed else 'All passed'}. Files in {out}")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
