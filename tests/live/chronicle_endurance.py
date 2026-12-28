"""#744. VS Live endurance observation. No supplies, no forced outcomes. Run in an idle stable editor copy.
python -B tests/live/chronicle_endurance.py run/local-01/engine
"""
import json
import re
import shutil
import sys
import time
from pathlib import Path
from uuid import uuid4
from editor import ROOT, Session, wait

# Compiled ONLY into the disposable country. Remove the native starter items once, before
# settlement. Mark the housing entitlement used so Unpack never delivers a first-house kit.
OBSERVER = r"""
using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    public sealed class CampTrial : ModSystem
    {
        public override bool ShouldLoad(EnumAppSide side) => side==EnumAppSide.Server;
        public override void StartServerSide(ICoreServerAPI api)
        {
            var save=api.WorldManager.SaveGame;
            if (!save.WorldName.StartsWith("vs-live-test-") || save.WorldName!=Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD"))
                throw new InvalidOperationException("Disposable worlds only");
            api.Event.RegisterGameTickListener(_=>Villages.Of(api)?.SurveyCamp(),250);
        }
    }
    internal sealed partial class Villages
    {
        bool announced, emptied, halted;
        long nextReport;
        internal void SurveyCamp()
        {
            if (halted || Wild.Places.FirstOrDefault() is not { } camp) return;
            var a=camp.At;
            if (!announced)
            {
                api.Logger.Notification("TRIAL SITE {0} {1} {2}",a.X,a.Y,a.Z);
                announced=true;
            }
            if (camp.Village==null || Founded.FirstOrDefault(v=>v.Mark==camp.Village) is not { } village) return;
            if (!emptied)
            {
                halted=true;
                if (village.HasStartedTrialWork || camp.Packs!=null || camp.Later!=null || camp.House!=null)
                { api.Logger.Warning("TRIAL ABORT late"); return; }
                var at=village.Centre;
                int count=0,items=0;
                for (int x=-12;x<=12;x++) for (int z=-12;z<=12;z++) for (int y=-4;y<=4;y++)
                {
                    var p=new BlockPos(at.X+x,at.Y+y,at.Z+z,at.Dimension);
                    if (api.World.BlockAccessor.GetBlockEntity(p) is not BlockEntityContainer chest ||
                        !api.World.BlockAccessor.GetBlock(p).Code.Path.StartsWith("chest-")) continue;
                    count++;
                    foreach (var slot in chest.Inventory.Where(slot=>!slot.Empty).ToArray())
                    {
                        items+=slot.StackSize;
                        slot.TakeOut(slot.StackSize);
                        slot.MarkDirty();
                        if (!slot.Empty) throw new InvalidOperationException("Could not empty camp chest");
                    }
                    chest.MarkDirty();
                }
                if (count!=4 || items!=9+2*camp.People) {api.Logger.Warning("TRIAL ABORT {0} chests {1} items for {2}",count,items,camp.People);return;}
                Keep(camp with {Beds=camp.People});
                api.Logger.Notification("TRIAL EMPTY {0} removed {1} people",items,camp.People);
                emptied=true;
                halted=false;
            }
            if (api.World.ElapsedMilliseconds<nextReport) return;
            nextReport=api.World.ElapsedMilliseconds+4000;
            village.TrialReport();
        }
    }
    internal sealed partial class Membership
    {
        internal bool HasStartedTrialWork => Read() is { } v && v.History.Length>0;
        internal void TrialReport()
        {
            var v=Read();
            var all=v.Buildings ?? Array.Empty<Building>();
            int placed=0;
            foreach (var b in all.Where(b=>!b.Quit && !b.Room && !b.Razes))
            {
                var plan=Standing(b);
                if (plan==null) continue;
                placed+=plan.Pieces.Except(Resident.Missing(api.World,b,plan)).Count(p=>!p.Ground && !p.Floor && !p.Goes);
            }
            var guards=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Guards && Ours(r)).ToArray();
            api.Logger.Notification("TRIAL WATCH {0} {1} {2}",(int)(Hour/Day),guards.Length,guards.Count(r=>r.Foe!=null));
            api.Logger.Notification("TRIAL COUNTS {0} {1} {2} {3} {4} {5}",(int)(Hour/Day),Members(v).Count(g=>g.Current(Hour)),all.Count(b=>!b.Quit),all.Count(b=>b.Done && !b.Quit),placed,api.World.Calendar.DaysPerMonth);
        }
    }
}
"""


def prepare():
    folder = ROOT / "run" / ("chronicle-country-" + uuid4().hex[:8]) / "Villagers"
    shutil.copytree(ROOT / "Villagers", folder, ignore=shutil.ignore_patterns("bin", "obj"))
    shutil.copyfile(ROOT / "tests/live/Country/Country.cs", folder / "Country.cs")
    (folder / "EmptyCamp.cs").write_text(OBSERVER, "utf-8")
    return folder


def observe(s):
    log = s.out / "data/Logs/server-main.log"
    def logs():
        s.healthy()
        text = log.read_text("utf-8-sig", errors="replace")
        assert "TRIAL ABORT" not in text and "[Error]" not in text, "inspect the disposable server log"
        return text
    assert "Village test country:" in logs()
    s.command("gamemode spectator", "")
    s.command("time calendarspeedmul 0.1", "")
    found = wait(lambda: re.search(r"TRIAL SITE (\d+) (\d+) (\d+)", logs()), 240, "a natural camp location")
    x, y, z = map(int, found.groups())
    print("site located", flush=True)
    s.aim((x, y, z), (x+9, y+9, z+9))
    wait(lambda: "TRIAL EMPTY" in logs(), 90, "zero stock")
    pattern = r"TRIAL COUNTS (\d+) (\d+) (\d+) (\d+) (\d+) (\d+)"
    def rows():
        return [list(map(int,row)) for row in re.findall(pattern, logs())]
    wait(lambda: rows() and rows()[-1][1] >= 2, 210, "two residents")
    start, people, _, _, _, month = rows()[-1]
    print("started", start, people, flush=True)
    s.photo("camp-start")
    s.command("time calendarspeedmul 240", "")
    # One game day in 6 real seconds. No calendar jumps, restocks or additional workers.
    until = time.monotonic() + 510
    for k in range(1, 7):
        goal = start + month*k
        while rows()[-1][0] < goal:
            if time.monotonic() > until:
                raise TimeoutError("Survival observation")
            time.sleep(4)
        print("month", k, rows()[-1], flush=True)
        s.photo(f"camp-{k}")
    s.command("time calendarspeedmul 0.1", "")
    evidence = rows()
    watch = [list(map(int, row)) for row in re.findall(r"TRIAL WATCH (\d+) (\d+) (\d+)", logs())]
    assert watch and len(watch) >= len(evidence)
    print("samples with guards", sum(g > 0 for _, g, _ in watch),
          "samples with a target", sum(f > 0 for _, _, f in watch), flush=True)
    (s.out / "endurance.json").write_text(json.dumps(dict(start=start, people=people, readings=evidence,
                                                        guard_samples=watch)), "utf-8")
    print("elapsed days", evidence[-1][0]-start, "final", evidence[-1], flush=True)
    assert evidence[-1][0]-start >= 6*month


if __name__ == "__main__":
    t = Session(sys.argv[1], [prepare()])
    if t.desk or t.out.exists() or not t.world.startswith("vs-live-test-"):
        raise RuntimeError("Dedicated idle editor and disposable world only")
    with t as trial:
        observe(trial)
        trial.stop()
