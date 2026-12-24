"""Live trial: a wood cutter reaches every part of a village, over steps and through a door.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/walk.py run/local-01/engine

They sleep 80 blocks from work. The tools are on a mound with stairs, the tree grows behind a wall with a door,
and the store stands on a platform behind a slab. An axe on a high pillar stays out of reach. The report has the
time that the search for these ways takes. A cook with a firepit downstairs gets no chests from upstairs.
"""
import json
from pathlib import Path
import re
import sys

from editor import ROOT, Refused, Session, wait
from timber import PERSON as IVO, arrive, beside, entity, join, receipts, resident
from trades import chest

BED, TOOLS, STORE, PILLAR, DOOR = (512024, 3, 512021), (512102, 5, 512021), (512108, 4, 512026), (512094, 5, 512024), (512095, 3, 512016)

LOW_BED, FIRE, ABOVE = (512072, 3, 512040), (512082, 3, 512040), (512082, 6, 512041)


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((DOOR[0] + .5, 4, DOOR[2] + .5), (DOOR[0] + .5, 3, DOOR[2] + 3.5))
        s.command("testsite hills", "Site ready.")
        s.photo("hills")
        who = arrive(s, IVO, BED[0] + 4.5, BED[2] - 3.5)
        s.aim((512064.5, 3, 512021), (512064.5, 3, 512018.5))
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")  # Everybody here is part of the trial.
        join(s, who, "arborist day", "Forestry", BED, (BED[0] + .5, 3, BED[2] - 2.5))
        wait(lambda: "(forestry)" in s.command("villagepact workplace", ""), 20, "the wood cutter to get a workplace")
        home = s.command("villagepact workplace", "tool chest at 102, 5, 21, store chest at 108, 4, 26")
        print("PASS found the tools on the mound and the store on the platform, 80 blocks from the bed", flush=True)

        s.choose(PILLAR, (PILLAR[0] + .5, 3, PILLAR[2] + 3.5), "villagepact supply", "Selected supply")
        s.command(f"villagepact workplace {who[1]}", "out of reach", refused=True)
        s.command("villagepact clear", "Nothing is selected now.")
        print("PASS an axe on a high pillar is out of reach", flush=True)
        beside(s, who)
        times = s.command("testsite time", "ms")

        s.command("time calendarspeedmul 1", "")
        s.command(f"villagepact timber {who[1]}", "Timber harvest ordered.")
        seen, track = [], []

        def finished():
            now, at = resident(s, who)[1], entity(s, who)
            track.append([round(at[k] - (512000 if k != "y" else 0), 1) for k in "xyz"])
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen or seen[-1] != step:
                print("  wood cutter:", step, track[-1], flush=True)
                seen.append(step)
            assert step[1] != "blocked", (step, now.get("arboristProblem"))
            return step[1:] == ["done", "deposit completed"] and not now.get("unsettled")
        wait(finished, 8 * 60, "the timber to be delivered")
        s.photo("delivered")
        made = {}
        for name, count in chest(s, STORE).values():
            made[name] = made.get(name, 0) + count
        # Leaves can drop a seed or a stick as well.
        assert made.pop("log-placed-pine-ud") == 4 and set(made) <= {"treeseed-pine", "stick"}, made
        assert min(p[0] for p in track) < 40 and max(p[1] for p in track) > 4.9 and min(p[2] for p in track) < 15, track
        assert any(94 < x < 97 and 14 < z < 19 for x, _, z in track), "They never came through the door."
        door = s.api("block?x={}&y={}&z={}".format(*DOOR))
        assert all(result == "completed" for *_, result in receipts(s) if result != "interrupted"), receipts(s)
        assert s.command("villagepact workplace", "") == home
        print("PASS walked 80 blocks, up the stairs, through the door and over the slab, and delivered the wood", flush=True)

        s.aim((FIRE[0] + .5, 4, FIRE[2] + .5), (FIRE[0] - 5.5, 3, FIRE[2] - 9.5))
        s.command("testsite floors", "Site ready.")
        s.photo("floors")
        cook = arrive(s, "villagersample:resident-pia", LOW_BED[0] + 3.5, LOW_BED[2] - 2.5)
        join(s, cook, "cook day", "Cooking", LOW_BED, (LOW_BED[0] + .5, 3, LOW_BED[2] - 2.5))
        kitchen = lambda: re.search(r"\(cooking\): (.*)", s.command("villagepact workplace", ""))
        wait(kitchen, 20, "the cook to get a workplace")
        assert kitchen()[1].endswith("at 82, 3, 40, supply chest at 82, 3, 45, store chest at 84, 3, 45"), kitchen()[1]

        def upstairs(answer, refused=False):
            s.choose(ABOVE, (ABOVE[0] + .5, 6, ABOVE[2] - 2.5), "villagepact supply", "Selected supply")
            s.choose(FIRE, (FIRE[0] + .5, 3, FIRE[2] - 3.5), f"villagepact workplace {cook[1]}", answer, refused)
        upstairs("is on another floor than the firepit", True)
        assert "supply chest at 82, 3, 45, store chest at 84, 3, 45" in kitchen()[1], kitchen()[1]
        s.command("testsite hole", "Site ready.")
        upstairs("Pia uses the supply chest at 82, 6, 41")
        assert "supply chest at 82, 6, 41" in kitchen()[1], kitchen()[1]
        print("PASS chests upstairs belong to another workplace, unless no ceiling is between them", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, times=times, seen=seen, track=track,
        door=door), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
