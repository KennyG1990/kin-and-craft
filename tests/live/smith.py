"""Live trial: two smiths and two workshops. Each has their own, like their bed, and never uses the other's.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/smith.py run/local-01/engine

An order must be refused while stones stand around the store chest. The first order then uses up the supplies
of the first workshop. A complete second workshop is built, turned a quarter. The first smith must not go
there, and says what their own workshop lacks. A second smith is hired and gets it. Both keep their workplaces
after the game was closed, and the first smith makes another hammer at home once there are supplies again.
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import STAND, arrive, beside, hire, join, picture, receipts, resident

PERSON = "villagersample:resident-bera"
# Site.cs builds the workshops at these places. The second is near enough to be seen from the first (#156).
STORES = (512078, 3, 512017), (512068, 3, 512030)
STANDS = (512072.5, 3, 512024.5), (512069.5, 3, 512025.5)
LOOKS = (512076.5, 4, 512021.5), (512064.5, 4, 512028.5)
ANVIL, BESIDE = (512064, 3, 512028), (512066.5, 3, 512028.5)  # The second one, and next to it.
BED = (512062, 3, 512021)
WORK = ["gather", "smelt", "cast", "equip", "heat", "shape", "haft", "deposit"]


def bera(s, who=PERSON):
    return resident(s, who)


def hammers(s, store):
    view = s.api("block?x={}&y={}&z={}".format(*store))
    return sum(slot["count"] for slot in view["server"]["inventory"]["slots"] if slot["code"] == "game:hammer-copper")


def ask(s, who=PERSON):
    person, now = bera(s, who)
    return f"villagepact hammer {person} {now.get('smithOrder', '')}".strip()


def workplaces(s):
    """Where the anvils of the smiths stand, in the order of the list."""
    return re.findall(r"Bera \(smithing\): anvil at (-?\d+, -?\d+, -?\d+)", s.command("villagepact workplace", ""))


def forge(s, place, who=PERSON, order=1):
    """One hammer, made in workshop number place. It is this smith's order number order."""
    place -= 1
    s.aim(LOOKS[place], STANDS[place])
    both = [hammers(s, store) for store in STORES[:1 if place == 0 and order == 1 else 2]]
    start = len(receipts(s))
    s.command("time calendarspeedmul 1", "")
    beside(s, who)  # Orders are given in person, wherever the workshop is.
    accepted = time.monotonic() + 720
    while True:
        try:
            s.command(ask(s, who), "Copper hammer ordered.")
            break
        except AssertionError as problem:
            # The charcoal of the last order may still burn. Everything else has to be right at once.
            if not problem.refused or "still burning" not in str(problem) and "still warm" not in str(problem) or time.monotonic() > accepted:
                raise
            time.sleep(20)
    s.aim(LOOKS[place], STANDS[place])
    seen = []

    def finished():
        now = bera(s, who)[1]
        step = [now.get(k) for k in ("activity", "job", "result")]
        if not seen or seen[-1] != step:
            if not seen or seen[-1][0].split("\u00b7")[0] != step[0].split("\u00b7")[0]:
                print("  Bera:", step, flush=True)
            seen.append(step)
        assert step[1] != "blocked", (step, now.get("smithProblem"))
        return step[1:] == ["done", "deposit completed"] and not now.get("unsettled")
    wait(finished, 480, "Bera to make a hammer")
    s.command("time calendarspeedmul 0.1", "")
    new = receipts(s)[start:]
    both[place] += 1
    assert bera(s, who)[1]["orders"] == str(order) and [hammers(s, store) for store in STORES[:len(both)]] == both
    assert [verb for _, verb, _ in new if verb != "walk"] == WORK and all(result == "completed" for *_, result in new), new
    s.healthy()
    return new


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        # A full day, so two orders fit in one agreement.
        first = hire(s, "smithy", PERSON, "smith day", "Smithing", 6)
        wait(lambda: len(workplaces(s)) == 1, 20, "the smith to get a workplace")
        home, = workplaces(s)
        s.aim(LOOKS[0], STANDS[0])
        s.command("testsite wall", "Site ready.")
        s.command(ask(s, first), "The store chest near the anvil at " + home, refused=True)
        assert bera(s, first)[1].get("smithOrder", "") == "" and hammers(s, STORES[0]) == 0
        s.command("testsite open", "Site ready.")
        print("PASS got a workplace when hired, and refused it while the chest cannot be reached", flush=True)

        report["first smith"] = forge(s, 1, first)
        picture(s, first, "first-workshop")
        print("PASS made a hammer in the first workshop", flush=True)

        # The hearth is still warm, or else the supplies are missing. The other workshop has everything.
        s.command("testsite second", "Site ready.")
        beside(s, first)
        said = s.command(ask(s, first), "anvil at " + home, refused=True)
        assert said.count("anvil at") == 1 and bera(s, first)[1]["orders"] == "1" and workplaces(s) == [home], said
        print("PASS stayed at the own workshop although the other one is complete:", said, flush=True)

        s.aim((BED[0] + .5, BED[1] + .4, BED[2] + .5), STAND)
        second = join(s, arrive(s, PERSON), "smith day", "Smithing", BED)
        wait(lambda: len(workplaces(s)) == 2, 20, "the second smith to get a workplace")
        other, = set(workplaces(s)) - {home}
        report["second smith"] = forge(s, 2, second)
        picture(s, second, "second-workshop")
        print("PASS a second smith got the other workshop and made a hammer there", flush=True)

        s.choose(ANVIL, BESIDE, f"villagepact workplace {first[1]}", "is the workplace of Bera", refused=True)
        assert set(workplaces(s)) == {home, other}
        print("PASS nobody is moved to a workplace that someone has", flush=True)

        s.stop()
        s.play()
        assert set(workplaces(s)) == {home, other}
        s.aim(LOOKS[0], STANDS[0])
        s.command("testsite restock", "Site ready.")
        report["first smith again"] = forge(s, 1, first, 2)
        picture(s, first, "first-workshop-again")
        s.stop()
        print("PASS both kept their workplaces after reopening, and the first smith worked at home again", flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, workplaces=[home, other], receipts=report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
