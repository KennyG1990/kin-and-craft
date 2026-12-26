"""Live trial: the page of the village window, with the mouse and the keyboard alone (#467).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/page.py run/local-01/engine

A player founds a village, gives it another name, and says who may come and how much is kept. What they type stays while the page is
drawn again. Then a camp appears on the list, and a click puts it on the map.
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait


def page(s, what="", text="", answer=None):
    replies = s.api("command", {"text": f".testpage {what} {text}".strip(), "wait_ms": 500})["replies"]
    said = next((r["text"] for r in replies), "")
    assert answer is None or answer in said, (what, text, replies)
    return said


def shown(s):
    """What stands on the page, which buttons and fields it has, and what is typed in."""
    return page(s, answer="Shown: ").removeprefix("Shown: ").split(" // ")


def main(simulation):
    began = time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 10", "")
        s.command("time calendarspeedmul 0.1", "")
        page(s, "open", answer="Opened.")
        wait(lambda: "begin-do" in shown(s)[1].split(), 15, "the page to offer a village")
        # Why something is refused has to stay there until it can be read, and what was typed too.
        page(s, "begin", "Dale?!", answer="Typed [Dale?!]")
        page(s, "begin-do", answer="Clicked.")
        time.sleep(6)
        assert "Use a short name for the village" in shown(s)[0] and shown(s)[2] == "[Dale?!]", shown(s)
        s.photo("refused")
        wait(lambda: "begin-do" in shown(s)[1].split(), 15, "the page to offer a village")
        s.photo("begin")
        page(s, "begin", "Maple wick", answer="Typed [Maple wick]")
        time.sleep(5)  # The page asks again every two seconds.
        assert shown(s)[2] == "[Maple wick]", ("What was typed is gone.", shown(s))
        s.photo("typed")
        page(s, "begin-do", answer="Clicked.")
        wait(lambda: "[Maple wick]" in shown(s)[2] and "name-do" in shown(s)[1].split(), 15, "the village")
        time.sleep(1)
        s.photo("village")
        print("PASS a village is founded with one name and one click:", shown(s)[0], flush=True)
        page(s, "name", "Upper Maple", answer="Typed [Upper Maple]")
        page(s, "name-do", answer="Clicked.")
        wait(lambda: shown(s)[0].startswith("Upper Maple / "), 15, "the new name")
        before = shown(s)[0].split(" / ")
        page(s, "more-baker", answer="Clicked.")
        wait(lambda: shown(s)[0].split(" / ") != before, 15, "more bread to be kept")
        page(s, "less-smith", answer="Clicked.")
        time.sleep(1)
        s.photo("changed")
        print("PASS it has another name, and keeps something else:", shown(s)[0], flush=True)
        page(s, "places", answer="Opened.")
        wait(lambda: any(k.startswith("mark-") for k in shown(s)[1].split()), 15, "the known villages")
        marks = [k for k in shown(s)[1].split() if k.startswith("mark-")]
        assert marks, shown(s)
        page(s, marks[0], answer="Clicked.")
        time.sleep(1)
        assert "It is on your map." in shown(s)[0], shown(s)
        s.photo("marked")
        page(s, "close", answer="Clicked.")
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
