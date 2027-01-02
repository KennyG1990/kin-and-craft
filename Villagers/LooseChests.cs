using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // Once there is a store with room, no chests stand around loose. They carry over what lies in them and take them down. A chest that a player put up stays, and so do those in the houses.
    internal sealed partial class Membership
    {
        string SparesKey => Kept("spares");
        Site[] spares; double cleared=double.MinValue;
        // The chests that they put up themselves because all others were full (#513).
        Site[] Spares
        {
            get
            {
                if (spares!=null) return spares;
                try { return spares=save.GetData(SparesKey) is { } raw ? JsonSerializer.Deserialize<Site[]>(raw) ?? Array.Empty<Site>() : Array.Empty<Site>(); }
                catch (JsonException e) { api.Logger.Warning("Nobody knows any more which chests were only for a while: {0}",e.Message); return spares=Array.Empty<Site>(); }
            }
            set { save.StoreData(SparesKey,JsonSerializer.SerializeToUtf8Bytes(value)); spares=value; }
        }
        internal void PutUp(Site at)
        {
            Spares=Spares.Append(at).Distinct().ToArray();
            if (Read() is { } v && StoreChests(v).Length==0 && Villages.Of(api) is { } all && all.CampOf(v.Id) is { Heap: null } camp) all.Keep(camp with {Heap=at}); // #892
        }

        // #909. Somebody broke the chest for what they find, or the one that a camp builds from, or carried it away. Then another one of theirs takes its place, and without one they put up a new one.
        const int Misses=10000; // Milliseconds.
        long nextMissed;
        void Missed(Register v)
        {
            long now=api.World.ElapsedMilliseconds;
            if (now<nextMissed || Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { } camp) return;
            nextMissed=now+Misses;
            if (camp.Heap is { } heap && Vanished(heap))
            {
                var next=StoreChests(v).Length>0 ? null : Spares.FirstOrDefault(p=>p!=heap && IsChest(p) && v.Workplaces?.Any(w=>w.Places.ContainsValue(p))!=true);
                Spares=Spares.Where(p=>p!=heap).ToArray();
                all.Keep(camp=camp with {Heap=next});
                api.Logger.Notification("Village: the chest for what {0} finds is gone from {1}.",v.Name,Location(Block(heap)));
            }
            if (!Alone || camp.Trunk is not { } trunk || !Vanished(trunk) || Rights(v) is not { } self) return;
            var other=SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is BlockEntityGenericTypedContainer && ChestAt(Place(s.At),self)!=null)
                .OrderBy(s=>Place(s.At)==camp.Heap).ThenBy(s=>s.At.DistanceTo(Block(trunk))).FirstOrDefault().At;
            if (other!=null) all.Keep(camp with {Trunk=Place(other)});
        }
        // It counts as there while nobody can see it.
        bool Vanished(Site p) => api.World.BlockAccessor.GetChunkAtBlockPos(Block(p))!=null && api.World.BlockAccessor.GetBlockEntity(Block(p)) is not BlockEntityContainer;

        Site[] StoreChests(Register v) => (v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Barn && b.Done && !b.Quit).SelectMany(b=>Standing(b).Pieces.Where(p=>p.Role=="chest").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,b.At.Dimension))).ToArray();
        // Those that nobody needs any more when there is a store: the first one for what they find, and those from times when all was full.
        Site[] Unneeded(Register v)
        {
            if (Villages.Of(api)?.CampOf(v.Id) is not { } camp || Spares.Length==0 && camp.Heap==null || StoreChests(v).Length==0) return Array.Empty<Site>();
            var used=(v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values).Append(Trunk).ToHashSet();
            return (Alone ? Spares.Append(camp.Heap) : Spares).Where(p=>p!=null && !used.Contains(p)).Distinct().ToArray();
        }
        // Nothing is in there, and nobody is on the way to it.
        internal bool Idle(Site p,Resident but) => Read() is { } v && Unneeded(v).Contains(p) && ChestAt(p,Rights(v)) is { } chest && chest.All(s=>s.Empty) &&
            !api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r!=but && r.Alive && Ours(r) && r.OpenOrder?.Places?.ContainsValue(p)==true);
        internal void TookDown(Site p)
        {
            Spares=Spares.Where(s=>s!=p).ToArray();
            if (Read() is { } v && Villages.Of(api) is { } all && all.CampOf(v.Id) is { } camp && camp.Heap==p) all.Keep(camp with {Heap=null});
        }

        // One load at a time goes into the store, and then the empty chest. Only when all of it fits in there, because otherwise they still need that chest. True when they began.
        bool ClearLoose(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            int pockets=who.FreePockets(duty);
            if (CreativeConstruction || pockets==0 || Hour<cleared+Pauses/2 || Unneeded(v) is not { Length: >0 } loose) return false;
            var store=StoreChests(v).Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).Select(c=>(c.At,c.Chest,Room:c.Chest.Count(s=>s.Empty)-people.Count(r=>r.OpenOrder?.Places?.GetValueOrDefault("store")==c.At))).ToArray();
            int room=store.Sum(c=>Math.Max(0,c.Room));
            foreach (var p in loose)
            {
                if (ChestAt(p,owner) is not { } chest || people.Any(r=>r.OpenOrder?.Places?.ContainsValue(p)==true)) continue;
                int full=chest.Count(s=>!s.Empty);
                if (full==0)
                {
                    var at=new BlockPos(p.X,p.Y,p.Z,p.Dimension);
                    var to=new[] {Trunk}.Concat(store.Select(c=>c.At)).FirstOrDefault(c=>c!=null && Fits(ChestAt(c,owner),Resident.SpareChest)); // The builder has a use for it.
                    if (to==null || !Resident.MayBreak(api.World,at,owner)) continue;
                    who.BringChest(duty,owner,p,to);
                    cleared=Hour;
                    return true;
                }
                if (room<full+Tight) continue;
                var stacks=chest.Where(s=>!s.Empty && Resident.Plain(s)!=null && Resident.Stocked(s).Holds==null).ToArray();
                if (stacks.Length==0) continue; // What they cannot carry keeps its chest.
                string kind=stacks.GroupBy(s=>KindOf(s.Itemstack.Collectible)).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).First().Key;
                bool far=store.All(c=>Sorting.Far(p,c.At)); // Then they take all that they can carry, and put it in order when they have time.
                var into=store.Where(c=>c.Room>0).OrderByDescending(c=>far ? 0 : Sorting.Suits(Shelved(c.At,c.Chest),kind)).ThenByDescending(c=>c.Room).First();
                var goods=stacks.Where(s=>far || KindOf(s.Itemstack.Collectible)==kind).Take(Math.Min(pockets,into.Room)).GroupBy(Resident.Plain)
                    .Select(g=>new Parcel(Codes.Full(g.Key),g.Sum(s=>s.StackSize),g.First().Itemstack.GetName().ToLowerInvariant())).ToArray();
                who.StartErrand(duty,owner,new(p,into.At,Shelf.Common,goods));
                cleared=Hour;
                return true;
            }
            return false;
        }
    }

    public partial class Resident
    {
        static readonly Find spareChest=new("chest-",SpareChest,"Taking down a chest that nobody needs","took down","balanced-tinkering-floor",2,1,0);
        internal void BringChest(string duty,IPlayer owner,Site from,Site to) =>
            StartAside(Society.Actions.GatherJob(duty,NewTicket()),owner,new() {["patch"]=Block(from),["store"]=Block(to)},new[] {new Parcel(Codes.Full(SpareChest),1,"chest")},VillageSample.Shelf.Loose);

        // True when they have it, or when somebody has put something in there by now.
        bool TakeChest(Execution a,SideJob b,IPlayer owner)
        {
            var bag=Bag(b).ToArray();
            bool Has() => bag.Any(s=>!s.Empty && SmithCode(s)==Codes.Full(SpareChest));
            if (!Has() && OurVillage is { } village && village.Idle(Spot(a.Site),this) && MayBreak(World,a.Site,owner))
            {
                VerifyCook(bag.Any(s=>s.Empty),"My pack is full");
                var stack=new ItemStack(World.GetBlock(new AssetLocation("game",SpareChest)));
                stack.Attributes.SetString("type",(World.BlockAccessor.GetBlockEntity(a.Site) as BlockEntityGenericTypedContainer)?.type ?? "normal-generic");
                var slot=new DummySlot(stack);
                World.BlockAccessor.SetBlock(0,a.Site);
                World.BlockAccessor.TriggerNeighbourBlockUpdate(a.Site);
                village.TookDown(Spot(a.Site));
                foreach (var to in bag.Where(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,1);
                foreach (var s in bag) s.MarkDirty();
                Carrier().storeInv();
                World.Logger.Notification("Village: {0} takes down a chest at {1}. What was in there lies in the store.",GetName(),Membership.DisplayLocation(World,a.Site));
            }
            return Has() || (b.Lost=true);
        }
    }
}
