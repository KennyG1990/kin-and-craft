"""Checks the live driver against a stand-in editor. No game, no lock and no published editor are used."""
import http.server
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import threading

import editor

IDLE = "import time; time.sleep(300)"
KILLED = """
import subprocess, sys, time
sys.path.insert(0, sys.argv[1])
import editor
editor.GAME, editor.EDITOR = map(int, sys.argv[4:6])
process = subprocess.Popen([sys.executable, "-B", sys.argv[2], "alone", *sys.argv[3:6], "works", "--play"], stdout=subprocess.DEVNULL)
family = editor.Family(process)
ask = editor.Session.__new__(editor.Session)
print(process.pid, flush=True)
print(editor.wait(lambda: ask.api("status")["process"], 30, "the game"), flush=True)
time.sleep(120)
"""


def stand_in(world, save, game, port, mode, *options):
    """Plays the editor and the game. A child process plays the engine."""
    state = dict(engine=None, failures=0, joined=[])

    def play():
        if mode != "refuses":
            state["engine"] = subprocess.Popen([sys.executable, "-c", IDLE], stdin=subprocess.DEVNULL,
                                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    def stop():
        save.parent.mkdir(parents=True, exist_ok=True)
        save.write_bytes(b"world")
        state["engine"].kill()
        state["engine"].wait()
        state["engine"] = None

    asked = {}

    class Reply(http.server.BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def do_GET(self):
            self.answer({})

        def do_POST(self):
            self.answer(json.loads(self.rfile.read(int(self.headers["Content-Length"]))))

        def answer(self, body):
            path, up = self.path.strip("/"), state["engine"] is not None
            if self.server.server_port == port:
                if path == "play":
                    play()
                elif path == "stop":
                    if mode == "stuck":
                        return self.send(dict(stopped=False, reason="the game did not answer"))
                    stop()
                elif path == "open":
                    state["joined"].append(Path(body["mod"]).name)
                elif path == "opened":
                    return self.send(state["joined"])
                error = "The mod has an error." if mode == "refuses" else None
                self.send(dict(gameRunning=up, gameInViewport=up, entryError=error, started=True, stopped=True,
                               joined=True, reason=None))
            elif path == "failures":
                self.send(dict(last=len(state["joined"]) if mode == "fails" else 0, failures=["broken mod"]))
            elif path == "command":
                text = body["text"]
                asked[text] = asked.get(text, 0) + 1
                early = text == "/late" and asked[text] < 3 or text == "/never"
                self.send(dict(replies=[] if text == "/silent" else
                               [dict(text="Done " + text, type="CommandError" if early else "CommandSuccess")]))
            else:
                self.send(dict(phase="in world", world=world, process=up and state["engine"].pid, paused=False))

        def send(self, value):
            data = json.dumps(value).encode()
            self.send_response(200)
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

    if "--play" in options:
        play()
    servers = [http.server.ThreadingHTTPServer(("127.0.0.1", n), Reply) for n in (game, port)]
    threading.Thread(target=servers[0].serve_forever, daemon=True).start()
    servers[1].serve_forever()


def free_ports():
    with socket.socket() as a, socket.socket() as b:
        a.bind(("127.0.0.1", 0))
        b.bind(("127.0.0.1", 0))
        return a.getsockname()[1], b.getsockname()[1]


def check(ok, what):
    if not ok:
        raise SystemExit("FAIL " + what)
    print("PASS", what, flush=True)


def main(temp):
    editor.ROOT, home = temp / "repo", temp / "editor"
    (home / "bin").mkdir(parents=True)
    for name in editor.PROGRAMS:
        (home / "bin" / name).write_text("stand-in")
    engine, mod, helper = temp / "engine", temp / "Villagers", temp / "Site"
    for folder in (engine, mod, helper):
        folder.mkdir()
        (folder / "SocietySim.Cli.exe").write_text("stand-in")
    os.environ["APPDATA"] = str(temp / "appdata")
    world_file = temp / "appdata/VintagestoryData/Saves/mine.vcdbs"
    world_file.parent.mkdir(parents=True)
    world_file.write_text("personal")
    editor.GAME, editor.EDITOR = free_ports()
    facts = dict(version="v1.0.0", dirty=False, defaultGamePort=editor.GAME, defaultEditorPort=editor.EDITOR)
    marker = home / "RELEASE.json"

    def publish(**changes):
        marker.write_text(json.dumps({**facts, **changes}))
    publish()
    os.environ["VS_EDITOR_HOME"] = str(home)
    locks, held, after_take = [], [], []

    def lock(action, why=None):
        """Behaves like the shared board, which lets one agent take a lock twice."""
        locks.append(action)
        if action == "take":
            if held and not held[0].startswith("Claude:"):
                raise editor.Refused("Game lock: held by Gemini")
            held[:] = [f"Claude: {why}"]
            for step in after_take:
                step()
        elif action == "release":
            held.clear()
        return "#41 [LOCK] game: " + (f"HELD  HELD by {held[0]}" if held else "FREE  FREE")
    editor.lock, editor.free_gb = lock, lambda: 16.0
    real_running, others = editor.running, []
    editor.running = lambda folder: others or real_running(folder)
    started = []

    class Trial(editor.Session):
        mode = "works"

        def launch(self, *options):
            started.append(self)
            return [sys.executable, "-B", __file__, self.world, str(self.save), str(editor.GAME), str(editor.EDITOR), self.mode, *options]

    def refused(what, word):
        locks.clear()
        try:
            Trial(engine, [mod, helper], "check")
        except editor.Refused as reason:
            return check(word in str(reason) and not started and "take" not in locks and not (temp / "repo").exists(), what)
        check(False, what)

    check(os.getpid() in editor.running(Path(sys.executable).parent) and not editor.running(home), "programs are found by their folder")

    # Everything that must stop a run before it starts.
    del os.environ["VS_EDITOR_HOME"]
    refused("a missing setting is refused", "VS_EDITOR_HOME")
    os.environ["VS_EDITOR_HOME"] = str(home)
    marker.unlink()
    refused("a folder that is not a release is refused", "not a published release")
    publish(dirty=True)
    refused("a changed build is refused", "development build")
    publish(version="v1.1.0-dev")
    refused("a development version is refused", "development build")
    publish(defaultGamePort=47810)
    refused("an editor on other ports is refused", "stable ports")
    publish()
    (home / ".git").mkdir()
    refused("a source checkout is refused", "not a published release")
    (home / ".git").rmdir()
    (home / "bin/LiveCore.dll").rename(home / "bin/away")
    refused("an incomplete editor is refused", "LiveCore.dll")
    (home / "bin/away").rename(home / "bin/LiveCore.dll")
    for port in (editor.GAME, editor.EDITOR):
        with socket.socket() as other:
            other.bind(("127.0.0.1", port))
            other.listen()
            refused("a busy port is refused", str(port))
    others.append(4242)
    refused("an editor that is already running is refused", "4242")
    others.clear()
    editor.free_gb = lambda: 2.4
    refused("too little memory is refused", "2.4 GB")
    editor.free_gb = lambda: 16.0
    held.append("Gemini: a test")
    refused("a held game lock is refused", "Gemini")
    held.clear()
    for text, who in (("something went wrong", "someone"), ("#41 [LOCK] game: FREE  FREE", None),
                      ("#41 [LOCK] game: HELD  HELD by Claude: FREE camera trial", "Claude")):
        check(editor.holder(text) == who, f"the lock answer {text!r} is understood")

    def late(what, word, release):
        """Something changes between the first check and the start."""
        locks.clear()
        try:
            with Trial(engine, [mod, helper], "check"):
                check(False, what)
        except editor.Refused as reason:
            check(word in str(reason) and not started and ("release" in locks) == release, what)
        after_take.clear()
        others.clear()
    after_take.append(lambda: held.__setitem__(0, "Claude: another run"))
    late("a second run that takes the same lock is refused and its lock is kept", "same moment", False)
    held.clear()
    after_take.append(lambda: others.append(4242))
    late("an editor that starts in between is refused and the lock is given back", "4242", True)

    def slow():
        raise editor.Refused("Game lock: the board did not answer.")
    after_take.append(slow)
    late("a lock that was taken without an answer is given back", "did not answer", True)
    leftover = editor.ROOT / "run/live/killed/data/clientsettings.json"
    leftover.parent.mkdir(parents=True)
    leftover.write_text("sign-in")

    # A whole run, next to someone else's program.
    neighbour = subprocess.Popen([sys.executable, "-c", IDLE], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        locks.clear()
        with Trial(engine, [mod, helper], "check") as s:
            (s.out / "data").mkdir()
            (s.out / "data/clientsettings.json").write_text("sign-in")
            check(s.engine and s.command("hello", "Done"), "the game opens and answers")
            sent, s.api = [], lambda path, body: sent.append(body)
            s.aim((4.5, 3.4, 9.5), (1, 2, 3))
            check(sent == [dict(x=1, y=2, z=3), dict(x=4, y=2.9, z=9)], "a look aims at the given point")
            del s.api
            s.aim = lambda *_: None
            check(s.choose((0, 0, 0), (0, 0, 0), "late", "Done"), "a choice made before the look arrived is tried again")
            for text, why in (("never", "a choice that is always refused fails"), ("silent", "a choice without an answer is not repeated")):
                try:
                    s.choose((0, 0, 0), (0, 0, 0), text, "Done")
                    check(False, why)
                except AssertionError as problem:
                    check(problem.refused == (text == "never"), why)
            check(not leftover.exists(), "a sign-in left by a killed run is removed")
            taken = editor.Session.__new__(Trial)
            taken.home = s.home
            try:
                taken.alone()
                check(False, "a second run on this computer is refused")
            except editor.Refused as reason:
                check("Another live trial" in str(reason), "a second run on this computer is refused")
            first = s.engine
            s.stop()
            check(not editor.alive(first) and s.save.read_bytes() == b"world", "stopping saves the world and ends the game")
            s.play()
            check(s.engine != first, "the world opens again in a new game")
            game = s.engine
            check(all(str(p).startswith(str(home / "run")) for p in (s.mods, s.save)), "test worlds stay in the stable editor's own folder")
        check(s.process.poll() is not None and not editor.alive(game), "closing ends the editor and its game")
        check(neighbour.poll() is None, "another program is left running")
        check(not (s.out / "data/clientsettings.json").exists(), "the copied sign-in is removed")
        check(locks.count("take") == locks.count("release") == 1 and locks[-1] == "release" and not held,
              "the game lock is taken once and given back")
        try:
            with Trial(engine, [mod, helper], "check"):
                world_file.write_text("changed by a run")
            check(False, "a changed personal world is reported")
        except AssertionError as error:
            check("mine.vcdbs" in str(error), "a changed personal world is reported")

        # One editor stays open, and the trials run inside it.
        locks.clear()
        desk = Trial(engine, [mod], "check")
        keeper = threading.Thread(target=desk.stay, daemon=True)
        keeper.start()
        note = home / "run/villagers-open.json"
        editor.wait(lambda: note.is_file() and not desk.turn, 60, "the editor to open")
        others[:] = [desk.process.pid]
        check("take" not in locks, "an open editor without a game leaves the game lock alone")
        (mod / "gone.cs").write_text("old")
        seen = []
        for turn in (1, 2):
            with Trial(engine, [mod, helper], "check") as s:
                check(s.process.pid == desk.process.pid and s.world == desk.world and s.engine not in seen,
                      f"trial {turn} opens a new game in the open editor")
                check(not s.save.exists() and not (s.society / "worlds").exists() and not (s.out / "report.json").exists() and
                      (s.mods / "Villagers/gone.cs").exists() == (turn == 1), f"trial {turn} starts clean with today's mod")
                check(s.editor("opened")[-2:] == ["Villagers", "Site"], f"trial {turn} opens the villagers first")
                seen.append(s.engine)
                (s.society / "worlds").mkdir()
                (s.out / "report.json").write_text("result")
            (mod / "gone.cs").unlink(missing_ok=True)
            check(desk.process.poll() is None and not editor.alive(seen[-1]) and locks[-1] == "release" and not held,
                  f"trial {turn} ends its game, gives the lock back and leaves the editor open")
        put = [p.name for p in (s.out / "earlier").glob("*/*")]
        check({s.save.name, "worlds", "report.json"} <= set(put), "the world and results of an earlier trial are kept")
        desk.process.kill()
        keeper.join(60)
        others.clear()
        check(not keeper.is_alive() and editor.opened(home) is None, "a closed editor is not used again")

        # Cleanup steps that fail do not stop the others.
        locks.clear()

        def stalled(_):
            raise subprocess.TimeoutExpired("the editor", 30)
        with Trial(engine, [mod, helper], "check") as s:
            (s.out / "data").mkdir()
            copied = s.out / "data/clientsettings.json"
            copied.write_text("sign-in")
            game, busy = s.engine, open(copied)
            real_close, editor.close_windows = editor.close_windows, stalled
        editor.close_windows = real_close
        check(s.process.poll() is not None and not editor.alive(game) and locks[-1] == "release",
              "failed cleanup steps still end the editor and give the lock back")
        busy.close()
        editor.forget(s.out)

        # Runs that go wrong still clean up.
        for mode, word in (("refuses", "error"), ("fails", "failed in the game")):
            locks.clear()
            Trial.mode = mode
            try:
                with Trial(engine, [mod, helper], "check"):
                    check(False, mode)
            except RuntimeError as error:
                check(word in str(error) and started[-1].process.poll() is not None and locks[-1] == "release",
                      f"a game that {mode} is closed and the lock is given back")
        Trial.mode = "stuck"
        locks.clear()
        try:
            with Trial(engine, [mod, helper], "check") as s:
                game = s.engine
                s.stop()
        except RuntimeError as error:
            check("did not stop" in str(error) and not editor.alive(game) and s.process.poll() is not None and
                  locks[-1] == "release", "a stuck game is ended and the lock is given back")
        # The script itself is killed.
        Trial.mode = "works"
        killed = subprocess.Popen([sys.executable, "-B", "-c", KILLED, str(Path(__file__).parent), __file__, str(temp / "alone.vcdbs"),
                                   *map(str, free_ports())], stdout=subprocess.PIPE, text=True)
        pids = [int(killed.stdout.readline()) for _ in range(2)]
        check(all(map(editor.alive, pids)), "a run is under way")
        killed.kill()
        killed.wait()
        editor.wait(lambda: not any(map(editor.alive, pids)), 15, "the killed run's programs to end")
        check(True, "killing the script ends its editor and its game")
        check(neighbour.poll() is None, "another program is still left running")
    finally:
        neighbour.kill()
    here = Path(__file__).parent
    for name in ("editor.py", "timber.py", "smith.py"):
        text = (here / name).read_text("utf-8")
        check("scripts/harness" not in text and '"vs-live"' not in text and "47810" not in text, f"{name} uses nothing from the development editor")


if __name__ == "__main__":
    if len(sys.argv) > 1:
        stand_in(sys.argv[1], Path(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]), *sys.argv[5:])
    else:
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
            main(Path(folder).resolve())
