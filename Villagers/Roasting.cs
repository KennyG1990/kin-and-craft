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
        IEnumerable<Site> Kitchen(Register v) => Piles.Concat(Nobodys(v)).Concat(Larders(v)).Distinct();
        Site Pantry(Register v,IPlayer owner) => Kitchen(v).Select(p=>(At:p,Free:ChestAt(p,owner)?.Count(s=>s.Empty) ?? 0)).Where(c=>c.Free>1).OrderBy(c=>c.Free<Tight).ThenBy(c=>ForFood(c.At)).Select(c=>c.At).FirstOrDefault();
        // #570. Food keeps longest in a cellar. Then comes a pantry, then the room with the fire, then a chest outside. Beside a bed it goes last.
        int ForFood(Site p)
        {
            var at=new Cell(p.X,p.Y,p.Z);
            if (Map.Buildings.SelectMany(b=>b.Rooms).FirstOrDefault(r=>r.Shape?.Things.Any(t=>t.At==at)==true) is not { } room) return 3;
            return room.Is("cellar") ? 0 : room.Is("storeroom") ? 1 : room.Shape.Count("fire")>0 ? 2 : room.Shape.Count("bed")>0 ? 4 : 3;
        }

        // How much meat is on its way to be food: raw in the chests, over a fire, and in the pack of whoever brings or roasts it.
        int RawMeat(Register v,IPlayer owner,Resident[] people)
        {
            int Of(IEnumerable<ItemSlot> slots,bool done) => slots.Where(s=>!s.Empty && s.Itemstack.Collectible.Code.Path is var path && (Meat.Raw(path) || done && Meat.Roasted(path))).Sum(s=>(int)Math.Ceiling(s.StackSize*Meat.Worth(s.Itemstack.Collectible.Code.Path)/Meat.Each));
            return Kitchen(v).Select(p=>ChestAt(p,owner)).Where(c=>c!=null).Sum(c=>Of(c,false)) + people.Sum(r=>Of(r.Carried,true)) +
                Hearths(v).Select(p=>Resident.Left(api.World,p)).Where(p=>p!=null).Sum(p=>Of(p.Inventory,true));
        }

        // #657. Every unfinished building with an unplaced firepit keeps its hearth firewood protected across meat, stew, campfire, and porridge.
        internal int HearthFirewood(Register v) =>
            4 * (v?.Buildings ?? Array.Empty<Building>())
                .Where(b => !b.Done && !b.Room && !b.Quit && !b.Razes)
                .Sum(b => Standing(b) is not { } plan ? 0 : api?.World != null
                    ? Resident.Missing(api.World, b, plan).Count(p => p.Role == "firepit")
                    : plan.Pieces.Count(p => p.Role == "firepit"));

        // Those of these chests that are there, with what lies in them.
        (Site At,string Whose,IInventory Chest)[] Opened(IPlayer owner,IEnumerable<(Site At,string Whose)> places) => places.Where(c=>c.At!=null).DistinctBy(c=>c.At).Select(c=>(c.At,c.Whose,Chest:ChestAt(c.At,owner))).Where(c=>c.Chest!=null).ToArray();
        (Site At,string Whose,IInventory Chest)[] Pantries(Register v,IPlayer owner) =>
            Opened(owner,Kitchen(v).Select(p=>(At:p,Whose:Shelf.Common)).Concat(Timbers(v,owner).Select(t=>(At:t.At,Whose:t.Of.Name))).Append((At:Trunk,Whose:Shelf.House)));

        // True when somebody went to roast it, or gets what it needs.
        bool RoastMeat(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            // One of them does all of it, so that not everybody runs for the same firewood or the same meat.
            // #837. The builder only does it when nobody else can.
            if (duty is "builder" or "guard" && !Netting.Goes(duty,Hands(people)) || people.Any(r=>r.OpenOrder is { } o && (o.Makes is { } makes && (Meat.Roasted(makes) || Stew.Cooks(makes) || makes is Campfire.Order or "firewood" or "firestarter") ||
                o.Carries?.Any(g=>g.Code is "game:firewood" or "game:firestarter" || g.Code.Split(':')[^1] is var path && (Meat.Raw(path) || Stew.Grain(path) || Stew.Pot(path) || Stew.Full(path) || Stew.Bowl(path)))==true))) return false;
            var chests=Pantries(v,owner);
            // The potter keeps what they have made in a chest of their own, and works out of it. So nobody takes anything else from there.
            var shelves=chests.Concat(Opened(owner,(v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty is "potter" or "cook").SelectMany(w=>w.Places.Where(p=>p.Key is "store" or "supply").Select(p=>(At:p.Value,Whose:w.Name))))).DistinctBy(c=>c.At).ToArray();
            int Of(IInventory chest,string code) => chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
            if (shelves.Any(c=>c.Chest.Any(s=>!s.Empty && (Stew.Full(Resident.Plain(s)) || Meat.Raw(Resident.Plain(s))))))
            {
                // From a chest that they cannot walk to nobody gets anything.
                var can=Reach(who,owner,v.Centre);
                (chests,shelves)=(chests.Where(c=>can(c.At)).ToArray(),shelves.Where(c=>can(c.At)).ToArray());
                if (SetTable(v,who,duty,owner,shelves,Eaters(v).Length)) return true;
            }
            var (at,_,store)=chests.FirstOrDefault(c=>c.Chest.Any(s=>!s.Empty && Meat.Raw(Resident.Plain(s))));
            bool Forgotten() => Hearths(v).Any(p=>Resident.Left(api.World,p) is { } pit && !pit.IsBurning);
            bool forgotten=Forgotten();
            // #620. Without meat they make a porridge, when they have grain, a pot that nobody eats from just now, and bowls.
            if (store==null && !forgotten && Porridge(v,who,duty,owner,people,chests,shelves) is { } mash)
            {
                if (mash) return true;
                return LightFire(v,who,duty,owner,chests);
            }
            if (store==null && !forgotten) { waited=-1; return LightFire(v,who,duty,owner,chests); }
            if (FireFor(v,who,owner) is not { } fire) return LightFire(v,who,duty,owner,chests,true); // #907
            if (CookComes(who,duty,people)) return false;
            // What somebody left over the fire is taken care of, too. A pot needs more pockets than a smith has.
            if (who.FreePockets(duty)<=4 && api.World.BlockAccessor.GetBlockEntity(fire) is BlockEntityFirepit { Inventory: { } hot } && hot.Any(s=>!s.Empty && (Stew.Pot(Resident.Plain(s)) || Stew.Full(Resident.Plain(s))))) return false;
            string raw=store?.Where(s=>!s.Empty).Select(Resident.Plain).First(Meat.Raw); double burns=Resident.Burns(api.World,"firewood");
            if (store==null) { at=Pantry(v,owner); if (at==null) return false; store=ChestAt(at,owner); }
            // #483. A stew, when there is a pot, and a bowl to eat from.
            int servings=raw!=null && Stew.Takes(raw) && who.FreePockets(duty)>4 && Resident.Left(api.World,fire)==null ? Stew.Servings(Eaters(v).Length,Of(store,raw)) : 0; string beside=null;
            // Pot, bowls, wood and something to light it with lie beside the meat. Where they have no room the meat goes elsewhere first, and not after half of it is there.
            if (raw!=null)
            {
                bool Lies(IInventory chest,System.Func<string,bool> what) => chest.Any(s=>!s.Empty && what(Resident.Plain(s) ?? ""));
                int room=(Of(store,"firewood")==0 ? 1 : 0)+(Of(store,"firestarter")==0 && !store.Any(Resident.Lit) ? 1 : 0)+
                    (servings>0 && shelves.Any(c=>Lies(c.Chest,Stew.Pot)) && shelves.Any(c=>Lies(c.Chest,Stew.Bowl)) ? (Lies(store,Stew.Pot) ? 0 : 1)+(Lies(store,Stew.Bowl) ? 0 : 1) : 0);
                if (store.Count(s=>s.Empty)<room && Pantry(v,owner) is { } roomy && roomy!=at && chests.Any(c=>c.At==roomy) && ChestAt(roomy,owner).Count(s=>s.Empty)>=Tight)
                {
                    var with=store.Where(s=>!s.Empty && Stew.Beside(Resident.Plain(s)) && Resident.Wholesome(s.Itemstack.Collectible)).Select(Resident.Plain).OrderByDescending(m=>Of(store,m)).FirstOrDefault();
                    who.StartErrand(duty,owner,new(at,roomy,chests.First(c=>c.At==at).Whose,new[] {new Parcel("game:"+raw,Of(store,raw),"raw meat"),new Parcel("game:"+with,with==null ? 0 : Math.Min(Stew.Most,Of(store,with)),with==null ? "" : who.NameOf(with).ToLowerInvariant())}.Where(g=>g.Count>0).ToArray()));
                    return true;
                }
            }
            if (servings>0)
            {
                if (Dishes(who,duty,owner,at,store,shelves,Eaters(v).Length) is not { } going) servings=0;
                else if (going) return true;
                else beside=store.Where(s=>!s.Empty && Stew.Beside(Resident.Plain(s)) && Resident.Wholesome(s.Itemstack.Collectible)).Select(Resident.Plain).FirstOrDefault(m=>Of(store,m)>=servings);
            }
            int count=raw==null ? 0 : Math.Min(Meat.Batch,Of(store,raw)), wood=servings>0 ? Stew.Wood(servings,beside!=null,burns) : Meat.Wood(Math.Max(1,count),burns);
            // #628, #657. The wood for the hearths of all unfinished houses stays with the building materials.
            int hearths=HearthFirewood(v);
            int Free(Site at,IInventory chest,string code) => CampTools.FreeFirewood(Of(chest,code),hearths,code=="firewood" && at==Trunk);
            // Wood and something to light it with lie in the same chest, or somebody brings them there first, or makes them.
            foreach (var (code,need) in new[] {("firewood",wood),("firestarter",1)})
            {
                int lacks=need-Free(at,store,code);
                if (lacks<=0 || code=="firestarter" && store.Any(Resident.Lit)) continue;
                if (Fits(store,code))
                {
                    if (chests.Where(c=>c.At!=at).OrderByDescending(c=>Free(c.At,c.Chest,code)).FirstOrDefault() is { Chest: { } } other && Free(other.At,other.Chest,code) is >0 and var there)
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
                // With less wood there is less meat at one time, and no stew.
                servings=0;
                if (code=="firestarter" || (count=Math.Min(count,Meat.Pieces(Free(at,store,code),burns)))<1) return false;
                wood=Meat.Wood(count,burns);
            }
            var light=store.Where(s=>!s.Empty && (Resident.Plain(s)=="firestarter" || Resident.Lit(s))).OrderBy(s=>!Resident.Lit(s)).First();
            return servings>0 ? who.Simmer(duty,owner,at,fire,store,raw,servings,beside,wood,light) : who.Roast(duty,owner,at,fire,raw,count,wood,light);
        }

        // #628. Kept as alias to HearthFirewood (#657).
        int HearthWood(Register v) => HearthFirewood(v);

        // How much more the grain in the chests is worth than it is raw, when they can cook it.
        double Cooked(Register v,IPlayer owner) => LacksPot || !HasBowls(v) ? 0 :
            Kitchen(v).Select(p=>ChestAt(p,owner)).Where(c=>c!=null).SelectMany(c=>c).Where(s=>!s.Empty && Stew.Grain(Resident.Plain(s))).Sum(s=>s.StackSize*Math.Max(0,InMeal(Resident.Plain(s))-Resident.Satiety(api.World,s,out _)));

        double InMeal(string goods) => api.World.GetItem(new AssetLocation("game",goods))?.Attributes?["nutritionPropsWhenInMeal"]?["satiety"].AsDouble() ?? 0;

        // Null when there is nothing for it, true when somebody went to cook or gets what it needs, and false when it does not work now.
        bool? Porridge(Register v,Resident who,string duty,IPlayer owner,Resident[] people,(Site At,string Whose,IInventory Chest)[] chests,(Site At,string Whose,IInventory Chest)[] shelves)
        {
            int Of(IInventory chest,string code) => chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
            bool Any(System.Func<string,bool> what) => shelves.Any(c=>c.Chest.Any(s=>!s.Empty && what(Resident.Plain(s) ?? "")));
            int eaters=Eaters(v).Length;
            var best=chests.SelectMany(c=>c.Chest.Where(s=>!s.Empty && Stew.Grain(Resident.Plain(s))).Select(Resident.Plain).Distinct().Select(g=>(c.At,c.Chest,Grain:g,Each:2*InMeal(g))).Select(g=>(g.At,g.Chest,g.Grain,g.Each,Servings:g.Each>0 ? Stew.Servings(eaters,Of(g.Chest,g.Grain),g.Each) : 0)))
                .Where(g=>Stew.Enough(eaters,g.Servings,g.Each)).OrderByDescending(g=>g.Servings*g.Each).ThenByDescending(g=>g.Chest.Any(s=>Stew.Pot(Resident.Plain(s)))).ThenByDescending(g=>g.At==Pantry(v,owner)).FirstOrDefault();
            if (best.Chest==null || Any(Stew.Full) || !Any(Stew.Pot) || !Any(Stew.Bowl)) return null;
            if (CookComes(who,duty,people) || who.FreePockets(duty)<=4 || FireFor(v,who,owner) is not { } fire || Resident.Left(api.World,fire)!=null || !Reach(who,owner,v.Centre)(best.At)) return false;
            var (at,store,grain,_,servings)=best;
            // All of it has to lie beside the grain. Where there is no room for that the grain goes elsewhere first.
            int dishes=(store.Any(s=>Stew.Pot(Resident.Plain(s))) ? 0 : 1)+(store.Any(s=>!s.Empty && Stew.Bowl(Resident.Plain(s))) ? 0 : 1);
            int room=(Of(store,"firewood")==0 ? 1 : 0)+(Of(store,"firestarter")==0 && !store.Any(Resident.Lit) ? 1 : 0)+dishes;
            if (dishes>0) room=Math.Max(room,dishes+1); // One stays free.
            if (store.Count(s=>s.Empty)<room)
            {
                if (Pantry(v,owner) is not { } roomy || roomy==at || !chests.Any(c=>c.At==roomy) || ChestAt(roomy,owner).Count(s=>s.Empty)<=room) return false;
                who.StartErrand(duty,owner,new(at,roomy,chests.First(c=>c.At==at).Whose,new[] {new Parcel("game:"+grain,Math.Min(2*Stew.Most,Of(store,grain)),"grain")}));
                return true;
            }
            if (Dishes(who,duty,owner,at,store,shelves,eaters) is not { } going) return false;
            if (going) return true;
            string beside=store.Where(s=>!s.Empty && Stew.Beside(Resident.Plain(s)) && Resident.Wholesome(s.Itemstack.Collectible)).Select(Resident.Plain).FirstOrDefault(m=>Of(store,m)>=servings);
            int wood=Stew.Wood(servings,beside!=null,Resident.Burns(api.World,"firewood")), hearths=HearthFirewood(v);
            int Free(Site place,IInventory chest,string code) => CampTools.FreeFirewood(Of(chest,code),hearths,code=="firewood" && place==Trunk);
            foreach (var (code,need) in new[] {("firewood",wood),("firestarter",1)})
            {
                int lacks=need-Free(at,store,code);
                if (lacks<=0 || code=="firestarter" && store.Any(Resident.Lit)) continue;
                if (!Fits(store,code)) return false;
                if (chests.Where(c=>c.At!=at).OrderByDescending(c=>Free(c.At,c.Chest,code)).FirstOrDefault() is { Chest: { } } other && Free(other.At,other.Chest,code) is >0 and var there)
                {
                    who.StartErrand(duty,owner,new(other.At,at,other.Whose,new[] {new Parcel("game:"+code,Math.Min(lacks,there),code)}));
                    return true;
                }
                return Prepare(who,duty,owner,chests.Select(c=>(c.At,c.Chest)).OrderBy(c=>c.At!=at).ToArray(),code,v,lacks,at);
            }
            return who.Simmer(duty,owner,at,fire,store,grain,servings,beside,wood,store.Where(s=>!s.Empty && (Resident.Plain(s)=="firestarter" || Resident.Lit(s))).OrderBy(s=>!Resident.Lit(s)).First());
        }

        // The fires of the camp itself. A visitor may have one next to it, and that one is theirs.
        IEnumerable<BlockPos> Hearths(Register v) => SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is BlockEntityFirepit && Grounds(s.At) && !KeptOut(Place(s.At))).Select(s=>s.At)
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
            pit.Inventory.All(s=>s.Empty || Food(s) || Rotten(s) || s==pit.fuelSlot || Stew.Pot(Plain(s)) || Stew.Full(Plain(s)) || Stew.Beside(Plain(s)) || Stew.Grain(Plain(s)));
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
            void Kindle() => Strike(pockets);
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
            foreach (var bad in pit.Inventory.Where(Rotten).ToArray()) { bad.Itemstack=null; pit.MarkDirty(true); } // Nobody wants that.
            // #483. A pot goes over the fire with everything in it, and comes off when it is done. So does one that somebody else has left there.
            var kettle=Mine(s=>Stew.Pot(Plain(s))); bool hangs=Stew.Pot(Plain(pit.inputSlot)), served=Stew.Full(Plain(pit.outputSlot));
            if (kettle!=null || hangs || served)
            {
                Write("activity",b.Makes==Stew.Porridge ? "Cooking porridge" : "Cooking a stew");
                var logs=Mine(s=>Plain(s)=="firewood");
                if (served || hangs && !pit.canSmeltInput())
                {
                    Write("unsettled",a.Intent.Token);
                    // The pot last. Without it the game throws what is in it onto the ground.
                    foreach (var from in pit.Inventory.Where(s=>!s.Empty && s!=pit.fuelSlot).OrderBy(s=>s==pit.inputSlot).ToArray()) Take(from);
                    Done();
                    return false;
                }
                if (hangs)
                {
                    if (logs!=null && (pit.fuelSlot.Empty || pit.fuelSlot.CanTakeFrom(logs)))
                    {
                        Write("unsettled",a.Intent.Token);
                        logs.TryPutInto(World,pit.fuelSlot,logs.StackSize);
                        Done();
                    }
                    FirepitBurns(a,pit,60,Kindle,b.Hung);
                    b.Hung|=pit.IsBurning;
                    return false;
                }
                if (Mine(s=>Stew.Takes(Plain(s))) is { StackSize: >1 } meat && pit.inputSlot.Empty && pit.outputSlot.Empty && (logs!=null || Smoulders()))
                {
                    if (!Smoulders() && !Dry(a,a.Site,HoursOf(300)) || a.Time<4) return false;
                    int servings=Math.Min(Stew.Most,meat.StackSize/2); var beside=Mine(s=>Stew.Beside(Plain(s)) && s.StackSize>=servings);
                    Write("unsettled",a.Intent.Token);
                    kettle.TryPutInto(World,pit.inputSlot,1);
                    foreach (var (what,slot) in new[] {(meat,3),(meat,4),(beside,5)}) what?.TryPutInto(World,pit.Inventory[slot],servings);
                    if (logs!=null) logs.TryPutInto(World,pit.fuelSlot,logs.StackSize);
                    Done();
                    return false; // When it is no stew after all, it comes off again with the next look.
                }
            }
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
