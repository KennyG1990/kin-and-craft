"""#530: the film of a community while it grows.

    python -B tests/live/lapse.py <engine folder> <hours> [saved world]     lets a camp live for so many real hours, and writes down what happens
    python -B tests/live/lapse.py film <journal> <film.mp4>                 draws it, seen from the south and from above

The recording only reads. A player who only watches is there, because people live only near one. Nights in which everybody sleeps pass faster, as
they do when all players sleep. The drawing is a plain one, for our own tests: a standstill shows at one glance.
"""
import base64
import json
from pathlib import Path
import shutil
import subprocess
import sys
import time
import zlib

ROOT = Path(__file__).resolve().parents[2]
HOME, PORT = ROOT / "run/lapse", 48030
EACH = .25  # Hours of the game between two pictures.
# What a block looks like from far away, by the beginning of its code. The first one that fits counts.
LOOKS = [("torch", (255, 214, 110)), ("firepit", (240, 130, 50)), ("log-placed", (150, 112, 74)), ("debarkedlog", (176, 138, 92)), ("log-", (98, 76, 54)), ("leaves", (72, 112, 52)), ("branchy", (72, 104, 50)),
         ("slantedroofing", (196, 168, 96)), ("hay", (206, 178, 92)), ("thatch", (196, 168, 96)), ("bed", (170, 60, 56)), ("plank", (170, 128, 82)), ("roughhewnfence", (120, 92, 62)), ("fence", (120, 92, 62)),
         ("door", (130, 94, 58)), ("chest", (188, 140, 70)), ("stonepath", (150, 146, 138)), ("cobble", (138, 134, 128)), ("rock", (124, 122, 120)), ("stone", (140, 138, 134)), ("gravel", (136, 128, 118)),
         ("sand", (212, 196, 146)), ("rawclay", (150, 130, 116)), ("farmland", (92, 66, 44)), ("crop", (118, 160, 64)), ("packeddirt", (134, 102, 70)), ("soil-low-none", (122, 92, 62)), ("soil-medium-none", (116, 86, 58)),
         ("soil", (98, 134, 64)), ("forestfloor", (92, 98, 52)), ("tallgrass", (110, 150, 70)), ("flower", (190, 150, 190)), ("snow", (236, 240, 244)), ("glacierice", (190, 215, 235)), ("lakeice", (190, 215, 235)),
         ("water", (62, 104, 158)), ("saltwater", (54, 96, 150)), ("sapling", (90, 140, 60)), ("ore", (120, 120, 126))]
THIN = ("torch", "roughhewnfence", "fence", "crop", "tallgrass", "flower", "sapling", "stick", "loosestones", "looseflints", "looseores", "looseboulders", "fern", "mushroom", "gearpile")
SKIN = {"Guard": (220, 60, 50), "Builder": (250, 200, 60), "Arborist": (70, 170, 70), "Cook": (240, 240, 240), "Potter": (210, 120, 70), "Breeder": (150, 110, 220), "Baker": (240, 180, 210)}


def look(code):
    name = code.split(":")[-1]
    return next((c for start, c in LOOKS if name.startswith(start)), (150, 140, 128)), name.startswith(THIN)


def moments(journal):
    """Every moment of the recording: the hour, how bright it is, all blocks as numbers, who is there, and what they look like."""
    import numpy as np
    codes, land, head = {}, None, None
    for line in open(journal, encoding="utf-8"):
        try:
            m = json.loads(line)
        except ValueError:
            continue  # The server ended while it wrote.
        if "Low" in m:
            head = m
            continue
        codes.update({int(k): v for k, v in m["Codes"].items()})
        unpack = lambda text: np.frombuffer(zlib.decompress(base64.b64decode(text)), "<i4")  # noqa: E731
        if m["Whole"]:
            whole = unpack(m["Whole"]).reshape(head["Tall"], head["Wide"], head["Wide"]).copy()
            land = whole if land is None else np.where(whole < 0, land, whole)
        if m["Changed"]:
            pairs = unpack(m["Changed"]).reshape(-1, 2)
            land.reshape(-1)[pairs[:, 0]] = pairs[:, 1]
        yield head, m, land, codes


def drawn(land, codes, side, deep, high, bottom):
    """The land from the south and from above, as numbers. Of each block that can be seen its top and its front, the farthest first."""
    import numpy as np
    tall, wide = land.shape[0], land.shape[1]
    most = max(codes) + 1 if isinstance(codes, dict) else len(codes)
    colour, thin, shine = np.zeros((most, 3), "f4"), np.zeros(most, bool), np.zeros(most, bool)
    for n in np.unique(land):
        if n > 0:
            colour[n], thin[n] = look(codes[n])
            shine[n] = "torch" in codes[n] and "-lit-" in codes[n] or "firepit-lit" in codes[n]
    full = land > 0
    solid = full & ~thin[land]
    over, front = np.zeros_like(solid), np.zeros_like(solid)
    over[:-1], front[:, :-1] = solid[1:], solid[:, 1:]
    seen = full & (~over | ~front)
    seen[:max(bottom, 0)] = False
    y, z, x = np.nonzero(seen)
    order = np.lexsort((y, z))
    y, z, x = y[order], z[order], x[order]
    n = land[y, z, x]
    size = (wide * deep + (tall - bottom) * high, wide * side)
    j, i = np.mgrid[:deep + high, :side]
    j, i = j.ravel(), i.ravel()
    middle = (i >= side // 3) & (i < side - side // 3)
    row = (z * deep + (tall - y - 1) * high)[:, None] + j
    at = row * size[1] + (x * side)[:, None] + i
    dim = .92 + .032 * ((x * 7 + z * 13 + y * 5) % 5)
    shade = np.where(j < deep, 1., .72)[None] * dim[:, None]
    # A top that something stands on is hidden, and so is a front with a block before it.
    show = (~thin[n][:, None] | middle) & np.where(j < deep, ~over[y, z, x][:, None], ~front[y, z, x][:, None]) & (row < size[0])
    picture = np.zeros((size[0] * size[1], 3), "f4")
    picture[:] = (150, 180, 205)
    picture[at[show]] = (colour[n][:, None] * shade[..., None])[show]  # Whatever comes later lies on top.
    lights = [(int(a) * side + side / 2, int(b) * deep + (tall - int(c) - 1) * high + deep) for c, b, a in zip(*np.nonzero(shine[land] & full))]
    return picture.reshape(size[0], size[1], 3), lights


def film(journal, out, rate=24):
    import numpy as np
    from PIL import Image, ImageDraw
    side, deep, high = 9, 6, 6
    pipe, count, bottom = None, 0, None
    for head, m, land, codes in moments(journal):
        tall, low = head["Tall"], head["Low"]
        full = land > 0
        if bottom is None:  # The same for the whole film.
            tops = np.where(full.any(0), tall - 1 - full[::-1].argmax(0), 0)
            bottom = max(0, int(np.percentile(tops, 2)) - 1)
        land = np.where(full, land, 0)
        light = .28 + .72 * min(1, m["Light"])
        plain, shines = drawn(land, codes, side, deep, high, bottom)
        plain = plain[:len(plain) // 2 * 2, :plain.shape[1] // 2 * 2]
        people = []
        for p in sorted(m["Alive"], key=lambda a: a["At"][2]):
            x, y, z = (p["At"][k] - low[k] for k in range(3))
            if not (0 <= int(x) < land.shape[2] and 0 <= int(z) < land.shape[1]) or (land[min(int(y) + 2, tall - 1):, int(z), int(x)] > 0).any():
                continue  # Under a roof or a tree.
            a, b = x * side, z * deep + (tall - y) * high
            people.append((p, a, b))
            if any("torch" in k for k in p["Moves"] or ()):
                shines.append((a, b - 10))
        if shines and light < .8:
            glow = np.zeros((plain.shape[0] // 6 + 1, plain.shape[1] // 6 + 1), "f4")
            j, i = np.mgrid[:glow.shape[0], :glow.shape[1]] * 6
            for a, b in shines:
                glow = np.maximum(glow, np.exp(-((i - a) ** 2 + ((j - b) * 1.5) ** 2) / 3600))
            glow = np.asarray(Image.fromarray(glow).resize((plain.shape[1], plain.shape[0]), Image.BILINEAR))[..., None]
            plain = plain * (light + glow * np.array([1.05, .75, .4], "f4") * (1 - light))
        else:
            plain = plain * light
        picture = Image.fromarray(plain.clip(0, 255).astype("u1"))
        draw = ImageDraw.Draw(picture)
        for p, a, b in people:
            own = p["Path"].startswith("resident") or p["Trade"]
            tone = SKIN.get(p["Trade"], (90, 170, 230)) if own else (120, 100, 84)
            r = 5 if own else 4
            draw.rectangle((a - r / 2, b - (15 if own else 6), a + r / 2, b), tuple(int(c * max(.55, light)) for c in tone), (20, 20, 20))
        own = [p for p in m["Alive"] if p["Trade"]]
        draw.text((14, 10), f"Day {int(m['Hour'] // 24) + 1}, {int(m['Hour'] % 24):02}:{int(m['Hour'] % 1 * 60):02}   {len(own)} people", (255, 255, 255), font_size=22, stroke_width=2, stroke_fill=(30, 30, 30))
        if pipe is None:
            size = picture.size
            pipe = subprocess.Popen(["ffmpeg", "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{size[0]}x{size[1]}", "-r", str(rate), "-i", "-", "-c:v", "libx264", "-crf", "20", "-pix_fmt", "yuv420p", str(out)], stdin=subprocess.PIPE)
            shape = size
        pipe.stdin.write((picture if picture.size == shape else picture.resize(shape)).tobytes())
        count += 1
        if count % 200 == 1:
            picture.save(Path(out).with_name(f"{Path(out).stem}-{count:05}.png"))
    pipe.stdin.close()
    pipe.wait()
    print(f"{count} pictures, {count / rate:.0f} s of film: {out}", flush=True)


def record(engine, hours, saved=None):
    from camps import Wild, camps, near, settled, visit
    from newcomers import MIDDLE
    from server import FOUNDER, wait
    s = Wild(engine, HOME, PORT)
    s.brings = False  # The film begins with beds around a fire, and nothing else.
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1}', "utf-8")
    if saved:
        for folder in ("Saves", "ModData"):
            shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    journal = HOME / "journal.jsonl"
    journal.unlink(missing_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        if not saved:
            s.do("time set 7", "time set")
        at, name = wait(lambda: camps(s), 600, "a camp", 5)[0]
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        s.host(f"journal {journal.as_posix()} {x},{y},{z} 64 14 30 {EACH}")
        end, told, fast = time.time() + hours * 3600, 0, False
        while time.time() < end:
            time.sleep(5)
            here = near(s, at)
            sleeps = here and all((p["Now"]["activity"] or "").startswith("Sleeping") for p in here)
            if sleeps != fast:
                fast = sleeps
                s.host(f"speed {8 if fast else .5}")
            news = [l.split("] ", 1)[-1].strip() for l in s.text().splitlines() if "Village: " in l]
            for line in news[told:]:
                print(f"  {s.host('hour') / 24:6.2f}  {line[:190]}", flush=True)
            told = len(news)
        s.healthy()
        print(f"PASS {len(near(s, at))} people live in {name} now, and {sum(1 for _ in open(journal, encoding='utf-8')) - 1} moments are written down in {journal}", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    if sys.argv[1] == "film":
        film(sys.argv[2], sys.argv[3])
    else:
        record(Path(sys.argv[1]).resolve(), float(sys.argv[2]), *sys.argv[3:4])
