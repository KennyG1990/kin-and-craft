using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #452. A camp is a place to live for a while. Once everybody sleeps in a house they take up the beds that still stand under the open
    // sky, and the next house gets them.
    internal sealed partial class Membership
    {
        string LaidKey => Kept("beds");
        Site[] laid;
        // The beds that the camp began with, as long as they are there. A bed that a player puts down is none of them, also not where one of these stood.
        Site[] Laid
        {
            get
            {
                if (laid!=null) return laid;
                try { if (save.GetData(LaidKey) is { } raw) return laid=JsonSerializer.Deserialize<Site[]>(raw) ?? Array.Empty<Site>(); }
                catch (JsonException e) { api.Logger.Warning("Nobody knows any more which beds the camp began with: {0}",e.Message); return laid=Array.Empty<Site>(); }
                // An older version did not write them down. They stand around the fire, and somebody has slept in them.
                if (Read() is not { } v) return Array.Empty<Site>();
                var houses=HouseOfBed(v); const int round=10;
                return Laid=v.History.Select(g=>g.Terms.Bed).Distinct().Where(p=>Math.Abs(p.X-v.Centre.X)<=round && Math.Abs(p.Z-v.Centre.Z)<=round && !houses.ContainsKey(p)).ToArray();
            }
            set { save.StoreData(LaidKey,JsonSerializer.SerializeToUtf8Bytes(value)); laid=value; }
        }

        // Nobody sleeps there now. Only in a camp. In a village of a player the player says where the beds stand.
        Site[] OldBeds(Register v)
        {
            if (!Alone || promised.Count>0) return Array.Empty<Site>();
            var members=Members(v);
            if (members.Length==0 || members.Any(g=>Unsure(g.Terms.Bed))) return Array.Empty<Site>();
            int without=members.Count(g=>!Indoors(g.Terms.Bed))+Coming.Waiting.Count(g=>v.Active(g.Person,Hour)==null);
            // Somebody else took it away.
            bool Gone(Site p) => new BlockPos(p.X,p.Y,p.Z,p.Dimension) is var at && api.World.BlockAccessor.GetChunkAtBlockPos(at)!=null && api.World.BlockAccessor.GetBlockEntity(at) is not BlockEntityBed;
            if (Laid.Any(Gone)) Laid=Laid.Where(p=>!Gone(p)).ToArray();
            Dictionary<Site,int> houses=null;
            return Moved.Behind(Laid,members.Select(g=>g.Terms.Bed),without,
                p=>Hay(p) && !(houses??=HouseOfBed(v)).ContainsKey(p) && !Unsure(p) && !Indoors(p));
        }
        bool Hay(Site p)
        {
            var at=new BlockPos(p.X,p.Y,p.Z,p.Dimension); var map=api.World.BlockAccessor;
            return map.GetChunkAtBlockPos(at)!=null && map.GetBlock(at) is { Code: { Domain: "game" } code } && code.Path.StartsWith(Find.Bed.Blocks,StringComparison.Ordinal) &&
                map.GetBlockEntity(at) is BlockEntityBed { MountedBy: null };
        }
        internal bool LeftBehind(Site p) => Read() is { } v && OldBeds(v).Contains(p);

        // Their own one first. True when they went for it.
        bool TakeUp(Register v,Resident who,string duty,IPlayer owner)
        {
            if (!Alone || who.FreePockets(duty)==0 || OldBeds(v) is not { Length: >0 } old) return false;
            var chest=(Trunk is { } trunk ? new[] {trunk} : Array.Empty<Site>()).Concat(Piles).FirstOrDefault(p=>Fits(ChestAt(p,owner),Find.Bedding));
            if (chest==null) return false;
            string id=who.Read("identity");
            var taken=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r) && r.OpenOrder?.Gathers==true).Select(r=>r.OpenOrder.Places["patch"]).ToHashSet();
            var walkable=Reach(who,owner,v.Centre);
            foreach (var p in old.Where(p=>!taken.Contains(p) && !Shunned(p.X,p.Z)).OrderByDescending(p=>v.History.Any(g=>g.Terms.Person==id && g.Terms.Bed==p)).ThenBy(p=>who.Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)))
            {
                var at=new BlockPos(p.X,p.Y,p.Z,p.Dimension);
                if (Resident.MayBreak(api.World,at,owner) && BlockFacing.HORIZONTALS.Any(f=>walkable(Place(at.AddCopy(f)))))
                    return who.Gather(duty,owner,chest,p,Find.Bedding,1);
            }
            return false;
        }
    }

    public partial class Resident
    {
        // Head and foot are one piece. True when they have it, or when somebody else was there first.
        bool TakeBed(Execution a,SideJob b,IPlayer owner)
        {
            var bag=Bag(b).ToArray();
            bool Has() => bag.Any(s=>!s.Empty && SmithCode(s)=="game:"+Find.Bedding);
            if (!Has() && OurVillage?.LeftBehind(Spot(a.Site))==true && MayBreak(World,a.Site,owner))
            {
                VerifyCook(bag.Any(s=>s.Empty),"My pack is full");
                var slot=new DummySlot(new ItemStack(World.GetBlock(new AssetLocation("game",Find.Bedding))));
                World.BlockAccessor.SetBlock(0,a.Site); // The game takes away the foot with it.
                foreach (var to in bag.Where(s=>s.Empty || s.CanTakeFrom(slot)).OrderBy(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,slot.StackSize);
                foreach (var s in bag) s.MarkDirty();
                Carrier().storeInv();
            }
            return Has() || (b.Lost=true);
        }
    }
}
