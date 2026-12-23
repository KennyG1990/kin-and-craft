"""#145. Reject text that was encoded twice, such as an apostrophe shown as three odd characters."""
from pathlib import Path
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
    return bool(bad)


if __name__ == "__main__":
    sys.exit(main())
