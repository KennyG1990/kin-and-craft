using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #506. In the evening somebody lights the fire of the camp, before they sit down there. With nothing over it a piece of wood burns
    // four times as long as under a pot, so a log and a half last until everybody sleeps.
    internal static class Campfire
    {
        internal const string Order="campfire";
        internal const int Wood=6, Pit=4, Spare=24; // Pieces for one evening, how many more a new fireplace takes (#892), and how many logs have to be there before somebody splits one for it.
        const double From=16.75, Until=20;
        internal const int Around=10; // Blocks from the middle of the village.
        internal static bool Near(BlockPos fire,Site middle) => Math.Abs(fire.X-middle.X)<=Around && Math.Abs(fire.Z-middle.Z)<=Around;
        internal static bool Due(double hour,double lit) => hour%24 is >=From and <Until && hour-lit>12;
    }

    internal sealed partial class Membership
    {
        double lit=double.MinValue/2, nextKindle;

        // None that they could sit at, whoever put it there.
        bool Fireless(Register v) => !Alone && !Hearths(v).Any(p=>Campfire.Near(p,v.Centre));

        // True when somebody went to light it, or gets what it needs. Without wood to spare they sit at a cold one.
        // Meat: some lies there raw, and there is nothing to roast it on. That does not wait until the evening.
        bool LightFire(Register v,Resident who,string duty,IPlayer owner,(Site At,string Whose,IInventory Chest)[] chests,bool meat=false)
        {
            if (!Campfire.Due(Hour*24/Day,lit*24/Day) && !(meat && Fireless(v))) return false;
            // The hearth of a house is no place where all of them meet (#907).
            bool lays=Fireless(v); var fire=lays ? ChestGround(v,who,owner,v.Centre) : FireFor(v,who,owner);
            if (fire==null || !lays && api.World.BlockAccessor.GetBlockEntity(fire) is not BlockEntityFirepit { IsBurning: false }) return false;
            // What lies there for any house that is not done stays there (#657).
            var can=Reach(who,owner,v.Centre); bool builds=Rising(v)!=null || CottageRises(v); int hearthWood=HearthFirewood(v);
            int Of(IInventory chest,string code) => chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
            int FirewoodFree(Site at,IInventory chest) => CampTools.FreeFirewood(Of(chest,"firewood"),hearthWood,at==Trunk);
            bool Kindles(IInventory chest) => Of(chest,"firestarter")>0 || chest.Any(Resident.Lit);
            chests=chests.Where(c=>!(builds && c.At==Trunk) && !(hearthWood>0 && c.At==Trunk && FirewoodFree(c.At,c.Chest)<=0) && can(c.At)).ToArray();
            if (chests.Length==0) return false;
            int logs=chests.Sum(c=>c.Chest.Where(s=>!s.Empty && Handwork.Star(Resident.Plain(s) ?? "",Handwork.Logs)!=null).Sum(s=>s.StackSize));
            // As long as a house takes all the wood they only make the fireplace, out of one log, and sit at it. They light it when there is wood to spare (#907).
            bool poor=lays && (meat || logs<Campfire.Spare && !chests.Any(c=>FirewoodFree(c.At,c.Chest)>=Campfire.Wood+Campfire.Pit));
            int takes=poor ? Campfire.Pit : Campfire.Wood+(lays ? Campfire.Pit : 0);
            // All of it has to lie in one chest. One that is full of stones is no use, unless nothing is missing there.
            bool Holds(Site at,IInventory chest) => (FirewoodFree(at,chest)>=takes || Fits(chest,"firewood") && !(hearthWood>0 && at==Trunk)) &&
                (Kindles(chest) || chest.Count(s=>s.Empty)>(FirewoodFree(at,chest)>0 ? 0 : 1));
            var (at,_,store)=chests.OrderByDescending(c=>Holds(c.At,c.Chest)).ThenByDescending(c=>Math.Min(takes,FirewoodFree(c.At,c.Chest))).ThenByDescending(c=>Kindles(c.Chest)).First();
            int lacks=takes-FirewoodFree(at,store);
            if (lacks>0)
            {
                if (hearthWood>0 && at==Trunk) return false;
                return (logs>=Campfire.Spare || poor && logs>0) && Fits(store,"firewood") && Prepare(who,duty,owner,chests.Where(c=>c.At==at || FirewoodFree(c.At,c.Chest)>=0 && !(hearthWood>0 && c.At==Trunk)).Select(c=>(c.At,c.Chest)).OrderBy(c=>c.At!=at).ToArray(),"firewood",v,lacks,at);
            }
            if (!Kindles(store))
            {
                if (hearthWood>0 && at==Trunk || !Fits(store,"firestarter")) return false;
                if (chests.FirstOrDefault(c=>c.At!=at && Of(c.Chest,"firestarter")>0) is not { Chest: { } } other)
                    return Prepare(who,duty,owner,chests.Select(c=>(c.At,c.Chest)).OrderBy(c=>c.At!=at).ToArray(),"firestarter",v,1,at);
                who.StartErrand(duty,owner,new(other.At,at,other.Whose,new[] {new Parcel("game:firestarter",1,"firestarter")}));
                return true;
            }
            if (!poor) lit=Hour;
            return who.Light(duty,owner,at,fire,takes,store.Where(s=>!s.Empty && (Resident.Plain(s)=="firestarter" || Resident.Lit(s))).OrderBy(s=>!Resident.Lit(s)).First());
        }
    }

    internal sealed partial class Membership
    {
        // #860. Nobody works in their free hours. But when all of them are free before anybody has lit the fire, whoever likes to sit there most does it now.
        bool Kindle(Register v,Resident[] free,Resident[] people)
        {
            if (Hour<nextKindle && nextKindle-Hour<=1 || !Campfire.Due(Hour*24/Day,lit*24/Day) || Hearth(v)!=null || Rights(v) is not { } owner ||
                people.Any(r=>r.OpenOrder is { } o && (o.Makes is Campfire.Order || o.Carries?.Any(g=>g.Code is "game:firewood" or "game:firestarter")==true))) return false;
            nextKindle=Hour+.1;
            var chests=Pantries(v,owner);
            foreach (var who in free.OrderByDescending(p=>Pastime.Likes(p.Read("identity"),p.Nature.Traits.Select(t=>t.Code).ToArray(),p.Sheet?.Faith)["fire"]))
                if (v.Active(who.Read("identity"),Hour)?.Terms.Duty is { } duty && duty is not ("guard" or "home") && who.CannotStart(duty)==null && LightFire(v,who,duty,owner,chests)) return true;
            return false;
        }
    }

    public partial class Resident
    {
        internal bool Light(string duty,IPlayer owner,Site chest,BlockPos fire,int wood,ItemSlot light)
        {
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=fire,["store"]=Block(chest)},
                new[] {new Parcel("game:firewood",wood,"firewood"),new Parcel(SmithCode(light),1,Lit(light) ? "torch" : "firestarter")},null,Campfire.Order);
            return true;
        }

        // With what somebody carries. A firestarter wears, and a torch goes on burning.
        void Strike(ItemSlot[] bag)
        {
            if (bag.FirstOrDefault(s=>Plain(s)=="firestarter") is { } sticks) { sticks.Itemstack.Collectible.DamageItem(World,this,sticks,1); sticks.MarkDirty(); }
            else VerifyCook(bag.Any(Lit),"I have nothing to light the fire with");
        }

        // #892. In a village of a player nobody has put one there yet. The game takes grass and four pieces of firewood for it.
        BlockEntityFirepit LayFire(Execution a,ItemSlot wood,IPlayer owner)
        {
            if (OurVillage is not { Alone: false } || !HoldsChest(World,a.Site,owner) || wood==null || wood.StackSize<Campfire.Pit) return null;
            var map=World.BlockAccessor; var at=a.Site;
            Write("unsettled",a.Intent.Token);
            wood.TakeOut(Campfire.Pit); wood.MarkDirty(); Carrier().storeInv();
            foreach (var p in new[] {at,at.UpCopy()}) if (map.GetBlock(p).Id!=0) map.SetBlock(0,p); // Grass and flowers.
            map.SetBlock(World.GetBlock(new AssetLocation("game","firepit-cold")).Id,at);
            map.TriggerNeighbourBlockUpdate(at);
            World.Logger.Notification("Village: {0} makes a fireplace at {1}.",GetName(),Membership.DisplayLocation(World,at));
            return map.GetBlockEntity(at) as BlockEntityFirepit;
        }

        // True when it burns, or when it rains now. What is left goes home with them.
        bool Light(Execution a,SideJob b,IPlayer owner)
        {
            var pit=World.BlockAccessor.GetBlockEntity(a.Site) as BlockEntityFirepit ?? LayFire(a,Pockets(b.Pack,b.Job.Duty).FirstOrDefault(s=>Plain(s)=="firewood"),owner) ?? throw new InvalidOperationException("The fire is gone");
            var bag=Pockets(b.Pack,b.Job.Duty).ToArray(); var wood=bag.FirstOrDefault(s=>Plain(s)=="firewood");
            Write("activity","Lighting the fire");
            Write("ambient","");
            if (!pit.IsBurning && !(pit.fuelSlot.Empty && (wood==null || Wet(a.Site,HoursOf(60)))))
            {
                if (pit.fuelSlot.Empty)
                {
                    Write("unsettled",a.Intent.Token);
                    wood.TryPutInto(World,pit.fuelSlot,wood.StackSize);
                    pit.MarkDirty(true); wood.MarkDirty(); Carrier().storeInv(); KeepOrder(b.Job.Duty);
                }
                FirepitBurns(a,pit,60,()=>Strike(bag),false);
                return false;
            }
            b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
            return true;
        }
    }
}
