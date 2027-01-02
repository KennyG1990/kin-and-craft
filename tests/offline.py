"""Runs every offline test: all groups of tests/Program.cs and all checks beside this file. No game and no server starts.

    python -B tests/offline.py <build> <engine> <older engine> [<how many at once>]
    python -B tests/offline.py list

<build> is the folder with Transport.dll, <engine> the Society Sim of this version, and <older engine> one that players may come from.
It reads the groups out of Program.cs, so nobody can forget a new one. A group that needs a word more has it below. One that nobody
knows here is a fault. Every group gets a folder of its own, with a copy of the engine, and that goes when the group ends. After a
fault its report stays in run/offline. The last line says PASS or FAIL.
"""
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE / "live"))
from server import workshop  # noqa: E402

LOGS = HERE.parent / "run/offline"
WORK = workshop(LOGS)
TRADES = "smith cook baker arborist potter glass".split()
WORDS = {  # Groups that take a word more.
    "overnight": [[t] for t in TRADES],
    "recovery": [[t, way] for t in TRADES + ["glass+", "baker+"] for way in ("resume", "even", "odd")],
    "upgrade": [["older"]],
}
NOT_HERE = {  # Each with the reason.
    "bench": "measures how long things take, and nothing can be wrong", "long": "makes a big history for a measurement", "leave": "the second half of long",
    "first": "makes one single call for a measurement",
}
OLDER = "session", "pairing"  # Also with the older engine.
CHECKS = "text movement ports pond_cost rights village light runfolder packet".split()
LONG = 2400  # Seconds. Hundreds of houses take ten minutes.


def groups():
    """Every group with all that it is called with. A part of another group is left out when its line says so."""
    text = (HERE / "Program.cs").read_text("utf-8")
    plain = [(m[1], m[0]) for m in re.finditer(r'if \(args\.SequenceEqual\(new ?\[\] ?\{ ?"([a-z-]+)" ?\}\).*', text)]
    more = re.findall(r'if \(args\.Length==\d && args\[0\]=="([a-z-]+)"', text)
    assert len(plain) + len(more) == len(re.findall(r"^if \(args\b", text, re.M)), "A line of Program.cs chooses a group in a way that is not known here"
    unknown = set(more) - WORDS.keys() - NOT_HERE.keys()
    assert not unknown, f"Nobody says here how to call {sorted(unknown)}"
    gone = (WORDS.keys() | NOT_HERE.keys()) - set(more)
    assert not gone, f"Program.cs has no {sorted(gone)} any more"
    return [[name] for name, line in plain if "// Also a part of" not in line] + [[name, *words] for name in more for words in WORDS.get(name, [])]


def run(build, engine, older, words, old=False, always=0):
    """always: so many checks come before every group. With no more than these the program did not know the group."""
    name = "-".join(words) + ("-older" if old else "")
    home, log = WORK / name, LOGS / (name + ".log")
    shutil.rmtree(home, ignore_errors=True)
    (home / "temp").mkdir(parents=True)
    # upgrade-older starts on the engine players come from and swaps to the new version.
    upgrade = words == ["upgrade", "older"]
    shutil.copytree(older if (old or upgrade) else engine, home / "engine")
    env = dict(os.environ, VILLAGE_SOCIETY_HOME=str(home), VILLAGE_SEMANTIC="0", TEMP=str(home / "temp"), TMP=str(home / "temp"))
    began = time.monotonic()
    with open(log, "w", encoding="utf-8") as out:
        try:
            code = subprocess.run(["dotnet", str(build / "Transport.dll"), *(str(engine) if (upgrade and w == "older") else str(older) if w == "older" else w for w in words)], cwd=HERE.parent, env=env,
                                  stdout=out, stderr=subprocess.STDOUT, timeout=LONG, creationflags=getattr(subprocess, "BELOW_NORMAL_PRIORITY_CLASS", 0)).returncode
        except subprocess.TimeoutExpired:
            code = f"nothing after {LONG} seconds"
    lines = log.read_text("utf-8", errors="replace").splitlines()
    passed = sum("PASS" in l for l in lines)
    good = code == 0 and passed > always and not any("FAIL" in l for l in lines)
    for _ in range(20):  # A simulation that was stopped holds its files for a moment.
        shutil.rmtree(home, ignore_errors=True)
        if not home.exists():
            break
        time.sleep(.5)
    if good:
        log.unlink()
    print(f"{'PASS' if good else 'FAIL'} {name}: {passed} passed in {time.monotonic() - began:.0f} s" + ("" if good else f", ended with {code}: {lines[-1] if lines else 'no word'}"), flush=True)
    return good


def check(name):
    did = subprocess.run([sys.executable, "-B", str(HERE / f"{name}_check.py")], cwd=HERE.parent, capture_output=True, text=True, encoding="utf-8", errors="replace")
    lines = (did.stdout + did.stderr).strip().splitlines()
    print(f"{'FAIL' if did.returncode else 'PASS'} {name}_check.py: {lines[-1] if lines else ''}", flush=True)
    return did.returncode == 0


def main(build, engine, older, most=3):
    build, engine, older = (Path(p).resolve() for p in (build, engine, older))
    for file in (build / "Transport.dll", engine / "SocietySim.Cli.dll", older / "SocietySim.Cli.dll"):
        assert file.exists(), f"{file.name} is not in {file.parent.name}"
    every = [(g, False) for g in groups()] + [([g], True) for g in OLDER]
    every.sort(key=lambda job: job[0][0] != "extensions")  # The longest one first.
    LOGS.mkdir(parents=True, exist_ok=True)
    always = subprocess.run(["dotnet", str(build / "Transport.dll"), "none"], cwd=HERE.parent, capture_output=True, text=True, encoding="utf-8", errors="replace").stdout.count("PASS")
    assert always, "The test program does not start"
    with ThreadPoolExecutor(int(most)) as desk:
        good = list(desk.map(lambda job: run(build, engine, older, *job, always), every)) + list(desk.map(check, CHECKS))
    shutil.rmtree(WORK, ignore_errors=True)
    if not any(LOGS.iterdir()):
        LOGS.rmdir()
    print(f"{'PASS' if all(good) else 'FAIL'} {sum(good)} of {len(good)}", flush=True)
    return 0 if all(good) else 1


if __name__ == "__main__":
    if sys.argv[1:] == ["list"]:
        for words in groups():
            print(" ".join(words))
        for name, why in NOT_HERE.items():
            print(f"not {name}: {why}")
        missing = {p.name.removesuffix("_check.py") for p in HERE.glob("*_check.py")} ^ set(CHECKS)
        assert not missing, f"These checks are only in one of the two places: {sorted(missing)}"
    elif len(sys.argv) in (4, 5):
        sys.exit(main(*sys.argv[1:]))
    else:
        raise SystemExit(__doc__)
