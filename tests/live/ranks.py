"""Live trial: four players, and every right by itself (#548, #549).

    python -B tests/live/ranks.py <folder with SocietySim.Cli.dll> [short [<right>]]

The founder of a village makes a rank with one right, and gives another player the highest rank without this one right. Then both try the same
thing, with what a window would send or with the words of an order. That goes on for each right. A player without a rank is refused everything.
Another player has a village of their own not far away, where none of these ranks counts. The server is restarted once.
With "short" only one right is tried by itself, such as Gates, and all the rest as well.
"""
import json
from pathlib import Path
import sys
import time
import uuid

from players import MAP, Village
from server import FOUNDER, GUEST, ROOT, STAND, wait

HOME, PORT, PAGE = ROOT / "run/ranks", 48032, 52516
DEPUTY, NEIGHBOUR, OTHER = "Dora", "Nils", "Otis"
DAY = "ssssssswwwwwlwwwwwllllss"
NO = "You may not do that in ", "Your rank does not allow that.", "refused"


class Ranks(Village):
    seen = None

    def page(self, who, what=None, value=None, count=0, of=None):
        time.sleep(.6)  # Nobody presses faster than that.
        return self.click(who, "me", PAGE, dict(Of=of or self.seen, What=what, Value=value, Count=count))

    def ordered(self, who, words):
        """The answer to the words of an order, whatever it is."""
        return self.do("villagepact " + words, "", who)


def text(answer):
    return answer if isinstance(answer, str) else " ".join(answer) if isinstance(answer, list) else json.dumps(answer)


def main(engine, short=False, which="See"):
    s = Ranks(Path(engine).resolve(), HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, STAND, "admin")
        s.join(GUEST, (STAND[0] + 2, STAND[1], STAND[2]))
        s.join(DEPUTY, (STAND[0] + 4, STAND[1], STAND[2]))
        s.do("time set 12", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        for who in (GUEST, DEPUTY):  # In creative mode every chest opens.
            s.host(f"mode {who} Survival")
        s.do("villagepact found Dale", "Founded Dale.")
        first = s.page(FOUNDER, of="")
        s.seen = first["Id"]
        ids = {name: uid for uid, name in first["Ranks"]["Names"].items()}
        assert first["Mine"] and first["Ranks"]["Height"] == -1 and {FOUNDER, GUEST, DEPUTY} <= set(ids), first["Ranks"]
        sees = s.page(GUEST)
        assert not sees["Mine"] and sees["Ranks"]["Now"]["People"] is None and not sees["Ranks"]["Names"] and not sees["Ranks"]["Here"], sees["Ranks"]
        print("PASS the founder sees the ranks and who could get one. A guest only learns what guests may do", flush=True)

        def decide(what, value, count=0, who=FOUNDER):
            answer = s.page(who, what, value, count)
            assert answer["Problem"] is None, (what, value, answer["Problem"])
            return answer["Ranks"]

        # A rank of their own, between two others.
        made = decide("addrank", "Watch captain", 0x123456)
        only = next(r["Id"] for r in made["Now"]["Ranks"] if r["Name"] == "Watch captain")
        made = decide("moverank", only, -1)
        assert [r["Id"] for r in made["Now"]["Ranks"]] == ["deputy", "helper", only, "member", "guest"], made["Now"]["Ranks"]
        decide("rank", f"{ids[GUEST]}|{only}")
        decide("rank", f"{ids[DEPUTY]}|deputy")
        assert any("gives you a rank in Dale: Watch captain" in (h.get("Say") or "") for h in s.host("heard " + GUEST)), s.host("heard " + GUEST)
        print("PASS a new rank between two others, and somebody who has it", flush=True)

        def map_(who):
            return s.map(who, "name", "Hall", 1)["Problem"] or ""

        chest = f"{STAND[0] + 3},{STAND[1]},{STAND[2] + 3}"
        s.host(f"set chest-east {chest} {chest}")
        yard = f"{STAND[0] + 40},{STAND[1]},{STAND[2] + 3}"
        s.host(f"set chest-east {yard} {yard}")
        assert s.host(f"store {FOUNDER} {chest} game:stone-granite 60") == "opened 60"

        # A draw gate of the village. Everybody may turn its winch, and only those with the right put the bar in front.
        bx, by, bz = STAND[0] - 14, STAND[1], STAND[2] - 10
        s.host(f"set planks-oak-ud {bx - 1},{by},{bz} {bx - 1},{by + 6},{bz}")
        s.host(f"set planks-oak-ud {bx + 3},{by},{bz} {bx + 3},{by + 6},{bz}")
        s.host(f"set kinandcraft:gatebars-full0-we {bx},{by},{bz} {bx + 2},{by + 2},{bz}")
        winch = f"{bx + 4},{by},{bz - 1}"
        s.host(f"set kinandcraft:gatewinch-0-east {winch} {winch}")

        def bar(who):
            was = s.host(f"winch {winch}")["Barred"]
            s.host(f"press {who} {winch} .2 shift")
            return "refused" if s.host(f"winch {winch}")["Barred"] == was else "barred"
        assert [bar(FOUNDER), bar(FOUNDER)] == ["barred", "barred"], s.host(f"winch {winch}")

        ways = {  # What somebody does with it. The answer may be anything but a refusal: here is no smith, and no wolf either.
            "See": lambda w: s.ordered(w, "roster"), "Days": lambda w: s.page(w, "keepday", DAY + "Early")["Problem"] or "", "Places": lambda w: s.ordered(w, "workplace free"),
            "Hire": lambda w: s.page(w, "close")["Problem"] or "", "Dismiss": lambda w: s.ordered(w, "end " + uuid.uuid4().hex), "Orders": lambda w: s.ordered(w, "hammer"),
            "Stock": lambda w: s.page(w, "keep", "baker", 5)["Problem"] or "", "Build": lambda w: s.ordered(w, "home room"), "Names": lambda w: s.ordered(w, "building name Hall"),
            "Wolves": lambda w: s.ordered(w, "wolf"), "Gates": bar, "TakeOut": lambda w: s.host(f"store {w} {chest} game:stone-granite -1"), "Rename": lambda w: s.page(w, "name", "Dale")["Problem"] or "",
            "Ranks": lambda w: s.page(w, "rank", ids[GUEST if w == FOUNDER else FOUNDER] + "|guest")["Problem"] or "", "Ticks": lambda w: s.page(w, "tick", "guest|See", 0)["Problem"] or ""}
        refused = lambda answer: any(n in text(answer) for n in NO)  # noqa: E731
        for right, way in [(which, ways[which])] if short else list(ways.items()):
            decide("tick", f"{only}|{right}", 1)
            decide("single", f"{ids[DEPUTY]}|{right}", 0)
            one, less = way(GUEST), way(DEPUTY)
            assert not refused(one), f"With {right} alone somebody is refused: {text(one)}"
            assert refused(less), f"Without {right} somebody is not refused: {text(less)}"
            others = [r for r in ways if r != right][::4]
            for other in others:  # And nothing else comes with it.
                assert refused(ways[other](GUEST)), f"With {right} alone somebody can do what needs {other}."
                assert not refused(ways[other](DEPUTY)), f"Without {right} somebody cannot do what needs {other}."
            decide("single", f"{ids[DEPUTY]}|{right}", -1)
            decide("tick", f"{only}|{right}", 0)
            assert refused(way(GUEST)), f"{right} is still there after it was taken away."
            print(f"PASS {right}: whoever has only this can do it, whoever lacks only this cannot, and it is gone at once", flush=True)
        decide("tick", f"{only}|Names", 1)
        assert map_(GUEST) != "owner"
        decide("tick", f"{only}|Names", 0)
        assert map_(GUEST) == "owner"
        print("PASS the same holds for the map of the buildings", flush=True)

        stones = lambda who, where, many: s.host(f"store {who} {where} game:stone-granite {many}")  # noqa: E731
        assert stones(DEPUTY, chest, 4) == "opened 4" and stones(GUEST, yard, 4) == "opened 4" and stones(GUEST, yard, -4) == "opened 4"
        assert stones(GUEST, chest, 4) == "refused" and s.host(f"rights {GUEST} {chest}")["Build"] == "DeniedByMod" and s.host(f"rights {DEPUTY} {chest}")["Build"] == "Granted"
        decide("tick", f"{only}|PutIn", 1)
        assert stones(GUEST, chest, 4) == "gift 4" and stones(GUEST, chest, -4) == "refused"
        decide("tick", f"{only}|PutIn", 0)
        print("PASS the chest in the middle opens for those who may, takes what others bring, and one that stands elsewhere opens for everybody", flush=True)

        # #850. Ways around it: a changed client, the other half of a trunk, a chute below, and a chest that is still open.
        assert s.host(f"sneak {GUEST} {chest}") == {"Got": 0, "Open": False}
        got = s.host(f"sneak {DEPUTY} {chest}")
        assert got["Got"] > 0 and got["Open"], ("Somebody who may take gets nothing that way, so it shows nothing.", got)
        place = lambda x, y, z: f"{STAND[0] + x},{STAND[1] + y},{STAND[2] + z}"  # noqa: E731
        builds = lambda who, where: s.host(f"rights {who} {where}")["Build"]  # noqa: E731
        s.host(f"build {FOUNDER} {place(-4, 0, 4)} game:trunk-east")
        halves = s.host(f"find {place(-6, 0, 2)} {place(-2, 0, 6)} multiblock-") + s.host(f"find {place(-6, 0, 2)} {place(-2, 0, 6)} trunk-")
        assert len(halves) == 2, halves
        for half in halves:
            assert (builds(GUEST, half), builds(DEPUTY, half), stones(GUEST, half, 4), stones(DEPUTY, half, 4)) == ("DeniedByMod", "Granted", "refused", "opened 4"), half
        for x, y, z in (3, -1, 3), (-4, -1, 4):
            assert (builds(GUEST, place(x, y, z)), builds(DEPUTY, place(x, y, z))) == ("DeniedByMod", "Granted"), (x, y, z)
        assert builds(GUEST, place(5, -1, 5)) == "Granted"
        assert s.host(f"store {DEPUTY} {chest} game:stone-granite 4 stays") == "opened 4"
        decide("single", f"{ids[DEPUTY]}|TakeOut", 0)
        assert s.host(f"sneak {DEPUTY} {chest}") == {"Got": 0, "Open": False}
        print("PASS no packet, no other half, no hole below and no open chest is a way around that", flush=True)

        # #849. What the founder has taken from the deputy, the deputy gives to nobody.
        for what, value, count in ("rank", ids[GUEST] + "|helper", 0), ("single", ids[DEPUTY] + "|TakeOut", -1), ("tick", f"{only}|TakeOut", 1):
            assert s.page(DEPUTY, what, value, count)["Problem"], (what, value)
        decide("single", f"{ids[DEPUTY]}|TakeOut", -1)
        print("PASS a rank with a right that somebody lacks is not theirs to give", flush=True)

        # #851. What a guest puts down is theirs.
        own, heap = place(6, 0, 1), place(6, 0, 3)
        assert s.host(f"build {GUEST} {own} game:chest-east") == "game:chest-east" and s.host(f"pile {GUEST} {place(6, -1, 3)} game:stone-granite 8") == "game:groundstorage"
        assert stones(GUEST, own, 4) == "opened 4" and builds(GUEST, own) == builds(GUEST, heap) == "Granted"
        s.join(OTHER, (STAND[0] + 5, STAND[1], STAND[2]))
        s.host(f"mode {OTHER} Survival")  # Every chest opens for whoever plays in creative mode.
        assert stones(OTHER, own, 4) == stones(OTHER, own, -4) == "refused" and builds(OTHER, own) == builds(OTHER, heap) == "DeniedByMod"
        assert s.host(f"build {GUEST} {heap}") == "game:air"
        time.sleep(3)
        s.host(f"build {FOUNDER} {heap} game:chest-east")
        assert builds(GUEST, heap) == "DeniedByMod"
        print("PASS a chest and a pile of a guest are theirs, and what somebody else puts there later is not", flush=True)
        # On land that somebody has claimed only the claim counts, also inside the village and for a chest that somebody else has put there.
        theirs = place(9, 0, -6)
        s.host(f"build {FOUNDER} {theirs} game:chest-east")
        before = stones(DEPUTY, theirs, 8), stones(OTHER, theirs, -4)
        assert before == ("opened 8", "refused"), before
        s.host(f"claim {place(8, -2, -8)} {place(12, 4, -4)} {OTHER}")
        assert stones(OTHER, theirs, 4) == "opened 4" and stones(OTHER, theirs, -4) == "opened 4" and builds(OTHER, theirs) == "Granted"
        assert stones(GUEST, theirs, 4) == stones(DEPUTY, theirs, -4) == "refused" and builds(GUEST, theirs) == builds(DEPUTY, theirs) == "LandClaimed", (builds(GUEST, theirs), builds(DEPUTY, theirs))
        assert stones(OTHER, chest, -4) == "refused"
        print("PASS a neighbour with claimed land inside the village uses the chests there, and nobody else does", flush=True)

        # Nobody reaches up.
        for what, value, count in ("rank", ids[FOUNDER] + "|guest", 0), ("tick", "deputy|Build", 0), ("rank", ids[GUEST] + "|deputy", 0), ("droprank", "deputy", 0), ("moverank", "helper|", -1), ("single", ids[DEPUTY] + "|Build", 1):
            assert s.page(DEPUTY, what, value, count)["Problem"], (what, value)
        decide("rank", ids[GUEST] + "|helper", who=DEPUTY)
        print("PASS the deputy gives lower ranks, and touches neither their own nor the founder", flush=True)

        # The village of somebody else.
        s.join(NEIGHBOUR, (STAND[0] + 600, STAND[1], STAND[2]), "admin")
        s.do("villagepact found Holm", "Founded Holm.", NEIGHBOUR)
        s.host(f"move {GUEST} {STAND[0] + 602},{STAND[1]},{STAND[2]}", 60)
        assert refused(s.ordered(GUEST, "keep baker 3")) and "Holm" in text(s.ordered(GUEST, "keep baker 3"))
        s.host(f"move {GUEST} {STAND[0] + 2},{STAND[1]},{STAND[2]}", 60)
        assert not refused(s.ordered(GUEST, "keep baker 3"))
        s.host(f"move {NEIGHBOUR} {STAND[0] + 4},{STAND[1]},{STAND[2] + 2}", 60)
        assert refused(s.ordered(NEIGHBOUR, "keep baker 3")) and "Dale" in text(s.ordered(NEIGHBOUR, "keep baker 3"))
        print("PASS a rank in one village counts for nothing in the next one", flush=True)

        # Somebody without a rank helps for three days.
        s.host(f"mode {NEIGHBOUR} Survival")
        help_ = lambda: next((d for d in s.page(FOUNDER)["Ranks"]["Help"] if d["Name"] == NEIGHBOUR), None)  # noqa: E731
        for day in range(3):
            for _ in range(3):
                assert stones(NEIGHBOUR, chest, 64) == "gift 64"
            time.sleep(2.5)
            line = help_()
            assert line["Days"] == day + 1 and line["Loads"] == 3 * (day + 1) and (line["Earned"] == "member") == (day == 2), line
            if day < 2:
                s.do("time add 24 hours", "")
        foe = s.host(f"spawn game:wolf-eurasian-adult-male {STAND[0] + 12},{STAND[1]},{STAND[2] + 12}")
        s.host(f"hurt {foe} 1000 {NEIGHBOUR}")
        assert help_()["Beaten"] == 1, help_()
        assert refused(s.ordered(NEIGHBOUR, "keep baker 3")) and stones(NEIGHBOUR, chest, -1) == "refused"
        decide("rank", line["Uid"] + "|" + line["Earned"])
        assert stones(NEIGHBOUR, chest, -64) == "opened 64" and help_()["Loads"] == 8 and help_()["Earned"] is None, help_()
        assert DEPUTY not in [d["Name"] for d in s.page(FOUNDER)["Ranks"]["Help"] if d["Earned"]]
        print("PASS whoever brings something on three days is proposed, gets nothing by that, and then the rank that the founder gives", flush=True)

        # Whoever loses a rank falls to the bottom, and what happened can be read.
        decide("rank", f"{ids[GUEST]}|{only}")
        last = decide("droprank", only)
        assert ids[GUEST] not in [p["Uid"] for p in last["Now"]["People"]] and refused(s.ordered(GUEST, "roster"))
        log = s.page(FOUNDER, count=1)["Ranks"]["Now"]["Changes"]
        assert log[-1]["What"] == "drop" and log[-1]["Whom"] == "Watch captain" and s.page(DEPUTY, count=1)["Ranks"]["Now"]["Changes"] is None, log[-3:]
        print(f"PASS a rank that goes leaves guests behind, and the founder can read {len(log)} changes", flush=True)

        # What no window would send.
        for what in "rank", "single", "tick", "addrank", "callrank", "moverank", "droprank":
            for value in None, "", "|", "x|y", ids[DEPUTY], ids[DEPUTY] + "|", "guest|99", "deputy|Build", "<b>|<b>", "helper|" + "x" * 200:
                assert s.page(NEIGHBOUR, what, value, 2 ** 31 - 1)["Problem"], (what, value)
        s.healthy()
        before = s.page(FOUNDER, count=1)["Ranks"]
        s.stop()
        s.start()
        s.join(FOUNDER, STAND, "admin")
        s.join(DEPUTY, (STAND[0] + 4, STAND[1], STAND[2]))
        after = s.page(FOUNDER, count=1)["Ranks"]
        assert after["Now"] == before["Now"], (before["Now"], after["Now"])
        assert not refused(s.ordered(DEPUTY, "keep baker 4"))
        s.join(GUEST, (STAND[0] + 5, STAND[1], STAND[2]))
        assert stones(GUEST, own, -4) == "opened 4" and s.host(f"build {GUEST} {own}") == "game:air" and stones(GUEST, chest, -4) == "refused"
        print("PASS a restart keeps the ranks, who has them, the changes and whose chest it is", flush=True)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    main(sys.argv[1], "short" in sys.argv, *sys.argv[3:4])
