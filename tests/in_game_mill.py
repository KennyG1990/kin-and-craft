"""Run from vs-live with the game lock and isolated engine home. Leaves the world open for inspection."""
import os
from pathlib import Path
import shutil
import sys
import time
from uuid import uuid4

if not __debug__:
    raise RuntimeError("Run without -O")

MOD = Path(__file__).resolve().parents[1]
LIVE = MOD.parent / "vs-live"
assert Path.cwd() == LIVE
home = Path(os.environ["VILLAGE_SOCIETY_HOME"]).resolve(strict=True)
assert home.parent == MOD/"run" and os.environ["VILLAGE_SEMANTIC"] == "0"
assert (home/"engine/SocietySim.Cli.exe").is_file()
sys.path.insert(0, str(LIVE/"scripts/harness/paired"))
import world
import condition
import navigation as nav
import doors
import trades
import membership
import delivery
from world import h, load, save
from shift import command, data, read, tool


def employ_miller(label):
    # The editor's older bundled sample still reports absolute coordinates.
    # This mod must show the same HUD position at selection and consent.
    membership.guard()
    assert all(nav.block((512052,y,512007))["block"]=="game:air" for y in (4,5))
    delivery.aim((512052,3.75,512005),(512052.5,4,512007.5))
    command("villagepact bed","Selected bed 52, 4, 5.")
    ticket = membership.offer(label,"mill")
    review = h.api("command",dict(text="/villagepact review "+ticket,wait_ms=750))
    save(label+"-terms",review)
    terms = [r["text"] for r in review["replies"] if r["type"]=="CommandSuccess"]
    assert len(terms)==1 and "Milling in exchange for lodging." in terms[0] and terms[0].endswith("Bed 52, 4, 5"),terms
    command("villagepact confirm "+ticket,"Joined Oak.")
    command("villagepact roster","population 1")
    command("village stock","No current village agreement",True)
    membership.guard()


def prepare(check_plot=None):
    assert not h.api("viewport")["mouseGrabbed"]
    name, root = nav.context()
    pid = h.api("status")["process"]
    assert load("fixture")["world"] == name
    source = MOD/"Villagers"
    for f in source.rglob("*"):
        assert f.resolve()==f and not f.is_symlink()
        if f.is_file():
            assert f.suffix in (".json",".cs")
    scratch = root/"Villagers"
    shutil.copytree(source, scratch)
    reply = h.editor("open", {"mod": str(scratch)})
    save("join34",reply)
    assert reply["joined"] and not reply["engineRelaunched"]
    assert h.api("status")["process"] == pid
    assert nav.block((512042,2,512006))["block"].startswith("game:soil-")
    spawn = tool("vs_spawn_entity",code="villagersample:resident-orin", x=512042.5,y=3.1,z=512006.5)
    time.sleep(1.5)
    assert read("orin")[0]["id"] == spawn["id"]
    nav.join()
    if check_plot is not None:
        check_plot()
    command("testlayout","differences 0")
    # Reuse the matching identity guard in the editor's village fixtures.
    save("finished262-done",data("orin"))
    doors.join()
    trades.provision("stock34")
    delivery.install()
    h.api("teleport",dict(x=512052.5,y=4,z=512007.5))
    time.sleep(1)
    command("villagepact found Oak","Founded Oak.")
    employ_miller("employ34")
    return name, pid, source, scratch


def trial():
    name, pid, source, scratch = prepare()
    delivery.start("native34")
    delivery.full_store("full34")
    delivery.recover("retry34")
    assert all(row[5]!="walk" for row in load("retry34"))
    assert h.api("status")["process"] == pid and not h.api("viewport")["captures"]
    for f in source.rglob("*"):
        if f.is_file():
            assert f.read_bytes() == (scratch/f.relative_to(source)).read_bytes()
    print("PASS native order, refusal, retry without phantom travel",name,pid)


if __name__ == "__main__":
    nav.layout()  # require local, hash-checked geometry before launching
    world.select("run/paired/mill34-" + uuid4().hex[:10])
    print("Evidence",h.OUT,flush=True)
    condition.start()
    trial()
