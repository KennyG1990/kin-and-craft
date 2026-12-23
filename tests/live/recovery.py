"""Live trial: orders that are interrupted. Close the game while a villager works, and take away what they need.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/recovery.py run/local-01/engine forest
    python -B tests/live/recovery.py run/local-01/engine smithy

Each part starts a new world. An interrupted order must be finished once, with nothing lost or made twice.
An order that cannot be finished must end by itself, with the goods back in a chest, and the next one must work.
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from smith import LOOKS, PERSON as SMITH, STANDS, STORES, ask, bera, hammers
from timber import PERSON as ARBORIST, STAND, STORE, TOOLS, TREE, fell, hire, ivo, logs, order, picture, standing


def slots(s, chest):
    view = s.api("block?x={}&y={}&z={}".format(*chest))
    return [(slot["code"], slot["count"]) for slot in view["server"]["inventory"]["slots"]]


def until(who, s, name, seconds, what, *results):
    """Waits for an activity that starts with what, or for one of these results of a finished order."""
    seen = []

    def there():
        now = who(s)[1]
        step = [now.get(k) for k in ("activity", "job", "result")]
        brief = (step[0].split("\u00b7")[0], *step[1:])
        if not seen or seen[-1] != brief:
            seen.append(brief)
            print(f"  {name}:", step, flush=True)
        if results:
            return now.get("job") == "done" and now.get("result") in results and not now.get("unsettled")
        return step[0].startswith(what)
    wait(there, seconds, f"{name}: {what or results}")
    return who(s)[1]


def reopen(s):
    s.stop()
    s.play()
    s.command("time calendarspeedmul 0.1", "")


def log(s):
    return (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")


def forest(s):
    hire(s)
    axe = "game:axe-felling-copper"
    order(s)
    ticket = ivo(s)[1]["arboristOrder"]
    until(ivo, s, "Ivo", 120, "Walking to the store chest")
    assert not standing(s) and logs(s) == 0
    reopen(s)
    now = until(ivo, s, "Ivo", 120, "", "deposit completed", "order returned")
    assert now["result"] == "deposit completed" and now["orders"] == "1" and now["arboristOrder"] == ticket, now
    assert logs(s) == 4 and slots(s, TOOLS)[0] == (axe, 1)
    assert f"Village order {ticket}" in log(s)
    picture(s, ARBORIST, "carried-on")
    s.healthy()
    print("PASS closed the game with timber in hand, and it was delivered once", flush=True)

    s.aim((TREE[0] + .5, TREE[1] + 1, TREE[2] + .5), STAND)
    s.command("testsite plant", "Site ready.")
    order(s)
    until(ivo, s, "Ivo", 60, "Walking to the tree")
    s.command("testsite clear", "Site ready.")
    now = until(ivo, s, "Ivo", 260, "", "deposit completed", "order returned")
    assert now["result"] == "order returned" and now["orders"] == "1" and now["activity"].startswith("I could not finish"), now
    assert logs(s) == 4 and slots(s, TOOLS)[0] == (axe, 1), slots(s, TOOLS)
    picture(s, ARBORIST, "gave-up")
    print("PASS the tree was gone, so the axe went back and the order ended", flush=True)

    s.command("testsite plant", "Site ready.")
    fell(s, 2)
    s.stop()
    print("PASS and the next order worked", flush=True)


def smithy(s):
    # A full day, so the order and two interruptions fit in one agreement.
    hire(s, "smithy", SMITH, "smith day", "Smithing", 6)
    s.aim(LOOKS[0], STANDS[0])
    s.command("time calendarspeedmul 1", "")
    s.command(ask(s), "Copper hammer ordered.")
    ticket = bera(s)[1]["smithOrder"]
    for what in ("Smelting copper", "Smithing copper"):
        until(bera, s, "Bera", 300, what)
        reopen(s)
        s.command("time calendarspeedmul 1", "")
        print("PASS closed the game at", what, flush=True)
    now = until(bera, s, "Bera", 300, "", "deposit completed", "order returned")
    assert now["result"] == "deposit completed" and now["orders"] == "1" and now["smithOrder"] == ticket, now
    assert now["blows"] == "38" and hammers(s, STORES[0]) == 1, now
    picture(s, SMITH, "one-hammer")
    s.stop()
    print("PASS one hammer from one order, with the same blows as always", flush=True)


def main(simulation, part):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        dict(forest=forest, smithy=smithy)[part](s)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, part=part), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[2] not in ("forest", "smithy"):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, and forest or smithy.")
    try:
        main(Path(sys.argv[1]), sys.argv[2])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
