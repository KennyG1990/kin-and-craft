"""Nobody gets more stones out of a block of the fishpond than it took.

    python -B tests/pond_cost_check.py
"""
from fnmatch import fnmatch
import json
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parents[1] / "Villagers/assets/kinandcraft"
wall = json.loads((HERE / "blocktypes/kuapa.json").read_text("utf-8"))
recipes = json.loads((HERE / "recipes/grid/fishpond.json").read_text("utf-8"))


def drops(kind, state):
    code = f"kuapa-{kind}-{state}-granite"
    return next((d for p, d in wall["dropsByType"].items() if fnmatch(code, p)), []) if "dropsByType" in wall else wall["drops"]


def costs():
    """Stones that went into one block of each kind."""
    cost = {}
    for _ in range(3):  # A cap and a daubed block are made of loose ones.
        for r in recipes:
            code = r["output"]["code"]
            if ":kuapa-" not in code:
                continue
            stones = 0
            for sign, what in r["ingredients"].items():
                n = r["ingredientPattern"].count(sign)
                name = what["code"].split(":")[1]
                stones += n if name.startswith("stone-") else n * cost.get(name.split("-")[1], 0) if name.startswith("kuapa-") else 0
            cost[code.split("-")[1]] = stones / r["output"].get("quantity", 1)
    return cost


if __name__ == "__main__":
    wrong = 0
    for kind, cost in costs().items():
        for state in ("whole", "cracked"):
            back = 0
            for d in drops(kind, state):
                q = d.get("quantity", {"avg": 1})
                if d["code"].startswith("game:stone-"):
                    back += q["avg"] + q.get("var", 0)
                elif d["code"] != f"kinandcraft:kuapa-{{kind}}-{'whole'}-{{rock}}" or state != "whole":
                    back = 99  # A cracked one must not come back whole.
                else:
                    back += cost * q["avg"]
            bad = back > cost + 1e-6
            wrong += bad
            print(f"{'FAIL' if bad else 'PASS'} {kind}, {state}: it took {cost:.2f} stones and gives back {back:.2f} at most")
    sys.exit(bool(wrong))
