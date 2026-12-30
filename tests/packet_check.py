"""No two pages listen to the same packet of a player. The first one that hears it keeps it, and the other one waits for ever.

    python -B tests/packet_check.py
"""
from collections import defaultdict
from pathlib import Path
import re

found = defaultdict(list)
for file in (Path(__file__).parent.parent / "Villagers").rglob("*.cs"):
    code = file.read_text("utf-8-sig")
    for line in re.findall(r"const int ([^;]+);", code):
        for name, number in re.findall(r"(\w*(?:Packet|Id)\w*)\s*=\s*(\d{4,6})\b", line):
            found[int(number)].append(f"{file.name} {name}")
            for more in {int(n) for n in re.findall(rf"\b{name}\s*\+\s*(\d)\b", code)}:
                found[int(number) + more].append(f"{file.name} {name}+{more}")
twice = {n: who for n, who in found.items() if len(who) > 1}
assert found, "No packets found."
print("FAIL" if twice else "PASS", f"{len(found)} packet numbers, {len(twice)} of them used twice. {twice or ''}")
raise SystemExit(bool(twice))
