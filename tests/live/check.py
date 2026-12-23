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


def stand_in(world, save, game, port, mode):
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
                error = "The mod has an error." if mode == "refuses" else None
                self.send(dict(gameRunning=up, gameInViewport=up, entryError=error, started=True, stopped=True,
                               joined=True, reason=None))
            elif path == "failures":
                self.send(dict(last=len(state["joined"]) if mode == "fails" else 0, failures=["broken mod"]))
            elif path == "command":
                self.send(dict(replies=[dict(text="Done " + body["text"], type="CommandSuccess")]))
            else:
                self.send(dict(phase="in world", world=world, process=up and state["engine"].pid, paused=False))

        def send(self, value):
            data = json.dumps(value).encode()
            self.send_response(200)
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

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
    locks, held = [], []

    def lock(action, why=None):
        locks.append(action)
        if action == "take" and held:
            raise editor.Refused("Game lock: held by Gemini")
        return "#41 [LOCK] game: " + (f"HELD  HELD by {held[0]}: a test" if held else "FREE  FREE")
    editor.lock, editor.free_gb = lock, lambda: 16.0
    real_running, others = editor.running, []
    started = []

    def running(folder):
        # The stand-in game is Python, so its program is not inside the editor's folder like a real one.
        mine = [s.engine for s in started if s.engine and editor.alive(s.engine)]
        return others or mine or real_running(folder)
    editor.running = running

    class Trial(editor.Session):
        mode = "works"

        def launch(self):
            started.append(self)
            return [sys.executable, "-B", __file__, self.world, str(self.save), str(editor.GAME), str(editor.EDITOR), self.mode]

    def refused(what, word):
        locks.clear()
        try:
            Trial(engine, [mod, helper], "check")
        except editor.Refused as reason:
            return check(word in str(reason) and not started and "take" not in locks and not (temp / "repo").exists(), what)
        check(False, what)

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
    held.append("Gemini")
    refused("a held game lock is refused", "Gemini")
    held.clear()
    check(editor.holder("something went wrong") == "someone", "an unclear lock answer counts as held")

    # A whole run, next to someone else's program.
    neighbour = subprocess.Popen([sys.executable, "-c", IDLE])
    try:
        locks.clear()
        with Trial(engine, [mod, helper], "check") as s:
            (s.out / "data").mkdir()
            (s.out / "data/clientsettings.json").write_text("sign-in")
            check(s.engine and s.command("hello", "Done"), "the game opens and answers")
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
        check(locks == ["status", "take", "release"], "the game lock is taken once and given back")
        s.untouched()
        world_file.write_text("changed by a run")
        try:
            s.untouched()
            check(False, "a changed personal world is reported")
        except AssertionError:
            check(True, "a changed personal world is reported")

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
        check(neighbour.poll() is None, "another program is still left running")
    finally:
        neighbour.kill()
    here = Path(__file__).parent
    for name in ("editor.py", "boards.py"):
        text = (here / name).read_text("utf-8")
        check("scripts/harness" not in text and '"vs-live"' not in text and "47810" not in text, f"{name} uses nothing from the development editor")


if __name__ == "__main__":
    if len(sys.argv) == 6:
        stand_in(sys.argv[1], Path(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]), sys.argv[5])
    else:
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
            main(Path(folder).resolve())
