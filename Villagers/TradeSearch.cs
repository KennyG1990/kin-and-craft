using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        internal Grant Agreement(Resident who) => Read()?.Active(who.Read("identity"),Hour);
    }

    // #144, #158. The village as the search in TradePlaces sees it.
    public partial class Resident
    {
        static BlockPos Block(Site p) => new(p.X,p.Y,p.Z,p.Dimension);
        static Site Spot(BlockPos p) => new(p.X,p.Y,p.Z,p.dimension);

        // Every place that this villager's running order needs. Nobody else may use them until it ends.
        IEnumerable<BlockPos> HeldPlaces() =>
            OpenOrder is { } note ? note.Places.Values.Select(Block) :
            Read("job")=="mill" && shipment is { } d ? new[] {d.Source,d.Mill,d.Store} : Enumerable.Empty<BlockPos>();

        static string StationKind(BlockEntity be) => be switch { BlockEntityAnvil=>"anvil", BlockEntityForge=>"forge",
            BlockEntityFirepit=>"firepit", BlockEntityIngotMold=>"mold", BlockEntityOven=>"oven", BlockEntityBloomery=>"bloomery",
            BlockEntityGenericTypedContainer=>"chest", _=>null };

        // Why a station cannot take a new order now, or null.
        static string StationBusy(IWorldAccessor world,BlockEntity be)
        {
            string Hearth(bool burning,bool empty) => burning ? "still burning" : empty ? null : "not empty";
            return be switch
            {
                BlockEntityFirepit f => !f.IsBurning && f.IsSmoldering ? "still warm" : Hearth(f.IsBurning,f.Inventory.All(s=>s.Empty)),
                BlockEntityIngotMold m => m.ShatteredLeft ? "broken" : m.FillLevelLeft==0 && m.ContentsLeft==null ? null : "not empty",
                BlockEntityForge f => Hearth(f.IsBurning,f.Inventory.All(s=>s.Empty)),
                BlockEntityAnvil a => a.WorkItemStack==null ? null : "not empty",
                BlockEntityOven o => Hearth(o.IsBurning,!o.HasFuel && !o.HasBakeables && o.Inventory.All(s=>s.Empty)),
                BlockEntityBloomery b => Hearth(b.IsBurning,(BloomeryInvField?.GetValue(b) as IInventory)?.All(s=>s.Empty)!=false) ??
                    (world.BlockAccessor.GetBlock(b.Pos.UpCopy()).Code?.Path=="bloomerychimney" ? null : "missing its chimney"),
                _ => null
            };
        }

        static Stock Stocked(ItemSlot slot)
        {
            if (slot.Empty) return default;
            var stack=slot.Itemstack;
            int room=stack.Collectible.MaxStackSize-stack.StackSize;
            if (stack.Block is BlockLiquidContainerBase box && box.GetContent(stack) is { } inside)
                return new(SmithCode(slot),stack.StackSize,inside.StackSize,inside.Collectible.Code.Path,room);
            return new(SmithCode(slot),stack.StackSize,
                stack.Collectible.GetMaxDurability(stack)>0 ? stack.Collectible.GetRemainingDurability(stack) : int.MaxValue,null,room);
        }

        // The stations, chests and other places that one trade could use. Everything else is left out.
        Part[] Parts(Trade trade,IPlayer owner,Site centre,ICollection<Site> chosen)
        {
            var api=(ICoreServerAPI)Api;
            var taken=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>!ReferenceEquals(r,this) && r.Alive)
                .SelectMany(r=>r.HeldPlaces()).Select(Spot).ToHashSet();
            var floor=SurveyFloor(owner);
            string Shut(BlockPos p) => taken.Contains(Spot(p)) ? "in use by another villager" :
                !MayHandle(World,p,owner) || ReservedMill(p) ? "locked or not yours to use" : null;
            bool Inside(BlockPos p) => SettlementLogic.InBounds(centre,p.dimension,p.X,p.Y,p.Z);
            // Asking about locks is slow, so ask only for the best ones. The player's choice is always among them.
            IEnumerable<BlockPos> Best(IEnumerable<BlockPos> cells,int count,System.Func<BlockPos,double> cost) =>
                cells.Where(Inside).OrderBy(p=>chosen.Contains(Spot(p)) ? double.MinValue : cost(p)).Take(count);
            double Walk(BlockPos p) => BlockFacing.HORIZONTALS.Min(d=>floor.GetValueOrDefault(p.AddCopy(d),int.MaxValue));
            bool Reached(BlockPos p) => BlockFacing.HORIZONTALS.Any(d=>floor.ContainsKey(p.AddCopy(d)));

            var seen=SettlementScan.Stations(api,centre).Select(s=>(At:Spot(s.At),s.Entity,Kind:StationKind(s.Entity)))
                .Where(s=>s.Kind=="chest" || s.Kind==trade.Kind || trade.Stations.Any(t=>t.Kind==s.Kind)).ToArray();
            var parts=trade.Kind switch
            {
                "tree" => Best(Trunks(floor.Keys),24,Walk).Select(p=>(At:p,Logs:TrunkSize(p)))
                    .Select(t=>new Part("tree",Spot(t.At),Shut(t.At) ?? (t.Logs>MaxTrunk ? "too big for one order" : null),null,0,trade.Fell(t.Logs))).ToList(),
                "pit" => Best(KilnPits(floor.Keys),12,Walk).Select(p=>new Part("pit",Spot(p),Shut(p) ?? Shut(p.DownCopy()) ?? KilnBusy(p.DownCopy(),owner))).ToList(),
                "spent" => LastBloomery() is { } p && SpentSite(p,owner) && Reached(p) ? new List<Part> {new("spent",Spot(p),Shut(p))} : new(),
                _ => new List<Part>()
            };
            var mains=seen.Where(s=>s.Kind==trade.Kind).Select(s=>s.At).Concat(parts.Select(p=>p.At)).ToArray();
            if (trade.Kind=="pit")
                foreach (var pit in mains)
                    parts.AddRange(Best(floor.Keys.Where(c=>IsBench(c,pit)),8,
                            c=>Crowd(c)*1000+Math.Abs(c.X-pit.X)+Math.Abs(c.Z-pit.Z))
                        .Where(c=>!parts.Any(p=>p.At==Spot(c))).Select(c=>new Part("floor",Spot(c),Shut(c),null,Crowd(c))).ToArray());

            parts.AddRange(seen.Where(s=>chosen.Contains(s.At) || mains.Any(m=>TradePlaces.Near(trade,s.At,m))).Select(s=>
            {
                var p=Block(s.At);
                var box=(s.Entity as IBlockEntityContainer)?.Inventory;
                string busy=Shut(p) ?? (box!=null && World.AllOnlinePlayers.Any(box.HasOpened) ? "open" :
                    s.Kind=="chest" && Storehouse(World,p,owner)==null ? "a kind that villagers cannot use yet" :
                    Reached(p) ? StationBusy(World,s.Entity) :
                    "out of reach. It may be too far away, or behind a wall or a step");
                return new Part(s.Kind,s.At,busy,s.Kind=="chest" ? box.Select(Stocked).ToArray() : null);
            }));
            return parts.ToArray();
        }

        // Neighbouring cells that something stands on. Work on an open floor is in nobody's way.
        int Crowd(BlockPos cell) => BlockFacing.HORIZONTALS.Count(d=>!Footing(cell.AddCopy(d)));

        // Clear floor to form clay on, away from the fire. The pit is given by the cell above it.
        bool IsBench(BlockPos cell,Site pit) => TradePlaces.Near(Trade.All["potter"],Spot(cell),pit) &&
            Math.Abs(cell.X-pit.X)+Math.Abs(cell.Z-pit.Z)>2 && Footing(cell) && Crowd(cell)<4;

        // Chooses the places for one order. Check gets each complete workplace and throws if it will not do.
        Found Search(Trade trade,IPlayer owner,Site centre,IReadOnlyDictionary<string,Site> chosen,Action<Found> check)
        {
            var parts=Parts(trade,owner,centre,chosen.Values.ToArray());
            // Players know a pit by its floor.
            var pits=parts.Where(p=>p.Kind=="pit").Select(p=>p.At).Append(chosen.GetValueOrDefault("kiln")).ToHashSet();
            var (found,problem)=TradePlaces.Find(Spot(Pos.AsBlockPos),trade,parts,
                at=>Membership.DisplayLocation(World,pits.Contains(at) ? Block(at).DownCopy() : Block(at)),chosen,at=>
                {
                    try { check(at); return null; }
                    catch (InvalidOperationException e) { return e.Message; }
                });
            return found ?? throw new InvalidOperationException(problem);
        }

        // The place that the player looks at counts as chosen when this trade works at such a place.
        internal void Point(string duty,IPlayer who,BlockPos pit,IDictionary<string,Site> chosen)
        {
            var trade=Trade.All[duty];
            var map=World.BlockAccessor;
            if (pit!=null && duty=="potter") chosen["kiln"]=Spot(pit.UpCopy());
            if (who.CurrentBlockSelection is not {Position: { } p} look) return;
            var above=p.UpCopy();
            if (duty=="arborist" && IsMarkedWood(map.GetBlock(p)))
            {
                while (IsMarkedWood(map.GetBlock(p.DownCopy()))) p=p.DownCopy();
                chosen["tree"]=Spot(p);
            }
            // They look at the pit to choose it, or anywhere. So a floor counts only if the villager can work there.
            else if (duty=="potter" && pit!=null && look.Face==BlockFacing.UP && IsBench(above,chosen["kiln"]) &&
                SurveyFloor(who).ContainsKey(above)) chosen["bench"]=Spot(above);
            else if (duty=="glass" && look.Face==BlockFacing.UP && above.Equals(LastBloomery())) chosen["bloomery"]=Spot(above);
            else if (duty=="glass" && StationKind(map.GetBlockEntity(p.DownCopy()))=="bloomery") chosen["bloomery"]=Spot(p.DownCopy());
            else if (StationKind(map.GetBlockEntity(p))==trade.Kind) chosen[trade.Place]=Spot(p);
        }

        internal string StartOrder(string duty,IPlayer owner,Site centre,IReadOnlyDictionary<string,Site> chosen)
        {
            if (CannotStart(duty) is { } busy) throw new InvalidOperationException(busy);
            var pack=GetBehavior<EntityBehaviorVillagerInv>()?.Inventory;
            if (duty!="smith" && pack!=null && (pack.Count!=6 || pack.Any(s=>!s.Empty)))
                throw new InvalidOperationException("Need six free pack slots");
            var trade=Trade.All[duty];
            var (batch,station,said)=duty switch
            {
                "smith" => PlanSmith(trade,owner,centre,chosen,pack),
                "arborist" => PlanArborist(trade,owner,centre,chosen),
                "potter" => PlanPotter(trade,owner,centre,chosen),
                "glass" => PlanGlass(trade,owner,centre,chosen),
                "cook" => PlanCook(trade,owner,centre,chosen),
                "baker" => PlanBaker(trade,owner,centre,chosen),
                _ => throw new InvalidOperationException("Unknown trade")
            };
            batch.Ticket=Guid.NewGuid().ToString("N");
            batch.Pack=Carrier().Inventory;
            AssignDuty(station,owner,duty);
            TakeOn(batch);
            Write(duty+"Order",batch.Ticket);
            Write("result","");
            Write(duty+"Problem","");
            BeginExecution(duty,batch.Ticket,owner.PlayerUID);
            KeepOrder(duty);
            return said+" "+batch.Ticket;
        }

        void TakeOn(TradeBatch batch)
        {
            switch (batch)
            {
                case SmithBatch b: smithBatch=b; Stat("blows",0); break;
                case ArboristBatch b: arboristBatch=b; break;
                case PotterBatch b: potterBatch=b; Stat("claySteps",0); break;
                case GlassBatch b: glassBatch=b; break;
                case CookBatch b: cookBatch=b; break;
                case BakerBatch b: bakerBatch=b; break;
            }
        }
    }
}
