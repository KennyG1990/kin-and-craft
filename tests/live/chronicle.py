"""Village Chronicle in a disposable VS Live world (#731).

    python -B tests/live/chronicle.py run/local-01/engine [--family]

The longer trial waits for real family decisions, which can vary. Never assign relatives to make it pass.
"""
import argparse
import re
import time

from editor import ROOT, Session, wait
from families import HUTS, PEOPLE
from timber import arrive


def check(s, operation="state", **expect):
    replies = s.api("command", {"text": ".testchronicle " + operation, "wait_ms": 750})["replies"]
    line = next((r["text"] for r in replies if r["text"].startswith("Chronicle tab ")), None)
    assert line, f"No open book for {operation}"
    actual = {k: int(v) for k, v in re.findall(r"(\w+) (-?\d+)", line)}
    assert all(actual[k] == v for k, v in expect.items()), (operation, expect, actual)
    print(operation, line, flush=True)
    return actual


def book(s, shortcut=True, **expect):
    if shortcut:
        assert s.api("hotkey", {"code": "kinandcraft-chronicle"})["handled"]
    else:
        s.api("command", {"text": ".chronicle", "wait_ms": 750})
    time.sleep(2)
    return check(s, tab=0, **expect)


def close(s):
    assert "ChronicleBook" in s.api("dialogs/close", {})["closed"]
    time.sleep(.6)


def hut(s, n):
    x, z = HUTS[n]
    s.aim((x + 2, 4, z + 2), (x + 2, 3, z + 6))
    s.command(f"testsite hut:{x},{z}", "Site ready.")
    for bed in (x + 1, x + 3):
        for dz, part in ((1, "head"), (2, "feet")):
            s.command(f"testsite block:{bed},3,{z + dz},bed-wood-{part}-south", "Was air")


def settle(s, n):
    name, role = PEOPLE[n]
    x, z = HUTS[n // 2]
    if n % 2 == 0:
        hut(s, n // 2)
    code, who = arrive(s, "kinandcraft:resident-" + name, x + 2.5, z + 6.5)
    if n == 0:
        s.command("villagepact found Brackenford", "Founded Brackenford.")
        s.command("villagepact newcomer off", "Nobody new")
        s.command("villagepact keep 0", "The village keeps")
    bed = (x + 1 + 2 * (n % 2), 3, z + 1)
    s.choose(bed, (x + 2.5, 3, z + 3.3), "villagepact bed", "Selected bed")
    offer = s.command(f"villagepact offer {who} {role} stay", "Considering")
    ticket = re.search(r"[0-9a-f]{32}", offer)[0]
    wait(lambda: any("in exchange for lodging" in r["text"] for r in
                     s.api("command", {"text": "/villagepact review " + ticket, "wait_ms": 750})["replies"]),
         30, "a lodging agreement")
    s.command("villagepact confirm " + ticket, "Joined")
    return code, who, ticket


def family(s):
    def heard(text):
        return text in (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")

    s.command("time add 5 days", "Added")
    wait(lambda: heard("are a couple now"), 60, "a partnership")
    s.command("time add 7 days", "Added")
    for i in (3, 4):
        hut(s, i)
    wait(lambda: heard("expect a child"), 150, "a couple choosing to have a child")
    s.command("time add 28 days", "Added")
    s.command("time set 11", "")
    wait(lambda: heard("was born in Brackenford to "), 120, "the birth")
    state = book(s)
    assert state["births"] >= 1 and state["links"] >= 6 and state["present"] == 6 + state["births"]
    s.photo("history")
    check(s, "PageDown", page=1)
    check(s, "PageUp", page=0)
    child = check(s, "click 626 160", tab=1)["selected"]
    s.photo("family")
    parent = check(s, "click 625 212", tab=1)["selected"]
    assert child and parent and child != parent
    close(s)


def run(engine, extended):
    trial = Session(engine, [ROOT / "Villagers", ROOT / "tests/live/Site", ROOT / "tests/live/ChronicleProbe"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Use a dedicated, idle VS Live copy with a fresh test world.")
    print(trial.world, flush=True)
    with trial as s:
        book(s, people=-1)
        s.photo("before-founding")
        close(s)
        s.command("gamemode creative", "")
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        size = 6 if extended else 2
        people = [settle(s, n) for n in range(size)]
        book(s, False, present=size, deaths=0)
        check(s, "click 515 75", tab=2)
        check(s, "click 206 161", tab=1)
        close(s)
        if extended:
            family(s)
        s.command("villagepact end " + people[0][2], "Agreement ended")
        before = book(s, deaths=0)
        check(s, "Number4", tab=3, selected=0)
        s.photo("dismissal")
        close(s)
        code, who, _ = people[1]
        target, = s.api("entities?code=" + code)["server"]
        assert target["id"] == who and code == "kinandcraft:resident-arne"
        s.command(f"entity cmd e[id={int(who)},alive=true] kill", "Ok, entity killed")
        time.sleep(2)
        after = book(s, deaths=1)
        assert after["present"] == before["present"] - 1
        check(s, "Number4", tab=3)
        s.photo("memorial")
        check(s, "click 585 351", tab=1)
        close(s)
        s.editor("open", {"mod": str(s.mods / "Villagers")})
        s.stop()
        s.play()
        book(s, deaths=1, present=after["present"], births=after["births"])
        check(s, "Number3", tab=2)
        s.photo("census")
        check(s, "Number4", tab=3)
        s.photo("reopened")
        close(s)
        s.stop()
    print("PASS", trial.world, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("engine")
    parser.add_argument("--family", action="store_true")
    options = parser.parse_args()
    run(options.engine, options.family)
