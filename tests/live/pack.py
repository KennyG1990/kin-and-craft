"""Live trial: tame wolves guard a village together with its guards (#368).

    python -B tests/live/pack.py <folder with SocietySim.Cli.dll>

One guard runs from a bear. With a tame wolf beside them they go for it together. The wolf follows the guard, and leaves lambs, hares and
people alone. Then an animal breeder comes, and takes in a wolf pup that has lost its mother. It grows up, and the two have young. One of
them goes to the founder, and follows them after a restart as well (#369).
"""
import math
import re
from pathlib import Path
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/pack", 47900
BEAR, TAME = "game:bear-black-adult-male", "villagersample:tamewolf-adult-male"
load.TRADES["guard"] = ("villagersample:resident-halvar", "guard", "Keeping watch")
load.TRADES["breeder"] = ("villagersample:resident-hilda", "breeder", "Looking after animals")
RUNS = ("Running from", "Hiding from", "Looking out")


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 16", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")
        cook = load.hire(s, "cook", (512060, 3, 512021))
        guard = load.hire(s, "guard", (512062, 3, 512021))
        s.host(f"move {FOUNDER} 512050,30,512040")
        s.host(f"mode {FOUNDER} Spectator")

        def who(i):
            return next((p for p in s.host("people") if p["Id"] == i), None)

        def does(i):
            p = who(i)
            return (p["Now"]["activity"] or "") if p else "gone"

        def apart(a, b):
            a, b = s.host("there " + a), s.host("there " + b)
            return math.dist((a["X"], a["Z"]), (b["X"], b["Z"])) if a and b else 999

        def beside(i, dx, dz=0):
            p = s.host("there " + i)
            return "%d,3,%d" % (p["X"] + dx, p["Z"] + dz)

        def told(word):
            return [h["Say"] for h in s.host("heard " + FOUNDER) if word in (h.get("Say") or "")]
        wait(lambda: does(guard) == "Keeping watch", 120, "the guard to keep watch", 1)
        bear = s.host(f"spawn {BEAR} {beside(guard, 9)}")
        wait(lambda: does(guard).startswith(RUNS), 15, "the guard to run from a bear", .3)
        s.host("gone " + bear)
        print("PASS one guard alone runs from a bear", flush=True)
        s.host("heal")

        wolf = s.host(f"spawn {TAME} {beside(guard, 12)}")
        wait(lambda: apart(wolf, guard) < 8, 60, "the wolf to come to the guard", 1)
        wait(lambda: does(guard) == "Keeping watch", 60, "the guard to keep watch again", 1)
        # Small animals and people are all around it.
        prey = [s.host(f"spawn {kind} {beside(wolf, *at)}") for kind, at in
                (("game:sheep-bighorn-baby-female", (3, 0)), ("game:sheep-bighorn-baby-male", (-3, 1)), ("game:sheep-bighorn-adult-female", (0, 3)))]
        well, off, began = {i: s.host("there " + i)["Health"] for i in [*prey, cook]}, [], time.monotonic()
        while time.monotonic() - began < 75:
            off.append(apart(wolf, guard))
            time.sleep(1)
        now = {i: (s.host("there " + i) or {}).get("Health") for i in [*prey, cook]}
        assert all(now[i] is not None and now[i] >= well[i] - .01 for i in well), (well, now)
        near = sum(d < 14 for d in off) / len(off)
        assert near > .8, [round(d) for d in off]
        print(f"PASS the wolf stays with the guard ({near:.0%} of the time within 14 blocks), and bites neither sheep nor cook", flush=True)

        bear = s.host(f"spawn {BEAR} {beside(guard, 10)}")
        began, last, fought, bit = time.monotonic(), "", False, False
        while (seen := s.host("there " + bear)) and seen["Alive"] and time.monotonic() - began < 120:
            dog = s.host("there " + wolf)
            line = f"{does(guard)}; the guard has {(s.host('there ' + guard) or {}).get('Health')}, the wolf {dog and dog['Health']}, the bear {seen['Health']}"
            if line != last:
                print(f"  {time.monotonic() - began:5.1f} s  {line}, {apart(wolf, bear):.0f} blocks between wolf and bear", flush=True)
                last = line
            fought |= does(guard).startswith("Fighting")
            bit |= apart(wolf, bear) < 3
            time.sleep(.4)
        assert not seen or not seen["Alive"] or apart(guard, bear) > 40, f"the bear is still here: {seen}"
        assert fought and bit, (fought, bit)
        assert who(guard) and who(cook), "somebody died"
        print(f"PASS guard and wolf went for the bear together, and were rid of it after {time.monotonic() - began:.0f} s", flush=True)
        if seen:
            s.host("gone " + bear)
        s.host("heal")
        if not (s.host("there " + wolf) or {}).get("Alive"):
            print("  The wolf died in the fight. Another one comes for the rest.", flush=True)
            wolf = s.host(f"spawn {TAME} {beside(guard, 3)}")

        # A farm with a chest for the hay and a trough, and a pup without its mother.
        s.do("time set 16", "time set")
        for what, x, z in (("chest-east", 512046, 512021), ("trough-genericwood-large-head-north", 512043, 512020), ("trough-genericwood-large-feet-north", 512043, 512019)):
            s.host(f"set game:{what} {x},3,{z} {x},3,{z}")
        s.host("fill 512046,3,512021 drygrass:40")
        breeder = load.hire(s, "breeder", (512064, 3, 512021))
        s.do("villagepact keep breeder 32", "breeder 32")
        s.host(f"move {FOUNDER} 512050,30,512040")
        s.host("spawn game:wolf-eurasian-baby-female 512036,3,512030")
        herd = lambda: [a for a in s.host("herd 512050,512024 60") if "wolf" in a["Code"]]
        last = ""

        def mine():
            nonlocal last
            s.healthy()
            line = f"{does(breeder)} | {', '.join(a['Code'] for a in herd())}"
            if line != last:
                print(f"  {line}", flush=True)
                last = line
            return any(a["Code"] == "tamewolf-baby-female" for a in herd())
        wait(mine, 420, "the breeder to take in the pup", 1)
        assert not any(a["Code"].startswith("wolf-") for a in herd()), herd()
        print("PASS the breeder took in a wolf pup:", told("grows up with us"), flush=True)

        began, days, day, shown = time.monotonic(), 0, time.monotonic(), ""
        grown = False
        while time.monotonic() - began < 420:
            pack = sorted(a["Code"][len("tamewolf-"):] + (" pregnant" if a["Pregnant"] else "") for a in herd())
            line = f"day {days}: {', '.join(pack)}"
            if line[line.index(":"):] != shown:
                shown = line[line.index(":"):]
                print("  " + line, flush=True)
            if not grown and any(p.startswith("adult-female") for p in pack):
                grown = True
                print(f"PASS the pup was grown up after {days} days", flush=True)
            if grown and any(p.startswith("baby") for p in pack):
                break
            if time.monotonic() - day > 5:
                s.do("time set 16", "time set")
                day, days = time.monotonic(), days + 1
            time.sleep(1)
        assert grown and any(p.startswith("baby") for p in pack), pack
        print(f"PASS the pair has young of its own after {days} days", flush=True)
        # All that time the sheep and the people were around them. The lambs have grown up since.
        flock = [a for a in s.host("herd 512050,512024 120") if "sheep" in a["Code"]]
        bitten = {a["Code"]: s.host(f"there {a['Id']}")["Health"] for a in flock if s.host(f"there {a['Id']}")["Health"] < (8.5 if "baby" in a["Code"] else 15.5)}  # Of 10, and of 17 or 19.
        people = {p["Name"]: s.host("there " + p["Id"])["Health"] for p in s.host("people")}
        print(f"  {len(flock)} sheep: {[a['Code'] for a in flock]}, people {people}", flush=True)
        assert len(flock) >= 3, "a sheep is gone"
        assert not bitten, bitten
        assert len(people) == 3 and min(people.values()) >= 20, people
        print(f"PASS in {days} days beside the wolves nobody was bitten", flush=True)

        # The guard has one. The other lives with somebody who is good with animals or likes them, and stays near their house at night (#369).
        def likes(i):
            _, _, gifts, best, worst, *_ = who(i)["Now"]["sheet"].split(";")
            return worst != "animals" and (best == "animals" or int(re.search(r"animals=(\d)", gifts)[1]) >= 3)
        name = lambda i: who(i)["Name"]  # noqa: E731
        homes = [i for i in (breeder, cook) if likes(i)]
        time.sleep(8)  # A pup that was born this moment has no name yet.
        grown = [a for a in herd() if "adult" in a["Code"]]
        print("  " + ", ".join(f"{a['Name']} goes with {a['With']}" for a in herd()), flush=True)
        assert all(", tame wolf" in a["Name"] for a in herd()) and len({a["Name"].split(",")[0] for a in herd()}) == len(herd()), herd()
        assert name(guard) in {a["With"] for a in grown}, (grown, name(guard))
        assert homes, "Nobody here would like a wolf. That tells nothing."
        pet = next((a for a in grown if a["With"] in map(name, homes)), None)
        assert pet, (grown, [name(i) for i in homes])
        friend = next(i for i in homes if name(i) == pet["With"])
        s.do("time set 23", "time set")
        wait(lambda: does(friend) == "Sleeping", 120, "them to sleep", 1)
        far = []
        for _ in range(40):
            far.append(apart(str(pet["Id"]), friend))
            time.sleep(1)
        assert sorted(far)[35] < 24, [round(d) for d in far]
        print(f"PASS {pet['Name']} lives with {pet['With']}, and is {sorted(far)[20]:.0f} blocks away while they sleep", flush=True)
        s.do("time set 16", "time set")

        # Once there are more of them than the village needs, the founder gets one (#369).
        assert "need the wolves" in s.do("villagepact wolf"), "they gave away one of a pair"
        while sum(a["Code"].startswith("tamewolf-adult") for a in herd()) < 3:
            assert time.monotonic() - began < 700, herd()
            if time.monotonic() - day > 4:
                s.do("time set 16", "time set")
                day, days = time.monotonic(), days + 1
            time.sleep(1)
        before = {a["Id"] for a in herd()}
        s.host(f"mode {FOUNDER} Creative")
        s.host(f"move {FOUNDER} 512056,3,512034")
        time.sleep(8)  # It has grown up this moment. The village looks after its wolves every few seconds.
        s.do("villagepact wolf", "goes with you from now on")

        def comes(x, z):
            """The one that is beside the founder there."""
            s.host(f"move {FOUNDER} {x},3,{z}")
            return wait(lambda: next((a for a in herd() if math.dist((a["X"], a["Z"]), (x, z)) < 7), None), 60, "the wolf to follow its friend", 1)
        mine = comes(512056, 512066)
        assert mine["Id"] in before
        assert comes(512020, 512066)["Id"] == mine["Id"]
        print(f"PASS the founder got one after {days} days, and it follows them: {mine['Code']}", flush=True)
        s.stop()
        s.start()
        s.join(FOUNDER, (512020, 3, 512066), "admin")
        s.host(f"mode {FOUNDER} Creative")
        again = comes(512056, 512066)
        assert again["Id"] == mine["Id"] and again["Name"] == mine["Name"], (mine, again)
        print("PASS after a restart it is still theirs", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
