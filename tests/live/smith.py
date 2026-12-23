"""Live trial: one smith makes a hammer in each of two workshops that stand in different places.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/smith.py run/local-01/engine

An order must be refused while stones stand around the store chest. The first order then uses up the
supplies of the first workshop, so the next one must be refused with the reason. Then a second workshop
is built elsewhere and turned a quarter, and the smith must find it.
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from timber import beside, hire, picture, receipts, resident

PERSON = "villagersample:resident-bera"
# Site.cs builds the workshops at these places. The second is near enough to be seen from the first (#156).
STORES = (512078, 3, 512017), (512068, 3, 512030)
STANDS = (512072.5, 3, 512024.5), (512069.5, 3, 512025.5)
LOOKS = (512076.5, 4, 512021.5), (512064.5, 4, 512028.5)
WORK = ["gather", "smelt", "cast", "equip", "heat", "shape", "haft", "deposit"]


def bera(s):
    return resident(s, PERSON)


def hammers(s, store):
    view = s.api("block?x={}&y={}&z={}".format(*store))
    return sum(slot["count"] for slot in view["server"]["inventory"]["slots"] if slot["code"] == "game:hammer-copper")


def ask(s):
    person, now = bera(s)
    return f"villagepact hammer {person} {now.get('smithOrder', '')}".strip()


def forge(s, done):
    """One hammer, made in workshop number done."""
    place = done - 1
    s.aim(LOOKS[place], STANDS[place])
    assert hammers(s, STORES[place]) == 0
    start = len(receipts(s))
    s.command("time calendarspeedmul 1", "")
    beside(s, PERSON)  # Orders are given in person, wherever the workshop is.
    s.command(ask(s), "Copper hammer ordered.")
    s.aim(LOOKS[place], STANDS[place])
    seen = []

    def finished():
        now = bera(s)[1]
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
    assert bera(s)[1]["orders"] == str(done) and hammers(s, STORES[place]) == 1
    assert [verb for _, verb, _ in new if verb != "walk"] == WORK and all(result == "completed" for *_, result in new), new
    s.healthy()
    return new


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        # A full day, so two orders fit in one agreement.
        hire(s, "smithy", PERSON, "smith day", "Smithing", 6)
        s.aim(LOOKS[0], STANDS[0])
        s.command("testsite wall", "Site ready.")
        s.command(ask(s), "The store chest near the anvil at", refused=True)
        assert bera(s)[1].get("smithOrder", "") == "" and hammers(s, STORES[0]) == 0
        s.command("testsite open", "Site ready.")
        print("PASS refused a workshop that cannot be reached", flush=True)

        report["first workshop"] = forge(s, 1)
        picture(s, PERSON, "first-workshop")
        print("PASS made a hammer in the first workshop", flush=True)

        # The hearth is still warm, or else the supplies are missing. Both name this anvil.
        s.command(ask(s), "anvil at", refused=True)
        assert bera(s)[1]["orders"] == "1" and hammers(s, STORES[0]) == 1
        print("PASS refused a used workshop, and said why", flush=True)

        s.command("testsite second", "Site ready.")
        report["second workshop"] = forge(s, 2)
        picture(s, PERSON, "second-workshop")
        assert hammers(s, STORES[0]) == 1
        s.stop()
        print("PASS found the second workshop and made a hammer there", flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, receipts=report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
