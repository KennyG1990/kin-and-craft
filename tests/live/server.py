"""Live trial: a village on a dedicated server, with the same file that a server owner puts into the Mods folder (#257).

    python -B tests/live/server.py <folder with SocietySim.Cli.dll> [<people>]

It needs no editor and no window. The server can only be reached from this computer, and its world is thrown away. Two
people join with the messages of the real game. The founder hires a builder, asks for a house and leaves. A guest without
any rights stays, first close by and then far away. When the guest leaves too, the builder rests. The server is stopped in
the middle of the work and started again, and later it is killed. The builder goes on each time that somebody comes, and
at the end every block is in the chest or in the house, once.

Every trial that uses this file has one folder for its server, its builds and its temporary files. It goes when the trial ends, however it ends. Beside the report only the logs of a trial
that failed stay, in run/<trial>. With VILLAGE_KEEP=1 the folder stays, for a world that another trial begins with.
"""
import atexit
from collections import Counter
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))
from package import compiled, package  # noqa: E402

GAME = Path(os.environ["APPDATA"]) / "Vintagestory"
HOME = ROOT / "run/server"
PORT = 47820
YARD, BED, STAND = (512060, 3, 512026), (512064, 3, 512021), (512062, 3, 512023)
FAR = (512060, 3, 512226)
FOUNDER, GUEST = "Founder", "Guest"
SIDES = ("north", "east", "south", "west")


def agree(s, people, during=None):
    """#459. A couple talks about a child at home in the evening. After "not yet" they ask again some days later. During: once, in the middle of it."""
    def spoken():
        return [line.split("Village: ")[-1] for line in s.text().splitlines() if "Village: " in line and "HOST|" not in line and "I would like to have" in line]
    for evening in range(4):
        s.do("time set 18", "time set")
        before = len(spoken())
        talks = {}

        def look():
            nonlocal during
            for p in people():
                now = p["Now"]["activity"] or ""
                if talks.get(p["Name"]) != now and re.search(r"about a child|^Listening|^Spending", now):
                    print(f"  {float(s.host('hour')) % 24:4.1f} h  {p['Name']}: {now}", flush=True)
                talks[p["Name"]] = now
            if during and any("about a child" in t for t in talks.values()):
                do, during = during, None
                do()
                return False
            s.healthy()
            return len(spoken()) > before
        wait(look, 460, "the two to talk about a child", 1)
        said = spoken()
        print("PASS they talk about it: " + said[-1], flush=True)
        assert during is None, "Nobody was seen talking, so the end of the server in the middle of it is not shown."
        if re.search(r"expect a child", s.text()):
            return said
        s.do("time add 2 days", "")
    raise AssertionError(f"They never agreed: {said}")


def spot(at):
    return ",".join(map(str, at))


def wait(ready, seconds, what, every=.5):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        if found := ready():
            return found
        time.sleep(every)
    raise TimeoutError(f"Waited {seconds} s for {what}.")


def workshop(home):
    """The folder of a run. It lies in the folder for the runs of all projects of this computer, or in the one for their temporary files, if there is one."""
    shared = next((p / ".tmp" for p in ROOT.parents if (p / ".tmp").is_dir()), None)
    if shared:
        shared = next((runs for runs in shared.glob("*/runs") if runs.is_dir()), shared)
    return shared / "kin-craft" / f"{ROOT.name}-{home.name}" if shared else home / "work"


def gone(folder, seconds=20):
    """A server that was stopped holds its files for a moment."""
    end = time.monotonic() + seconds
    while folder.exists() and time.monotonic() < end:
        shutil.rmtree(folder, ignore_errors=True)
        if folder.exists():
            time.sleep(.5)
    return not folder.exists()


made, broke = [], []  # The servers of this trial, and the error that ended it.


def noted(kind, error, trace, tell=sys.excepthook):
    broke.append(kind)
    tell(kind, error, trace)


@atexit.register
def tidy():
    for s in made:
        if s.process and s.process.poll() is None:
            s.process.kill()
            s.process.wait(30)
        if os.environ.get("VILLAGE_KEEP") == "1":
            print(f"Kept: {s.work}", flush=True)
            continue
        if broke:
            for log in (s.data / "Logs").glob("server-*.log"):
                shutil.copy(log, s.home)
        else:
            for log in (*s.home.glob("server-*.log"), *s.home.glob("console-*.txt")):
                log.unlink()
        if not gone(s.work):
            print(f"Still in use, so it stays: {s.work}", flush=True)
        if s.home.exists() and not any(s.home.iterdir()):
            s.home.rmdir()


class Server:
    stalled = None
    # Of the process. On Windows everything else on the computer goes first, and the simulation inherits that.
    flags = getattr(subprocess, "BELOW_NORMAL_PRIORITY_CLASS", 0)
    villages = 0  # That begin by themselves. None is what the mod does when nobody decides.
    rules = {}  # Of the world, such as whether it has storms.

    def __init__(self, engine, home=HOME, port=PORT):
        self.home, self.work, self.process, self.asked, self.starts = home, workshop(home), None, 0, 0
        self.data = self.work / "data"
        for folder in (home, self.work):
            assert gone(folder), f"{folder} is still in use."
        mods = self.data / "Mods"
        mods.mkdir(parents=True)
        home.mkdir(parents=True, exist_ok=True)
        (self.work / "temp").mkdir()
        os.environ["TEMP"] = os.environ["TMP"] = tempfile.tempdir = str(self.work / "temp")  # Also for what the trial starts.
        sys.excepthook = noted
        made[:] = [s for s in made if s.work != self.work] + [self]
        self.package = package(engine, GAME, self.work)
        shutil.copy(self.package, mods)
        for source, name in (ROOT / "tests/live/Site", "villagetestsite"), (ROOT / "tests/live/Host", "villagetesthost"):
            shutil.copytree(source, mods / name, ignore=shutil.ignore_patterns("*.cs"))
            shutil.copy(compiled(GAME, self.work / "build" / name, source, name, ("VintagestoryLib.dll",)), mods / name)
        if self.villages is not None:
            (self.data / "ModConfig").mkdir()
            (self.data / "ModConfig/villagers.json").write_text(json.dumps(dict(Villages=self.villages)), "utf-8")
        self.run("--genconfig").wait(60)
        file = self.data / "serverconfig.json"
        config = json.loads(file.read_text("utf-8-sig"))
        # Nobody signs in. Those who play are part of the trial, and nobody else can reach it.
        # Two copies of the project can run the same trial at once, each with a shift of its own.
        config.update(Ip="127.0.0.1", Port=port + int(os.environ.get("VILLAGE_PORT_SHIFT", 0)), AdvertiseServer=False, Upnp=False, MaxClients=8, VerifyPlayerAuth=False)
        # Not the name of any trial, so that the mod runs as it does for everybody.
        config["WorldConfig"].update(WorldName="A world to live in", PlayStyle="creativebuilding", PlayStyleLangCode="creativebuilding", WorldType="superflat", WorldConfiguration=self.rules)
        file.write_text(json.dumps(config, indent=2), "utf-8")

    def run(self, *options):
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("VSLIVE_", "VILLAGE_"))}
        env["VILLAGE_TRIAL_SERVER"] = "1"
        out = (self.home / f"console-{self.starts}.txt").open("w", encoding="utf-8")
        return subprocess.Popen([str(GAME / "VintagestoryServer.exe"), "--dataPath", str(self.data), *options], cwd=self.work, env=env,
                                stdin=subprocess.PIPE, stdout=out, stderr=subprocess.STDOUT, text=True, encoding="utf-8", creationflags=self.flags)

    @property
    def log(self):
        return self.data / "Logs/server-main.log"

    # What was read of the log already, all of it and without the answers of the host, which can be very long.
    _read, _told, _plain = 0, "", ""

    def text(self):
        """The log so far. Only what is new is read again, because a long trial asks for it thousands of times."""
        if not self.log.exists():
            return ""
        if self.log.stat().st_size < self._read:
            self._read, self._told, self._plain = 0, "", ""  # Another one.
        with self.log.open("rb") as log:
            log.seek(self._read)
            new = log.read()
        whole = new.rfind(b"\n") + 1
        if whole:
            lines = new[:whole].decode("utf-8", errors="replace").removeprefix("\ufeff").replace("\r\n", "\n")
            self._read += whole
            self._told += lines
            self._plain += "".join(line for line in lines.splitlines(True) if "HOST|" not in line)
        return self._told + new[whole:].decode("utf-8", errors="replace") if new[whole:] else self._told

    def start(self):
        self.starts += 1
        if self.log.exists():
            shutil.copy(self.log, self.home / f"server-main-{self.starts - 1}.log")
            self.log.unlink()
        self._read, self._told, self._plain = 0, "", ""
        self.process, began = self.run(), time.monotonic()

        def up():
            assert self.process.poll() is None, "The server ended. " + self.text()[-1500:]
            return "Dedicated Server now running" in self.text()
        wait(up, 180, "the server to start")
        print(f"The server is up after {time.monotonic() - began:.0f} s", flush=True)

    def host(self, line, seconds=90):  # The game stands still while it saves.
        self.asked += 1
        self.process.stdin.write(f"/host {self.asked} {line}\n")
        self.process.stdin.flush()

        def told():
            assert self.process.poll() is None, "The server ended. " + self.text()[-1500:]
            text = self.text()
            at, end = text.rfind(f"HOST|{self.asked}|"), text.rfind("\n")
            return text[at:text.index("\n", at)] if 0 <= at < end else None  # Half of a line may be there already.
        answer = json.loads(wait(told, seconds, "an answer to " + line, .2).split("|", 2)[2])
        assert answer["ok"], answer["answer"]
        return answer["answer"]

    def join(self, name, at, role=""):
        told = self.host(f"join {name} {spot(at)} {role}".strip(), 90)
        assert told.startswith(name), told
        print(f"{told.split()[0]} joined as {told.split()[1]}, {told.split()[2]} on the server", flush=True)

    def do(self, command, expected="", who=FOUNDER):
        """What somebody types into the chat, and what they read after it."""
        self.host(f"say {who} /{command}")

        def told():
            said = [h["Say"] for h in self.host("heard " + who) if h.get("Say")]
            return said if any(expected in line for line in said) else None
        try:
            said = wait(told, 15, "an answer to /" + command, .3)
        except TimeoutError:
            raise AssertionError((command, expected, self.host("heard " + who)))
        print("/" + command, "->", said, flush=True)
        return "\n".join(said)

    def stop(self):
        self.process.stdin.write("/stop\n")
        self.process.stdin.flush()
        assert self.process.wait(90) == 0, self.process.returncode
        self.nobody()

    def kill(self):
        self.process.kill()
        self.process.wait(30)
        self.nobody()

    def nobody(self):
        """No engine stays behind."""
        def left():
            found = subprocess.run(["powershell", "-NoProfile", "-Command",
                                    "Get-CimInstance Win32_Process -Filter \"Name='dotnet.exe'\" | ForEach-Object { $_.CommandLine }"],
                                   capture_output=True, text=True).stdout
            return [line for line in found.splitlines() if str(self.work / "x")[:-1] in line]  # Not one whose folder only begins like this one.
        wait(lambda: not left(), 20, "the engine to end", 1)

    def healthy(self, but=None):
        """But: what a trial has caused itself."""
        self.text()
        # The game itself warns about other things. These are about the village.
        # Now and then two threads of the game read the shape of the same animal at once while it makes new land, and one of them fails.
        text = re.sub(r"(?m)^[^\n]*Couldn't add entity type game:[^\n]*\n[^\n]*Index was outside the bounds of the array\.\s*\n(?=[^\n]*AnimationKeyFrame\.Resolve)", "", self._plain)
        # And while it is busy, one thread of it tells the players about the animals in a list that another one is just filling anew. It does so again a moment later.
        text = re.sub(r"(?m)^[^\n]*Object reference not set to an instance of an object\.\s*\n(?=[^\n]* at Vintagestory\.Server\.PhysicsManager\.SendAttributesViaTCP)", "", text)
        bad = [line for line in text.splitlines() if "HOST|" not in line and re.search(r"\[(Error|Fatal)\]|Village (?!passage obstructed).*(suspended|unavailable)|villagers? cannot|could not|Nobody could (eat|come|look)|found no work", line) and not any(b in line for b in ((but,) if isinstance(but, str) else but or ()))]
        # When the whole computer stands still for 20 seconds the engine cannot answer in time. That may happen once, and people go on by themselves.
        late = [line for line in bad if re.search("Receipt unavailable|Decision cancelled", line)]
        times = [int(h) * 3600 + int(m) * 60 + int(s) for h, m, s in (re.search(r"(\d\d):(\d\d):(\d\d)", line).groups() for line in late)]
        if late and max(times) - min(times) <= 30:
            if self.stalled != late[0]:
                self.stalled = late[0]
                print(f"  THE COMPUTER STOOD STILL: {len(late)} answers came too late. {late[0]}", flush=True)
            bad = [line for line in bad if line not in late]
        assert not bad, bad[:5]


def hire(s, code="kinandcraft:resident-thea", duty="builder stay", agreed="Building", site="home"):
    s.do("testsite " + site, "Site ready.")
    person = s.host(f"spawn {code} 512066,3,512019")
    s.do("villagepact found Trial", "Founded Trial.")
    seen = s.host(f"look {FOUNDER} {spot(BED)}")
    assert seen == spot(BED), seen
    s.do("villagepact bed", "Selected bed")
    ticket = re.search(r"[0-9a-f]{32}", s.do(f"villagepact offer {person} {duty}", "Considering"))[0]
    wait(lambda: agreed in s.do("villagepact review " + ticket), 30, "an answer to the offer", 1)
    s.do("villagepact confirm " + ticket, "Joined")
    wait(lambda: duty.split()[0] in s.do("villagepact roster", "population"), 30, "the new villager to join", 1)
    return person


def kinds(codes):
    """The same thing has another name for each way it can look. Grass and bare earth change by themselves."""
    many = Counter()
    for code, count in codes.items():
        if not code.startswith(("soil", "tallgrass", "flower", "packeddirt", "forestfloor", "mantle", "rock")):
            many["-".join([part for part in code.split("-") if part not in SIDES][:2])] += count
    return many


def main(engine, people=2):
    people, report = int(people), {}
    s = Server(engine)
    try:
        s.start()
        s.join(FOUNDER, STAND, "admin")
        assert not (s.data / "ModData/kinandcraft/residents").exists(), "Something was written before there was a village."
        s.do("time set 12", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        person = hire(s)
        area = "511990,1,511990 512110,20,512090"

        def chest():
            return Counter(s.host("chest " + spot(YARD)))
        given, before = chest(), kinds(s.host("tally " + area))
        s.do(f"villagepact home {people}", "is thinking about a house for")
        s.join(GUEST, (512050, 3, 512010))
        left = s.host(f"leave {FOUNDER}")
        assert left == 1, left
        print("The founder is gone. A guest without any rights is on the server.", flush=True)
        began, steps, stuck, refilled = time.monotonic(), [], [], 0

        def built():
            return sum((kinds(s.host("tally " + area)) - before).values())

        def look():
            now, = [p for p in s.host("people") if p["Id"] == person]
            return now, [now["Now"][k] for k in ("activity", "job", "result")]

        def far():
            s.host(f"move {GUEST} {spot(FAR)}", 60)
            print(f"  {time.monotonic() - began:5.0f} s  The guest is {FAR[2] - YARD[2]} blocks away now, with {built()} blocks in place", flush=True)

        def alone():
            """Nobody is there. The villager waits, and does not take that for a blocked way."""
            first, stands, hour = look()[0], built(), s.host("hour")
            s.host(f"leave {GUEST}")
            time.sleep(40)
            s.join(GUEST, (512050, 3, 512010))
            then = wait(lambda: next((p for p in s.host("people") if p["Id"] == person), None), 20, "the villager")
            report["alone"] = [stands, built(), s.host("hour") - hour, [then[k] - first[k] for k in "XYZ"], then["Now"]]
            assert built() <= stands + 3 and s.host("hour") - hour < .2 and max(abs(then[k] - first[k]) for k in "XYZ") < 8, report["alone"]
            assert "No route" not in then["Now"]["activity"], report["alone"]
            back = time.monotonic()
            wait(lambda: built() > stands + 3, 120, "the villager to go on")
            report["alone"].append(time.monotonic() - back)
            print(f"PASS with nobody on the server {then['Name']} waits, and goes on when somebody comes, after {report['alone'][-1]:.0f} s", flush=True)

        def again(how):
            def ends():
                stands = built()
                if how == "kill":
                    s.process.stdin.write("/autosavenow\n")
                    s.process.stdin.flush()
                    time.sleep(8)
                s.healthy()
                getattr(s, how)()
                print(f"  {time.monotonic() - began:5.0f} s  The server was {'stopped' if how == 'stop' else 'killed'} with {stands} blocks in place", flush=True)
                s.start()
                s.join(GUEST, (512050, 3, 512010))
                report[how] = [stands, built()]
                print(f"  {time.monotonic() - began:5.0f} s  It is back with {report[how][1]} blocks in place", flush=True)
            return ends
        events = [(15, alone), (30, far), (50, again("stop")), (80, again("kill"))]

        def ready():
            nonlocal refilled
            now, step = look()
            if not steps or steps[-1] != step:
                steps.append(step)
                print(f"  {time.monotonic() - began:5.0f} s  {now['Name']}: {step}", flush=True)
            stuck[:] = (stuck or [time.monotonic()]) if step[1] == "blocked" else []
            assert not stuck or time.monotonic() - stuck[0] < 60, now["Now"]
            assert "no good place" not in (step[0] or ""), step
            if " is full. I still have" in (step[0] or ""):
                # Somebody filled the chest to the last slot. The villager says so, and goes on when there is room.
                code = next(c for c in ("drygrass", "firewood", "soil", "planks") if any(k.startswith(c) for k in chest()))
                out = Counter({k: n for k, n in chest().items() if k.startswith(code)})
                s.host(f"take {spot(YARD)} {code}")
                given.subtract(out)
                print(f"  {time.monotonic() - began:5.0f} s  Somebody takes {dict(out)} out of the full chest", flush=True)
            if "still needs" in (step[0] or "") + (now["Now"]["lacking"] or "") and time.monotonic() - refilled > 15:
                refilled, had = time.monotonic(), chest()
                s.join(FOUNDER, STAND)
                s.do("testsite more", "Added ")
                s.host(f"leave {FOUNDER}")
                given.update(chest() - had)
            if events and built() >= events[0][0]:
                events.pop(0)[1]()
                stuck.clear()
            return (step[0] or "").startswith("Finished")
        wait(ready, 2700, "the house", 2)
        assert not events, events
        report["seconds"] = time.monotonic() - began
        print(f"PASS the house stands after {report['seconds'] / 60:.0f} minutes, and the founder was not on the server", flush=True)
        used, stands = kinds(given - chest()), kinds(s.host("tally " + area)) - before
        report.update(used=used, stands=stands)
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        for code, count in used.items():
            if code.startswith(("cobblestone", "slantedroofing", "glass", "planks", "chest", "table", "chair")):
                assert stands[code] == count, (code, count, stands[code])
        print(f"PASS every block is there once: {sum(used.values())} left the chest", flush=True)
        s.healthy()
        s.stop()
        print("PASS the server ends and leaves no engine behind. Report in", s.home, flush=True)
    finally:
        if s.process and s.process.poll() is None:
            s.process.kill()


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]), *sys.argv[2:])
