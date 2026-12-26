"""Live trial: two players and one village on a dedicated server (#256).

    python -B tests/live/players.py <folder with SocietySim.Cli.dll>

As in server.py, both join with the messages of the real game, and what their windows would send is sent here. A guest
can talk and look. They cannot found, order or label. Then the founder makes them a helper, both of them use the
village at the same time, and in the end the founder takes it back. Messages that no window would send change nothing,
and villagers leave the land of other players alone.
"""
import json
from pathlib import Path
import sys
import time
import uuid

from server import FOUNDER, GUEST, ROOT, STAND, YARD, Server, spot, wait

HOME, PORT = ROOT / "run/players", 47986
PACT, MAP = 52491, 52514
WAYS = "begin beginhome work home order house ownhouse progress stophouse leave confirm review otherbed offer build noplace".split()


class Village(Server):
    identity = person = None

    def click(self, who, about, packet, data, seconds=15):
        self.host(f"click {who} {about} {packet} {data if isinstance(data, str) else json.dumps(data)}")

        def told():
            return next((json.loads(h["Data"]) for h in self.host("heard " + who) if h.get("Click") == packet), None)
        return wait(told, seconds, f"an answer to {data}", .2) if seconds else None

    def talk(self, who, action, ticket=None):
        ask = dict(Request=uuid.uuid4().hex, Person=self.identity, Action=action, Ticket=ticket)
        answer = self.click(who, self.person, PACT, ask)
        assert answer["Request"] == ask["Request"] and answer["Person"] == self.identity, answer
        return answer

    def replies(self, who):
        return self.talk(who, "replies")["Message"].split()

    def map(self, who, what=None, value=None, about=0):
        """The window asks again when it hears that nothing is new, and so does this."""
        ask = dict(Revision=0, Id=about, What=what, Value=value)
        return wait(lambda: (a := self.click(who, "me", MAP, ask))["Problem"] != "same" and a, 10, "the map", .3)

    def meet(self, who):
        """The player goes where the villager is. They walk about."""
        now, = [p for p in self.host("people") if p["Id"] == self.person]
        self.host(f"move {who} {int(now['X'])},{int(now['Y'])},{int(now['Z']) + 2}", 60)
        return now


def main(engine):
    s, report = Village(engine, HOME, PORT), {}
    try:
        s.start()
        s.join(GUEST, (512050, 3, 512010))
        s.join(FOUNDER, STAND, "admin")
        s.do("time set 12", "time set")  # Some get up at eleven.
        s.do("time calendarspeedmul 0.1", "0.1")
        s.do("testsite home", "Site ready.")
        s.person = s.host("spawn villagersample:resident-thea 512066,3,512019")
        s.identity = wait(lambda: s.host("identity " + s.person), 10, "the villager to be somebody")
        s.meet(GUEST)
        assert s.replies(GUEST) == [], "A guest can found a village."
        for action in WAYS:
            answer = s.talk(GUEST, action)
            assert answer["State"] == "closed" or action == "noplace", (action, answer)
        s.do("villagepact found Mine", "Only an admin of this server can found a village.", GUEST)
        assert s.map(GUEST)["Problem"] == "village"
        s.meet(FOUNDER)
        assert set(s.replies(FOUNDER)) == {"begin"}, s.replies(FOUNDER)
        print("PASS a guest cannot found a village, and an admin can", flush=True)

        # Talking is enough for the founder, on a server too.
        said = [s.talk(FOUNDER, "begin")]
        wait(lambda: said.append(s.talk(FOUNDER, "review", said[0]["Ticket"])) or said[-1]["State"] == "review", 30, "an answer to the offer", .5)
        s.talk(FOUNDER, "confirm", said[0]["Ticket"])
        assert sum("Keep a copy of your save" in (h.get("Say") or "") for h in s.host("heard " + FOUNDER)) == 1, s.host("heard " + FOUNDER)
        wait(lambda: "leave" in s.replies(FOUNDER), 30, "the villager to join", 1)
        report["agreed"] = [a["Said"] for a in said if a["Said"]][-1]
        print("PASS the founder hired by talking:", report["agreed"], flush=True)

        roster = s.do("villagepact roster", "population")
        s.meet(GUEST)
        assert s.replies(GUEST) == [], s.replies(GUEST)
        for action in WAYS:
            answer = s.talk(GUEST, action, said[0]["Ticket"])
            assert answer["State"] in ("closed", "joined", "done") and not (answer["State"] == "done" and action != "noplace"), (action, answer)
        for command in "home 2", "end " + said[0]["Ticket"], "keep 5", "helper add Guest", "room name Mine", "build":
            s.do("villagepact " + command, "Only the founder of the village and their helpers may manage it.", GUEST)
        plan = wait(lambda: (m := s.map(GUEST))["Buildings"] is not None and m, 30, "the map")
        assert not plan["Mine"] and plan["Village"], plan
        assert s.map(GUEST, "name", "Mine", 1)["Problem"] == "owner" and s.map(FOUNDER)["Mine"]
        assert s.do("villagepact roster", "population") == roster
        print("PASS a guest can talk and look at the map, and changes nothing", flush=True)

        # What no window would send.
        for packet, about in (PACT, s.person), (MAP, "me"):
            for data in ["", "null", "[]", "{}", "{", '"x"', "7", '{"Request":null,"Person":null,"Action":null,"Ticket":null}', "long",
                         json.dumps(dict(Request=uuid.uuid4().hex, Person=s.identity, Action=None)), json.dumps(dict(Request="x", Person=s.identity, Action="leave")),
                         json.dumps(dict(Request=uuid.uuid4().hex, Person="somebody else", Action="leave")), json.dumps(dict(Revision=-1, Id=-5, What="use", Value="no such room")),
                         json.dumps(dict(Revision=2 ** 31 - 1, Id=2 ** 31 - 1, What="name", Value="<a href=\"command:///stop\">x</a>")), '{"Revision":1e99}']:
                for who in GUEST, FOUNDER:
                    s.click(who, about, packet, data or " ", 0)
        s.click(GUEST, 1, PACT, "{}", 0)
        s.healthy()
        assert s.do("villagepact roster", "population") == roster and s.map(FOUNDER)["Village"] == plan["Village"]
        print("PASS messages that no window would send change nothing", flush=True)

        # #270. Somebody who asks without a break gets one whole answer in a second.
        s.host("move Guest 512050,3,512010", 60)
        time.sleep(1.5)
        s.map(GUEST)
        began, whole, asked = time.monotonic(), 0, 0
        while (took := time.monotonic() - began) < 6 or asked <= 12 and took < 30:  # A busy computer asks more slowly.
            for what in None, "name":
                whole += s.click(GUEST, "me", MAP, dict(Revision=0, Id=1, What=what, Value="Mine"))["Problem"] != "same"
                asked += 1
        report["asked"] = [asked, whole]
        assert asked > 12 and whole <= took + 1 and whole < asked, (report["asked"], took)
        print(f"PASS {asked} questions for the map in {took:.0f} seconds got {whole} whole answers", flush=True)

        s.do("villagepact helper add Nobodyatall", "This server knows no player with the name Nobodyatall.")
        s.do("villagepact helper add guest", "Guest can manage " + plan["Village"] + " now.")
        assert any("asks you to help manage" in (h.get("Say") or "") for h in s.host("heard " + GUEST)), s.host("heard " + GUEST)
        s.do("villagepact helper add Founder", "Only the founder of the village chooses helpers.", GUEST)
        s.do("villagepact helper", "These players help to manage", GUEST)
        assert s.map(GUEST)["Mine"]
        for who in GUEST, FOUNDER:
            s.meet(who)
        assert set(s.replies(GUEST)) == set(s.replies(FOUNDER)) == {"house", "leave"}, (s.replies(GUEST), s.replies(FOUNDER))
        # #267. The chest belongs to a neighbour now. The founder is an admin in creative mode, and may take from it. Villagers may not.
        s.host("mode Founder Creative")
        s.host("claim 512058,1,512024 512063,8,512029")
        rights = s.host(f"rights {FOUNDER} {spot(YARD)}")
        assert not rights["Plays"] and rights["Mode"] == "Survival" and rights["Use"] == rights["Build"] == "LandClaimed", rights
        held = s.host("chest " + spot(YARD))
        answer = s.talk(GUEST, "ownhouse", "2")
        report["claimed"] = [answer]
        began = time.monotonic()
        while time.monotonic() - began < 60:
            now, = [p for p in s.host("people") if p["Id"] == s.person]
            if report["claimed"][-1] != now["Now"]:
                report["claimed"].append(now["Now"])
                print("  ", now["Now"]["activity"], "|", now["Now"]["lacking"], "|", now["Now"]["builderProblem"], flush=True)
            assert s.host("chest " + spot(YARD)) == held and now["Now"]["activity"] != "Building the house", report["claimed"]
            time.sleep(1)
        s.host("claim")
        assert s.host(f"rights {FOUNDER} {spot(YARD)}")["Use"] == "Granted"
        s.host("mode Founder Survival")
        print("PASS the chest of a neighbour stays closed for villagers, also while their founder is an admin in creative mode", flush=True)
        s.meet(GUEST)
        if answer["State"] != "done":
            answer = s.talk(GUEST, "ownhouse", "2")
        assert answer["State"] == "done", answer
        # Both at once. Only one of them can begin.
        for who in GUEST, FOUNDER:
            s.host(f"click {who} {s.person} {PACT} " + json.dumps(dict(Request=uuid.uuid4().hex, Person=s.identity, Action="ownhouse", Ticket="3")))
        both = [wait(lambda: next((json.loads(h["Data"]) for h in s.host("heard " + who) if h.get("Click") == PACT), None), 15, "both answers") for who in (GUEST, FOUNDER)]
        assert [b["State"] for b in both] == ["closed", "closed"], both
        print("PASS a helper asked for a house, and two at once do not get two", flush=True)

        # The founder is not needed for it.
        s.host("leave " + FOUNDER)

        def works():
            now, = [p for p in s.host("people") if p["Id"] == s.person]
            return now["Now"]["activity"] == "Building the house" and now
        began = time.monotonic()
        wait(works, 120, "the villager to build", 1)  # Without a workplace they try again after a minute.
        report["seconds"] = time.monotonic() - began
        print(f"PASS the villager builds for the helper after {report['seconds']:.0f} s, without the founder", flush=True)
        s.stop()
        s.start()
        s.join(GUEST, (512050, 3, 512010))
        s.meet(GUEST)
        assert "stophouse" in s.replies(GUEST), s.replies(GUEST)
        s.join(FOUNDER, STAND)
        s.do("villagepact helper remove Guest", "Guest does not manage")
        assert s.replies(GUEST) == [] and not s.map(GUEST)["Mine"]
        s.do("villagepact end " + said[0]["Ticket"], "Only the founder of the village and their helpers may manage it.", GUEST)
        print("PASS a helper stays one after a restart, until the founder takes it back", flush=True)
        s.healthy()

        # Somebody takes the mod away, plays, and puts it back.
        there, stands = s.host("people"), s.host("tally 511990,1,511990 512110,20,512090")
        s.stop()
        away = s.home / s.package.name.replace(".zip", ".away")
        (s.data / "Mods" / s.package.name).rename(away)
        s.start()
        s.join(GUEST, (512050, 3, 512010))
        report["without"] = [s.host("people"), [line for line in s.text().splitlines() if "[Error]" in line or "villagersample" in line][:20]]
        assert s.host("tally 511990,1,511990 512110,20,512090") == stands, "Without the mod the world is another one."
        s.stop()
        away.rename(s.data / "Mods" / s.package.name)
        s.start()
        s.join(GUEST, (512050, 3, 512010))
        wait(lambda: s.host("people"), 60, "the lost villager to come back", 1)
        s.join(FOUNDER, STAND)
        assert "population 1" in s.do("villagepact roster", "population"), "The village is gone."

        def same(who):
            report["back"] = [[(p["Name"], p["Who"]) for p in there], [(p["Name"], p["Who"]) for p in who]]
            assert report["back"][0] == report["back"][1], report["back"]
        same(s.host("people"))
        s.person = s.host("people")[0]["Id"]
        assert s.person != there[0]["Id"]
        wait(works, 120, "the villager to go on building", 1)
        print("PASS a world that was open without the mod gives the villager back, and they go on building", flush=True)

        # The server ended suddenly, and the save has the same person in two places.
        s.host("twice " + s.person)
        assert len(s.host("people")) == 2
        s.stop()
        s.start()
        s.join(GUEST, (512050, 3, 512010))
        wait(lambda: len(s.host("people")) == 1, 30, "one of the two to go", 1)
        time.sleep(10)
        same(s.host("people"))
        s.person = s.host("people")[0]["Id"]
        s.join(FOUNDER, STAND)
        wait(works, 120, "the villager to go on building", 1)
        print("PASS nobody is there twice", flush=True)
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        s.stop()
        print("PASS the server ends and leaves no engine behind. Report in", s.home, flush=True)
    finally:
        if s.process and s.process.poll() is None:
            s.process.kill()


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]))
