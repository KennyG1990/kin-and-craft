"""Live trial: somebody who died after the last backup lives on when the owner of a server goes back to that backup (#271).

    python -B tests/live/restored.py <folder with SocietySim.Cli.dll>

Which villagers have died is written down outside of the world, so that nobody comes back after a crash. The trial keeps a copy of the
world, lets one villager die, and puts the copy back. While the server starts nobody is near, so the land of the camp is not there yet.
Then the server ends without saving after another death, and that one stays dead.
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/restored", 48068


def main(engine):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    backup = HOME / "backup"

    def come(at):
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        time.sleep(15)  # Longer than they look for somebody who is missing.
        visit(s, at)
        time.sleep(15)
        return {p["Name"]: p for p in near(s, at)}

    def dies(at, name):
        who = near(s, at)
        entity = next(p["Entity"] for p in who if p["Name"] == name)
        s.host(f"hurt {entity} 500")
        wait(lambda: name not in {p["Name"] for p in near(s, at) if p.get("Alive", True)}, 60, "the death")
        time.sleep(5)

    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        at, _ = camps(s)[0]
        visit(s, at)
        first = sorted(p["Name"] for p in settled(s, at))
        print("  They live there:", ", ".join(first), flush=True)
        s.stop()
        shutil.copytree(s.data / "Saves", backup)

        s.start()
        assert sorted(come(at)) == first, "Somebody is missing already."
        gone = first[0]
        dies(at, gone)
        s.stop()
        print(f"PASS {gone} died after the backup", flush=True)

        shutil.rmtree(s.data / "Saves")
        shutil.copytree(backup, s.data / "Saves")
        s.start()
        now = come(at)
        assert sorted(now) == first and all(p["Village"] and p["Home"] for p in now.values()), ("Back to the backup:", {n: (p["Village"], p["Home"]) for n, p in now.items()}, first)
        assert not [l for l in s.text().splitlines() if "stays gone" in l], "Somebody was taken for dead."
        print(f"PASS in the backup {gone} lives, with a bed and a place in the village", flush=True)

        dies(at, gone)
        s.kill()
        s.start()
        now = come(at)
        assert gone not in now, "Somebody who died before the crash is back."
        print(f"PASS after a crash {gone} stays dead", flush=True)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main(Path(sys.argv[1]).resolve())
