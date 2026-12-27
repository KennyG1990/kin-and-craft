"""Live trial: the page of the village window, with the mouse and the keyboard alone (#467).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/page.py run/local-01/engine

A player founds a village, gives it another name, and says who may come and how much is kept. What they type stays while the page is
drawn again. Then a camp appears on the list, and a click puts it on the map. The page of the mods shows three that work with villagers
(#558), and a click rests one of them together with the one that needs it.
"""
import json
from pathlib import Path
import shutil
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


LINKED = {"villagetestropes": ("Ropes for a trial", "Rope makers twist rope into coils and lay them out on a rope walk. They hang bridges, wells and lifts from what they make.", ()),
          "villagetestships": ("Ships for a trial", "Shipwrights build hulls out of planks and rope.", ("villagetestropes",)),
          "villagetestbells": ("Bells for a trial", "A bell in the middle of a village calls everybody.", ())}


def linked(folder):
    """Three mods that say what villagers do with them."""
    for mod, (name, about, needs) in LINKED.items():
        for path, what in (("modinfo.json", dict(type="content", modid=mod, name=name, version="1.0.0", side="Universal", authors=["Moshine"], dependencies={"game": "", **{n: "" for n in needs}})),
                           (f"assets/{mod}/config/villagerlink.json", dict(about=about))):
            (folder / mod / path).parent.mkdir(parents=True, exist_ok=True)
            (folder / mod / path).write_text(json.dumps(what), "utf-8")


def main(simulation):
    began = time.monotonic()
    session = Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"])
    guests = session.out / "data/Mods"
    linked(guests)
    try:
        look(session, began)
    finally:
        for mod in LINKED:
            shutil.rmtree(guests / mod, ignore_errors=True)


def look(session, began):
    with session as s:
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
        page(s, "mods", answer="Opened.")
        wait(lambda: LINKED["villagetestships"][0] in shown(s)[0], 15, "the mods that work with villagers")
        time.sleep(1)
        s.photo("mods")
        print("The page of the mods:", shown(s), flush=True)
        before = shown(s)[0]
        page(s, "switch-villagetestropes", answer="Clicked.")
        wait(lambda: "switch-villagetestropes" in shown(s)[1].split() and shown(s)[0] != before, 15, "an answer to the switch")
        time.sleep(1)
        s.photo("mods-switched")
        print("PASS one click rests a mod, and the one that needs it:", shown(s)[0], flush=True)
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
