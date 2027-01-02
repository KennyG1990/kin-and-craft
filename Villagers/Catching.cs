using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        const int Broad=400; // Cells. What is bigger is no pen.
        // Where the animals of this trough walk about. Null when nothing keeps them there.
        internal HashSet<Cell> PenAt(BlockPos trough)
        {
            // Best from where somebody can stand. In deep snow that is nowhere.
            foreach (var from in BlockFacing.HORIZONTALS.Select(d=>trough.AddCopy(d)).OrderBy(p=>!Resident.Footing(api.World.BlockAccessor,p)))
                if (Danger.Room(api.World,from,1,Broad,true) is { } pen) return pen; // Also while somebody goes through the gate.
            return null;
        }
        // A monster from a rift can stand in a pen too, and is no part of the herd: it eats nothing.
        internal Entity[] Animals(HashSet<Cell> pen,int dimension) => pen==null ? Array.Empty<Entity>() : api.World.LoadedEntities.Values.Where(e=>e.Alive && e is EntityAgent && e is not (EntityPlayer or Resident) && e.Properties.Attributes?["creatureDiet"].Exists==true &&
            e.Pos.Dimension==dimension && About(e).Any(p=>pen.Contains(new(p.X,p.Y,p.Z)) || pen.Contains(new(p.X,p.Y+1,p.Z)))).ToArray();
        // #365. The game writes that on whatever a player let out of a trap or a crate. It is theirs, wherever it runs now.
        static bool Released(Entity e) => e.Attributes.GetString("origin")=="playerplaced" || Danger.Raised(e);

        // Whoever leans on a fence is in the cell of the fence. Their body shows on which side of it they are.
        static IEnumerable<BlockPos> About(Entity e) => (from x in new[] {-.3,.3} from z in new[] {-.3,.3} select new BlockPos((int)Math.Floor(e.Pos.X+x),e.Pos.AsBlockPos.Y,(int)Math.Floor(e.Pos.Z+z),e.Pos.Dimension)).Distinct();

        // The closest young animal that they can use, that eats what they have for it, and that belongs to nobody.
        internal Entity Quarry(Resident who,IPlayer owner,BlockPos trough,string code=null)
        {
            if (Pack.Pup(code)) return Stray(who,owner,code);
            if (Read() is not { } v || api.World.BlockAccessor.GetBlock(trough) is not BlockTroughBase box || PenAt(trough) is not { } pen) return null;
            var herd=Animals(pen,trough.dimension); var mine=herd.Select(e=>e.Code.Path).ToArray();
            if (mine.Length>=Herd.Females+Herd.Males && Herd.Wants(mine,mine[0])==false && code==null && mine.Select(Herd.Kind).Distinct().Count()==1 && mine.Count(p=>Herd.Female(p)==true)>=Herd.Females && mine.Any(p=>Herd.Female(p)==false)) return null;
            var hay=new ItemStack(api.World.GetItem(new AssetLocation("game:drygrass")));
            var young=api.World.LoadedEntities.Values.Where(e=>e.Alive && !herd.Contains(e) && e.Code.Domain=="game" && e.Code.Path.Contains("-baby") && e.Pos.Dimension==trough.dimension && (code==null || e.Code.ToString()==code) &&
                    SettlementLogic.InBounds(v.Estate,e.Pos.Dimension,(int)e.Pos.X,(int)e.Pos.Y,(int)e.Pos.Z) && Herd.Wants(mine,e.Code.Path) && Resident.CatchChance(e)>0 &&
                    e.WatchedAttributes.GetInt("generation")==0 && !Released(e) && !box.UnsuitableForEntity(e.Code.Path) && e.Properties.Attributes?["creatureDiet"].AsObject<CreatureDiet>()?.Matches(hay)==true && !Shunned(e.Pos.X,e.Pos.Z))
                .ToArray();
            // A herd needs both. They begin with a kind that has both around here, if there is one.
            bool Pair(Entity e) => mine.Length>0 || young.Where(o=>Herd.Kind(o.Code.Path)==Herd.Kind(e.Code.Path)).Select(o=>Herd.Female(o.Code.Path)).Distinct().Count()>1;
            return young.OrderByDescending(Pair).ThenBy(e=>e.Pos.SquareDistanceTo(who.Pos.XYZ)).Take(3).FirstOrDefault(e=>who.CanWalkTo(e,owner) && About(e).All(p=>Danger.Room(api.World,p,1,Broad)==null)); // Not out of a pen, and least of all out of their own.
        }

        // True when they go for one.
        bool Catch(Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (duty!="breeder" || home?.Places.TryGetValue("trough",out var at)!=true || !home.Places.TryGetValue("supply",out var chest) || who.FreePockets(duty)==0 || !who.Willing) return false;
            var trough=new BlockPos(at.X,at.Y,at.Z,at.Dimension);
            // Those that are there eat first.
            if (InTrough(home,owner)<Fodder.Portion && Animals(PenAt(trough),trough.dimension).Length>0) return false;
            if (Quarry(who,owner,trough) is { } beast) who.GoAfter(duty,owner,trough,beast);
            // #368. Their own animals come first. A pup comes along to the chest with the hay, and stays with them.
            else if (Stray(who,owner) is { } pup) who.GoAfter(duty,owner,new BlockPos(chest.X,chest.Y,chest.Z,chest.Dimension),pup);
            else return false;
            return true;
        }

        // #565. Pens for goats, deer, or empty pens that can still take them. Cached so hover placement never hitches.
        (long At,string VillageId,Cell[][] Pens) goatPensCache;
        internal Cell[][] GoatPens(Register v)
        {
            if (v==null) return Array.Empty<Cell[]>();
            long now=Environment.TickCount64;
            if (goatPensCache.Pens!=null && goatPensCache.VillageId==v.Id && now-goatPensCache.At is >=0 and <1000)
                return goatPensCache.Pens;
            var troughs=new HashSet<BlockPos>();
            foreach (var w in v.Workplaces ?? Array.Empty<Workshop>())
                if (w.Places.TryGetValue("trough",out var tp)) troughs.Add(new(tp.X,tp.Y,tp.Z,tp.Dimension));
            foreach (var b in v.Buildings ?? Array.Empty<Building>())
                if (!b.Quit && b.Plan==Pen && (b.Drawing!=null || Plans.ContainsKey(b.Plan)))
                    foreach (var p in Standing(b).Pieces)
                        if (p.Role is "manger" or "trough") troughs.Add(new(p.At.X,p.At.Y,p.At.Z,b.At.Dimension));
            foreach (var (at,entity) in SettlementScan.Stations(api,v.Estate))
                if (entity?.Block is BlockTroughBase) troughs.Add(at.Copy());
            var result=new List<Cell[]>();
            var anchors=new HashSet<Cell>();
            foreach (var trough in troughs)
            {
                if (api.World.BlockAccessor.GetChunkAtBlockPos(trough)==null) continue;
                if (PenAt(trough) is not { Count: >0 } pen) continue;
                var anchor=pen.OrderBy(c=>c.X).ThenBy(c=>c.Z).ThenBy(c=>c.Y).First();
                if (!anchors.Add(anchor)) continue;
                var herd=Animals(pen,trough.dimension);
                if (PenClearance.NeedsClearance(herd.Select(e=>e.Code?.Path))) result.Add(pen.ToArray());
            }
            var arr=result.ToArray();
            goatPensCache=(now,v.Id,arr);
            return arr;
        }
    }

    public partial class Resident
    {
        const float Grab=2, Arms=2.3f; // Seconds between two tries, and how close they have to be.
        const int Tries=8, Chase=180000, Rehunt=60000; // ms after which they give up, and until they try again.
        long gaveUpHunt=long.MinValue/2;
        internal bool Willing => World.ElapsedMilliseconds-gaveUpHunt>Rehunt;

        internal static float CatchChance(Entity e) => TrapChances.FromEntityAttr(e) is { } traps ? Math.Max(traps.GetValueOrDefault("large")?.TrapChance ?? 0,traps.GetValueOrDefault("small")?.TrapChance ?? 0) : 0;
        static string Beast(Entity e) => Danger.Named(e) is var name && name.StartsWith("a ") ? name[2..] : name;
        internal bool CanWalkTo(Entity e,IPlayer owner)
        {
            var at=e.Pos.AsBlockPos;
            return MayHandle(World,at,owner) && SurveyFloor(owner,new[] {at}) is var floor && (floor.ContainsKey(at) || BlockFacing.HORIZONTALS.Any(d=>floor.ContainsKey(at.AddCopy(d))));
        }

        internal void GoAfter(string duty,IPlayer owner,BlockPos trough,Entity beast)
        {
            StartAside(Society.Actions.CatchJob(duty,NewTicket()),owner,new() {["patch"]=beast.Pos.AsBlockPos,["store"]=trough},new[] {new Parcel(beast.Code.ToString(),1,Beast(beast))},VillageSample.Shelf.Wild);
            if (aside?.Catches==true) aside.Beast=beast;
        }

        static bool Holds(ItemSlot s) => s.Itemstack?.Attributes.HasAttribute("animalSerialized")==true;
        internal bool HasBeast => GetBehavior<Vintagestory.GameContent.EntityBehaviorVillagerInv>()?.Inventory.Any(Holds)==true;

        // It does not wait for them.
        void Follow(Execution a,SideJob b,IPlayer owner)
        {
            if (b.Lost) return;
            if (b.Hunts==0) b.Hunts=World.ElapsedMilliseconds;
            bool there=b.Beast!=null && World.GetEntityById(b.Beast.EntityId)!=null;
            if (!b.Stalks) { if (!there || !b.Beast.Alive || Danger.Raised(b.Beast)) b.Beast=OurVillage?.Quarry(this,owner,b.Places["store"],b.Goods[0].Code); }
            // #203. Nobody follows it to the end of the world. What they have killed waits for them.
            else if (!there || !b.Beast.Alive && !b.Slain || b.Beast.Alive && OurVillage?.Within(b.Beast.Pos.AsBlockPos,2*Outing)!=true)
            {
                b.Beast=NextBeast(b.Slaughters,owner);
                (b.Slain,b.Hops,b.Name,b.Last)=(b.Beast is { Alive: false },0,null,a.Time);
            }
            // Whoever is hurt goes home.
            if (b.Beast==null || !b.Slain && World.ElapsedMilliseconds-b.Hunts>(b.Stalks ? Tracks : Chase) || b.Stalks && !Fit) { b.Lost=true; return; }
            var at=b.Beast.Pos.AsBlockPos;
            // It strolls on while they come. So they go to where it will be.
            var way=b.Beast.Pos.Motion; double pace=Math.Sqrt(way.X*way.X+way.Z*way.Z);
            if (pace>.002 && at.AddCopy((int)Math.Round(way.X/pace*2),0,(int)Math.Round(way.Z/pace*2)) is var ahead && Footing(ahead)) at=ahead;
            double off=Math.Max(Math.Abs(at.X-a.Site.X),Math.Abs(at.Z-a.Site.Z));
            if (at.Equals(a.Site) || off<3 && path!=null || World.ElapsedMilliseconds-b.Turned<700 || !MayHandle(World,at,owner)) return;
            b.Turned=World.ElapsedMilliseconds;
            Halt();
            bool returning=a.Returning; float time=a.Time;
            MoveOn(a,at);
            (a.Returning,a.Time)=(returning,time);
        }
        bool Beside(SideJob b) => b.Beast is { } e && Math.Pow(e.Pos.X-Pos.X,2)+Math.Pow(e.Pos.Z-Pos.Z,2)<Arms*Arms && Math.Abs(e.Pos.Y-Pos.Y)<1.3;

        // True when it is in the crate.
        bool Snatch(Execution a,SideJob b)
        {
            var beast=b.Beast;
            Pos.Yaw=(float)Math.Atan2(beast.Pos.X-Pos.X,beast.Pos.Z-Pos.Z);
            if (World.Rand.NextDouble()>=CatchChance(beast))
            {
                b.Lost=++b.Hops>=Tries;
                // It jumps aside. Startled in earnest it would run sixty blocks.
                double dx=beast.Pos.X-Pos.X, dz=beast.Pos.Z-Pos.Z, far=Math.Max(.3,Math.Sqrt(dx*dx+dz*dz));
                beast.Pos.Motion.Add(dx/far*.12,.05,dz/far*.12);
                return false;
            }
            var pocket=Pockets(b.Pack,b.Job.Duty).FirstOrDefault(s=>s.Empty) ?? throw new InvalidOperationException("My pack is full");
            pocket.Itemstack=new ItemStack(World.GetBlock(new AssetLocation("game:trapcrate-wood"))); // They bring it along, as a guard does a spear.
            string name=Beast(beast); // The game calls it dead as soon as it is in there.
            BlockBehaviorCreatureContainer.CatchCreature(pocket,beast);
            b.Goods=new[] {new Parcel(beast.Code.ToString(),1,name)};
            pocket.MarkDirty();
            Carrier().storeInv();
            World.Logger.Notification("Village: {0} caught a {1} ({2}) after {3} tries.",GetName(),name,beast.Code,b.Hops+1);
            return true;
        }

        // Beside the trough. Without a trough it runs off from where they are.
        void LetOut(BlockPos trough,bool home=true)
        {
            var known=((ICoreServerAPI)Api).World.LoadedEntities; var before=home ? null : known.Keys.ToHashSet();
            var slot=Carrier().Inventory.FirstOrDefault(Holds) ?? throw new InvalidOperationException("The crate is empty");
            var feet=Pos.AsBlockPos;
            if (home && aside?.Goods[0].Code is { } code && Pack.Pup(code))
            {
                VerifyCook(OurVillage?.Adopt(code,feet)==true,"The pup does not want to come out");
                slot.Itemstack=null;
                slot.MarkDirty();
                Carrier().storeInv();
                return;
            }
            var pen=home ? OurVillage?.PenAt(trough) : null;
            VerifyCook(!home || pen!=null,"The pen is open");
            var cells=(home ? BlockFacing.HORIZONTALS.Select(d=>trough.AddCopy(d)) : Enumerable.Empty<BlockPos>()).Concat(BlockFacing.HORIZONTALS.Select(d=>feet.AddCopy(d))).Append(feet)
                .Where(p=>Footing(p) && (pen==null || pen.Contains(new(p.X,p.Y,p.Z)))).OrderBy(p=>p.Equals(feet));
            foreach (var p in cells)
                if (BlockBehaviorCreatureContainer.ReleaseCreature(slot,new BlockSelection {Position=p,Face=BlockFacing.UP,DidOffset=true,HitPosition=new Vec3d(.5,.05,.5)},this))
                {
                    // Out there it belongs to nobody, as before.
                    if (before!=null) foreach (var free in known.Values.Where(e=>!before.Contains(e.EntityId) && e.Pos.DistanceTo(Pos)<4)) free.Attributes.RemoveAttribute("origin");
                    slot.Itemstack=null;
                    slot.MarkDirty();
                    Carrier().storeInv();
                    return;
                }
            throw new InvalidOperationException("There is no room to let it out");
        }
    }
}
