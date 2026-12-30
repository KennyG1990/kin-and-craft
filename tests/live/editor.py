"""Drives the published stable editor through one disposable world.

It has its own ports and folders, so it runs next to the development editor. They only share the memory.

Set VS_EDITOR_HOME to an unpacked release. Everything is checked before anything starts.

    python -B tests/live/editor.py                              only checks, starts nothing
    python -B tests/live/editor.py open run/local-01/engine     opens the editor and leaves it open

While an editor is open that way, every trial runs inside it, one after the other. Without one, a trial opens
an editor for itself and closes it at the end. Stop the second command, or close the editor, when you are done.
"""
import base64
from cmath import rect
import ctypes
import json
from math import radians
import msvcrt
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import sys
import time
from urllib.error import HTTPError
from urllib.request import ProxyHandler, Request, build_opener
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
GAME, EDITOR = 47800, 47801
NEEDED_GB = 3.0  # A game with a small test world takes 2.8 GB.
PROGRAMS = ("VsLive.Editor.exe", "VsLive.Engine.exe", "VsLive.Mcp.exe", "LiveCore.dll")
WEB = build_opener(ProxyHandler({}))
WINDOWS = ctypes.WinDLL("kernel32", use_last_error=True)
WINDOWS.OpenProcess.restype = WINDOWS.CreateJobObjectW.restype = ctypes.c_void_p


class Refused(Exception):
    """Nothing was started."""


def release():
    """The stable editor's folder. Development builds have no clean release marker."""
    setting = os.environ.get("VS_EDITOR_HOME", "").strip()
    if not setting:
        raise Refused("Set VS_EDITOR_HOME to the folder of the published stable editor.")
    home = Path(setting).resolve()
    marker = home / "RELEASE.json"
    if not marker.is_file() or (home / ".git").exists():
        raise Refused(f"{home} is not a published release of the editor.")
    facts = json.loads(marker.read_text("utf-8-sig"))
    if facts.get("dirty") is not False or not re.fullmatch(r"v\d+\.\d+\.\d+", str(facts.get("version"))):
        raise Refused(f"{home} is a development build. Use a published release.")
    if (facts.get("defaultGamePort"), facts.get("defaultEditorPort")) != (GAME, EDITOR):
        raise Refused(f"{home} does not use the stable ports {GAME} and {EDITOR}.")
    for name in PROGRAMS:
        if not (home / "bin" / name).is_file():
            raise Refused(f"The editor in {home} is incomplete. {name} is missing.")
    return home, facts


def running(folder):
    """Process ids of programs started from this folder."""
    ids, size, found = (ctypes.c_ulong * 8192)(), ctypes.c_ulong(), []
    if not WINDOWS.K32EnumProcesses(ids, ctypes.sizeof(ids), ctypes.byref(size)):
        raise ctypes.WinError(ctypes.get_last_error())
    prefix = str(folder).lower() + "\\"
    for pid in ids[:size.value // 4]:
        handle = ctypes.c_void_p(WINDOWS.OpenProcess(0x1000, False, pid))
        if handle:
            path, length = ctypes.create_unicode_buffer(32768), ctypes.c_ulong(32768)
            if WINDOWS.QueryFullProcessImageNameW(handle, 0, path, ctypes.byref(length)) and path.value.lower().startswith(prefix):
                found.append(pid)
            WINDOWS.CloseHandle(handle)
    return found


def busy(port):
    with socket.socket() as probe:
        probe.settimeout(1)
        if probe.connect_ex(("127.0.0.1", port)) == 0:
            return True
    with socket.socket() as probe:
        probe.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        try:
            probe.bind(("127.0.0.1", port))
        except OSError:
            return True
    return False


def free_gb():
    class Memory(ctypes.Structure):
        _fields_ = [("length", ctypes.c_ulong), ("load", ctypes.c_ulong)] + [
            (name, ctypes.c_ulonglong) for name in ("total", "free", "a", "b", "c", "d", "e")]
    memory = Memory(length=ctypes.sizeof(Memory))
    if not ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(memory)):
        raise ctypes.WinError()
    return memory.free / 2**30


class Family:
    """The editor and everything it starts. They end together, even if this script is killed."""

    def __init__(self, process):
        class Limits(ctypes.Structure):
            _fields_ = [("a", ctypes.c_int64), ("b", ctypes.c_int64), ("flags", ctypes.c_uint32), ("c", ctypes.c_size_t),
                        ("d", ctypes.c_size_t), ("e", ctypes.c_uint32), ("f", ctypes.c_size_t), ("g", ctypes.c_uint32),
                        ("h", ctypes.c_uint32), ("io", ctypes.c_uint64 * 6), ("sizes", ctypes.c_size_t * 4)]
        self.group = ctypes.c_void_p(WINDOWS.CreateJobObjectW(None, None))
        limits = Limits(flags=0x2000)  # End every member when the last handle closes.
        if not (self.group and WINDOWS.SetInformationJobObject(self.group, 9, ctypes.byref(limits), ctypes.sizeof(limits)) and
                WINDOWS.AssignProcessToJobObject(self.group, ctypes.c_void_p(int(process._handle)))):
            raise ctypes.WinError(ctypes.get_last_error())

    def end(self):
        WINDOWS.TerminateJobObject(self.group, 1)


def opened(home):
    """The editor that was opened for all trials, or None."""
    try:
        desk = json.loads((home / "run/villagers-open.json").read_text("utf-8"))
    except (OSError, ValueError):
        return None
    return desk if desk["process"] in running(home) else None


class Opened:
    """That editor's process. This script did not start it."""

    def __init__(self, pid):
        self.pid = pid

    def poll(self):
        return None if alive(self.pid) else 0


def vacant(home):
    here = running(home)
    if here:
        raise Refused(f"The stable editor is already running (process {here[0]}).")
    for port in (GAME, EDITOR):
        if busy(port):
            raise Refused(f"Port {port} is in use by another program.")


def preflight():
    home, facts = release()
    if not opened(home):
        vacant(home)
    free = free_gb()
    if free < NEEDED_GB:
        raise Refused(f"Only {free:.1f} GB of memory is free. A game needs at least {NEEDED_GB:g} GB.")
    return home, facts


def personal():
    """Sizes and times of personal worlds, mods and settings, to show that a run left them alone."""
    base = Path(os.environ["APPDATA"]) / "VintagestoryData"
    files = [p for name in ("Saves", "Mods", "ModConfig") for p in (base / name).rglob("*") if p.is_file()]
    files += [p for p in [base / "clientsettings.json"] if p.is_file()]
    return {str(p.relative_to(base)): (p.stat().st_size, p.stat().st_mtime_ns) for p in files}


def wait(check, seconds, what):
    limit = time.monotonic() + seconds
    while time.monotonic() < limit:
        try:
            value = check()
            if value:
                return value
        except OSError:
            pass  # The program is not answering yet.
        time.sleep(.5)
    raise TimeoutError(f"Waited {seconds} seconds for {what}.")


def alive(pid):
    handle = ctypes.c_void_p(WINDOWS.OpenProcess(0x1000, False, pid))
    if not handle:
        return False
    code = ctypes.c_ulong()
    WINDOWS.GetExitCodeProcess(handle, ctypes.byref(code))
    WINDOWS.CloseHandle(handle)
    return code.value == 259


def close_windows(pid):
    """Asks a program to close, like clicking the X. Returns whether it had a window."""
    desktop, asked = ctypes.WinDLL("user32"), []

    @ctypes.WINFUNCTYPE(ctypes.c_int, ctypes.c_void_p, ctypes.c_void_p)
    def visit(window, _):
        owner = ctypes.c_ulong()
        desktop.GetWindowThreadProcessId(ctypes.c_void_p(window), ctypes.byref(owner))
        if owner.value == pid and desktop.IsWindowVisible(ctypes.c_void_p(window)):
            desktop.PostMessageW(ctypes.c_void_p(window), 0x10, None, None)
            asked.append(window)
        return True
    desktop.EnumWindows(visit, None)
    return bool(asked)


class Session:
    """One editor, one game and one disposable world. Use it in a with block."""

    def __init__(self, simulation, mods, saved=None):
        """Saved: the data folder of a server trial. Its world is copied, and the player joins that instead of a new one."""
        self.saved = saved and Path(saved).resolve()
        self.simulation, self.sources = Path(simulation).resolve(), [Path(m).resolve() for m in mods]
        if not (self.simulation / "SocietySim.Cli.exe").is_file():
            raise Refused(f"No Society Sim program in {self.simulation}. Build it with scripts/village-sim.ps1.")
        self.home, self.facts = preflight()
        self.desk = opened(self.home)
        self.world = self.desk["world"] if self.desk else "vs-live-test-" + uuid4().hex[:10]
        self.out = ROOT / "run/live" / self.world
        # The editor accepts a test world only when its mods and save are inside its own run folder.
        self.mods = self.home / "run/villagers" / self.world
        self.save = self.home / "run/editor/test-saves" / self.world / (self.world + ".vcdbs")
        self.society = self.out / "society"
        self.process = self.engine = self.family = self.turn = None

    def launch(self, *options):
        return [str(self.home / "bin/VsLive.Editor.exe"), *options, "--api-port", str(GAME),
                "--world", self.world, "--mod", str(self.mods / self.sources[0].name)]

    def __enter__(self):
        try:
            self.alone()
            self.before = personal()
            if self.desk:
                self.process = Opened(self.desk["process"])
                self.settle()
            self.supply()
            if self.saved:
                self.save.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(next((self.saved / "Saves").glob("*.vcdbs")), self.save)
                shutil.copytree(self.saved / "ModData", self.out / "data/ModData", dirs_exist_ok=True)
            if self.desk:
                print("Editor", self.facts["version"], "stays open, process", self.process.pid, "world", self.world, flush=True)
                self.editor("open", {"mod": str(self.mods / self.sources[0].name)})  # A new world starts with the last one opened.
                self.play()
            else:
                vacant(self.home)
                self.start("--play")
                self.ready()
            for source in self.sources[1:]:
                self.open(self.mods / source.name)
            return self
        except BaseException:
            self.close()
            raise

    def supply(self):
        """Fresh copies. An open editor watches its mod folder, so replace what is in it and never the folder."""
        for source, copy in [(self.simulation, self.society / "engine")] + [(m, self.mods / m.name) for m in self.sources]:
            for old in [p for p in copy.rglob("*") if p.is_file() and not (source / p.relative_to(copy)).is_file()]:
                old.unlink()
            shutil.copytree(source, copy, ignore=shutil.ignore_patterns("bin", "obj", "__pycache__"), dirs_exist_ok=True)

    def settle(self):
        """Ends a game that an earlier trial left behind, and puts its world and results aside."""
        if self.editor()["gameRunning"]:
            self.editor("stop", {})
            wait(lambda: not self.editor()["gameRunning"], 90, "the earlier game to end")
        aside = self.out / "earlier" / time.strftime("%m%d-%H%M%S")
        aside.mkdir(parents=True)
        for item in [*self.out.iterdir(), *self.save.parent.glob("*"), *self.society.iterdir()]:
            if item.name not in ("data", "society", "engine", "earlier"):
                shutil.move(item, aside / item.name)

    def start(self, *options):
        environment = {k: v for k, v in os.environ.items() if not k.upper().startswith(("VSLIVE_", "VILLAGE_"))}
        environment.update(VSLIVE_API_PORT=str(GAME), VSLIVE_TEST_WORLD=self.world, VSLIVE_MUTE="1",
                           VSLIVE_DATA_PATH=str(self.out / "data"), VSLIVE_LAYOUT_PROFILE="villagers",
                           VILLAGE_SOCIETY_HOME=str(self.society), VILLAGE_SEMANTIC="0")
        self.process = subprocess.Popen(self.launch(*options), cwd=self.home, env=environment)
        self.family = Family(self.process)
        print("Editor", self.facts["version"], "process", self.process.pid, "world", self.world, flush=True)

    def stay(self):
        """Opens the editor for all trials and waits until someone closes it."""
        note = self.home / "run/villagers-open.json"
        try:
            self.alone()
            if self.desk:
                raise Refused("The editor is already open.")
            vacant(self.home)
            self.supply()
            self.start()
            wait(self.editor, 60, "the editor to answer")
            note.write_text(json.dumps(dict(process=self.process.pid, world=self.world)), "utf-8")
            self.turn.close()  # Now the trials take turns.
            self.turn = None
            print("The editor is open for trials.", flush=True)
            self.process.wait()
        finally:
            if self.family:
                self.family.end()
            if self.turn:
                self.turn.close()

    def __exit__(self, kind, *_):
        if kind and self.engine:
            self.attempt("No picture of the failure.", lambda: self.photo("failure"))
            self.attempt("No details of the failure.", lambda: (self.out / "failure.json").write_text(
                json.dumps({name: self.api(name) for name in ("status", "player", "chat", "entities?code=kinandcraft:*")}, indent=2), "utf-8"))
            for log in ("server-main", "server-debug"):  # The game keeps only the last few of them.
                self.attempt(f"No {log} log of the failure.", lambda: shutil.copyfile(self.out / f"data/Logs/{log}.log", self.out / f"failure-{log}.log"))
        self.close()
        changed = self.changed()
        if changed and kind is None:
            raise AssertionError(f"Personal game files changed during the run: {changed}")
        if changed:
            print("Personal game files changed during the run:", changed, flush=True)

    def alone(self):
        """One run at a time on this computer. Windows gives this back even if the script is killed."""
        path = self.home / "run/villagers.lock"
        path.parent.mkdir(exist_ok=True)
        self.turn = open(path, "a+b")
        try:
            self.turn.seek(0)
            msvcrt.locking(self.turn.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            self.turn.close()
            self.turn = None
            raise Refused("Another live trial is running.") from None
        forget(ROOT / "run/live")  # A killed run cannot clean up after itself.

    # Talking to the editor and the game

    def api(self, path, body=None, port=None):
        request = Request(f"http://127.0.0.1:{port or GAME}/{path}", None if body is None else json.dumps(body).encode(),
                          {"Content-Type": "application/json"})
        try:
            for again in range(4):
                try:
                    with WEB.open(request, timeout=180) as reply:
                        return json.load(reply)
                except HTTPError as slow:
                    if slow.code != 504 or body is not None or again == 3:  # The game was busy for a moment. Reading once more changes nothing.
                        raise
                    time.sleep(3)
        except OSError:
            # Nobody will answer any more, so there is nothing to wait for.
            if (port or GAME) == GAME and self.engine and not alive(self.engine):
                raise RuntimeError("The game has ended.") from None
            raise

    def editor(self, path="state", body=None):
        return self.api(path, body, EDITOR)

    def ready(self):
        logs, began = self.out / "data/Logs", time.time()

        def inside():
            if self.process.poll() is not None:
                raise RuntimeError("The editor closed while starting.")
            state = self.editor()
            if state.get("entryError"):
                raise RuntimeError(state["entryError"])
            # The editor goes on waiting for a world that could not start.
            server, client = logs / "server-main.log", logs / "client-main.log"
            if server.exists() and server.stat().st_mtime > began and "Exception thrown by server during startup" in server.read_text("utf-8-sig", errors="replace"):
                raise RuntimeError("The world could not start. " + "\n".join(re.findall(r"\[Error\].*(?:\n +at .*)*", client.read_text("utf-8-sig", errors="replace"))[:2]))
            if state["gameInViewport"]:
                status = self.api("status")
                if status.get("screen") == "GuiScreenDisconnected":
                    raise RuntimeError("The game closed the world by itself. " + "\n".join(re.findall(r"\[Error\].*", server.read_text("utf-8-sig", errors="replace"))[-1:]))
                return status if status["phase"] == "in world" else None
        status = wait(inside, 900, "the world to open")  # On a busy computer the game has taken five minutes for its mods and textures.
        self.engine = status["process"]
        if status["world"] != self.world:
            raise RuntimeError(f"The editor opened {status['world']} instead of the test world.")
        time.sleep(2)  # The first character screen can pause the game just after entry.
        self.api("dialogs/close", {})
        wait(lambda: self.api("status")["paused"] is False, 20, "the game to run")
        self.healthy()

    def open(self, folder):
        reply = self.editor("open", {"mod": str(folder)})
        if not reply.get("joined"):
            raise RuntimeError(f"{folder.name} did not join the world. {reply}")
        self.healthy()

    def healthy(self):
        failures = self.api("failures")
        if failures["last"]:
            raise RuntimeError(f"The mod failed in the game. {json.dumps(failures['failures'])[:600]}")
        # What the game does not find for our blocks is a grey spot with question marks for the players.
        lost = {line.split("[Warning] ", 1)[-1] for line in (self.out / "data/Logs/client-main.log").read_text("utf-8", "replace").splitlines()
                if "not found" in line and "kinandcraft:" in line}
        if lost:
            raise RuntimeError(f"The game misses pictures of the mod. {sorted(lost)[:5]}")

    def command(self, text, expected, refused=False):
        kind = "CommandError" if refused else "CommandSuccess"
        chat = self.out / "data/Logs/client-chat.log"
        before = chat.stat().st_size if chat.exists() else 0
        replies = self.api("command", {"text": "/" + text, "wait_ms": 750})["replies"]
        # A busy computer may answer later, or only say something else so far. The game writes everything down.
        if not any(r["type"] == "CommandError" or r["type"] == kind and expected in r["text"] for r in replies):
            def late():
                with chat.open("rb") as log:
                    log.seek(before)
                    return [line for line in log.read().decode("utf-8", "replace").splitlines() if "[Chat] " in line and expected in line]
            try:
                replies += [dict(type=kind, text=line.split("[Chat] ", 1)[-1].rsplit(" @ ", 1)[0]) for line in wait(late, 10, "an answer")]
            except TimeoutError:
                pass
        print("/" + text, "->", [r["text"] for r in replies], flush=True)
        for reply in replies:
            if reply["type"] == kind and expected in reply["text"]:
                return reply["text"]
        problem = AssertionError(f"/{text} did not answer {expected!r}: {replies}")
        problem.refused = any(reply["type"] == "CommandError" for reply in replies)
        raise problem

    def aim(self, point, stand):
        self.api("teleport", dict(zip("xyz", stand)))
        time.sleep(.8)
        self.api("look", {axis: at - .5 for axis, at in zip("xyz", point)})  # It aims at the middle of a block.
        time.sleep(.7)

    def choose(self, block, stand, text, expected, refused=False):
        """Looks at a block and gives a command about it. On a slow computer the look can arrive after the
        command, so a clear refusal is tried again, from another side in case a villager stands in between.
        No answer at all is a failure, because it may have worked."""
        x, z = block[0] + .5, block[2] + .5
        for tries, turn in zip(range(5, -1, -1), (0, 0, 25, -25, 50, -50)):
            turned = complex(stand[0] - x, stand[2] - z) * rect(1, radians(turn))
            self.aim((x, block[1] + .4, z), (x + turned.real, stand[1], z + turned.imag))
            try:
                return self.command(text, expected, refused)
            except AssertionError as problem:
                if not problem.refused or not tries:
                    raise
                at = self.api("player")  # Its lookingAt stays empty as long as nobody plays in the view of the editor.
                print("  Looking again. The player stands and looks", at["shown"], at["yaw"], at["pitch"], flush=True)

    def photo(self, name):
        call = {"jsonrpc": "2.0", "id": 1, "method": "tools/call",
                "params": {"name": "vs_screenshot", "arguments": {"target": "game", "max_width": 1280}}}
        done = subprocess.run([str(self.home / "bin/VsLive.Mcp.exe")], input=json.dumps(call) + "\n", capture_output=True,
                              text=True, encoding="utf-8", timeout=90, check=True,
                              env={**os.environ, "VSLIVE_API_PORT": str(GAME)})
        result = json.loads(done.stdout)["result"]
        if result.get("isError"):
            raise RuntimeError(str(result)[:300])
        (self.out / (name + ".png")).write_bytes(base64.b64decode(result["content"][-1]["data"]))

    # Saving, reopening and closing

    def stop(self):
        """Saves the world and ends the game. The editor stays open."""
        self.healthy()
        reply = self.editor("stop", {})
        if not reply["stopped"]:
            raise RuntimeError(f"The game did not stop. {reply['reason']}")
        wait(lambda: not alive(self.engine), 90, "the game to end")
        self.engine = None
        files = [f for f in self.save.parent.iterdir() if f.is_file()]  # The editor keeps a ModConfig folder there.
        if files != [self.save] or not self.save.stat().st_size:
            raise RuntimeError(f"The world was not saved cleanly. {[f.name for f in files]}")

    def play(self):
        reply = self.editor("play", {"world": self.world})
        if not reply["started"]:
            raise RuntimeError(f"The world did not start. {reply['reason']}")
        self.ready()
        # A world that has only just opened can be too busy for its first command.
        wait(lambda: self.api("command", {"text": "/time", "wait_ms": 750})["replies"], 60, "the game to answer")

    def close(self):
        """Ends only what this run started. One failed step never stops the next."""
        if not self.turn:
            return
        if self.process and self.process.poll() is None:
            self.attempt("The game did not save on the way out.",
                         lambda: self.editor()["gameRunning"] and self.editor("stop", {}))
            if not self.desk:
                self.attempt("The editor did not close by itself.", self.leave)
        if self.family:
            self.family.end()
        elif self.process and not self.desk:
            self.process.kill()
        ended = self.desk or not self.process or self.attempt(
            "The editor is still running.", lambda: self.process.wait(30) is not None)
        if self.engine and ended:
            self.attempt("The game is still running.", lambda: wait(lambda: not alive(self.engine), 30, "it to end"))
        self.attempt("The copied sign-in is still in the run folder.", lambda: forget(self.out))
        self.turn.close()
        self.turn = None

    def leave(self):
        if close_windows(self.process.pid):
            self.process.wait(30)

    @staticmethod
    def attempt(problem, action):
        try:
            action()
            return True
        except Exception as error:
            print(problem, type(error).__name__, error, flush=True)
            return False

    def changed(self):
        after = personal()
        return [name for name in {**self.before, **after} if self.before.get(name) != after.get(name)][:5]


def country(source):
    """The mod together with what makes the new world one with hills and forests. A mod that changes animals of the game cannot join
    a world that runs already, and the world gets its kind when it begins. So both of them have to be in the first mod."""
    both = Path(source) / "run/country/Villagers"
    if both.exists():
        shutil.rmtree(both)
    shutil.copytree(Path(source) / "Villagers", both, ignore=shutil.ignore_patterns("bin", "obj"))
    shutil.copy2(Path(source) / "tests/live/Country/Country.cs", both / "Country.cs")
    return both


def forget(folder):
    """The game copies the player's sign-in into its data folder. Never keep it."""
    for copy in folder.rglob("clientsettings*"):
        for again in range(20):
            try:
                copy.unlink(missing_ok=True)
                break
            except OSError:
                if again == 19:
                    raise
                time.sleep(.25)


if __name__ == "__main__":
    if len(sys.argv) == 3 and sys.argv[1] == "open":
        try:
            Session(sys.argv[2], [ROOT / "Villagers"]).stay()
        except Refused as reason:
            raise SystemExit(f"Not started. {reason}")
        except KeyboardInterrupt:
            pass
        raise SystemExit(0)
    try:
        folder, facts = preflight()
    except Refused as reason:
        raise SystemExit(f"Not ready. {reason}")
    print("Ready.", folder, facts["version"])
