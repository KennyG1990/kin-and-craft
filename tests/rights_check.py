"""#548: every place that lets a player do something asks for exactly one right.

    python -B tests/rights_check.py

It compares the rights that the window shows with those that the code asks for, and fails when a new way for players to reach the server
appears that nobody has looked at.
"""
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
CODE = {p.relative_to(ROOT / "Villagers").as_posix(): p.read_text(encoding="utf-8") for p in (ROOT / "Villagers").rglob("*.cs") if not {"bin", "obj"} & set(p.parts)}
# Where a packet or a click of a player arrives, and what it asks before it changes anything.
LOOKED = {
    "Bedtime.cs": "Days", "Chronicle.cs": "See", "MapChannel.cs": "Names, and what the page of the village decides goes through Membership.Decide", "PactChannel.cs": "one right for each reply of a talk",
}
failed = []


def check(ok, what):
    print("PASS" if ok else "FAIL", what)
    if not ok:
        failed.append(what)


ranks = CODE["Ranks.cs"]
shown = set(re.findall(r"Right\.(\w+)", re.search(r"Right\[\] Asked=\{(.*?)\}", ranks).group(1)))
known = set(re.findall(r"(\w+)=\d+", re.search(r"enum Right\s*\{(.*?)\n    \}", ranks, re.S).group(1)))
asked = set(re.findall(r"=> (?:words\.Length==1 \? Right\.See : )?Right\.(\w+)", ranks[ranks.index("static Right? For("):ranks.index("string Asks(")]))
asked |= {r for name, text in CODE.items() if name != "RanksPage.cs" for r in re.findall(r"\b(?:May|Ask|may|Asks|Mine)\((?:[^()]|\(\))*?Right\.(\w+)", text)}
check(shown <= known, "the window shows only rights that exist")
check(not shown - asked, f"something asks for each right in the window{': nothing asks for ' + ', '.join(sorted(shown - asked)) if shown - asked else ''}")
check(not asked - shown, f"and each right that something asks for is in the window{': missing ' + ', '.join(sorted(asked - shown)) if asked - shown else ''}")

page = CODE["RanksPage.cs"]
grouped = re.findall(r"Right\.(\w+)", page[page.index("Groups="):page.index("static readonly int[] Colours")])
check(sorted(grouped) == sorted(shown), "each of them stands once on the page")
words = (ROOT / "Villagers/assets/kinandcraft/lang/en.json").read_text(encoding="utf-8")
check(all(f'"ranks-may-{r.lower()}"' in words for r in shown), "and has words")

takes = {name for name, text in CODE.items() if re.search(r"override void OnReceivedClientPacket", text)}
check(takes == set(LOOKED), f"players reach the server only where somebody looked at the rights{': ' + ', '.join(sorted(takes ^ set(LOOKED))) if takes != set(LOOKED) else ''}")
# The old question knows no single right. Only gates still ask it, and for them it means the right to open and lock.
old = {name for name, text in CODE.items() if re.search(r"\bManages\(", text)} - {"Access.cs", "Gatekeeping.cs", "GateWinch.cs"}
check(not old, f"nobody asks whether a player manages everything{': ' + ', '.join(sorted(old)) if old else ''}")
owner = {name for name, text in CODE.items() if re.search(r"(?<![\w.])v\.Owner\s*==\s*(?:who|player|reader|by)\.PlayerUID|(?:who|player|reader|by)\.PlayerUID\s*==\s*v\.Owner", text)} - {"RanksHost.cs"}
check(not owner, f"and nobody asks for the owner in person{': ' + ', '.join(sorted(owner)) if owner else ''}")
sys.exit(bool(failed))
