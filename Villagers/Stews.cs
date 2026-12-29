using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #482, #483. Pots and bowls in a camp: who makes them, and who cooks with them.
    internal sealed partial class Membership
    {
        // Every pot and bowl that somebody here could use, wherever it is just now: in a chest, over a fire, or in a pack.
        // Also in a chest that a player has open, and in other vessels. What belongs to a visitor beside a camp does not count.
        int Vessels(Register v,System.Func<string,bool> what) => SettlementScan.Stations(api,v.Centre).Where(s=>!Alone || Grounds(s.At)).Select(s=>s.Entity).Distinct().OfType<IBlockEntityContainer>().Where(c=>c.Inventory!=null).SelectMany(c=>c.Inventory)
            .Concat(api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && Ours(r)).SelectMany(r=>r.Carried)).Where(s=>!s.Empty && what(Resident.Plain(s) ?? "")).Sum(s=>s.StackSize);

        // Whether the potter makes a cooking pot next: a camp has none, or somebody in a village cooks and has none.
        (long Until,bool Lacks) pots;
        internal bool LacksPot
        {
            get
            {
                long now=api.World.ElapsedMilliseconds;
                if (now<pots.Until) return pots.Lacks;
                bool lacks=Read() is { } v && Rights(v) is { } self && (Alone || Members(v).Any(g=>g.Terms.Duty=="cook")) && Vessels(v,p=>Stew.Pot(p) || Stew.Full(p))==0 &&
                    (Alone || CreativeConstruction || Vessels(v,p=>p==Pottery.Pot.Goods[0].Code)>=Pottery.Pot.Goods[0].Count); // In a village of a player they make a bowl of what is there. #713. In Creative the clay lies nowhere.
                pots=(now+2000,lacks);
                return lacks;
            }
        }
        // Whether anybody has a bowl to eat from.
        (long Until,bool Has) bowls;
        bool HasBowls(Register v)
        {
            long now=api.World.ElapsedMilliseconds;
            if (now>=bowls.Until) bowls=(now+5000,Vessels(v,p=>Stew.Bowl(p) || Stew.Meal(p))>0);
            return bowls.Has;
        }
        // How many bowls are still missing, so that each of them has one.
        int LacksBowls(Register v,IPlayer owner) => Alone ? Math.Max(0,Eaters(v).Length-Vessels(v,p=>Stew.Bowl(p) || Stew.Meal(p))) : 0;

        // Meat is work for the cook. Others leave it to them for a while, as long as the cook is up and about.
        double waited=-1;
        bool CookComes(Resident who,string duty,Resident[] people)
        {
            if (duty=="cook") { waited=-1; return false; }
            if (!people.Any(r=>Duties.Training(r.Read("trade"))=="cook" && r.MountedOn==null && r.Fit && !r.Careful && r.Tends==null && r.Pos.SquareDistanceTo(who.Pos)<96*96)) return false;
            if (waited<0 || Hour-waited is <0 or >4) waited=Hour;
            return Hour-waited<1.5;
        }

        // #484. A pot with a stew in it stands where they eat, with bowls beside it. True when somebody went to bring them together.
        bool SetTable(Register v,Resident who,string duty,IPlayer owner,(Site At,string Whose,IInventory Chest)[] chests,int people)
        {
            var kitchen=Kitchen(v).ToHashSet();
            foreach (var (at,whose,chest) in chests)
            {
                if (chest.FirstOrDefault(s=>!s.Empty && Stew.Full(Resident.Plain(s)) && Resident.Serving(api.World,s,out _)>0) is not { } pot) continue;
                if (!kitchen.Contains(at))
                {
                    if (chests.FirstOrDefault(c=>c.At==Pantry(v,owner)) is not { Chest: { } } table) return false;
                    who.StartErrand(duty,owner,new(at,table.At,whose,new[] {new Parcel("game:"+Resident.Plain(pot),1,"pot of "+Resident.Dish(pot))}));
                    return true;
                }
                int there=chest.Where(s=>!s.Empty && Resident.IsEmptyBowl(s.Itemstack)).Sum(s=>s.StackSize), lacks=Math.Min(people,Stew.Portions(Resident.Servings(api.World,pot),Resident.Serving(api.World,pot,out _)))-there;
                if (lacks<=0) continue;
                foreach (var other in chests.Where(c=>c.At!=at).OrderByDescending(c=>c.Chest.Where(s=>!s.Empty && Resident.IsEmptyBowl(s.Itemstack)).Sum(s=>s.StackSize)))
                {
                    if (other.Chest.FirstOrDefault(s=>!s.Empty && Resident.IsEmptyBowl(s.Itemstack)) is not { } bowl) break;
                    if (!chest.Any(s=>s.Empty || s.CanTakeFrom(bowl)))
                    {
                        // No room for them. Then the pot goes to the bowls, unless some are here already.
                        if (there>0 || !kitchen.Contains(other.At) || !other.Chest.Any(s=>s.Empty)) break;
                        who.StartErrand(duty,owner,new(at,other.At,whose,new[] {new Parcel("game:"+Resident.Plain(pot),1,"pot of "+Resident.Dish(pot))}));
                        return true;
                    }
                    who.StartErrand(duty,owner,new(other.At,at,other.Whose,new[] {new Parcel("game:"+Resident.Plain(bowl),Math.Min(lacks,other.Chest.Where(s=>!s.Empty && Resident.Plain(s)==Resident.Plain(bowl)).Sum(s=>s.StackSize)),"clay bowl")}));
                    return true;
                }
            }
            return false;
        }

        // Pot and bowls into the chest where the meat lies. True when somebody went for them, false when all of it is there, and null when there is none.
        bool? Dishes(Resident who,string duty,IPlayer owner,Site at,IInventory store,(Site At,string Whose,IInventory Chest)[] chests,int people)
        {
            // What nobody can eat any more they throw away.
            foreach (var old in chests.SelectMany(c=>c.Chest).Where(s=>!s.Empty && Stew.Full(Resident.Plain(s)) && Resident.Serving(api.World,s,out _)<=0)) { old.Itemstack=Resident.Emptied(api.World,old.Itemstack); old.MarkDirty(); }
            int Of(IInventory chest,System.Func<string,bool> what) => chest.Where(s=>!s.Empty && what(Resident.Plain(s) ?? "") && (!Stew.Bowl(Resident.Plain(s)) || Resident.IsEmptyBowl(s.Itemstack))).Sum(s=>s.StackSize);
            bool pot=Of(store,Stew.Pot)>0; int bowls=Of(store,Stew.Bowl);
            if (!pot && chests.All(c=>Of(c.Chest,Stew.Pot)==0) || bowls==0 && chests.All(c=>Of(c.Chest,Stew.Bowl)==0)) return null;
            foreach (var other in chests.Where(c=>c.At!=at).OrderByDescending(c=>!pot && Of(c.Chest,Stew.Pot)>0))
            {
                var goods=new List<Parcel>();
                foreach (var (what,lacks) in new (System.Func<string,bool>,int)[] {(Stew.Pot,pot ? 0 : 1),(Stew.Bowl,people-bowls)})
                    if (lacks>0 && other.Chest.FirstOrDefault(s=>!s.Empty && what(Resident.Plain(s) ?? "") && (!Stew.Bowl(Resident.Plain(s)) || Resident.IsEmptyBowl(s.Itemstack))) is { } slot)
                        goods.Add(new("game:"+Resident.Plain(slot),Math.Min(lacks,other.Chest.Where(s=>!s.Empty && Resident.Plain(s)==Resident.Plain(slot)).Sum(s=>s.StackSize)),Stew.Bowl(Resident.Plain(slot)) ? "clay bowl" : "cooking pot"));
                if (goods.Count==0) continue;
                if (store.Count(s=>s.Empty)<=goods.Count) return pot && bowls>0 ? false : null; // No room beside the meat.
                who.StartErrand(duty,owner,new(other.At,at,other.Whose,goods.ToArray()));
                return true;
            }
            return false;
        }

        // What keeps the cook of a camp from their own work, in their own words.
        string CookLacks(Register v,IPlayer owner) => LacksPot ? "We have no cooking pot yet, so I roast our meat over the fire" :
            Vessels(v,p=>Stew.Bowl(p) || Stew.Meal(p))==0 ? "We have no bowls yet, so I roast our meat over the fire" : "There is nothing to cook just now, so I help where I can";
    }

    public partial class Resident
    {
        // What one serving in a pot or a bowl does for somebody, or nothing when it has gone bad. Fresh: how long it still is good.
        internal static double Serving(IWorldAccessor world,ItemSlot slot,out double fresh)
        {
            fresh=double.MaxValue;
            if (slot.Empty || slot.Itemstack.Block is not IBlockMealContainer dish || dish.GetNonEmptyContents(world,slot.Itemstack) is not { Length: >0 } inside || inside.Any(s=>s.Collectible.Code.Path=="rot")) return 0;
            foreach (var part in inside)
                if (part.Collectible.UpdateAndGetTransitionState(world,new DummySlot(part,slot.Inventory),EnumTransitionType.Perish) is { } rots) { if (rots.TransitionLevel>.5) return 0; fresh=Math.Min(fresh,rots.FreshHoursLeft); }
            var gives=BlockMeal.GetContentNutritionProperties(world,slot,inside,null);
            return gives.Any(g=>g.Health<0 || g.Intoxication>0) ? 0 : gives.Sum(g=>g.Satiety);
        }
        // What somebody calls it who eats it.
        internal static string Dish(ItemSlot slot) => slot.Itemstack?.Attributes?.GetString("recipeCode")==Stew.Porridge ? "porridge" : "stew";
        internal static double Servings(IWorldAccessor world,ItemSlot slot) => slot.Itemstack?.Block is IBlockMealContainer dish ? dish.GetQuantityServings(world,slot.Itemstack) : 0;
        internal static ItemStack Emptied(IWorldAccessor world,ItemStack dish) => new(world.GetBlock(new AssetLocation(dish.Block.Attributes?["emptiedBlockCode"].AsString() ?? dish.Block.Attributes?["eatenBlock"].AsString() ?? "claypot-blue-fired")));

        // Out of the pot into a bowl from the same chest. Nothing is lost in between.
        bool Ladle(IInventory chest,ItemSlot to)
        {
            var pot=chest.FirstOrDefault(s=>!s.Empty && Stew.Full(Plain(s)) && Serving(World,s,out _)>0); var bowl=chest.FirstOrDefault(s=>!s.Empty && Stew.Bowl(Plain(s)) && IsEmptyBowl(s.Itemstack));
            if (pot==null || bowl==null || pot.Itemstack.Block is not BlockCookedContainerBase from || bowl.Itemstack.Block.Attributes?["mealBlockCode"].AsString() is not { } full || World.GetBlock(new AssetLocation(full)) is not BlockMeal meal) return false;
            double there=from.GetQuantityServings(World,pot.Itemstack), takes=Stew.Share(there,Serving(World,pot,out _),Fed);
            if (takes<=0) return false;
            var served=new ItemStack(meal);
            meal.SetContents(from.GetRecipeCode(World,pot.Itemstack),served,from.GetNonEmptyContents(World,pot.Itemstack).Select(s=>s.Clone()).ToArray(),(float)takes);
            bowl.TakeOut(1); bowl.MarkDirty();
            if (there-takes<.02) pot.Itemstack=Emptied(World,pot.Itemstack); else from.SetQuantityServings(World,pot.Itemstack,(float)(there-takes));
            pot.MarkDirty();
            to.Itemstack=served; to.MarkDirty();
            return true;
        }

        // What kind of vessel an order was about, after a restart. Rebinds by canonical identity and validates original clay cost.
        (string Vessel,int RecipeId) Forming(int recipeId,string savedVessel,int savedClay)
        {
            var blueClay=World.GetItem(new AssetLocation("game","clay-blue"))
                ?? throw new InvalidOperationException("Missing blue clay definition on reopen");
            var clayStack=new ItemStack(blueClay);
            var live=((Vintagestory.API.Server.ICoreServerAPI)Api).GetClayformingRecipes()
                .Where(r=>r.Enabled)
                .Select(r=>new Pottery.ClayRecipeInfo(
                    r.RecipeId,
                    r.Output?.ResolvedItemstack?.Collectible?.Code?.Domain=="game" ? r.Output.ResolvedItemstack.Collectible.Code.Path : null,
                    r.Voxels?.Cast<bool>().Count(v=>v) ?? 0,
                    r.Output?.ResolvedItemstack?.StackSize ?? 0,
                    r.Ingredient?.SatisfiesAsIngredient(clayStack,true)==true));
            var (vessel,matched)=Pottery.RebindReload(live,recipeId,savedVessel,savedClay);
            return (vessel,matched.RecipeId);
        }

        internal bool Simmer(string duty,IPlayer owner,Site chest,BlockPos fire,IInventory store,string raw,int servings,string beside,int wood,ItemSlot light)
        {
            string pot=Plain(store.First(s=>!s.Empty && Stew.Pot(Plain(s))));
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=fire,["store"]=Block(chest)},
                new[] {new Parcel("game:"+pot,1,"cooking pot"),new Parcel("game:"+raw,2*servings,Thing(NameOf(raw))),new Parcel("game:"+beside,beside==null ? 0 : servings,beside==null ? "" : Thing(NameOf(beside))),new Parcel("game:firewood",wood,"firewood"),
                    new Parcel(SmithCode(light),1,Lit(light) ? "torch" : "firestarter")}.Where(g=>g.Count>0).ToArray(),null,Stew.Grain(raw) ? Stew.Porridge : Stew.Recipe);
            return true;
        }
    }
}
