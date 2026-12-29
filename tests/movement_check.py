"""#319: every movement that the mod asks for is there in the figure that has to make it.

    python -B tests/movement_check.py [folder of the game's assets]

The game says nothing when a figure does not know a movement. The villager only stands still. So this reads all names of movements in the code and in the files of the villagers, and looks
for them in the game's own figures of a man, a woman and a child. It reads the installed game and changes nothing.
"""
import os
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ENTITIES = ROOT / "Villagers/assets/kinandcraft/entities"
MOVES = re.compile(r'"(balanced-[a-z-]*[a-z])"')
CHILD = {"Child.cs"}  # Only children make these.
INSTEAD = re.compile(r'"balanced-[a-z-]+"\s*=>\s*(?=")')  # What they were asked for, and make another one of.
GROWN = {"villager-male", "villager-female"}


def known(figure):
    """The movements of one figure. The game's files are not strict JSON, so this looks for the codes behind the list of them."""
    text = figure.read_text("utf-8")
    start = re.search(r'"?animations"?\s*:\s*\[', text)
    assert start, f"{figure.name} has no movements"
    return {code.lower() for code in re.findall(r'"?code"?\s*:\s*"([^"]+)"', text[start.end():])}


def main(assets):
    wants = {}  # figure -> movement -> where it is asked for
    for source in sorted((ROOT / "Villagers").glob("**/*.cs")):
        for n, line in enumerate(source.read_text("utf-8").splitlines(), 1):
            for code in MOVES.findall(INSTEAD.sub("", line) if source.name in CHILD else line):
                for figure in {"villager-child"} if source.name in CHILD else GROWN:
                    wants.setdefault(figure, {}).setdefault(code, f"{source.name}:{n}")
    for entity, figures in (("resident.json", GROWN), ("child.json", {"villager-child"})):
        text = (ENTITIES / entity).read_text("utf-8")
        used = set(re.findall(r'"game:entity/humanoid/([a-z-]+)"', text))
        assert used == figures, f"{entity} uses other figures than this check knows: {sorted(used)}"
        for code in MOVES.findall(text):
            for figure in figures:
                wants.setdefault(figure, {}).setdefault(code, entity)
    failed = 0
    for figure, moves in sorted(wants.items()):
        there = known(next(assets.glob(f"*/shapes/entity/humanoid/{figure}.json")))
        missing = {code: where for code, where in moves.items() if code not in there}
        failed += len(missing)
        for code, where in sorted(missing.items()):
            print(f"FAIL {figure} does not know {code}, which {where} asks for")
        print(f"{'PASS' if not missing else '    '} {figure} knows {len(moves) - len(missing)} of the {len(moves)} movements that the mod asks for, out of {len(there)}")
        assert len(moves) >= 5 and len(there) >= 20, "This looks at nothing."
    return failed


if __name__ == "__main__":
    folder = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(os.environ["APPDATA"]) / "Vintagestory/assets"
    sys.exit(1 if main(folder) else 0)
