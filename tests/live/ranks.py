"""Live trial: four players, and every right by itself (#548, #549).

    python -B tests/live/ranks.py <folder with SocietySim.Cli.dll>

The founder of a village makes a rank with one right, and gives another player the highest rank without this one right. Then both try the same
thing, with what a window would send or with the words of an order. That goes on for each right. A player without a rank is refused everything.
Another player has a village of their own not far away, where none of these ranks counts. The server is restarted once.
"""
import json
from pathlib import Path
import sys
import time
import uuid

from players import MAP, Village
from server import FOUNDER, GUEST, ROOT, STAND, wait

HOME, PORT, PAGE = ROOT / "run/ranks", 48032, 52516
DEPUTY, NEIGHBOUR = "Dora", "Nils"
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


def main(engine):
    s = Ranks(Path(engine).resolve(), HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, STAND, "admin")
        s.join(GUEST, (STAND[0] + 2, STAND[1], STAND[2]))
        s.join(DEPUTY, (STAND[0] + 4, STAND[1], STAND[2]))
        s.do("time set 12", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.do("villagepact found Dale", "Founded Dale.")
        first = s.page(FOUNDER, of="")
        s.seen = first["Id"]
        ids = {name: uid for uid, name in first["Ranks"]["Names"].items()}
        assert first["Mine"] and first["Ranks"]["Height"] == -1 and {FOUNDER, GUEST, DEPUTY} <= set(ids), first["Ranks"]
        assert s.page(GUEST)["Ranks"] is None
        print("PASS the founder sees the ranks and who could get one. A guest sees nothing of it", flush=True)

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

        ways = {  # What somebody does with it. The answer may be anything but a refusal: here is no smith, and no wolf either.
            "See": lambda w: s.ordered(w, "roster"), "Days": lambda w: s.page(w, "keepday", DAY + "Early")["Problem"] or "", "Places": lambda w: s.ordered(w, "workplace free"),
            "Hire": lambda w: s.page(w, "close")["Problem"] or "", "Dismiss": lambda w: s.ordered(w, "end " + uuid.uuid4().hex), "Orders": lambda w: s.ordered(w, "hammer"),
            "Stock": lambda w: s.page(w, "keep", "baker", 5)["Problem"] or "", "Build": lambda w: s.ordered(w, "home room"), "Names": lambda w: s.ordered(w, "building name Hall"),
            "Wolves": lambda w: s.ordered(w, "wolf"), "TakeOut": lambda w: s.host(f"store {w} {chest} game:stone-granite -1"), "Rename": lambda w: s.page(w, "name", "Dale")["Problem"] or "",
            "Ranks": lambda w: s.page(w, "rank", ids[GUEST if w == FOUNDER else FOUNDER] + "|guest")["Problem"] or "", "Ticks": lambda w: s.page(w, "tick", "guest|See", 0)["Problem"] or ""}
        refused = lambda answer: any(n in text(answer) for n in NO)  # noqa: E731
        for right, way in ways.items():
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
        print("PASS a restart keeps the ranks, who has them and the changes", flush=True)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    main(sys.argv[1])
