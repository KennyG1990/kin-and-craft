using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #189. The wood cutter makes firewood when somebody needs it.
    public partial class Resident
    {
        const int Logs=8; // For one time.

        static ItemSlot AxeFor(IInventory tools,int logs) =>
            tools?.FirstOrDefault(s=>TradePlaces.Is(Stocked(s),Trade.All["arborist"].Goods[0]) && Stocked(s).Left>logs);

        // The game's own recipe for one log, or null when it gives something else than firewood.
        GridRecipe Splitting(IPlayer owner,ItemStack axe,ItemStack log)
        {
            var one=log.Clone();
            one.StackSize=1;
            ItemSlot[] grid={new DummySlot(axe.Clone()),new DummySlot(one)};
            return World.GridRecipes.FirstOrDefault(r=>r.Enabled && r.Width==1 && r.Height==2 && r.RequiresTrait==null &&
                r.Output?.Code?.ToString()=="game:firewood" && r.Matches(owner,World,grid,1));
        }

        // The logs in their store that they can split now, or null. Their axe has to last, and the store has to take the firewood.
        // Problem is what the player has to change, or null when there are just no logs.
        internal Parcel ToSplit(Workshop home,IPlayer owner,out string problem)
        {
            problem=null;
            if (home?.Places.TryGetValue("store",out var store)!=true || !home.Places.TryGetValue("tools",out var tools) ||
                Storehouse(World,Block(store),owner) is not { } chest || Storehouse(World,Block(tools),owner) is not { } box) return null;
            var kinds=chest.Where(s=>!s.Empty && SmithCode(s).StartsWith("game:log-placed-",StringComparison.Ordinal)).GroupBy(SmithCode)
                .OrderByDescending(g=>g.Sum(s=>s.StackSize)).ToArray();
            if (kinds.Length==0) return null;
            if (AxeFor(box,1) is not { } axe) { problem="I need a less worn axe to split logs"; return null; }
            foreach (var logs in kinds)
            {
                if (Splitting(owner,axe.Itemstack,logs.First().Itemstack)?.Output.ResolvedItemStack is not { } wood) continue;
                int count=Errand.Splits(logs.Select(s=>s.StackSize),Math.Min(Math.Min(Logs,Stocked(axe).Left-1),logs.Sum(s=>s.StackSize)),chest.Count(s=>s.Empty),
                    chest.Where(s=>SmithCode(s)=="game:firewood").Sum(s=>Stocked(s).Room),wood.StackSize,wood.Collectible.MaxStackSize);
                if (count>0) { problem=null; return new(logs.Key,count,"logs"); }
                problem="My store has no room for firewood";
            }
            return null;
        }

        internal void Split(Workshop home,IPlayer owner,Parcel logs)
        {
            var (tools,store)=(Block(home.Places["tools"]),Block(home.Places["store"]));
            StartAside(Society.Actions.SplitJob(NewTicket()),owner,new() {["logs"]=store,["tools"]=tools,["store"]=store},new[] {logs},null);
        }

        // Beside the tool chest. The axe wears as it does for a player, and goes back at once.
        void Split(Execution a,SideJob b,IPlayer owner)
        {
            var tools=Storehouse(World,a.Site,owner) ?? throw new InvalidOperationException($"I cannot open the chest at {Membership.DisplayLocation(World,a.Site)}");
            var pack=b.Pack;
            var carried=pack.Where(s=>!s.Empty).ToArray();
            int logs=carried.Sum(s=>s.StackSize);
            VerifyArborist(logs>0 && carried.All(s=>SmithCode(s)==b.Goods[0].Code),"Check the logs to split");
            var axe=AxeFor(tools,logs) ?? throw new InvalidOperationException("My axe is too worn to split logs");
            // On copies first, so that nothing is lost when a recipe is not what it was.
            var worn=axe.Itemstack.Clone();
            int life=worn.Collectible.GetRemainingDurability(worn), wood=0;
            ItemStack made=null;
            for (int i=0;i<logs;i++)
            {
                var recipe=Splitting(owner,worn,carried[0].Itemstack) ?? throw new InvalidOperationException("These logs give no firewood");
                var log=carried[0].Itemstack.Clone();
                log.StackSize=1;
                ItemSlot[] grid={new DummySlot(worn),new DummySlot(log)};
                made=recipe.Output.ResolvedItemStack.Clone();
                VerifyArborist(recipe.ConsumeInput(owner,grid,1) && grid[1].Empty && !grid[0].Empty,"Firewood recipe changed");
                worn=grid[0].Itemstack;
                wood+=made.StackSize;
            }
            VerifyArborist(worn.Collectible.GetRemainingDurability(worn)==life-logs,"Expected exact axe wear");
            int stack=made.Collectible.MaxStackSize;
            VerifyArborist((wood+stack-1)/stack<=pack.Count,"Too much firewood for one time");
            Write("unsettled",a.Intent.Token);
            axe.Itemstack=worn;
            foreach (var slot in carried) slot.Itemstack=null;
            b.Goods=new[] {new Parcel("game:firewood",wood,"firewood")};
            for (int i=0;wood>0;i++)
            {
                var pile=made.Clone();
                pile.StackSize=Math.Min(stack,wood);
                wood-=pile.StackSize;
                pack[i].Itemstack=pile;
            }
            foreach (var slot in pack.Append(axe)) slot.MarkDirty();
            Carrier().storeInv();
            World.BlockAccessor.GetBlockEntity(a.Site).MarkDirty(true);
        }
    }
}
