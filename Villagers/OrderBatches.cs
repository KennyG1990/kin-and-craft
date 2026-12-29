using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #155. How the running order of each trade is written down, and how it is found again in the world.
    // The names of the places are those that the simulation knows. Others only belong to the order.
    public partial class Resident
    {
        TradeBatch Batch(string duty) => aside!=null ? aside : builderBatch?.OnTheSide==true ? builderBatch : duty switch
        {
            "smith"=>smithBatch, "arborist"=>arboristBatch, "potter"=>potterBatch,
            "glass"=>glassBatch, "cook"=>cookBatch, "baker"=>bakerBatch, "builder"=>builderBatch, _=>null
        };

        OrderNote Describe(string duty)
        {
            OrderNote Note(TradeBatch b,(string,BlockPos)[] places,params (string,int)[] counts) => new(duty,b.Ticket,b.Stage,
                places.ToDictionary(p=>p.Item1,p=>Spot(p.Item2)),counts.ToDictionary(c=>c.Item1,c=>c.Item2)) {Slots=b.Slots};
            var order=Batch(duty) switch
            {
                SmithBatch b => new OrderNote(duty,b.Ticket,b.Stage,b.Places.ToDictionary(p=>p.Key,p=>p.Value),
                    b.CreativeTools ? new() {["part"]=b.Part,["strokes"]=b.Blows,["creativeTools"]=1} : new() {["part"]=b.Part,["strokes"]=b.Blows}) {Slots=b.Slots,Makes=b.Makes.Tool},
                ArboristBatch b => Note(b,new[] {("tools",b.ToolsPos),("tree",b.TreePos),("store",b.StorePos),("next",b.Next)}.Where(p=>p.Item2!=null).ToArray(),
                    ("axe",b.StartDurability),("wood",b.WoodBlocks),("built",b.Built ? 1 : 0),("before",b.Before),("trees",b.Trees),("again",b.Again ? 1 : 0),("goes",b.Goes ? 1 : 0)) with
                    { Wood=b.BaseCode,Tree=b.TreeBlocks.Select(Spot).ToArray(),Drops=b.SpawnedDropIds.Select(id=>new Fallen(id,"",0)).ToArray() },
                PotterBatch b => b.IsFirebricks
                    ? Note(b,new[] {("supply",b.SupplyPos),("kiln",b.KilnRimPos),("store",b.StorePos),
                        ("pit",b.KilnPos),("stand",b.KilnStandPos)},("firestarter",b.StartDurability),("bricks",b.Bricks)) with {More=true,Vessel=null}
                    : Note(b,new[] {("supply",b.SupplyPos),("bench",b.BenchPos),("kiln",b.KilnRimPos),("store",b.StorePos),
                        ("pit",b.KilnPos),("stand",b.KilnStandPos)},("strokes",b.ClaySteps),("firestarter",b.StartDurability),("recipe",b.RecipeId),("clay",b.Clay)) with {Vessel=b.Vessel},
                GlassBatch b => Note(b,new[] {("supply",b.SupplyPos),("bloomery",b.BloomeryPos),("store",b.StorePos)},
                    ("firestarter",b.StartFirestarter),("pickaxe",b.StartPickaxe),("fires",b.Fires),
                    ("bricks",b.BrickCount),("baseSlot",b.BaseSlot),("chimneySlot",b.ChimneySlot),
                    ("hasBase",b.HaveBase ? 1 : 0),("hasChimney",b.HaveChimney ? 1 : 0),("basePlaced",b.BasePlaced ? 1 : 0)) with
                    { More=b.Replacement,Drops=b.Drops.Select(d=>new Fallen(d.Item.EntityId,d.Code,d.Count)).ToArray() },
                CookBatch b => Note(b,new[] {("supply",b.SupplyPos),("firepit",b.FirepitPos),("store",b.StorePos)},
                    ("firestarter",b.StartFirestarter)),
                BakerBatch b => Note(b,new[] {("supply",b.SupplyPos),("oven",b.OvenPos),("store",b.StorePos)},
                    ("firestarter",b.StartFirestarter),("water",b.StartWaterCount),("reserve",b.ReserveCount),("loaves",b.Loaves)) with { More=b.ReserveCount>0 },
                BuilderBatch b => Note(b,new[] {("supply",b.SupplyPos),("site",b.SitePos),("store",b.SupplyPos)},("part",b.Left)) with { House=b.House,Helps=b.Helper!=null },
                SideJob b => Note(b,b.Places.Select(p=>(p.Key,p.Value)).ToArray()) with { Carries=b.Goods,Whose=b.Whose,Makes=b.Makes },
                _ => throw new InvalidOperationException("No running order.")
            };
            if (Batch(duty)?.Inputs!=null) order.Counts["creative"]=1;
            return order;
        }

        void Restore(OrderNote n,IPlayer owner)
        {
            BlockPos At(string place) => Block(n.Places[place]);
            IInventory Chest(string place) => Storehouse(World,At(place),owner) ??
                throw new InvalidOperationException($"Check the {place} chest at {Membership.DisplayLocation(World,At(place))}");
            var pack=Carrier().Inventory;
            aside=n.Carries==null ? null : new SideJob {Job=n.Job,Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,
                Places=n.Places.Keys.ToDictionary(p=>p,At),Goods=n.Carries,Whose=n.Whose,Makes=n.Makes,
                Inputs=n.Count("creative")==1 ? new InventoryGeneric(1,"kinandcraft-parcel",Api) : null};
            if (aside!=null) return;
            if (n.House!=null)
            {
                builderBatch=new BuilderBatch {Resumed=true,Trade=n.Furnishes ? n.Duty : null,Helper=n.Helps ? n.Duty : null,Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,SupplyPos=At("supply"),SitePos=At("site"),
                    Supply=Chest("supply"),House=n.House,Left=n.Count("part")};
                return;
            }
            switch (n.Duty)
            {
                case "smith":
                    var smith=new SmithBatch {Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Places=n.Places,Pack=pack,
                        Part=n.Count("part"),Blows=n.Count("strokes"),Makes=Forging.Of(n.Makes),CreativeTools=n.Count("creativeTools")>0};
                    smith.Stations=InspectSmith(smith,owner);
                    smith.Metal=(n.Stage,smith.Part) switch
                    {
                        ("cast",>0) => ((BlockEntityIngotMold)smith.Stations[2]).ContentsLeft,
                        ("heat",>0) => ((BlockEntityForge)smith.Stations[3]).WorkItemStack,
                        ("shape",>0) => ((BlockEntityAnvil)smith.Stations[4]).WorkItemStack,
                        ("heat" or "shape",_) => pack[2].Itemstack,
                        _ => null
                    };
                    smithBatch=smith;
                    break;
                case "arborist":
                    var tools=Chest("tools");
                    arboristBatch=new ArboristBatch {Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,ToolsPos=At("tools"),TreePos=At("tree"),
                        StorePos=At("store"),Supply=tools,Store=Chest("store"),
                        Axe=n.Stage is "equip" or "deposit" ? n.Count("creative")==1 ? null : TradeBatch.SlotAt(tools,n.Slots,0).Itemstack : pack[0].Itemstack,
                        StartDurability=n.Count("axe"),WoodBlocks=n.Count("wood"),Built=n.Count("built")>0,BaseCode=n.Wood,
                        Next=n.Places.ContainsKey("next") ? At("next") : null,Before=n.Count("before"),Trees=Math.Max(1,n.Count("trees")),Again=n.Count("again")>0,Goes=n.Count("goes")>0,
                        TreeBlocks=n.Tree.Select(Block).ToArray(),SpawnedDropIds=n.Drops.Select(d=>d.Id).ToHashSet()};
                    // Whatever kept them from the next tree is still there: an animal, or something in the way.
                    if (arboristBatch is { Again: true } next && (recovery?.Why is { Length: >0 } || OurVillage is { } its && (its.Shunned(next.Trunk.X,next.Trunk.Z) || its.Haunted(next.Trunk.X,next.Trunk.Z)))) LeaveIt(next,recovery?.Why);
                    break;
                case "potter":
                    if (n.More)
                    {
                        int bricks=n.Count("bricks");
                        VerifyPotter(bricks is >=1 and <=Firebricks.BatchMax,"Invalid firebrick batch on reopen");
                        potterBatch=new PotterBatch {Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,SupplyPos=At("supply"),BenchPos=null,
                            KilnPos=At("pit"),KilnRimPos=At("kiln"),KilnStandPos=At("stand"),StorePos=At("store"),
                            Supply=Chest("supply"),Store=Chest("store"),StartDurability=n.Count("firestarter"),Bricks=bricks,Vessel=null};
                    }
                    else
                    {
                        int savedClay=n.Counts.ContainsKey("clay") ? n.Count("clay") : (n.Vessel==null ? 1 : 0);
                        var (vessel,recipeId)=Forming(n.Count("recipe"),n.Vessel,savedClay);
                        potterBatch=new PotterBatch {Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,SupplyPos=At("supply"),BenchPos=At("bench"),
                            KilnPos=At("pit"),KilnRimPos=At("kiln"),KilnStandPos=At("stand"),StorePos=At("store"),
                            Supply=Chest("supply"),Store=Chest("store"),StartDurability=n.Count("firestarter"),RecipeId=recipeId,
                            ClaySteps=n.Count("strokes"),Clay=savedClay,Vessel=vessel};
                    }
                    break;
                case "glass":
                    var glass=new GlassBatch {Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,SupplyPos=At("supply"),BloomeryPos=At("bloomery"),
                        StorePos=At("store"),Supply=Chest("supply"),Store=Chest("store"),Replacement=n.More,
                        StartFirestarter=n.Count("firestarter"),StartPickaxe=n.Count("pickaxe"),Fires=Math.Max(1,n.Count("fires")),
                        BrickCount=n.Counts.ContainsKey("bricks") ? n.Count("bricks") : GlassParts.BaseBricks+GlassParts.ChimneyBricks,
                        BaseSlot=n.Counts.ContainsKey("baseSlot") ? n.Count("baseSlot") : -1,
                        ChimneySlot=n.Counts.ContainsKey("chimneySlot") ? n.Count("chimneySlot") : -1,
                        HaveBase=n.Count("hasBase")>0,HaveChimney=n.Count("hasChimney")>0,BasePlaced=n.Count("basePlaced")>0,
                        BuiltBase=World.BlockAccessor.GetBlockEntity(At("bloomery")) as BlockEntityBloomery};
                    foreach (var d in n.Drops)
                        glass.Drops.Add((World.GetEntityById(d.Id) as EntityItem ??
                            throw new InvalidOperationException("The glass from the bloomery is gone"),d.Code,d.Count));
                    glassBatch=glass;
                    break;
                case "cook":
                    cookBatch=new CookBatch {Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,SupplyPos=At("supply"),FirepitPos=At("firepit"),
                        StorePos=At("store"),Supply=Chest("supply"),Store=Chest("store"),StartFirestarter=n.Count("firestarter")};
                    break;
                case "baker":
                    var supply=Chest("supply");
                    bakerBatch=new BakerBatch {Ticket=n.Ticket,Stage=n.Stage,Slots=n.Slots,Pack=pack,SupplyPos=At("supply"),OvenPos=At("oven"),
                        StorePos=At("store"),Supply=supply,Store=Chest("store"),StartFirestarter=n.Count("firestarter"),
                        StartWaterCount=n.Count("water"),ReserveCount=n.Count("reserve"),Loaves=Math.Max(1,n.Count("loaves")),Working=n.Count("creative")==1 ? null : TradeBatch.SlotAt(supply,n.Slots,1).Itemstack,
                        Reserve=n.More ? n.Count("creative")==1 ? null : TradeBatch.SlotAt(supply,n.Slots,4).Itemstack : null};
                    break;
            }
            if (n.Count("creative")==1) RestoreInputs(Batch(n.Duty),n);
        }
    }
}
