"""#530: plays a recording of lapse.py back inside the game and films it, in the open editor or in one that it opens.

    python -B tests/live/stage.py <engine folder> <journal> <film.mp4> [first] [last] [every] [hour]

It takes the land that the recording comes from, builds one recorded moment after the other in it, with everybody who was there, and takes a picture of
each. The camera looks at the middle of the settlement and turns around it slowly. With an hour of the day every picture has that light, and otherwise
the light that it had then. Nobody on the stage thinks: this is a film of what happened, and nothing in it is made up. #530
"""
import json
from math import cos, pi, sin
from pathlib import Path
import shutil
import subprocess
import sys
import time

from editor import ROOT, Refused, Session, country

FAR, HIGH, ROUND = 46, 30, 260  # How far away and how high the camera is, and after how many pictures it has gone around once.
RATE = 24


def middle(journal):
    """Where the people are most of the time, and how many moments there are."""
    spots, count = [], -1
    for line in open(journal, encoding="utf-8"):
        count += 1
        try:
            alive = json.loads(line).get("Alive", ())
        except ValueError:
            count -= 1
            continue
        spots += [a["At"][:3] for a in alive if a["Trade"]]
    return [sorted(s[k] for s in spots)[len(spots) // 2] for k in range(3)], count


class Stage(Session):
    """A world of its own in which no village begins and nobody comes."""

    def play(self):
        config = self.save.parent / "ModConfig/villagers.json"  # The editor keeps the settings next to the world.
        config.parent.mkdir(parents=True, exist_ok=True)
        config.write_text(json.dumps({"Enabled": False, "Villages": 0, "Newcomers": False}), "utf-8")
        super().play()

    def close(self):
        super().close()
        (self.save.parent / "ModConfig/villagers.json").unlink(missing_ok=True)  # The next trial gets the usual settings.

    def chat(self, text, wait_ms=300):
        return [r["text"] for r in self.api("command", {"text": text, "wait_ms": wait_ms})["replies"]]


def main(engine, journal, film, first="0", last="", every="1", hour=""):
    journal, film = Path(journal).resolve(), Path(film).resolve()
    (x, y, z), count = middle(journal)
    frames = range(int(first), min(int(last or count), count), int(every))
    shots = film.with_suffix("")
    shots.mkdir(parents=True, exist_ok=True)
    with Stage(engine, [country(ROOT), ROOT / "tests/live/Stage"]) as s:
        s.command("gamemode spectator", "")
        s.api("teleport", dict(x=x, y=y + HIGH, z=z))
        time.sleep(15)  # The land has to be there.
        s.chat("/weather acp 0", 500)
        s.chat("/weather setprecip -1", 500)
        print(s.command(f"stage open {journal.as_posix()}", "moments"), flush=True)
        began = time.time()
        for n, moment in enumerate(frames):
            turn = 2 * pi * n / ROUND + .6
            s.chat(f".camera {x + FAR * sin(turn):.2f} {y + HIGH:.2f} {z + FAR * cos(turn):.2f} {x:.2f} {y + 2:.2f} {z:.2f}", 50)
            told = s.command(f"stage show {moment} {hour}".strip(), "moment")
            time.sleep(2.5 if n == 0 else .6)  # Until the game has drawn what is new.
            s.photo("stage")
            shutil.move(s.out / "stage.png", shots / f"{n:05}.png")
            if n % 20 == 0:
                print(f"  {time.time() - began:5.0f} s  picture {n + 1} of {len(frames)}: {told}", flush=True)
        s.chat(".camera", 200)
        s.command("stage end", "over")
        s.healthy()
    subprocess.run(["ffmpeg", "-y", "-v", "error", "-framerate", str(RATE), "-i", str(shots / "%05d.png"), "-vf", "crop=trunc(iw/2)*2:trunc(ih/2)*2",
                    "-c:v", "libx264", "-crf", "19", "-pix_fmt", "yuv420p", str(film)], check=True)
    print(f"PASS {len(frames)} pictures, {len(frames) / RATE:.0f} s of film: {film}", flush=True)


if __name__ == "__main__":
    if not 4 <= len(sys.argv) <= 8:
        raise SystemExit(__doc__)
    try:
        main(*sys.argv[1:])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
