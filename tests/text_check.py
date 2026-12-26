"""#145. Reject text that was encoded twice, such as an apostrophe shown as three odd characters.
#467. Reject a chat command in the mod, and a guide or a text of the game that tells players to type one.
#474. Reject two texts with the same name. The game takes the last one, and nobody sees the other."""
from collections import Counter
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]


def damaged(text):
    """Return each run of characters that is really UTF-8 bytes read as Windows-1252."""
    found, run = [], ""
    for ch in text + "\0":
        if ord(ch) > 127:
            run += ch
            continue
        if len(run) > 1:
            try:
                run.encode("cp1252").decode("utf8")
                found.append(run)
            except UnicodeError:
                pass
        run = ""
    return found


COMMAND = re.compile(r"ChatCommands|(?<![\w./])[/.](village|villagepact|villagetalk|villagechat|villageai|villageenergy)\b(?![/.\w])")


def commands():
    """Every place in the mod or in a guide that has a command or names one."""
    assert COMMAND.search("enter `/villagepact found`") and COMMAND.search("api.ChatCommands.Create") and COMMAND.search("Use .villagechat off"), "missed a known command"
    assert not COMMAND.search("tests/live/village.py") and not COMMAND.search("see docs/village.md"), "took a path for a command"
    files = [p for p in (ROOT / "Villagers").rglob("*") if p.suffix in {".cs", ".json"} and not {"bin", "obj"} & set(p.parts)] + [ROOT / "README.md", *(ROOT / "docs/howto").glob("*.md")]
    return [f"{p.relative_to(ROOT)}:{n} {found[0]}" for p in sorted(files) for n, line in enumerate(p.read_text(encoding="utf-8-sig").splitlines(), 1) if (found := COMMAND.search(line))]


def twice(text):
    """The names that a language file has more than once."""
    found = []
    json.loads(text, object_pairs_hook=lambda pairs: found.extend(k for k, n in Counter(k for k, _ in pairs).items() if n > 1))
    return found


def main():
    # Known good and known bad text first, so a broken check cannot pass quietly.
    good = "grandfather\u2019s caf\u00e9 \u00b7 na\u00efve \u2014 \u00fcber"
    assert not damaged(good), damaged(good)
    assert damaged("grandfather\u2019s".encode("utf8").decode("cp1252")), "missed known damage"
    bad = 0
    for path in sorted((ROOT / "Villagers").rglob("*")):
        if path.suffix not in {".cs", ".json"}:
            continue
        for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
            for run in damaged(line):
                bad += 1
                print(f"{path.relative_to(ROOT)}:{number} damaged text {run!a}")
    print(f"{'FAILED' if bad else 'PASS'} {bad} damaged passages")
    typed = commands()
    print("\n".join(typed + [f"{'FAILED' if typed else 'PASS'} {len(typed)} chat commands"]))
    assert twice('{"a": "1", "b": "2", "a": "3"}') == ["a"] and not twice('{"a": "1", "b": "1"}'), "missed a known double"
    double = [f"{p.relative_to(ROOT)}: {name}" for p in sorted((ROOT / "Villagers").rglob("lang/*.json")) for name in twice(p.read_text(encoding="utf-8-sig"))]
    print("\n".join(double + [f"{'FAILED' if double else 'PASS'} {len(double)} texts with a name that is there twice"]))
    return bool(bad or typed or double)


if __name__ == "__main__":
    sys.exit(main())
