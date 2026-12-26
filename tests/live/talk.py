"""Live trial: a village begins, and somebody moves in, works and leaves again, by talking alone.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/talk.py run/local-01/engine [tired]

The player opens the window of a wood cutter with a right click and clicks on the replies. First there is no bed, then two.
The player wants the other bed, asks for timber twice, changes their mind once, and at last sends the wood cutter away.
Then somebody very tired is asked, and rests first. Last, the
game is closed right after a handshake (#196). With "tired" they do no work before that. The only commands here look at the result or prepare the world.
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from people import client, click, meet
from recovery import reopen
from timber import PERSON as IVO, STAND, STORE, TREE, arrive, beside, logs, resident, standing


def heard(s):
    """Everything in the window. What can be said is in brackets."""
    replies = s.api("command", {"text": ".testsay", "wait_ms": 750})["replies"]
    return next((r["text"] for r in replies if r["text"].startswith("Said: ")), "")


def say(s, words, answer, seconds=30):
    """Clicks on a reply and waits for the answer. Returns what was said after it."""
    before = len(heard(s).split("[")[0])
    client(s, ".testsay " + words, "Clicked.")
    wait(lambda: answer in heard(s)[max(0, before - 5):], seconds, f"{answer!r} after {words!r}")
    text = heard(s)
    print("  " + text[max(0, before - 5):], flush=True)
    return text


def offered(s):
    return re.findall(r"\[\d+\. (.*?)\]", heard(s))


def main(simulation, short=False):
    began = time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((TREE[0] + .5, TREE[1] + 1, TREE[2] + .5), STAND)
        who = arrive(s, IVO)
        beside(s, who)
        click(s, "", "Opened.")
        wait(lambda: any("founding a village" in line for line in offered(s)), 15, "the first offer")
        s.photo("stranger")
        say(s, "founding a village", "I would need a free bed.")
        s.command("villagepact roster", "Found a village first.", True)
        print("PASS without a bed there is no village", flush=True)

        s.command("testsite talk", "Site ready.")
        text = say(s, "founding a village", "I would sleep in the bed", 60)
        name = re.search(r"We could call it ([^.]+)\.", text)[1]
        assert offered(s) == ["Agreed. Welcome!", "I would rather give you another bed.", "I have changed my mind."], offered(s)
        s.photo("offer")
        first = re.findall(r"in the bed (.*?)\.", text)[-1]
        second = re.findall(r"in the bed (.*?)\.", say(s, "another bed", "Yes. I would live here", 60))[-1]
        wait(lambda: len(offered(s)) == 3, 30, "the offer with the other bed")
        second = re.findall(r"in the bed (.*?)\.", heard(s))[-1]
        assert first != second, (first, second)
        say(s, "another bed", "I see no other free bed here.")
        s.command("villagepact roster", "Found a village first.", True)
        print(f"PASS {name} is only planned so far, and the player can choose between two beds: {first}, or {second}", flush=True)

        wait(lambda: any("founding a village" in line for line in offered(s)), 15, "the question to come back")
        say(s, "founding a village", "I would sleep in the bed", 60)
        say(s, "changed my mind", "All right.")
        s.command("villagepact roster", "Found a village first.", True)
        say(s, "founding a village", "I would sleep in the bed", 60)
        say(s, "Agreed", f"Then {name} is my home now.", 60)
        s.command("villagepact roster", "population 1")
        s.command("villagepact newcomer off", "Nobody new comes to")
        wait(lambda: any("fell a tree" in line for line in offered(s)), 15, "what a wood cutter can be asked")
        assert not any("Would you live" in line for line in offered(s)), offered(s)
        s.photo("member")
        # The village wants timber, and there is a tree. They begin after the talk.
        time.sleep(20)
        assert any("fell a tree" in line for line in offered(s)) and resident(s, who)[1].get("job") in (None, "", "done"), resident(s, who)
        print("PASS they moved in after a handshake, and not before", flush=True)

        s.command("villagepact keep 0", "arborist 0")
        if not short:
            for _ in range(2):  # One after the other, before they are out of earshot.
                client(s, ".testsay fell a tree", "Clicked.")
            wait(lambda: "I will do that after the work I have now." in heard(s), 20, "the second order")
            assert "I will begin right away." in heard(s), heard(s)
            s.command("time calendarspeedmul 1", "")
            done = lambda: resident(s, who)[1].get("result") == "deposit completed"
            # The second tree stands before they are back. Without one they would say so, and try again after five minutes.
            wait(lambda: not standing(s) and resident(s, who)[1].get("result") in ("collect completed", "stow_tool completed", "deposit completed"), 240, "the first tree to fall")
            s.command("testsite plant", "Site ready.")
            wait(lambda: logs(s) >= 4, 240, "the first timber")
            wait(lambda: logs(s) == 8 and done(), 700, "the second timber")  # Without a tree they try again after five minutes.
            print("PASS both orders were done, one after the other", flush=True)

            # Whoever is working can still be asked to leave.
            s.command("testsite plant", "Site ready.")
            s.command("villagepact keep arborist 20", "arborist 20")
            wait(lambda: resident(s, who)[1].get("activity", "").startswith("Felling"), 120, "their own work")

            s.command("time calendarspeedmul 0.1", "")
            meet(s, who)
            wait(lambda: any("leave the village" in line for line in offered(s)), 15, "the window to answer")
            say(s, "leave the village", "Are you sure?")
            s.photo("sure")
            say(s, "please stay", "All right.")
            s.command("villagepact roster", "population 1")
            say(s, "leave the village", "Are you sure?")
            say(s, "please go", "Then I will go.")
            s.command("villagepact roster", "population 0")
            wait(lambda: any("Would you live here?" in line for line in offered(s)), 15, "a new offer")
            print("PASS they leave only after a second question, and can be asked again", flush=True)

            s.command("villagepact keep 0", "arborist 0")
            # They put everything back first, and that still changes how tired they are.
            wait(lambda: resident(s, who)[1].get("job") in (None, "", "done"), 120, "the end of the order they had")
            meet(s, who)
            say(s, "work as a wood cutter", "I would sleep in the bed", 60)
            say(s, "Agreed", f"Then {name} is my home now.", 60)
            wait(lambda: any("fell a tree" in line for line in offered(s)), 15, "what they can be asked")

        # Felling a tree takes one (#322). The simulation says how tired they are a moment after they moved in, on a busy computer some
        # seconds later. So maybe once more.
        for more in (True, True, True, False):
            s.command("testsite energy:0", "Site ready.")
            try:
                say(s, "fell a tree", "I will do it after a night's sleep.", 12)
                break
            except TimeoutError:
                if not more:
                    raise
        s.photo("tired")
        print("PASS somebody very tired says so, and rests first", flush=True)

        say(s, "leave the village", "Are you sure?")
        say(s, "please go", "Then I will go.")
        wait(lambda: any("work as a wood cutter" in line for line in offered(s)), 15, "a new offer")
        say(s, "work as a wood cutter", "I would sleep in the bed", 60)
        s.api("command", {"text": ".testsay Agreed", "wait_ms": 50})
        reopen(s)
        s.command("time calendarspeedmul 0.1", "")
        meet(s, who)
        wait(lambda: any("wood cutter?" in line or "fell a tree" in line for line in offered(s)), 15, "a reply after the game was closed")
        moved = "population 1" in s.command("villagepact roster", name)
        if not moved:
            say(s, "work as a wood cutter", "I would sleep in the bed", 60)
            say(s, "Agreed", f"Then {name} is my home now.", 60)
        s.command("villagepact roster", "population 1")
        print("PASS the game was closed right after the handshake.", "They had moved in." if moved else "They could be asked again.", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, village=name, beds=[first, second],
        minutes=round((time.monotonic() - began) / 60, 1)), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3) or sys.argv[2:] not in ([], ["tired"]):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]), len(sys.argv) == 3)
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
