"""People act by themselves in every village, whoever founded it (#139, #892). A village of a player is no separate mode.

    python -B tests/village_check.py

`Alone` says that a village belongs to nobody but the people in it. New code must not ask that before somebody does something. Each place that asks it stands here with the reason. There are
three good ones: whose chests, beds and houses those are, who decides about hiring and orders, and what a camp brings along when it begins. A new place fails this check until it has a reason.
"""
from collections import Counter
from pathlib import Path
import re
import sys

VILLAGERS = Path(__file__).resolve().parents[1] / "Villagers"
OTHER = {"Conversation.cs", "VillageChat.cs", "Ramparts.cs", "TakingIn.cs", "Family.cs", "Errands.cs"}  # The word means something else there.
REASONS = {
    "Affairs.cs": (1, "the window says whose village it is"),
    "Campfire.cs": (2, "a camp begins with a fireplace, and anybody else lays one first"),
    "Camps.cs": (12, "hiring and guests, the goods that a camp brings along, and which chest the builder uses"),
    "Crafting.cs": (1, "a workplace that the player gave"),
    "DeedsHost.cs": (1, "what a player has done for a village of somebody else"),
    "Families.cs": (3, "how a child gets its bed"),
    "FirebrickKiln.cs": (6, "which chests are the player's, and a stock that the player set to nothing"),
    "FirstHomestead.cs": (4, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadBasket.cs": (1, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadFood.cs": (2, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadHiring.cs": (1, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadPotterYard.cs": (1, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadReeds.cs": (1, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadSampleTrip.cs": (1, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadSupply.cs": (1, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FirstHomesteadTimber.cs": (1, "a camp brings its first goods along, and the first cottage is for a village that has nothing"),
    "FreeTime.cs": (1, "a player puts the fire where they like"),
    "FirstGoods.cs": (1, "an empty chest that the player put beside a station is for whoever works there"),
    "GardenWork.cs": (1, "a field that belongs to the player"),
    "Gatekeeping.cs": (1, "a gate that belongs to the player"),
    "Glassworks.cs": (2, "which furnace is theirs, and one round of glass for the stock that the player wants"),
    "Goals.cs": (1, "a player hires, so they say who is missing"),
    "HomePlans.cs": (3, "an order of the player comes first"),
    "HouseHost.cs": (1, "the goods that a camp brings along"),
    "HouseTalk.cs": (1, "an order of the player comes first"),
    "LooseChests.cs": (2, "a chest that the player put up stays, and only a camp has a chest that it builds from"),
    "MoreRoom.cs": (1, "a house for which the player gives the goods"),
    "MovingTogether.cs": (4, "whoever the player hired for a while keeps their bed"),
    "Newcomers.cs": (6, "a player decides who is hired"),
    "OldBeds.cs": (2, "a bed that the player put down stays"),
    "OldHouses.cs": (1, "a house that the player asked for stays"),
    "OrderRecovery.cs": (1, "a chest that a visitor put down beside a camp"),
    "OwnWork.cs": (5, "a field and a work chest that the player gave, and the stock of tools and glass that the player wants"),
    "Provide.cs": (1, "a chest that a visitor put down beside a camp"),
    "Shelters.cs": (4, "a chest that a visitor put down beside a camp, whoever has a workplace from the player, and that nobody gets goods for nothing twice"),
    "Slaughter.cs": (1, "the animals belong to the player, so only a butcher takes one"),
    "Smithy.cs": (2, "a player can want nothing from the smith, and the first saw is for the cottage of a player"),
    "SpareChests.cs": (1, "a camp keeps its chests on its own ground"),
    "Stews.cs": (1, "a chest that a visitor put down beside a camp"),
    "TheirBeds.cs": (3, "a bed that a player has slept in is the player's, and so is a house in which none of the others live"),
    "TheirChests.cs": (4, "a chest that the player put up is the player's, and so is what stands in their house"),
    "VillageTalk.cs": (1, "a player means the bed beside them"),
    "Villages.cs": (2, "who may give orders there"),
    "Walls.cs": (1, "the workplaces that the player gave come behind the wall"),
}


def main():
    found = Counter()
    for file in VILLAGERS.rglob("*.cs"):
        if file.name in OTHER:
            continue
        for line in file.read_text("utf-8-sig").splitlines():
            code = line.split("//")[0]
            if re.search(r"(?<![.\w])Alone\b|(?:OurVillage|village|v)\??\.Alone\b", code) and "bool Alone =>" not in code:
                found[file.name] += 1
    wrong = [f"{name} asks {found[name]} times who owns the village, and {REASONS[name][0] if name in REASONS else 'none'} of them have a reason in tests/village_check.py"
             for name in sorted(set(found) | set(REASONS)) if found[name] != (REASONS[name][0] if name in REASONS else 0)]
    print("\n".join("FAIL " + w for w in wrong) if wrong else f"PASS {sum(found.values())} places ask who owns a village, each with a reason, {sum('OPEN' in r for _, r in REASONS.values())} files are still open")
    return bool(wrong)


if __name__ == "__main__":
    sys.exit(main())
