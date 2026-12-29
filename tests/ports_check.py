"""Each live trial has a port of its own, so that two of them can run at the same time.

    python -B tests/ports_check.py
"""
import collections
from pathlib import Path
import re
import sys

HERE = Path(__file__).resolve().parent / "live"


def ports():
    found = collections.defaultdict(set)
    for file in sorted(HERE.glob("*.py")):
        for line in file.read_text("utf-8").splitlines():
            if "PORT" in line or "port=" in line or "(engine" in line:
                for port in re.findall(r"\b48\d{3}\b", line):
                    found[int(port)].add(file.name)
    return found


if __name__ == "__main__":
    all_ = ports()
    twice = {p: sorted(f) for p, f in sorted(all_.items()) if len(f) > 1}
    for port, files in twice.items():
        print(f"FAIL {port} is used by {', '.join(files)}")
    free = next(p for p in range(48000, 49000, 4) if not any(q in all_ for q in range(p, p + 4)))
    print(f"{'FAIL' if twice else 'PASS'} {len(all_)} ports of live trials, {len(twice)} of them used twice. The next free one is {free}")
    sys.exit(bool(twice))
