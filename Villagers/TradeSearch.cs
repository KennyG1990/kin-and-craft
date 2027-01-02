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
            // Somebody who fetches things from a store is in nobody's way there.
            // Many can furnish their rooms out of one chest. The chests of a camp are for all of them: whoever is on the way there with
            // something keeps nobody else from working out of it (#441).
            OpenOrder is { } note ? note.Places.Where(p=>!note.Aside || p.Key!="from" && !note.Helps && !(note.Furnishes && p.Key!="site") && !(note.Gathers && p.Key!="patch") && note.Makes==null && !(note.Carries!=null && OurVillage?.Shares(p.Value)==true)).Select(p=>Block(p.Value)) :
            Read("job")=="mill" && shipment is { } d ? new[] {d.Source,d.Mill,d.Store} : Enumerable.Empty<BlockPos>();

        internal static string StationKind(BlockEntity be) => be switch { BlockEntityAnvil=>"anvil", BlockEntityForge=>"forge",
            BlockEntityFirepit=>"firepit", BlockEntityIngotMold=>"mold", BlockEntityOven=>"oven", BlockEntityBloomery=>"bloomery", BlockEntityTrough t=>ForHay(t) ? "trough" : "feeder",
            BlockEntityGenericTypedContainer=>"chest", BlockEntityFarmland=>"farmland", _=>null };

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

        internal static Stock Stocked(ItemSlot slot)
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
        // #467. Where they are not to work, while they look for another place.
        internal HashSet<Site> Shuns;
        Part[] Parts(Trade trade,IPlayer owner,Site centre,ICollection<Site> chosen)
        {
            var api=(ICoreServerAPI)Api;
            var running=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>!ReferenceEquals(r,this) && r.Alive)
                .SelectMany(r=>r.HeldPlaces()).Select(Spot).ToHashSet();
            var others=OurVillage?.Others(Read("identity")) ?? new();
            var floor=SurveyFloor(owner,centre);
            // #219. The player says which rooms are for what, and which are for nobody.
            var village=OurVillage;
            string duty=trade.Kind switch { "anvil"=>"smith","pit"=>"potter","bloomery" or "spent"=>"glass","firepit"=>"cook","oven"=>"baker","tree"=>"arborist","trough"=>"breeder","farmland"=>"farmer",_=>trade.Duty ?? "" };
            Membership.Wish Said(BlockPos p,bool chest=false) => village?.Wanted(new(p.X,p.Y,p.Z),duty,chest) ?? default;
            int Rank(BlockPos p,bool chest=false) => Said(p,chest) switch { Membership.Wish.Better=>-1,Membership.Wish.Closed=>1,_=>0 };
            // What stands on land that the player keeps free stays, and nobody digs there. The same for a tree where players have begun to build (#911), but they may build a room around the pit of a potter (#935).
            var wish=trade.Kind=="tree" ? village?.Zoned : trade.Kind=="pit" ? village?.Wishes : null;
            string Shut(BlockPos p) => running.Contains(Spot(p)) ? "in use by another villager" : wish?.Kept(p.X,p.Z)==true ? "on land that is kept free" : Said(p)==Membership.Wish.Kept ? "in a room that nobody may use" :
                !MayHandle(World,p,owner) || ReservedMill(p) ? "locked or not yours to use" : null;
            var land=village?.Estate is { } ours && ours.Middle==centre ? ours : Estate.New(centre);
            bool Inside(BlockPos p) => SettlementLogic.InBounds(land,p.dimension,p.X,p.Y,p.Z);
            // Asking about locks is slow, so ask only for the best ones. The player's choice is always among them.
            IEnumerable<BlockPos> Best(IEnumerable<BlockPos> cells,int count,System.Func<BlockPos,double> cost) =>
                cells.Where(Inside).OrderBy(p=>chosen.Contains(Spot(p)) ? double.MinValue : cost(p)).Take(count);
            int[] levels=trade.Kind=="tree" ? Enumerable.Range(-Wilds.Below,Wilds.Below+Wilds.Above+1).ToArray() : new[] {0}; // #910
            double Walk(BlockPos p) => BlockFacing.HORIZONTALS.Min(d=>levels.Min(y=>floor.GetValueOrDefault(p.AddCopy(d.Normali.X,y,d.Normali.Z),int.MaxValue)));
            bool Tended(BlockPos p) => trade.Kind=="farmland" && World.BlockAccessor.GetBlockEntity(p) is BlockEntityFarmland && Reached(p.UpCopy()); // #620. They stand beside it, one higher.
            bool Reached(BlockPos p) => BlockFacing.HORIZONTALS.Any(d=>floor.ContainsKey(p.AddCopy(d)));

            // The first ceiling above something. A roof over the tools says nothing about a tree further up the hill.
            int Roof(BlockPos p)
            {
                if (trade.Kind is not ("tree" or "site"))
                    for (var up=p.UpCopy();up.Y<=p.Y+trade.Climb;up.Up())
                        if (World.BlockAccessor.GetBlock(up) is var b && (b.SideSolid[BlockFacing.UP.Index] || b.SideSolid[BlockFacing.DOWN.Index]) &&
                            b.BlockMaterial!=EnumBlockMaterial.Leaves) return up.Y;
                return int.MaxValue;
            }

            // #159. Someone else works there, or this villager could never use it.
            Part Main(BlockPos p,string busy,Trade order=null) => Shuns?.Contains(Spot(p))==true ? new(trade.Kind,Spot(p),"where they work now",Barred:true) :
                others.TryGetValue(Spot(p),out var who) ? new(trade.Kind,Spot(p),"the workplace of "+who.Name,Barred:true,Theirs:who.Waits) :
                Shut(p) is { } shut ? new(trade.Kind,Spot(p),shut,Barred:true) : new(trade.Kind,Spot(p),busy,Rank:Rank(p),Order:order,Roof:Roof(p));

            var piles=village?.Shelves ?? Array.Empty<Site>();
            var seen=SettlementScan.Stations(api,land).Select(s=>(At:Spot(s.At),s.Entity,Kind:StationKind(s.Entity)))
                .Where(s=>s.Kind=="chest" || s.Kind==trade.Kind || trade.Stations.Any(t=>t.Kind==s.Kind))
                // #277. What a camp brought along for its house is for the builder. #902. The first builder of a village begins with the chest that all of them use.
                .Where(s=>trade.Kind=="site" ? !piles.Contains(s.At) || chosen.Contains(s.At) : !piles.Contains(s.At) && s.At!=village?.Trunk).ToArray();
            List<Part> SpentParts()
            {
                var found = new List<Part>();
                foreach (var p in KnownBloomeries())
                {
                    if (!Inside(p) || !CanRebuild(p, owner, out bool basePlaced) || !Reached(p)) continue;
                    var spentSite = Spot(p);
                    var stocks = seen.Where(s => s.Kind == "chest" && (chosen.Contains(s.At) || TradePlaces.Near(trade, s.At, spentSite)) &&
                            !others.ContainsKey(s.At) && Shut(Block(s.At)) == null)
                        .Select(s => (s.Entity as IBlockEntityContainer)?.Inventory?.Select(Stocked).ToArray() ?? Array.Empty<Stock>())
                        .Where(g => g.Length > 0);
                    int needed = FreeProduction ? (basePlaced ? GlassParts.ChimneyBricks : GlassParts.BaseBricks + GlassParts.ChimneyBricks) : GlassParts.BestBricksNeeded(stocks, basePlaced);
                    found.Add(Main(p, null, Production(GlassParts.RebuildTrade(Trade.All["glass"], needed))));
                }
                return found;
            }
            var parts=trade.Kind switch
            {
                "tree" => (trade.Reach==Trade.Afar ? Trees(owner,trade.Only) : Best(Trunks(floor.Keys,trade.Only),24,Walk)).Select(p=>(At:p,Logs:TrunkSize(p)))
                    .Select(t=>Main(t.At,null,trade.Fell(Math.Min(MaxTrunk,t.Logs)))).ToList(),
                "pit" => Best(KilnPits(floor.Keys),12,Walk).Select(p=>Main(p,Shut(p.DownCopy()) ?? KilnBusy(p.DownCopy(),owner))).ToList(),
                "spent" => SpentParts(),
                // #869. The wall runs outside of the village, and so does the ground in front of some of its pieces. They walk there, as everybody who helps them does.
                "site" => chosen.Select(Block).Where(p=>SettlementLogic.InBounds(land,p.dimension,p.X,p.Y,p.Z,village?.Walks ?? 0) && World.BlockAccessor.GetBlockEntity(p)==null)
                    .Select(p=>Main(p,Reached(p) ? null : "out of reach")).ToList(),
                _ => new List<Part>()
            };
            var mains=seen.Where(s=>s.Kind==trade.Kind).Select(s=>s.At).Concat(parts.Select(p=>p.At)).ToArray();
            if (trade.Kind=="pit")
                foreach (var pit in mains)
                    parts.AddRange(Best(floor.Keys.Where(c=>IsBench(c,pit)),8,
                            c=>Crowd(c)*1000+Math.Abs(c.X-pit.X)+Math.Abs(c.Z-pit.Z))
                        .Where(c=>!parts.Any(p=>p.At==Spot(c))).Select(c=>new Part("floor",Spot(c),Shut(c),null,Crowd(c),Roof:Roof(c))).ToArray());

            parts.AddRange(seen.Where(s=>chosen.Contains(s.At) || mains.Any(m=>TradePlaces.Near(trade,s.At,m))).Select(s=>
            {
                var p=Block(s.At);
                var box=(s.Entity as IBlockEntityContainer)?.Inventory;
                bool open=box!=null && World.AllOnlinePlayers.Any(box.HasOpened);
                // The player may let two villagers share a chest.
                bool taken=others.TryGetValue(s.At,out var who) && !(s.Kind=="chest" && chosen.Contains(s.At));
                string never=(s.Kind==trade.Kind || trade.Kind=="tree") && Shuns?.Contains(s.At)==true ? "where they work now" : taken ? (s.Kind==trade.Kind ? "the workplace of " : "part of the workplace of ")+who.Name :
                    Shut(p) ?? (!open && s.Kind=="chest" && Storehouse(World,p,owner)==null ? "a kind that villagers cannot use yet" :
                    Reached(p) || Tended(p) ? null : "out of reach. Something may stand in the way, or it is too high to climb");
                var goods=s.Kind=="chest" ? box.Select(Stocked).ToArray() : null;
                // #425. Whoever works at a chest takes one with something that they need in it, or else an empty one. They choose no chest of the player.
                if (trade.Duty!=null && s.Kind==trade.Kind && !chosen.Contains(s.At) && goods.Any(g=>g.Code!=null) && !Crafters.Uses(trade.Duty,goods.Select(g=>g.Code))) never??="full of other things";
                var (room,slept)=village?.HouseRoom(s.At) ?? default; // #902. They would rather not take their goods out of a bedroom.
                return new Part(s.Kind,s.At,never ?? (open ? "open" : StationBusy(World,s.Entity)),goods,Rank:2*Rank(p,s.Kind=="chest")+(trade.Duty!=null && goods?.All(g=>g.Code==null)==true ? 1 : 0)+(slept && s.Kind=="chest" ? 4 : 0),Barred:never!=null,Theirs:taken && who.Waits,Roof:Roof(p),Room:room,Slept:slept);
            }));
            // Stations of other trades matter too, because chests stand around them.
            parts.AddRange(others.Where(o=>o.Value.Kind!="chest" && !parts.Any(p=>p.At==o.Key))
                .Select(o=>new Part(o.Value.Kind,o.Key,"part of the workplace of "+o.Value.Name,Barred:true,Theirs:o.Value.Waits,Roof:Roof(Block(o.Key)))).ToArray());
            return parts.ToArray();
        }

        // Neighbouring cells that something stands on. Work on an open floor is in nobody's way.
        int Crowd(BlockPos cell) => BlockFacing.HORIZONTALS.Count(d=>!Footing(cell.AddCopy(d)));

        // Clear floor to form clay on, away from the fire. The pit is given by the cell above it.
        bool IsBench(BlockPos cell,Site pit) => TradePlaces.Near(Trade.All["potter"],Spot(cell),pit) &&
            Math.Abs(cell.X-pit.X)+Math.Abs(cell.Z-pit.Z)>2 && Vacant(cell) && Crowd(cell)<4;

        // The places of the last order. Its note may call them something else.
        IReadOnlyDictionary<string,Site> searched;

        // Chooses the places for one order. Check gets each complete workplace and throws if it will not do.
        Found Search(Trade trade,IPlayer owner,Site centre,Chosen chosen,Action<Found> check)
        {
            trade=Production(trade);
            var parts=Parts(trade,owner,centre,chosen.Values.ToArray());
            var (found,problem)=TradePlaces.Find(Spot(Pos.AsBlockPos),trade,parts,Named(parts,chosen),chosen,at=>
            {
                try { check(at); return null; }
                catch (InvalidOperationException e) { return e.Message; }
            });
            searched=found?.Places;
            return found ?? throw new InvalidOperationException(problem);
        }

        // Players know a pit by its floor.
        System.Func<Site,string> Named(Part[] parts,Chosen chosen)
        {
            var pits=parts.Where(p=>p.Kind=="pit").Select(p=>p.At).Append(chosen.GetValueOrDefault("kiln")).ToHashSet();
            return at=>Membership.DisplayLocation(World,pits.Contains(at) ? Block(at).DownCopy() : Block(at));
        }

        // #159. Where this villager will work, or null, and what is still missing there. Shared: what a farmer needs lies in a chest of all of them (#908).
        internal (Dictionary<string,Site> Places,string Problem) Settle(string duty,IPlayer owner,Site centre,Chosen chosen,bool shared=false)
        {
            var here=Spot(Pos.AsBlockPos);
            (Dictionary<string,Site> Places,string Problem) Look(Trade trade)
            {
                trade=Production(trade);
                var parts=Parts(trade,owner,centre,chosen.Values.ToArray());
                return shared ? TradePlaces.Shared(here,trade,parts,Named(parts,chosen),chosen) : TradePlaces.Home(here,trade,parts,Named(parts,chosen),chosen);
            }
            var home=Look(duty=="smith" ? Equipped(Carrier()?.Inventory) : Trade.All[duty]);
            if (duty!="glass" || (home.Places!=null && home.Problem==null)) return home;
            // They can go on where they broke their last bloomery, or where a predecessor worked before dying (#673).
            if (Look(Rebuild) is {Places:not null} again) return again;
            var picked = chosen.GetValueOrDefault("bloomery");
            var match = duty == "glass" ? KnownBloomeries().FirstOrDefault(b => picked == null || Spot(b) == picked) : null;
            return match != null && NoRoom(match,owner) is { } full ? (null,full) : home;
        }

        // #181. Updates a workplace while keeping existing chests and small stations at the same main place.
        internal (Dictionary<string,Site> Places,string Problem) UpdateWorkplace(string duty,IPlayer owner,Site centre,Chosen chosen,bool storeExplicit)
        {
            var here=Spot(Pos.AsBlockPos);
            (Dictionary<string,Site> Places,string Problem) Look(Trade trade)
            {
                var parts=Parts(trade,owner,centre,chosen.Values.ToArray());
                return TradePlaces.UpdateWorkplace(here,trade,parts,Named(parts,chosen),chosen,storeExplicit);
            }
            var home=Look(duty=="smith" ? Equipped(Carrier()?.Inventory) : Trade.All[duty]);
            if (duty!="glass" || (home.Places!=null && home.Problem==null)) return home;
            if (Look(Rebuild) is {Places:not null} again) return again;
            var picked = chosen.GetValueOrDefault("bloomery");
            var match = duty == "glass" ? KnownBloomeries().FirstOrDefault(b => picked == null || Spot(b) == picked) : null;
            return match != null && NoRoom(match,owner) is { } full ? (null,full) : home;
        }

        // #642. What is wrong with the places that a player picked. They may have found another one for it since, and then nothing is missing there.
        internal string Refused(string duty,IPlayer owner,Site centre,Chosen chosen)
        {
            var trade=duty=="smith" ? Equipped(Carrier()?.Inventory) : Trade.All[duty];
            trade=Production(trade);
            var parts=Parts(trade,owner,centre,chosen.Values.ToArray());
            return TradePlaces.Find(Spot(Pos.AsBlockPos),trade,parts,Named(parts,chosen),chosen).Problem;
        }

        // Something that belongs to a workplace is not there any more. It counts as there while nobody can see it.
        internal bool Lost(string kind,Site at)
        {
            var map=World.BlockAccessor;
            return map.GetChunkAtBlockPos(Block(at))!=null && StationKind(map.GetBlockEntity(Block(at)))!=kind;
        }

        // Someone took the station away, or filled in the pit. Glassmakers break their own bloomery. Null when
        // it cannot be seen now.
        internal bool? StationGone(string duty,Site at)
        {
            var p=Block(at);
            var map=World.BlockAccessor;
            if (OpenOrder!=null || map.GetChunkAtBlockPos(p)==null) return null;
            var there=map.GetBlockEntity(duty=="potter" ? p.DownCopy() : p);
            return duty switch
            {
                "potter" => there==null && !KilnShape(World,p.DownCopy()),
                "arborist" or "builder" => StationKind(there)!="chest",
                "glass" => StationKind(there)!="bloomery" && !KnownBloomeries().Any(b=>p.Equals(b)),
                _ => StationKind(there)!=Trade.All[duty].Kind
            };
        }

        // The place that the player looks at counts as chosen when this trade works at such a place. Someone who
        // has a workplace stays there, wherever the player looks.
        internal void Point(string duty,IPlayer who,BlockPos pit,Chosen chosen)
        {
            var trade=Trade.All[duty];
            var map=World.BlockAccessor;
            void Pick(BlockPos at) { if (!chosen.Owns(trade.Place)) chosen.Pick(trade,trade.Place,Spot(at)); }
            if (pit!=null && duty=="potter") chosen.Pick(trade,"kiln",Spot(pit.UpCopy()));
            if (who.CurrentBlockSelection is not {Position: { } p} look) return;
            var above=p.UpCopy();
            if (duty=="arborist" && IsMarkedWood(map.GetBlock(p)))
            {
                while (IsMarkedWood(map.GetBlock(p.DownCopy()))) p=p.DownCopy();
                Pick(p);
            }
            // They look at the pit to choose it, or anywhere. So a floor counts only if the villager can work there.
            else if (duty=="potter" && pit!=null && look.Face==BlockFacing.UP && IsBench(above,chosen["kiln"]) &&
                Look(who,Pos.AsBlockPos,new[] {above}).Ways.To(At(above))!=null) chosen["bench"]=Spot(above);
            else if (duty=="glass" && look.Face==BlockFacing.UP && KnownBloomeries().Any(b=>above.Equals(b))) Pick(above);
            else if (duty=="glass" && StationKind(map.GetBlockEntity(p.DownCopy()))=="bloomery") Pick(p.DownCopy());
            else if (StationKind(map.GetBlockEntity(p))==trade.Kind) Pick(p);
        }

        internal string StartOrder(string duty,IPlayer owner,Site centre,Chosen chosen,out IReadOnlyDictionary<string,Site> places)
        {
            if (CannotStart(duty) is { } busy) throw new InvalidOperationException(busy);
            if (Tired(duty)) throw new InvalidOperationException($"{GetName()} is too tired for more work today, and needs a night in bed first");
            GetUp();
            var pack=GetBehavior<EntityBehaviorVillagerInv>()?.Inventory;
            if (duty!="smith" && pack!=null && (pack.Count!=6 || pack.Any(s=>!s.Empty)))
                throw new InvalidOperationException("Need six free pack slots");
            var trade=duty is "potter" or "smith" ? Needs(duty) : Trade.All[duty]; // #482, #639
            var (batch,station,said)=duty switch
            {
                "smith" => PlanSmith(trade,owner,centre,chosen,pack),
                "arborist" => PlanArborist(trade,owner,centre,chosen),
                "potter" => PlanPotter(trade,owner,centre,chosen),
                "glass" => PlanGlass(trade,owner,centre,chosen),
                "cook" => PlanCook(trade,owner,centre,chosen),
                "baker" => PlanBaker(trade,owner,centre,chosen),
                "builder" => PlanBuilder(trade,owner,centre,chosen),
                _ => throw new InvalidOperationException("Unknown trade")
            };
            places=searched;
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
            aside=null;
            switch (batch)
            {
                case SmithBatch b: smithBatch=b; Stat("blows",0); break;
                case ArboristBatch b: arboristBatch=b; break;
                case PotterBatch b: potterBatch=b; Stat("claySteps",0); break;
                case GlassBatch b: glassBatch=b; break;
                case CookBatch b: cookBatch=b; break;
                case BakerBatch b: bakerBatch=b; break;
                case BuilderBatch b: builderBatch=b; break;
            }
        }
    }
}
