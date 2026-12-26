"""Live trial: two villagers become a couple and have a child, and the child grows up (#283, #285).

    python -B tests/live/families.py <folder with SocietySim.Cli.dll>

Six villagers have a bed each. After some days there is a couple, but nowhere a bed for a child, and the founder reads
that. With two more beds a child is born and lies in its own bed. It learns to walk, gets bigger and takes up a trade.
The server ends twice in between. The calendar goes on by days, because nobody waits for a season here.
"""
import json
import math
from pathlib import Path
import re
import sys
import time

from server import FOUNDER, ROOT, Server, agree, spot, wait

HOME, PORT = ROOT / "run/families", 47844
PEOPLE = [("thea", "builder"), ("arne", "builder"), ("pia", "cook"), ("bram", "cook"), ("greta", "baker"), ("otto", "baker")]
HUTS = [(512040 + 8 * n, 512008) for n in range(3)] + [(512040, 512040), (512048, 512040)]


class Childless(Exception):
    pass


class Hamlet(Server):
    def hut(self, x, z):
        """Four walls and a roof of glass, with two beds."""
        self.do(f"testsite hut:{x},{z}", "Site ready.")
        for bed in (x + 1, x + 3):
            self.host(f"set game:bed-wood-head-south {bed},3,{z + 1} {bed},3,{z + 1}")
            self.host(f"set game:bed-wood-feet-south {bed},3,{z + 2} {bed},3,{z + 2}")

    def told(self, words):
        return next((h["Say"] for h in self.host("heard " + FOUNDER) if re.search(words, h.get("Say") or "")), None)

    def later(self, days, words, seconds=60):
        """So many days go by, and then somebody says this."""
        self.do(f"time add {days} days", "")
        said = wait(lambda: self.told(words), seconds, words, 1)
        print("PASS", said, flush=True)
        return said

    def person(self, name):
        found = [p for p in self.host("people") if p["Name"] == name]
        assert len(found) == 1, (name, found)
        return found[0]

    def hire(self, kind, duty, x, z, bed):
        self.host(f"move {FOUNDER} {x + 2},3,{z + 3}", 60)
        who = self.host(f"spawn villagersample:resident-{kind} {x + 2},3,{z + 6}")
        at = (bed, 3, z + 1)
        wait(lambda: self.host(f"look {FOUNDER} {spot(at)}") == spot(at), 20, "a look at the bed", 1)
        self.do("villagepact bed", "Selected bed")
        ticket = re.search(r"[0-9a-f]{32}", self.do(f"villagepact offer {who} {duty} stay", "Considering"))[0]
        wait(lambda: "in exchange for" in self.do("villagepact review " + ticket), 30, "an answer to the offer", 1)
        self.do("villagepact confirm " + ticket, "Joined")
        return who


def main(engine):
    s = Hamlet(engine, HOME, PORT)
    settings = dict(Villages=0, Newcomers=False, MostVillagers=12, DaysToBirth=3, DaysToGrowUp=8)
    (s.data / "ModConfig/villagers.json").write_text(json.dumps(settings), "utf-8")
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512024), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 9", "time set")
        s.host("peace")
        s.do("villagepact found Trial", "Founded Trial.")
        s.do("villagepact keep 0", "The village keeps")
        for n, (kind, duty) in enumerate(PEOPLE):
            x, z = HUTS[n // 2]
            if n % 2 == 0:
                s.hut(x, z)
            s.hire(kind, duty, x, z, x + 1 + 2 * (n % 2))
        s.host(f"move {FOUNDER} 512050,3,512026", 60)
        time.sleep(3)
        assert not s.told("couple"), "They have only just met."

        s.later(5, "are a couple now")
        time.sleep(6)
        wishes = [int(n) for n in re.findall(r"They would like (\d) children", s.text())]
        print(f"  {len(wishes)} couples. They would like {wishes} children.", flush=True)
        if not any(wishes):
            raise Childless("Nobody here wants a child. That happens.")
        said = s.later(7, "would like to have a child. It needs a bed of its own in a house")
        for x, z in HUTS[3:]:
            s.hut(x, z)

        def again():
            s.healthy(); s.stop(); s.start(); s.join(FOUNDER, (512050, 3, 512026))
            wait(lambda: len(s.host("people")) == 6, 60, "everybody to be there again", 1)
        agree(s, lambda: s.host("people"), again)
        said = wait(lambda: s.told("expect a child"), 60, "the founder to hear of it", 1)
        print("PASS with two more huts:", said, flush=True)
        parents = said.split(" expect")[0]
        again()

        # #459. The mother goes home before the birth. The server ends while she waits there.
        s.do("time add 71 hours", "")
        waits = wait(lambda: next((p for p in s.host("people") if p["Now"]["activity"] == "Waiting for the child"), None), 120, "the mother to wait at home", 1)
        assert waits["Name"] in parents, (waits["Name"], parents)
        print(f"PASS {waits['Name']} is at home and waits", flush=True)
        again()
        said = wait(lambda: s.told("have a (daughter|son): "), 300, "the birth", 1)
        assert "Its mother is with it." in s.text(), "It was born while its mother was somewhere else (#459)."
        assert len(s.host("people")) == 7, [p["Name"] for p in s.host("people")]
        print("PASS", said, flush=True)
        name = said.rstrip(".").split(": ")[1]
        assert said.startswith(parents), (said, parents)
        baby = wait(lambda: (p := s.person(name))["Home"] and p, 60, "the baby to have a home", 1)
        sex = "girl" if "daughter" in said else "boy"
        assert baby["Kind"] == "baby-" + sex and parents in baby["Now"]["story"] and baby["Now"]["sheet"], baby
        beds = [(x + b, z + 1) for x, z in HUTS[3:] for b in (1, 3)]
        near = min(math.dist((baby["X"], baby["Z"]), (x + .5, z + .5)) for x, z in beds)
        assert near < .2 and 3.2 < baby["Y"] < 4, baby
        print(f"PASS {name} lies in a bed of its own: {baby['Home']}", flush=True)
        visits, end = set(), time.monotonic() + 90
        while time.monotonic() < end and not visits:
            visits |= {p["Name"] for p in s.host("people") if (p["Now"]["activity"] or "") == "Sitting with " + name}
            time.sleep(1)
        assert visits and all(v in parents for v in visits), visits
        print(f"PASS {visits.pop()} sits with {name}", flush=True)

        s.later(2, name + " can walk now")
        small = s.person(name)
        assert small["Kind"] == "child-small-" + sex and small["Now"]["sheet"] == baby["Now"]["sheet"] and small["Home"] == baby["Home"], small
        s.do("time set 13", "time set")  # Somebody who goes to bed late and sleeps long gets up at eleven.
        s.host("rain 0")  # A child stays inside while it rains.
        seen, doing, end = [], set(), time.monotonic() + 100
        while time.monotonic() < end:
            p = s.person(name)
            seen.append((p["X"], p["Z"])); doing.add(p["Now"]["activity"])
            time.sleep(1)
        assert max(math.dist(seen[0], at) for at in seen) > 4, (seen[0], seen[-1], doing)
        print(f"PASS {name} walks about, {max(math.dist(seen[0], at) for at in seen):.0f} blocks away from the bed: {sorted(doing)}", flush=True)
        s.do("time set 23", "time set")
        wait(lambda: s.person(name)["Now"]["activity"] == "Sleeping", 420, "the child to go to bed", 1)  # Some go to bed at one.
        print(f"PASS at night {name} sleeps", flush=True)
        s.do("time set 9", "time set")
        wait(lambda: s.person(name)["Now"]["activity"] != "Sleeping", 420, "the child to get up", 1)  # Some sleep until eleven.

        s.later(2, name + " is getting big")
        s.healthy(); s.stop(); s.start(); s.join(FOUNDER, (512050, 3, 512026))
        older = wait(lambda: next((p for p in s.host("people") if p["Name"] == name), None), 60, "the child to be there again", 1)
        assert older["Kind"] == "child-older-" + sex, older
        said = s.later(5, name + " has grown up and is a ", 120)
        trade = said.rstrip(".").split(" is a ")[1]
        grown = wait(lambda: (p := s.person(name))["Home"] and p, 90, "a home for the grown-up", 1)
        assert grown["Kind"].startswith("resident-") and grown["Home"] == baby["Home"] and parents in grown["Now"]["story"], grown
        duty = f"{grown['Who'][:8]} "  # The village lists everybody with their work, and nobody has "home" as theirs any more.
        roster = wait(lambda: said if duty in (said := s.do("villagepact roster", "population")) and duty + "home" not in said else None, 300, "the grown-up among those who work", 1)
        print(f"PASS {name} is a {trade} ({grown['Kind']}) and keeps the bed", flush=True)
        print(roster, flush=True)
        everybody = [p["Name"] for p in s.host("people")]
        assert len(everybody) == len(set(everybody)) >= 7, everybody
        s.healthy()
        s.stop()
    except BaseException:
        s.kill()
        raise
    print("PASS a family from the first day to the next generation", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll.")
    for attempt in range(4):
        try:
            main(Path(sys.argv[1]))
            break
        except Childless as reason:
            print(reason, "Once more.", flush=True)
    else:
        raise SystemExit("Four times nobody wanted a child.")
