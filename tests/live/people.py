"""Live trial: villagers have traits that show, a bedtime of their own, and a window with their memories.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/people.py run/local-01/engine

One wood cutter fells the same tree twice, first as somebody quick and hardworking and then as somebody slow and
easygoing. Then an early riser who sleeps six hours goes to bed, and is woken by an order. The window opens with a click.
Add evening to the command to start with that.
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import PERSON as IVO, STAND, TREE, beside, entity, hire, order, resident, standing

TRAITS = {"quick", "hardworking", "shortsleeper", "friendly", "slow", "easygoing", "longsleeper", "slowstarter", "gruff", "nightowl",
          "earlyriser"}

WORK = ("Taking", "Felling", "Collecting", "Returning", "Storing")


def client(s, text, answer):
    replies = s.api("command", {"text": text.strip(), "wait_ms": 750})["replies"]
    assert any(answer in r["text"] for r in replies), (text, replies)
    time.sleep(.7)


def click(s, what, answer):
    """The test site does what a right click of the player, or a click on a tab, does."""
    client(s, ".testclick " + what, answer)


def meet(s, who):
    """Goes to somebody who may be on their way, and opens the window."""
    answers = []

    def opened():
        if "VillagerWindow" in str(s.api("dialogs")):
            return True
        beside(s, who)
        for _ in range(3):  # They walk on. The player looks after them.
            at = entity(s, who)
            s.api("look", {axis: n - .5 for axis, n in zip("xyz", (at["x"], at["y"] + 1, at["z"]))})
            time.sleep(.25)
            answers.append((round(at["x"], 1), round(at["z"], 1), resident(s, who)[1].get("activity"), [r["text"] for r in s.api("command", {"text": ".testclick", "wait_ms": 400})["replies"]]))
            if "Opened." in answers[-1][3]:
                return True
    try:
        wait(opened, 40, "the window")
    except TimeoutError:
        raise TimeoutError(f"The window did not open: {answers[-12:]}")


def harvest(s):
    """One order. Returns the walking speed in blocks a second, and the seconds of work besides walking."""
    s.command("testsite times", "Times")
    order(s)

    def finished():
        now = resident(s, IVO)[1]
        assert now.get("job") != "blocked", now
        return [now.get("job"), now.get("result")] == ["done", "deposit completed"] and not now.get("unsettled")
    wait(finished, 240, "the timber")
    times = {what: float(time) for what, time in (part.rsplit("=", 1) for part in s.command("testsite times", "Times").split("|")[1:])}
    return times["blocks"] / times["moving"], sum(time for what, time in times.items() if what.startswith(WORK))


def clock(hours):
    return f"{int(hours % 24)}:{round(hours % 1 * 60):02}"


def by_day(s, report):
    """Two harvests, and the windows in between."""
    s.command("testsite traits:quick,hardworking", "Site ready.")
    report["quick and hardworking"] = fast = harvest(s)
    meet(s, IVO)
    s.photo("talk")
    for topic in ("are you doing", "work going", "about yourself", "you good at", "you sleep"):
        client(s, ".testsay " + topic, "Clicked.")
    s.photo("answers")
    click(s, "1 -0.5", "Turned.")
    wait(lambda: resident(s, IVO)[1].get("bedtime"), 10, "the other bedtime")
    report["bedtime"] = resident(s, IVO)[1]["bedtime"]
    time.sleep(1.5)
    s.photo("person")
    click(s, "2", "Turned.")
    s.photo("abilities")
    click(s, "3", "Turned.")
    s.photo("memories")
    s.aim((TREE[0] + .5, TREE[1] + 1, TREE[2] + .5), (STAND[0], STAND[1], STAND[2] + 12))
    wait(lambda: "VillagerWindow" not in str(s.api("dialogs")), 10, "the window to close")
    print("PASS the window opens with a click, shows every tab and closes when the player leaves", flush=True)

    client(s, ".testpeople", "Turned.")
    s.photo("list")
    client(s, ".testpeople 0", "Turned.")
    s.photo("from-the-list")
    s.api("dialogs/close", {})
    print("PASS the list shows who lives here, and a click shows more about them", flush=True)

    s.command("testsite traits:slow,easygoing", "Site ready.")
    s.aim((TREE[0] + .5, TREE[1] + 1, TREE[2] + .5), STAND)
    s.command("testsite plant", "Site ready.")
    report["slow and easygoing"] = slow = harvest(s)
    assert fast[0] / slow[0] > 1.25, (fast[0], slow[0])
    at_work = [fast[1], slow[1]]
    report["seconds at work"] = at_work
    assert at_work[1] / at_work[0] > 1.15, at_work
    print(f"PASS a hard worker needs {at_work[0]:.1f} seconds besides walking, and an easygoing one {at_work[1]:.1f}", flush=True)
    print(f"PASS a quick villager walks {fast[0]:.1f} blocks a second and a slow one {slow[0]:.1f}", flush=True)


def main(simulation, evening=False):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, duty="arborist stay", keep=0)  # Only what the trial asks for.
        own = resident(s, IVO)[1]["traits"]
        assert 2 <= len(own.split(",")) <= 4 and set(own.split(",")) <= TRAITS, own
        print("PASS a new villager has traits:", own, flush=True)

        if not evening:
            by_day(s, report)
        s.command("testsite traits:earlyriser,shortsleeper", "Site ready.")  # The bedtime of the player goes first.
        meet(s, IVO)
        before = resident(s, IVO)[1].get("bedtime")
        click(s, "1 -0.5", "Turned.")
        wait(lambda: resident(s, IVO)[1].get("bedtime") not in (None, before), 10, "the earlier bedtime")
        bedtime = float(resident(s, IVO)[1]["bedtime"])
        assert before is None or bedtime == float(before) - .5, (before, bedtime)
        s.api("dialogs/close", {})
        s.command("time set " + clock(bedtime - 1), "")
        if not standing(s):
            s.command("testsite plant", "Site ready.")
        s.command("time calendarspeedmul 2", "")
        asleep = lambda: resident(s, IVO)[1].get("activity") == "Sleeping"
        wait(asleep, 180, "them to go to bed without being told")
        to = float(resident(s, IVO)[1]["bedEntered"]) % 24
        beside(s, IVO)
        s.photo("asleep")
        s.healthy()
        s.stop()
        s.play()
        s.command("time calendarspeedmul 2", "")
        time.sleep(8)
        now = resident(s, IVO)[1]
        assert (now["traits"], float(now["bedtime"])) == ("earlyriser,shortsleeper", bedtime), now
        assert asleep() and now.get("ambient") == "balanced-lie", now
        print("PASS the traits and the bedtime are the same after reopening, and who slept still sleeps", flush=True)
        order(s)
        up = float(resident(s, IVO)[1]["bedLeft"])
        print("PASS a villager without work goes to bed, and gets up for an order", flush=True)
        wait(asleep, 120, "them to go back to bed until the morning")
        s.command("time calendarspeedmul 8", "")
        wait(lambda: float(resident(s, IVO)[1]["bedLeft"]) > up, 180, "them to get up")
        s.command("time calendarspeedmul 1", "")
        up = float(resident(s, IVO)[1]["bedLeft"]) % 24
        assert bedtime <= to <= bedtime + 1.5 and 0 <= (up - bedtime - 6) % 24 <= .8, (bedtime, to, up)
        report["early riser"] = dict(to=to, up=up)
        print(f"PASS someone who needs six hours went to bed at {to:.1f}, as told by the player, and got up at {up:.1f}", flush=True)
        wait(lambda: resident(s, IVO)[1].get("result") == "deposit completed" and resident(s, IVO)[1].get("job") == "done", 240, "the timber")
        # Two days later. Someone who only came for a day would have left by now.
        s.command("time set 12", "")
        s.command("time add 48", "")
        s.command("villagepact roster", "population 1")
        if not standing(s):
            s.command("testsite plant", "Site ready.")
        harvest(s)
        meet(s, IVO)
        click(s, "1", "Turned.")
        s.photo("stays")
        s.api("dialogs/close", {})
        print("PASS two days later they still live and work here", flush=True)
        wait(lambda: resident(s, IVO)[1].get("job") == "done", 240, "the timber")
        energy = int(resident(s, IVO)[1]["energy"])
        s.command("time set " + clock(bedtime - .5), "")
        s.command("time calendarspeedmul 2", "")
        wait(asleep, 180, "them to go to bed without work")
        s.command("time calendarspeedmul 8", "")
        wait(lambda: not asleep(), 240, "the next morning")
        s.command("time calendarspeedmul 1", "")
        rested = min(100, energy + 90)
        wait(lambda: int(resident(s, IVO)[1]["energy"]) == rested, 60, "new energy")
        report["energy"] = dict(evening=energy, morning=rested)
        print(f"PASS a night without work gives new energy, from {energy} to {rested}", flush=True)
        # As fast as when the player sleeps. The way to bed takes longer than half the night.
        nights = lambda: int(resident(s, IVO)[1].get("rests", 0))
        before = nights()
        s.command("time set " + clock(bedtime - .5), "")
        s.command("time calendarspeedmul 40", "")
        time.sleep(14)
        s.command("time calendarspeedmul 1", "")
        wait(lambda: nights() == before + 1, 60, "the short night to count")
        time.sleep(10)
        assert nights() == before + 1, (before, nights())
        print("PASS a night that the player sleeps through counts once, too", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, drawn=own, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3) or sys.argv[2:] not in ([], ["evening"]):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]), len(sys.argv) == 3)
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
