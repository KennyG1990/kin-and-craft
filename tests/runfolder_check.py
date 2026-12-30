"""Checks that a trial leaves nothing behind but its report, and after a failure also its logs. No server starts here.

    python -B tests/runfolder_check.py
"""
import os
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
# What a trial does, without the game and without a build. The last word says how it ends.
TRIAL = '''
import json, os, subprocess, sys, tempfile
from pathlib import Path
sys.path.insert(0, sys.argv[1])
import server
home, way = Path(sys.argv[2]), sys.argv[3]
server.workshop = lambda home: Path(sys.argv[4])
def made(*a):
    Path(tempfile.gettempdir(), "left").write_text("x"); f = server.workshop(home) / "mod.zip"; f.write_text("x"); return f
server.package = made
server.compiled = lambda *a: made()
class Quick(server.Server):
    def run(self, *options):
        (self.data / "serverconfig.json").write_text('{"WorldConfig": {}}'); (self.data / "Logs").mkdir(exist_ok=True)
        self.log.write_text("the log"); (self.home / "console-0.txt").write_text("x")
        return subprocess.Popen([sys.executable, "-c", "import time; time.sleep(%d)" % (0 if options else 60)], cwd=self.work)
s = Quick(None, home, 1)
assert os.environ["TEMP"] == os.environ["TMP"] == tempfile.gettempdir() and Path(tempfile.gettempdir()).parent == s.work
s.process = s.run()
(home / "report.json").write_text("{}")
print(s.process.pid)
if way == "error": raise AssertionError("on purpose")
'''


def main():
    bad = 0
    with tempfile.TemporaryDirectory() as folder:
        for way, keep, stays, work in (("well", "", {"report.json"}, False), ("error", "", {"report.json", "server-main.log", "console-0.txt"}, False), ("well", "1", {"report.json", "console-0.txt"}, True)):
            home, place = Path(folder, way + keep), Path(folder, way + keep + "-work")
            done = subprocess.run([sys.executable, "-B", "-c", TRIAL, str(HERE / "live"), str(home), way, str(place)], capture_output=True, text=True, env={**os.environ, "VILLAGE_KEEP": keep})
            left = {f.name for f in home.iterdir()} if home.exists() else set()
            good = left == stays and place.exists() == work and (done.returncode != 0) == (way == "error")
            bad += not good
            print("PASS" if good else "FAIL", f"a trial that ends {'well' if way == 'well' else 'with an error'}{', and its folder is kept' if keep else ''}: {sorted(left)}" + ("" if good else done.stdout + done.stderr[-900:]))
    raise SystemExit(bad)


if __name__ == "__main__":
    main()
