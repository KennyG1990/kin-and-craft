using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    // #639, #897. A smith who acts by themselves forges the tool that nobody has any more, out of copper that the others brought home and charcoal from the
    // wood cutter. In a village of a player that comes on top of the stock that the player wants, unless they want nothing from the smith.
    internal sealed partial class Membership
    {
        internal const string Smithy="smithy";
        (double Until,Forging Next) forging;

        // Explicit orders bypass this automatic selection in Resident.Needs.
        internal Forging Forges
        {
            get
            {
                if (Read() is not { } v || Rights(v) is not { } self) return null;
                if (!Alone && (CreativeConstruction || StockLevel.Wanted(v.Wanted,Usual,"smith")==0)) return null;
                if (!Alone && FirstSaw(v,self) is { } saw) return saw;
                if (Hour<forging.Until && forging.Until-Hour<=.1) return forging.Next;
                // While somebody looks into a chest nobody knows what is in there.
                var chests=Stocks(v).Where(p=>api.World.BlockAccessor.GetBlock(Block(p)).FirstCodePart()=="chest").Select(p=>ChestAt(p,self)).ToArray();
                if (chests.Contains(null)) return null;
                var tools=chests.SelectMany(c=>c)
                    .Concat(api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && Ours(r)).SelectMany(r=>r.Carries())).Where(s=>!s.Empty && s.Itemstack.Collectible.Tool!=null).ToArray();
                forging=(Hour+.1,Forging.Next(code=>tools.Where(s=>Resident.Plain(s)==code).Select(s=>s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)).DefaultIfEmpty(0).Max()));
                return forging.Next;
            }
        }
        // Every chest where they keep something.
        IEnumerable<Site> Stocks(Register v) => Kitchen(v).Append(Trunk).Concat((v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values)).Where(p=>p!=null).Distinct();
        // Enough copper for a tool lies there, or a smith can do nothing.
        bool HasCopper(Register v,IPlayer self) => Stocks(v).Select(p=>ChestAt(p,self)).Where(c=>c!=null)
            .SelectMany(c=>c).Where(Resident.Cupric).GroupBy(Resident.Plain).Any(g=>g.Sum(s=>s.StackSize)>=Forging.Copper);

        // True consumes this work check, including a wait for a competing withdrawal.
        bool ForForge(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (duty!="smith" || Forges is not { } next || home?.Places.GetValueOrDefault("yard") is not { } yard || home.Places.GetValueOrDefault("bench") is not { } bench || Looking(home)) return false;
            if (ChestAt(yard,owner) is not { } coals || ChestAt(bench,owner) is not { } tools || who.FreePockets(duty)==0) return false;
            if (!HasCopper(v,owner)) return false; // #671. Nothing else is of any use without it.
            var others=Others(v,who,owner,yard,bench);
            bool Get(Site to,IInventory chest,System.Func<ItemSlot,bool> what,int count,string code) => Supply(v,who,duty,owner,others,to,chest,what,count,code);
            bool Is(ItemSlot s,string code) => Resident.Plain(s)==code;
            bool Good(ItemSlot s,string code,int uses) => Is(s,code) && s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)>uses;
            var copper=PlanCopper(who,others,yard,coals);
            // Falling through to StartOrder would let TradePlaces select the
            // reserved stack. Yield this turn without issuing a new order.
            if (copper.Wait) return true;
            if (!copper.Ready && copper.Trip==null) return false;
            if (Get(bench,tools,s=>Good(s,Forging.All[0].Tool,next.Uses),1,"")) return true;
            if (copper.Trip!=null)
            {
                who.StartErrand(duty,owner,copper.Trip);
                return true;
            }
            bool equipped=who.HasKit;
            return Supply(v,who,duty,owner,NoFire(v,duty,others),yard,coals,s=>Is(s,Coal.Good),10,"") ||
                !equipped && (Get(yard,coals,s=>Is(s,"tongs"),1,"") || Get(yard,coals,s=>Is(s,"crucible-blue-fired"),1,"") || Get(yard,coals,s=>Good(s,"firestarter",2),1,"firestarter")) ||
                Get(yard,coals,s=>Is(s,"firewood"),1,"firewood") || Get(bench,tools,s=>Is(s,"stick"),1,"stick");
        }

        // #303. Reuse a cooled charge before opening another batch of nuggets.
        // Only Others supplies the accessible chests. The ordinary errand still
        // checks access and the actual contents again at pickup and delivery.
        (bool Ready,Errand Trip,bool Wait) PlanCopper(Resident who,(Site At,IInventory Chest)[] others,Site yard,IInventory chest)
        {
            var peers=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive).ToArray();
            if (peers.Any(r=>r.Uses(yard))) return (false,null,true);
            var stores=others.Select(c=>new Shelf(c.At,c.At==Trunk ? Shelf.House : Shelf.Common,
                Resident.Contents(c.Chest.Where(Resident.Cupric)))).ToArray();
            return CopperTrip(yard,Resident.Contents(chest),stores,(at,code)=>peers.Sum(r=>r.Promised(at,code)));
        }

        internal static (bool Ready,Errand Trip,bool Wait) CopperTrip(Site yard,Stock[] here,Shelf[] stores,System.Func<Site,string,int> promised)
        {
            // A fetch origin is absent from HeldPlaces. Both kinds must be
            // checked here because the final shop selection is independent.
            const string bits="game:metalbit-copper", nuggets="game:nugget-nativecopper";
            if (promised(yard,bits)>0 || promised(yard,nuggets)>0) return (false,null,true);
            foreach (string code in new[]{bits,nuggets})
            {
                // Carry fills the largest matching stack first. Two small piles in
                // the yard do not count as one charge in TradePlaces.Slots.
                bool Matches(Stock s)=>s.Code==code && s.Holds==null && s.Count>0;
                var stack=here.Where(Matches).DefaultIfEmpty().MaxBy(s=>s.Count);
                int need=Forging.Copper-stack.Count;
                if (need<=0) return (true,null,false);
                if (stack.Count==0 ? !here.Any(s=>s.Code==null) : stack.Room<need) continue;

                // Take one trip at a time only if the entire remainder is available.
                var piles=stores.Where(s=>s.At!=yard).DistinctBy(s=>s.At)
                    .Select(s=>(Store:s,Free:Math.Max(0,s.Goods.Where(Matches).Sum(g=>g.Count)-promised(s.At,code))))
                    .OrderByDescending(p=>p.Free).ToArray();
                if (piles.Sum(p=>p.Free)<need) continue;
                var (source,available)=piles[0];
                string name=code==bits ? "copper bit" : "copper nuggets";
                return (false,new Errand(source.At,yard,source.Owner,new[]{new Parcel(code,Math.Min(available,need),name)}),false);
            }
            return default;
        }

        // #671. The charcoal of somebody else who works with fire is not for them. Otherwise the two would carry it back and forth.
        (Site At,IInventory Chest)[] NoFire(Register v,string duty,(Site At,IInventory Chest)[] chests) => chests.Where(c=>v.Workplaces?.Any(w=>w.Duty!=duty && w.Duty is "smith" or "glass" && w.Places.ContainsValue(c.At) && v.Active(w.Person,Hour)!=null)!=true).ToArray();

        // The other chests that they get to.
        (Site At,IInventory Chest)[] Others(Register v,Resident who,IPlayer owner,params Site[] but)
        {
            var can=Reach(who,owner,v.Centre);
            return Stocks(v).Where(p=>!but.Contains(p) && can(p)).Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
        }
        // They bring something from another chest, or make it. Each kind has to lie in one stack. Count: how much of it has to be there. Code: what
        // they can make for it, "" when nobody makes it, and null when less than that is no use.
        bool Supply(Register v,Resident who,string duty,IPlayer owner,(Site At,IInventory Chest)[] others,Site to,IInventory chest,System.Func<ItemSlot,bool> what,int count,string code)
        {
            if (chest.Where(s=>!s.Empty && what(s)).Select(s=>s.StackSize).DefaultIfEmpty(0).Max()>=count) return false;
            foreach (var (at,other) in others.OrderByDescending(c=>c.Chest.Where(s=>!s.Empty && what(s)).Sum(s=>s.StackSize)))
            {
                if (other.Where(s=>!s.Empty && what(s)).GroupBy(Resident.Plain).OrderByDescending(g=>g.Sum(s=>s.StackSize)).FirstOrDefault() is not { } lies || !Fits(chest,lies.Key)) break;
                int avail=lies.Sum(s=>s.StackSize);
                if (at==Trunk && lies.Key=="firewood") avail=CampTools.FreeFirewood(avail,HearthFirewood(v),true);
                if (avail<=0) continue;
                int has=chest.Where(s=>!s.Empty && Resident.Plain(s)==lies.Key).Sum(s=>s.StackSize), some=Math.Min(avail,Math.Max(1,count-has));
                if (code==null && has+some<count) return false; // Of copper there has to be enough of one kind.
                who.StartErrand(duty,owner,new(at,to,at==Trunk ? Shelf.House : Shelf.Common,new[] {new Parcel(Codes.Full(lies.Key),some,lies.First().Itemstack.GetName().ToLowerInvariant())}));
                return true;
            }
            return code!=null && Handwork.Of(code)!=null && Fits(chest,code) && Prepare(who,duty,owner,others.Select(c=>(c.At,c.Chest)).ToArray(),code,v,count,to);
        }
    }

    public partial class Resident
    {
        internal static bool Cupric(ItemSlot slot) => Plain(slot) is Nuggets or Bits;
        internal IEnumerable<ItemSlot> Carries() => Carrier()?.Inventory ?? Enumerable.Empty<ItemSlot>();
        internal bool HasKit => Carrier()?.Inventory is {Count:>3} pack && !pack[3].Empty; // They carry it from one order to the next.
    }
}
