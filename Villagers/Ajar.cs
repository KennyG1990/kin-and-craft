using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #436. What villagers have opened they shut again, also when somebody has changed their plan in the doorway. The gate of a pen is
    // always shut, and so is the one in the wall (#538). Any other door or gate that a player has opened stays as it is.
    internal sealed partial class Membership
    {
        const double Reaches=3, Company=6;
        const long Minute=60000;
        string DoorsKey => Kept("doors");
        HashSet<BlockPos> openedHere; // By one of them, and not shut yet.
        readonly Dictionary<BlockPos,(long Open,long Free)> ajar=new(); // Since when they stand open, and since when nobody needs them open.
        readonly Dictionary<BlockPos,long> vain=new(); // Where somebody went, and it did not help. Until then nobody else goes.
        readonly Dictionary<BlockPos,BlockPos> folds=new(); // The gates of the pens, and a place inside behind each of them.
        readonly HashSet<BlockPos> gates=new(); // Those in the wall around the village.
        readonly Dictionary<long,long> herds=new(); // Who lives in the pens, and when they were seen in there.
        long foldsAt=long.MinValue/2;
        (string Who,BlockPos For,long Since,long At) shutter; // Who is on the way to shut one.

        HashSet<BlockPos> Unshut
        {
            get
            {
                if (openedHere!=null) return openedHere;
                openedHere=new();
                var saved=save.GetData<int[]>(DoorsKey) ?? Array.Empty<int>();
                for (int n=0;n+3<saved.Length;n+=4) openedHere.Add(new(saved[n],saved[n+1],saved[n+2],saved[n+3]));
                return openedHere;
            }
        }
        // Just before the game saves. The server can stop while somebody is in a doorway.
        internal void KeepDoors()
        {
            if (Unshut.Count>0 || save.GetData(DoorsKey)!=null) save.StoreData(DoorsKey,Unshut.SelectMany(p=>new[] {p.X,p.Y,p.Z,p.dimension}).ToArray());
        }

        internal void HasOpened(BlockPos at) => Unshut.Add(at.Copy());
        internal void HasShut(BlockPos at) { Unshut.Remove(at); ajar.Remove(at); vain.Remove(at); if (at.Equals(shutter.For)) shutter=default; }
        // Whether it has to be shut again, whoever has opened it.
        internal bool Shuts(BlockPos at) => Unshut.Contains(at) || folds.ContainsKey(at) || gates.Contains(at);

        void LookAtPens(Register v,long now)
        {
            folds.Clear(); gates.Clear(); gates.UnionWith(Gateway(v));
            foreach (long gone in herds.Where(h=>now-h.Value>Minute/2).Select(h=>h.Key).ToArray()) herds.Remove(gone);
            foreach (var t in (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Places.ContainsKey("trough")).Select(w=>w.Places["trough"]).Distinct())
            {
                if (PenAt(new(t.X,t.Y,t.Z,t.Dimension)) is not { } pen) continue;
                foreach (var e in Animals(pen,t.Dimension)) herds[e.EntityId]=now;
                // A gate can stand one step higher than the ground in there.
                foreach (var c in pen) foreach (var f in BlockFacing.HORIZONTALS) foreach (int up in new[] {0,1})
                {
                    var at=new BlockPos(c.X+f.Normali.X,c.Y+up,c.Z+f.Normali.Z,t.Dimension);
                    if (!pen.Contains(new(at.X,at.Y,at.Z)) && Resident.Leaf.IsGate(api.World.BlockAccessor.GetBlock(at))) folds.TryAdd(at,new(c.X,c.Y,c.Z,t.Dimension));
                }
            }
        }

        internal void WatchDoors()
        {
            long now=api.World.ElapsedMilliseconds;
            if (now-foldsAt is <0 or >=5000) { foldsAt=now; if (Read() is { } v) LookAtPens(v,now); else { folds.Clear(); gates.Clear(); } }
            var all=Unshut.Concat(folds.Keys).Concat(gates).ToHashSet();
            foreach (var other in ajar.Keys.Where(k=>!all.Contains(k)).ToArray()) ajar.Remove(other); // It belongs to no pen any more.
            foreach (var over in vain.Where(p=>now>=p.Value).Select(p=>p.Key).ToArray()) vain.Remove(over);
            if (all.Count==0) return;
            Resident[] people=null; IPlayer owner=null;
            foreach (var at in all)
            {
                if (api.World.BlockAccessor.GetChunkAtBlockPos(at)==null) { ajar.Remove(at); continue; }
                if (Resident.Leaf.At(api.World,at) is not { AnyOpened: true }) { HasShut(at); continue; }
                people??=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && Ours(r)).ToArray();
                if (people.Length==0 || (owner??=ResolveOwner())==null) { ajar.Clear(); return; }
                // Somebody is in it, or a player has put a lock on it.
                if (people.Any(r=>r.Holds(at)) || !people[0].MayUse(at,owner)) { ajar.Remove(at); continue; }
                bool fold=folds.TryGetValue(at,out var inside);
                var (open,free)=ajar.TryGetValue(at,out var was) ? was : (now,now);
                // A player who stands there leads an animal in, or carries something through. What has got into a house has to get out again.
                if (fold || gates.Contains(at) ? now-open<Minute && Visited(at) : Trapped(at)) free=now;
                ajar[at]=(open,free);
                if (now-free<2000) continue;
                foreach (var who in people.Where(r=>r.Pos.Dimension==at.dimension && r.Pos.DistanceTo(at.ToVec3d().Add(.5,0,.5))<=Reaches).OrderBy(r=>r.Pos.DistanceTo(at.ToVec3d().Add(.5,0,.5))))
                    if (who.ShutsNow(at,owner,inside,e=>herds.ContainsKey(e.EntityId))) { HasShut(at); break; }
            }
        }

        bool Visited(BlockPos at) => api.World.AllOnlinePlayers.Any(p=>p.Entity is { Alive: true } e && p.WorldData?.CurrentGameMode!=EnumGameMode.Spectator &&
            e.Pos.Dimension==at.dimension && e.Pos.DistanceTo(at.ToVec3d().Add(.5,0,.5))<=Company);
        bool Trapped(BlockPos at) => roams.Any(f=>f.Alive && f.Pos.Dimension==at.dimension && f.Pos.DistanceTo(at.ToVec3d())<=2*Company &&
            SettlementScan.HasRoofCover(api.World.BlockAccessor,(int)Math.Floor(f.Pos.X),(int)Math.Floor(f.Pos.Y),(int)Math.Floor(f.Pos.Z),at.dimension));

        // One that has stood open for a while, for somebody who has nothing better to do. Only one of them goes. Pens: no door of a house, but the gates of pens and of the wall.
        internal BlockPos Ajar(Resident who,bool pens=false)
        {
            long now=api.World.ElapsedMilliseconds; string id=who.Read("identity");
            if (ajar.Count==0 || shutter.Who!=id && now-shutter.At is >=0 and <30000) return null;
            // They have been there and it is still open, so another one is next.
            if (shutter.Who==id && shutter.For is { } last && now-shutter.Since>Minute) { vain[last]=now+3*Minute; shutter=default; }
            var at=ajar.Where(p=>now-p.Value.Free>=8000 && !vain.ContainsKey(p.Key) && p.Key.dimension==who.Pos.Dimension && (!pens || folds.ContainsKey(p.Key) || gates.Contains(p.Key)))
                .OrderBy(p=>who.Pos.DistanceTo(p.Key.ToVec3d())).Select(p=>p.Key).FirstOrDefault();
            if (at!=null) shutter=(id,at,shutter.Who==id && at.Equals(shutter.For) ? shutter.Since : now,now);
            return at;
        }
    }

    public partial class Resident
    {
        internal bool Holds(BlockPos at) => HoldsDoor(Leaf.At(World,at)?.Anchor ?? at);
        internal bool MayUse(BlockPos at,IPlayer owner) => Leaf.At(World,at) is { } door && Allowed(door,owner);

        // A door that one of them has left open is theirs to shut, as if they had opened it.
        Passage Latch(Passage g)
        {
            bool open=g.Door.Opened;
            g.OpenedHere=open && OurVillage?.Shuts(g.Door.Anchor)==true;
            g.InitiallyOpen=open && !g.OpenedHere;
            return g;
        }

        // True when they have shut it, from where they stand. Inside: the place behind the gate of a pen. Whoever lives in there is sent
        // back in, and anything else out.
        internal bool ShutsNow(BlockPos at,IPlayer owner,BlockPos inside,System.Func<Entity,bool> theirs)
        {
            if (Helpless || InBed || climb!=null || MountedOn!=null || Leaf.At(World,at) is not { AnyOpened: true } door || !Allowed(door,owner)) return false;
            var places=door.Span;
            var there=places.SelectMany(p=>World.GetIntersectingEntities(p,new[] {new Cuboidf(0,0,0,1,door.Height,1)},e=>e is EntityAgent { Alive: true })).ToArray();
            if (there.Length==0) return door.Turn(owner,door.Facing,false);
            if (inside==null) AskForRoom(places);
            else foreach (var e in there)
                if (e is Resident other) { if (other!=this) other.StepAside(places); }
                else if (e is not EntityPlayer) Shoo(e,places,theirs(e) ? inside : at.AddCopy(at.X-inside.X,0,at.Z-inside.Z));
            return false;
        }
    }
}
