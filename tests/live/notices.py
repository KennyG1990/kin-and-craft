"""Live trial: the hiring board as a player uses it, with the mouse alone (#286).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/notices.py run/local-01/engine

A board is put up from each of the four sides. The player opens it with a right click, picks from its lists, puts up six
notices with the longest texts, and takes one down. Then somebody comes for one of them and says why they are here.
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from people import client
from talk import heard, meet
from timber import STAND

BOARD = (512064, 3, 512012)
# In the order of the list on the board.
TRADES = ["", *re.findall(r'\("(\w+)","\w+","\w+"\)', (ROOT / "Villagers/Arrivals.cs").read_text("utf-8-sig"))]
TRAITS = [t["code"] for t in json.loads((ROOT / "Villagers/assets/villagersample/config/villagertraits.json").read_text("utf-8-sig"))["traits"]]


def board(s, what="", row="", answer=None):
    replies = s.api("command", {"text": f".testboard {what} {row}".strip(), "wait_ms": 500})["replies"]
    said = next((r["text"] for r in replies), "")
    assert answer is None or answer in said, (what, row, replies)
    return said


def shown(s):
    """What stands in the window, how long it would take, what is picked, and whether it can be put up."""
    return board(s, answer="Shown: ").removeprefix("Shown: ").split(" // ")


def ask(s, trade="", sex="", must=(), never=(), count=1):
    """The mouse opens each list and clicks on a row."""
    board(s, "trade", TRADES.index(trade), "Clicked.")
    board(s, "sex", ["", "woman", "man"].index(sex), "Clicked.")
    for key, codes in ("must", must), ("never", never):
        for code in codes:
            picked = board(s, key, TRAITS.index(code), "Clicked.")
            assert code in picked, (key, code, picked)
            board(s, key)  # A list with several choices stays open until somebody clicks beside it.
    board(s, "count", count - 1, "Clicked.")
    return shown(s)


def main(simulation):
    began = time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 10", "")
        s.command("time calendarspeedmul 0.1", "")
        # The board looks at whoever puts it up.
        for n, (name, dx, dz) in enumerate((("south", 0, 4), ("north", 0, -4), ("east", 4, 0), ("west", -4, 0))):
            at = BOARD[0] + 6 * n, BOARD[1], BOARD[2]
            s.aim((at[0] + .5, at[1] + 1, at[2] + .5), (at[0] + .5 + dx, at[1], at[2] + .5 + dz))
            said = s.command("testsite board:{},{},{}".format(*at), "two high, gives back hiringboard-north")
            time.sleep(1)
            client(s, ".testhud", "Site ready.")
            s.photo("board-from-" + name)
            client(s, ".testhud", "Site ready.")
        assert "6 plank-" in said and "6 firewood" in said and "2 stick" in said, said
        print("PASS a board can be made of planks or firewood, and looks at whoever puts it up", flush=True)

        stand = BOARD[0] + .5, BOARD[1], BOARD[2] + 3.5
        s.aim((BOARD[0] + .5, BOARD[1] + 1.6, BOARD[2] + .5), stand)  # The upper half.
        board(s, "open", answer="Read the notices")
        wait(lambda: "There is no village here yet." in shown(s)[0], 10, "the board to say so")
        assert shown(s)[2] == "", shown(s)
        board(s, "close", answer="Clicked.")
        s.command("villagepact found Maplewick", "Founded Maplewick.")
        s.command("villagepact newcomer off", "Nobody new comes to")
        board(s, "open", answer="Read the notices")
        wait(lambda: "Nobody is looked for yet." in shown(s)[0], 10, "an empty board")
        s.photo("empty")

        lines, when, picked, up = ask(s, "smith", "man", ["nightowl"], ["gruff"])
        assert picked == "smith man nightowl gruff 1" and up == "up" and "in about" in when, (when, picked, up)
        s.photo("picked")
        # Nobody is both of these.
        lines, when, picked, up = ask(s, "smith", "man", ["earlyriser"])
        assert "nightowl+earlyriser" in picked and when == "There is nobody like that." and up == "", (when, picked, up)
        s.photo("nobody")
        board(s, "must", TRAITS.index("earlyriser"))
        board(s, "must")
        assert shown(s)[3] == "up", shown(s)
        board(s, "up", answer="Clicked.")
        wait(lambda: "Smith, a man, night owl, not gruff." in shown(s)[0], 10, "the first notice")
        print("PASS a notice is picked from the lists with the mouse, and nobody can ask for an early riser who is a night owl", flush=True)

        # The longest texts that there can be, up to the last place.
        for trade, sex, must, never, count in (("arborist", "woman", ["quick", "slowstarter"], ["easygoing", "longsleeper", "earlyriser", "nightowl"], 5), ("glass", "", [], ["slowstarter", "slow", "longsleeper", "easygoing"], 5),
                                               ("cook", "", [], [], 2), ("", "", [], [], 1), ("baker", "man", ["friendly"], [], 1)):
            before = shown(s)[0].count("Somebody should come")
            if before > 3:  # Then there is no room for the lists beside them.
                assert shown(s)[2] == "", shown(s)
                board(s, "another", answer="Clicked.")
                wait(lambda: shown(s)[2] != "" and "Somebody should come" not in shown(s)[0], 5, "the lists")
            what = ask(s, trade, sex, must, never, count)
            assert what[3] == "up", what
            board(s, "up", answer="Clicked.")
            wait(lambda: shown(s)[0].count("Somebody should come") == before + 1, 10, "the next notice")
        lines = shown(s)
        assert lines[2] == "", lines  # There is no room for a seventh one.
        s.photo("full")
        print("PASS six notices are up:", lines[0], flush=True)
        board(s, "down2", answer="Clicked.")
        wait(lambda: shown(s)[0].count("Somebody should come") == 5, 10, "the notice to come down")
        board(s, "another", answer="Clicked.")
        wait(lambda: shown(s)[2] != "", 5, "the lists")
        s.photo("another")
        board(s, "another", answer="Clicked.")
        wait(lambda: shown(s)[0].count("Somebody should come") == 5, 5, "all notices")
        board(s, "close", answer="Clicked.")

        # Somebody comes for the first of them.
        s.command("villagepact newcomer call", "is on the way.")
        who = wait(lambda: next((e for e in s.api("entities?code=villagersample:resident-viggo")["server"]), None), 10, "a man who is a smith")
        assert "nightowl" in who["watched"]["village:traits"] and "gruff" not in who["watched"]["village:traits"], who
        wait(lambda: max(abs(now[0] - BOARD[0]), abs(now[1] - BOARD[2])) < 7 if (now := next((e["x"], e["z"]) for e in s.api("entities?code=villagersample:resident-viggo")["server"])) else None, 120, "them at the board")
        s.photo("at-the-board")
        meet(s, "villagersample:resident-viggo")
        words = heard(s)
        assert "I read the notice on your board. You look for this: smith, night owl. Here I am." in words, words
        s.photo("applies")
        s.api("dialogs/close", {})
        s.aim((BOARD[0] + .5, BOARD[1] + 1.6, BOARD[2] + .5), stand)
        board(s, "open", answer="Read the notices")
        wait(lambda: "has come for this. Talk to them to hire them." in shown(s)[0], 10, "their name on the board")
        s.photo("here")
        board(s, "close", answer="Clicked.")
        print("PASS a smith who is a night owl walks to the board and says that they read it", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, minutes=round((time.monotonic() - began) / 60, 1)), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
