using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #450. An animal runs from noise. Anything else keeps them inside for as long as it stays, and it stays while a player is close.
    // When no guard gets rid of it, enough of them do it together. Nobody goes out for that at night or in a storm.
    internal sealed class Band
    {
        internal readonly Dictionary<long,Entity> Foes=new(); // Everything that stands so close together that they meet all of it.
        internal readonly Dictionary<Resident,long> People=new(); // And when each of them leaves the house, so that they get there together.
        internal long Began;
        internal Entity First;
    }

    internal sealed partial class Membership
    {
        internal const int Outside=24; // It shoots into the village from so far beyond its edge.
        const int KeptIn=90000, Forgets=60000, Longest=90000, Ages=600000;
        sealed class Siege
        {
            internal long Since, Seen, Not; internal int Tries; internal bool Told;
            internal readonly Dictionary<Resident,long> Hid=new(); // Who ran from it, and when they did so last. It hits them again as soon as they are out.
        }
        readonly Dictionary<long,Siege> sieges=new();
        Band band;
        void Sally(Register v,Resident[] people,long now)
        {
            foreach (long gone in sieges.Where(s=>now-s.Value.Seen>Ages || api.World.GetEntityById(s.Key) is not { Alive: true }).Select(s=>s.Key).ToArray()) sieges.Remove(gone);
            foreach (var foe in roams.Where(f=>!Danger.Shy(f)))
                foreach (var p in people.Where(p=>ReferenceEquals(p.RunsFrom,foe) && (p.Hides || p.BittenBy(foe))))
                {
                    if (!sieges.TryGetValue(foe.EntityId,out var one)) sieges[foe.EntityId]=one=new() {Since=now,Seen=now};
                    if (now-one.Seen>Forgets) one.Since=now;
                    one.Seen=now;
                    one.Hid[p]=now;
                }
            if (band!=null) { Lead(band,people,now); return; }
            if (sieges.Count==0 || !Arrivals.Light(Hour,Day) || Danger.Storm(api)) return;
            foreach (var foe in roams.Where(f=>sieges.TryGetValue(f.EntityId,out var s) && now-s.Since>=KeptIn && now>=s.Not && now-s.Seen<Forgets))
            {
                if (!Within(foe.Pos.AsBlockPos,Outside) || people.Any(p=>p.Guards && p.FightsWith(foe))) continue;
                var siege=sieges[foe.EntityId];
                var group=new List<Entity> {foe};
                for (int n=0;n<group.Count;n++) group.AddRange(roams.Where(f=>!group.Contains(f) && Danger.Off(f,group[n].Pos.XYZ)<=Danger.Sight).ToArray());
                int need=Watch.Joins(group.Sum(Resident.Health));
                if (need==0) continue;
                var go=people.Where(p=>p is not Child && !p.Guards && p.CanSally && !p.GaveUp(foe) && siege.Hid.TryGetValue(p,out long hid) && now-hid<Forgets && Danger.Off(foe,p.Pos.XYZ)<=Watch.Leaves)
                    .OrderByDescending(p=>p.Force).Take(need+1).ToArray();
                if (go.Length<need) continue;
                band=new() {Began=now,First=foe};
                foreach (var f in group) band.Foes[f.EntityId]=f;
                var starts=Watch.Starts(go.Select(p=>(Danger.Off(foe,p.Pos.XYZ),(double)p.Nature.Walk)).ToArray());
                for (int n=0;n<go.Length;n++) { band.People[go[n]]=now+starts[n]; go[n].Band=band; }
                if (!siege.Told) Tell(v,$"{v.Name}: {string.Join(", ",go.SkipLast(1).Select(p=>p.GetName()))} and {go[^1].GetName()} go for {Danger.Named(foe)} that kept them inside.");
                siege.Told=true;
                Lead(band,people,now);
                return;
            }
        }

        // They begin it together and end it together.
        void Lead(Band b,Resident[] people,long now)
        {
            var foes=b.Foes.Values.Where(f=>f.Alive && ReferenceEquals(api.World.GetEntityById(f.EntityId),f)).ToArray();
            // Whoever ran away, is hurt or has given up does not count any more.
            var left=b.People.Where(p=>p.Key.Alive && people.Contains(p.Key) && p.Key.Fit && (now<p.Value || p.Key.Fights || foes.Any(f=>!p.Key.GaveUp(f)) && !p.Key.Fled(b))).ToArray();
            bool ends=foes.Length==0, turns=!ends && (!Watch.Holds(foes.Sum(Resident.Health),left.Length) || now-b.Began>Longest || Danger.Storm(api));
            if (ends || turns)
            {
                if (turns) api.Logger.VerboseDebug("Village: they turn back from {0} after {1:0} s. It has {2:0.0} left. {3}.",Danger.Named(b.First),(now-b.Began)/1000.0,foes.Sum(Resident.Health),
                    string.Join(", ",b.People.Keys.Select(p=>$"{p.GetName()} {(!p.Fit ? "is hurt" : p.Fled(b) ? "ran" : foes.All(p.GaveUp) ? "did not get to it" : p.Fights ? "fights" : "is on the way")} at {p.Pos.XYZ}")));
                band=null;
                foreach (var person in b.People.Keys) person.Leave(turns ? b.First : null);
                foreach (var f in foes)
                {
                    if (!sieges.TryGetValue(f.EntityId,out var siege)) sieges[f.EntityId]=siege=new() {Since=now,Seen=now};
                    siege.Not=now+Watch.Pause(++siege.Tries);
                }
                return;
            }
            foreach (var (person,starts) in left)
                if (now<starts) person.Fear(b.First,2*Soon); // They wait inside for their turn.
                else if (!person.Fights && foes.Where(f=>!person.GaveUp(f)).OrderBy(f=>Danger.Off(f,person.Pos.XYZ)).FirstOrDefault() is { } next) person.Sally(next);
        }
    }

    public partial class Resident
    {
        internal Band Band;
        bool sallied; // They have left the house with the others.
        internal bool CanSally => Fit && !HasDelivery && !InBed && !HasBeast;
        internal bool Fled(Band b) => sallied && flight;
        // All that they went for together. One blow of it does not end that.
        internal bool Against(Entity what) => FightsWith(what) || Band?.Foes.ContainsKey(what.EntityId)==true && sallied;
        internal void Sally(Entity what)
        {
            if (!CanSally || !what.Alive) return;
            afraid=0; outside=default;
            sallied=true;
            Engage(what);
        }
        internal void Leave(Entity from)
        {
            bool went=sallied;
            (Band,sallied)=(null,false);
            if (foe!=null) Disengage();
            if (went && from!=null) Fear(from,10000);
        }
    }
}
