using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #477. Meat becomes food over the fire of the camp, the way a player does it: on the spit, with firewood below.
    internal sealed partial class Membership
    {
        // Where food lies: with what they find, and in the chests of the houses. When the first one is full of stones and earth, it goes into one of those.
        IEnumerable<Site> Kitchen(Register v) => Piles.Concat(Nobodys(v)).Distinct();
        Site Pantry(Register v,IPlayer owner) => Kitchen(v).Select(p=>(At:p,Free:ChestAt(p,owner)?.Count(s=>s.Empty) ?? 0)).Where(c=>c.Free>1).OrderBy(c=>c.Free<Tight).Select(c=>c.At).FirstOrDefault();

        // How much meat is on its way to be food: raw in the chests, over a fire, and in the pack of whoever brings or roasts it.
        int RawMeat(Register v,IPlayer owner,Resident[] people)
        {
            int Of(IEnumerable<ItemSlot> slots,bool done) => slots.Where(s=>!s.Empty && s.Itemstack.Collectible.Code.Path is var path && (Meat.Raw(path) || done && Meat.Roasted(path))).Sum(s=>s.StackSize);
            return Kitchen(v).Select(p=>ChestAt(p,owner)).Where(c=>c!=null).Sum(c=>Of(c,false)) + people.Sum(r=>Of(r.Carried,true)) +
                Hearths(v).Select(p=>Resident.Left(api.World,p)).Where(p=>p!=null).Sum(p=>Of(new[] {p.inputSlot,p.outputSlot},true));
        }

        // True when somebody went to roast it, or gets what it needs.
        bool RoastMeat(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            // One of them does all of it, so that not everybody runs for the same firewood or the same meat.
            if (duty is "builder" or "guard" || people.Any(r=>r.OpenOrder is { } o && (o.Makes is { } makes && (Meat.Roasted(makes) || makes is "firewood" or "firestarter") || o.Carries?.Any(g=>g.Code is "game:firewood" or "game:firestarter" || Meat.Raw(g.Code.Split(':')[^1]))==true))) return false;
            var chests=Kitchen(v).Select(p=>(At:p,Whose:Shelf.Common)).Concat(Timbers(v,owner).Select(t=>(At:t.At,Whose:t.Of.Name))).Append((At:Trunk,Whose:Shelf.House)).Where(c=>c.At!=null).DistinctBy(c=>c.At)
                .Select(c=>(c.At,c.Whose,Chest:ChestAt(c.At,owner))).Where(c=>c.Chest!=null).ToArray();
            int Of(IInventory chest,string code) => chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
            var (at,_,store)=chests.FirstOrDefault(c=>c.Chest.Any(s=>!s.Empty && Meat.Raw(Resident.Plain(s))));
            bool Forgotten() => Hearths(v).Any(p=>Resident.Left(api.World,p) is { } pit && !pit.IsBurning);
            if (store==null && !Forgotten() || FireFor(v,who,owner) is not { } fire) return false;
            // What somebody left over the fire is taken care of, too.
            string raw=store?.Where(s=>!s.Empty).Select(Resident.Plain).First(Meat.Raw); double burns=Resident.Burns(api.World,"firewood");
            if (store==null) { at=Pantry(v,owner); if (at==null) return false; store=ChestAt(at,owner); }
            int count=raw==null ? 0 : Math.Min(Meat.Batch,Of(store,raw)), wood=Meat.Wood(Math.Max(1,count),burns);
            // Wood and something to light it with lie in the same chest, or somebody brings them there first, or makes them.
            foreach (var (code,need) in new[] {("firewood",wood),("firestarter",1)})
            {
                int lacks=need-Of(store,code);
                if (lacks<=0 || code=="firestarter" && store.Any(Resident.Lit)) continue;
                if (Fits(store,code))
                {
                    if (chests.Where(c=>c.At!=at).OrderByDescending(c=>Of(c.Chest,code)).FirstOrDefault() is { Chest: { } } other && Of(other.Chest,code) is >0 and var there)
                    {
                        who.StartErrand(duty,owner,new(other.At,at,other.Whose,new[] {new Parcel("game:"+code,Math.Min(lacks,there),code)}));
                        return true;
                    }
                    if (Prepare(who,duty,owner,chests.Select(c=>(c.At,c.Chest)).OrderBy(c=>c.At!=at).ToArray(),code,v,lacks,at)) return true;
                }
                // No room for it beside the meat. Then the meat goes where there is some.
                else if (raw!=null && Pantry(v,owner) is { } other && other!=at && ChestAt(other,owner).Count(s=>s.Empty)>=Tight)
                {
                    who.StartErrand(duty,owner,new(at,other,chests.First(c=>c.At==at).Whose,new[] {new Parcel("game:"+raw,Of(store,raw),"raw meat")}));
                    return true;
                }
                // With less wood there is less meat at one time.
                if (code=="firestarter" || (count=Math.Min(count,Meat.Pieces(Of(store,code),burns)))<1) return false;
                wood=Meat.Wood(count,burns);
            }
            return who.Roast(duty,owner,at,fire,raw,count,wood,store.Where(s=>!s.Empty && (Resident.Plain(s)=="firestarter" || Resident.Lit(s))).OrderBy(s=>!Resident.Lit(s)).First());
        }

        // The fires of the camp itself. A visitor may have one next to it, and that one is theirs.
        IEnumerable<BlockPos> Hearths(Register v) => SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is BlockEntityFirepit && Grounds(s.At) && !KeptOut(Place(s.At))).Select(s=>s.At)
            .OrderBy(p=>p.DistanceSqTo(v.Centre.X,v.Centre.Y,v.Centre.Z));

        // The one in the middle first, and one with something in it before that. Not where a cook is at work.
        BlockPos FireFor(Register v,Resident who,IPlayer owner)
        {
            var others=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive).ToArray(); var can=Reach(who,owner,v.Centre);
            return Hearths(v).OrderBy(p=>Resident.Left(api.World,p)==null).FirstOrDefault(p=>Resident.Hearth(api.World,p) && !others.Any(r=>r.Uses(Place(p))) && who.MayHandle(p,owner) && can(Place(p)) && who.StaysDry(p));
        }
    }

    public partial class Resident
    {
        internal static double Burns(IWorldAccessor world,string code) => world.GetItem(new AssetLocation("game",code)) is { } item ? item.CombustibleProps?.BurnDuration ?? 24 : 24;
        internal static bool Lit(ItemSlot s) => !s.Empty && s.Itemstack.Collectible.Code is { Domain: "game" } code && code.Path.StartsWith("torch-basic-lit",StringComparison.Ordinal);
        // Built, and with nothing in it but meat, or cold.
        internal static bool Hearth(IWorldAccessor world,BlockPos at) => world.BlockAccessor.GetBlockEntity(at) is BlockEntityFirepit pit && pit.Inventory is InventorySmelting && !world.BlockAccessor.GetBlock(at).Code.Path.StartsWith("firepit-construct",StringComparison.Ordinal) &&
            pit.Inventory.All(s=>s.Empty || Food(s) || Rotten(s) || s==pit.fuelSlot);
        // Something that was over the fire is still in there.
        internal static BlockEntityFirepit Left(IWorldAccessor world,BlockPos at) => Hearth(world,at) && world.BlockAccessor.GetBlockEntity(at) is BlockEntityFirepit pit && !(pit.inputSlot.Empty && pit.outputSlot.Empty) ? pit : null;
        static bool Rotten(ItemSlot s) => Plain(s)=="rot";
        static bool Food(ItemSlot s) => !s.Empty && s.Itemstack.Collectible.Code.Path is var path && (Meat.Raw(path) || Meat.Roasted(path));
        internal IEnumerable<ItemSlot> Carried => Carrier()?.Inventory ?? Enumerable.Empty<ItemSlot>();
        internal bool StaysDry(BlockPos fire) => !Wet(fire,HoursOf(300));

        internal bool Roast(string duty,IPlayer owner,Site chest,BlockPos fire,string raw,int count,int wood,ItemSlot light)
        {
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=fire,["store"]=Block(chest)},
                new[] {new Parcel("game:"+raw,count,raw==null ? "meat" : Thing(NameOf(raw))),new Parcel("game:firewood",wood,"firewood"),new Parcel(SmithCode(light),1,Lit(light) ? "torch" : "firestarter")}.Where(g=>g.Count>0).ToArray(),null,Meat.Over(raw ?? "redmeat-raw"));
            return true;
        }

        // True when nothing is left to do at the fire, and the meat is in their pack.
        bool Roast(Execution a,SideJob b,IPlayer owner)
        {
            var pit=World.BlockAccessor.GetBlockEntity(a.Site) as BlockEntityFirepit ?? throw new InvalidOperationException("The fire is gone");
            var pockets=Pockets(b.Pack,b.Job.Duty).ToArray();
            ItemSlot Mine(System.Func<ItemSlot,bool> what) => pockets.FirstOrDefault(s=>!s.Empty && what(s));
            void Kindle()
            {
                if (Mine(s=>Plain(s)=="firestarter") is { } sticks) { sticks.Itemstack.Collectible.DamageItem(World,this,sticks,1); sticks.MarkDirty(); }
                else VerifyCook(Mine(Lit)!=null,"I have nothing to light the fire with");
            }
            void Done() { pit.MarkDirty(true); foreach (var s in pockets) s.MarkDirty(); Carrier().storeInv(); KeepOrder(b.Job.Duty); }
            Write("activity",Mine(s=>Meat.Raw(Plain(s))) is { } next ? "Roasting "+Meat.Kind(Plain(next)) : "Roasting meat");
            Write("ambient","");
            bool Smoulders() => pit.IsBurning || pit.IsSmoldering && !pit.fuelSlot.Empty;
            void Take(ItemSlot from)
            {
                foreach (var to in pockets.Where(s=>!s.Empty && s.CanTakeFrom(from)).Concat(pockets.Where(s=>s.Empty)).ToArray()) if (!from.Empty) from.TryPutInto(World,to,from.StackSize);
                VerifyCook(from.Empty,"My pack is full");
            }
            // What was good when they took it may have spoiled since, when the players slept through a night.
            foreach (var s in pockets.Where(s=>!s.Empty).ToArray()) s.Itemstack.Collectible.UpdateAndGetTransitionStates(World,s);
            foreach (var bad in new[] {pit.inputSlot,pit.outputSlot}.Where(Rotten)) { bad.Itemstack=null; pit.MarkDirty(true); } // Nobody wants that.
            var raw=Mine(s=>Meat.Raw(Plain(s))); var wood=Mine(s=>Plain(s)=="firewood"); bool fuel=!pit.fuelSlot.Empty || wood!=null;
            // What is done comes off the spit when all of it is, or when there is nothing more to burn.
            if (Food(pit.outputSlot) && (pit.inputSlot.Empty || Food(pit.inputSlot) && Meat.Raw(Plain(pit.inputSlot)) && Plain(pit.outputSlot)!=Meat.Over(Plain(pit.inputSlot))) || !Smoulders() && !fuel && (Food(pit.outputSlot) || Food(pit.inputSlot)))
            {
                Write("unsettled",a.Intent.Token);
                foreach (var from in (fuel || Smoulders() ? new[] {pit.outputSlot} : new[] {pit.outputSlot,pit.inputSlot}).Where(Food).ToArray()) Take(from);
                Done();
                return false;
            }
            // The next pieces go up, also over a fire that burns already.
            if (pit.inputSlot.Empty && raw!=null && (fuel || Smoulders()))
            {
                if (!Smoulders() && !Dry(a,a.Site,HoursOf(240))) return false;
                Write("unsettled",a.Intent.Token);
                raw.TryPutInto(World,pit.inputSlot,raw.StackSize);
                if (!Rotten(pit.inputSlot)) VerifyCook(pit.canSmeltInput(),$"Over a fire {Plain(pit.inputSlot)} does not get done");
                Done();
            }
            if (!pit.inputSlot.Empty)
            {
                if (wood!=null && (pit.fuelSlot.Empty || pit.fuelSlot.CanTakeFrom(wood)))
                {
                    Write("unsettled",a.Intent.Token);
                    wood.TryPutInto(World,pit.fuelSlot,wood.StackSize);
                    Done();
                }
                FirepitBurns(a,pit,60,Kindle,Food(pit.outputSlot));
                return false;
            }
            // Nothing is left at the fire.
            b.Goods=pockets.Where(s=>!s.Empty).GroupBy(SmithCode).OrderByDescending(g=>Meat.Roasted(g.Key["game:".Length..])).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
            VerifyCook(b.Goods.Length>0,"There is nothing to bring home");
            return true;
        }
    }
}
