"""Compare the installed handbook with observed equipment. Links alone never prove a recipe."""
import hashlib
import json
import os
from pathlib import Path
import re
import sys

from trade_sites import SITES
from trade_equipment import STATIONS


def audit(folder):
    run = Path(folder).resolve(strict=True)
    assert run.parent == Path(__file__).resolve().parents[2]/"vs-live/run/paired"
    assert re.fullmatch("trades36-[a-z0-9]+",run.name)
    def read(key):
        return json.loads((run/(key+".json")).read_bytes())
    root = Path(os.environ["APPDATA"])/"Vintagestory/assets"
    catalog = read("handbook36")
    language = (root/"game/lang/en.json").read_bytes()
    lines = language.decode("utf-8-sig").splitlines()
    refs = {}
    for key,page in catalog.items():
        if int(key) in (0,1,13,14,18):
            continue  # general progression, combat and environment
        file = root/"survival/config/handbook"/page["file"]
        assert hashlib.sha256(file.read_bytes()).hexdigest() == page["sha256"]
        text, = [line for line in lines if '"'+page["key"]+'"' in line]
        refs[int(key)] = set(re.findall(r'handbook://(?:item|block)-(?:game-)?([^"\\\s<>]+)',text))
    assert {"forge","hammer-copper","ingot-copper"} <= refs[11]
    stock = read("stock36-before")
    names = dict(mill="Miller",smith="Smith",nursery="Botanist",arborist="Arborist",
                 potter="Potter",glass="Glassmaker",delivery="Shared")
    assigned = {tuple(r["at"]):names[r["role"]] for r in stock["plan"]}
    assigned.update({(512000+x,4,512000+z):role for role,x,z,*_ in STATIONS})
    seen = {}
    states = read("stock36-after")+read("equipment36")
    assert len(states)==len(assigned)
    for block in states:
        at = tuple(block[k] for k in "xyz")
        role = assigned.pop(at)
        assert block["block"] == block["server"]["block"]
        owned = seen.setdefault(role,set())
        owned.add(block["block"].removeprefix("game:"))
        inventory = block.get("inventory")
        if inventory:
            assert inventory == block["server"]["inventory"]
            owned.update(s["code"].removeprefix("game:") for s in inventory["slots"] if s["count"])
    assert not assigned
    for files in stock["rules"].values():
        for file,digest in files.items():
            data = (root/"survival"/(file+".json")).read_bytes()
            assert hashlib.sha256(data).hexdigest() == digest
    result = []
    for name,role,_,_,chapters in SITES:
        links = set().union(*(refs[i] for i in chapters))
        present = seen[role]
        result.append(dict(resident=name,trade=role,chapters=chapters,
            seen_at_setup=sorted(present),references_found=sorted(links & present),
            other_references=sorted(links - present)))
    assert len(result)==len(seen)-1
    out = dict(language_sha256=hashlib.sha256(language).hexdigest(),
               scope="Assigned equipment at setup. Excludes shared storage and later installations. "
                     "Other references include examples, alternatives and outputs. No job verdict.",roles=result)
    (run/"handbook-audit.json").write_text(json.dumps(out,indent=2))
    print(len(result),"trades",sum(map(len,refs.values())),"handbook references",len(states),"observed stations and chests")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    audit(sys.argv[1])
