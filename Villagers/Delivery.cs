using System;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // Live references pin all endpoints. Loss of an endpoint never authorizes its replacement.
        sealed class Shipment
        {
            internal string Order, Person, Save, Owner, Ticket, Stage, Grain, Flour;
            internal BlockPos Source, Mill, Store;
            internal IInventory Stock, Quern, Destination;
            internal EntityBehaviorVillagerInv Pack;
            internal ItemStack Batch;
            internal ItemSlot Spelt;
            internal ItemSlot Hand => Pack.Inventory[0];
            internal BlockPos Target => Stage == "fetch" ? Source : Stage == "deposit" ? Store : Mill;
        }

        Shipment shipment;
        internal bool HasDelivery => Read("freight") != "";

        internal static bool MayHandle(IWorldAccessor world, BlockPos p, IPlayer owner)
        {
            var locks = world.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>();
            return owner?.Entity?.Alive == true && owner.Entity.Pos.Dimension == p.dimension &&
                world.BlockAccessor.GetChunkAtBlockPos(p) != null &&
                world.Claims.TestAccess(owner,p,EnumBlockAccessFlags.Use) == EnumWorldAccessResponse.Granted &&
                locks != null && locks.GetReinforcment(p)?.Locked != true && !locks.IsLockedForInteract(p,owner);
        }

        // A reed chest shares its block code with other baskets, including loot containers.
        // Only the ordinary shared reed inventory is village stock.
        static bool TradeStorage(string code, IBlockEntityContainer box) => code switch
        {
            "game:chest-east" or "game:chest-west" or "game:chest-north" or "game:chest-south" => true,
            "game:stationarybasket-east" or "game:stationarybasket-west" or
            "game:stationarybasket-north" or "game:stationarybasket-south" =>
                box is BlockEntityGenericTypedContainer { type: "reed", isPerPlayer: false, retrieveOnly: false },
            _ => false
        };

        internal static IInventory Storehouse(IWorldAccessor world, BlockPos p, IPlayer owner)
        {
            if (!MayHandle(world,p,owner) || world.BlockAccessor.GetBlockEntity(p) is not IBlockEntityContainer box ||
                !TradeStorage(world.BlockAccessor.GetBlock(p).Code.ToString(), box))
                return null;
            var slots = box.Inventory;
            return slots == null || slots.PutLocked || slots.TakeLocked || world.AllOnlinePlayers.Any(slots.HasOpened)
                ? null : slots;
        }

        EntityBehaviorVillagerInv Carrier()
        {
            var pack = GetBehavior<EntityBehaviorVillagerInv>();
            if (pack != null) return pack;
            pack = new EntityBehaviorVillagerInv(this);
            pack.Initialize(Properties, JsonObject.FromJson("{\"dropContentsOnDeath\":true}"));
            Behaviours.Add(this,pack);
            return pack;
        }

        bool ReservedMill(BlockPos at) => ((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>().Any(r =>
            !ReferenceEquals(r,this) && r.Alive && (r.Assigned || r.HasDelivery || r.OpenOrder!=null) && r.OpenOrder?.Aside!=true && r.Station.Equals(at));

        internal string StartDelivery(IPlayer owner, BlockPos source, BlockPos mill, BlockPos store)
        {
            if (!InVillageWorld() || Assigned || Settling || HasDelivery || !Society.Installed ||
                !MayHandle(World,mill,owner) || ReservedMill(mill) || source.Equals(store))
                throw new InvalidOperationException("Delivery unavailable.");
            var slots = Quern(World,mill,owner);
            var stock = Storehouse(World,source,owner);
            var dest = Storehouse(World,store,owner);
            if (slots == null || !slots[0].Empty || !slots[1].Empty || stock == null || dest == null)
                throw new InvalidOperationException("Need an empty quern and accessible chests.");
            var spelt = FreeProduction ? new DummySlot(Ingredient("grain-spelt",1)) : stock[0];
            var batch = spelt.Itemstack;
            var product = batch?.Collectible.GetGrindingProperties(World,batch)?.GroundStack?.ResolvedItemstack;
            if (batch?.Collectible.Code.ToString() != "game:grain-spelt" || batch.StackSize < 1 ||
                product?.Collectible.Code.ToString() != "game:flour-spelt" || product.StackSize != 1)
                throw new InvalidOperationException("Need millable spelt in the first supply slot.");
            if (!dest.Any(s => s.CanTakeFrom(new DummySlot(product))))
                throw new InvalidOperationException("Store has no free slot for flour.");
            var pack = Carrier();
            if (!pack.Inventory[0].Empty) throw new InvalidOperationException("Resident is already carrying something.");
            AssignDuty(mill, owner, "mill");
            shipment = new Shipment {
                Order = Guid.NewGuid().ToString("N"), Person = Read("identity"), Save = World.SavegameIdentifier,
                Owner = owner.PlayerUID, Ticket = Attributes.GetString(Key+"ticket"), Stage = "fetch",
                Source = source.Copy(), Mill = mill.Copy(), Store = store.Copy(), Stock = stock, Spelt = spelt,
                Quern = slots, Destination = dest, Pack = pack, Batch = batch,
                Grain = batch.Collectible.Code.ToString(), Flour = product.Collectible.Code.ToString()
            };
            Write("delivery", shipment.Order);
            Write("input", shipment.Grain);
            MarkFreight();
            return "Delivering one batch of spelt flour. Order " + shipment.Order;
        }

        internal string RetryDelivery(IPlayer owner)
        {
            if (shipment == null || Assigned || Settling || Read("job") != "blocked" ||
                owner.PlayerUID != shipment.Owner || !HasPermit(shipment.Ticket) ||
                OurVillage?.Permit(this,owner.PlayerUID,"mill") != shipment.Ticket ||
                ReservedMill(shipment.Mill) ||
                ValidateShipment(owner) is string)
                throw new InvalidOperationException("Cannot retry. Check the order, inventory and original grant.");
            Write("job","mill");
            WatchedAttributes.SetBool(Key+"paused",false);
            return "Resuming " + Read("freight");
        }

        // This is a server-only witness, never an item source. The original hand slot must survive.
        string FreightWitness(Shipment d) => FormattableString.Invariant(
            $"1|{d.Order}|{d.Save}|{d.Person}|{d.Owner}|{d.Ticket}|{d.Mill.dimension}|{d.Mill.X},{d.Mill.Y},{d.Mill.Z}|{d.Store.dimension}|{d.Store.X},{d.Store.Y},{d.Store.Z}|{World.BlockAccessor.GetBlock(d.Store).Code}|{Stat("orders")}|{d.Stage}|{d.Flour}");

        internal string RecoverDelivery(IPlayer owner, string order, BlockPos site, IInventory slots)
        {
            if (!InVillageWorld() || Assigned || Settling || shipment != null || !HasDelivery ||
                Read("job") != "blocked" || !Guid.TryParseExact(order,"N",out _) || order != Read("delivery") ||
                owner.PlayerUID != Attributes.GetString(Key+"owner") || site == null || slots == null ||
                !ReferenceEquals(Storehouse(World,site,owner),slots))
                throw new InvalidOperationException("No matching interrupted order.");
            var pack = GetBehavior<EntityBehaviorVillagerInv>();
            var batch = pack?.Inventory[0].Itemstack;
            if (batch?.Collectible?.Code?.ToString() != "game:flour-spelt" || batch.StackSize != 1)
                throw new InvalidOperationException("Cannot verify the carried flour.");
            var candidate = new Shipment {
                Order = order, Person = Read("identity"), Save = World.SavegameIdentifier, Owner = owner.PlayerUID,
                Ticket = Attributes.GetString(Key+"ticket"), Mill = Station, Store = site.Copy(),
                Destination = slots, Pack = pack, Batch = batch, Stage = "deposit",
                Grain = "game:grain-spelt", Flour = "game:flour-spelt"
            };
            if (Attributes.GetString(Key+"handoff") != FreightWitness(candidate))
                throw new InvalidOperationException("Order or original destination changed.");
            shipment = candidate;
            try { return RetryDelivery(owner); }
            catch { shipment = null; throw; }
        }

        string ValidateShipment(IPlayer owner)
        {
            var d = shipment;
            if (d == null || owner?.PlayerUID != d.Owner || d.Person != Read("identity") ||
                d.Save != World.SavegameIdentifier || d.Order != Read("delivery") || !HasPermit(d.Ticket) ||
                !ReferenceEquals(World.GetEntityById(EntityId),this) || !Station.Equals(d.Mill) ||
                !ReferenceEquals(GetBehavior<EntityBehaviorVillagerInv>(),d.Pack) ||
                d.Target.dimension != Pos.Dimension || Pos.SquareDistanceTo(d.Target.X+.5,d.Target.Y,d.Target.Z+.5)>96*96)
                return "Delivery identity or location changed";
            if (!ReferenceEquals(Storehouse(World,d.Store,owner),d.Destination))
                return "Store changed or unavailable";
            if (d.Stage == "fetch" && d.Spelt is DummySlot && !FreeProduction) return "Creative supply ended";
            if (d.Stage == "fetch" && !ReferenceEquals(Storehouse(World,d.Source,owner),d.Stock))
                return "Supply chest changed or unavailable";
            if (d.Stage != "deposit" && (!MayHandle(World,d.Mill,owner) ||
                !ReferenceEquals(Quern(World,d.Mill,owner),d.Quern))) return "Quern changed or unavailable";
            bool carried = d.Stage is "load" or "deposit";
            var current = d.Stage switch {
                "fetch" => d.Spelt, "grind" => d.Quern[0], "collect" => d.Quern[1],
                "load" or "deposit" => d.Hand, _ => null
            };
            if (current == null || !ReferenceEquals(current.Itemstack,d.Batch) ||
                current.StackSize < 1 || (d.Stage != "fetch" && current.StackSize != 1) ||
                current.Itemstack.Collectible.Code.ToString() != (d.Stage is "collect" or "deposit" ? d.Flour : d.Grain) ||
                (!carried && !d.Hand.Empty)) return "Batch changed";
            if (d.Stage != "deposit" && ((d.Stage != "grind" && !d.Quern[0].Empty) ||
                (d.Stage != "collect" && !d.Quern[1].Empty))) return "Quern is occupied";
            return null;
        }

        void MarkFreight()
        {
            var d = shipment;
            Attributes.SetString(Key+"handoff",d.Stage == "deposit" ? FreightWitness(d) : "");
            var (description, site) = d.Stage switch {
                "fetch" => ("Grain in supply chest ",d.Source),
                "load" => ("Carrying grain to quern ",d.Mill),
                "grind" => ("Grain loaded at quern ",d.Mill),
                "collect" => ("Flour ready at quern ",d.Mill),
                "deposit" => ("Carrying flour to store ",d.Store),
                _ => ("Delivered to ",d.Store)
            };
            string where = description + Membership.DisplayLocation(World,site);
            Write("freight",where);
            Write("activity",where);
            Write("cargo",d.Hand.Empty ? "" : d.Hand.StackSize + " " + d.Hand.Itemstack.Collectible.Code);
            World.Logger.Notification("Village delivery {0} {1} at {2}, cargo {3}",d.Order,description+site,Pos.XYZ,Read("cargo"));
        }

        void AdvanceDelivery(string stage)
        {
            var d = shipment;
            d.Stage = stage;
            MarkFreight();
            if (stage == "done")
            {
                Write("job","done");
                int prior = Stat("orders");
                if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                Stat("orders",prior+1);
                Write("memory",$"I ground {d.Grain} into {d.Flour} and delivered it to the village store.");
                Write("work-" + (prior+1),Read("memory"));
                RememberWork("mill",d.Flour.Replace(":","/"),d.Store,d.Order);
                Write("freight","");
                shipment = null;
            }
            Acknowledge(true,stage == "done");
        }

        void Transfer(ItemSlot from, ItemSlot to, BlockPos at, string next)
        {
            var d = shipment;
            if (to == null || (next != "done" && !to.Empty) || !to.CanTakeFrom(from) || !from.CanTake())
            {
                action.Engine.DestinationFull = next == "done" && to == null;
                Decline(action.Engine.DestinationFull ? "Store full. I still have the flour." : "No room to transfer this batch.");
                return;
            }
            int before = from.StackSize;
            int existing = to.StackSize;
            string code = from.Itemstack.Collectible.Code.ToString();
            Write("unsettled",action.Intent.Token);
            try
            {
                int moved = from.TryPutInto(World,to,1);
                d.Pack.storeInv();
                World.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
                if (moved == 0 && from.StackSize == before && to.StackSize == existing)
                {
                    Write("unsettled","");
                    Decline("Transfer refused");
                    return;
                }
                if (moved != 1 || from.StackSize != before-1 || to.StackSize != existing+1 ||
                    to.Itemstack?.Collectible.Code.ToString() != code)
                {
                    StopForReview("Transfer could not be verified");
                    return;
                }
                d.Batch = to.Itemstack;
                AdvanceDelivery(next);
            }
            catch (Exception ex) { StopForReview("Transfer interrupted: " + ex.GetType().Name); }
        }

        void DeliveryTick(float dt)
        {
            var d = shipment;
            var owner = Founder.Beside(this,Attributes.GetString(Key+"owner"));
            var problem = ValidateShipment(owner);
            if (problem != null) { Decline(problem); return; }
            if (Read("unsettled") != "") { StopForReview("Unconfirmed transfer"); return; }
            var target = d.Target;
            if (action == null)
            {
                if (!Society.Installed) { StopForReview("Society Sim unavailable"); return; }
                action = new Execution {
                    Identity = d.Person, WorldId = d.Save, Owner = d.Owner,
                    Engine = new Society.Actions(d.Save,d.Person,d.Order,new Need("energy",Stat("energy"),3))
                        { AlreadyAtTarget = Adjacent(target) }
                };
                Api.Event.OnEntityDespawn += EndExecution;
            }
            var a = action;
            if (a.Site == null || !target.Equals(a.Site))
            {
                a.Site = target.Copy();
                a.Surveyed = false;
                a.Replans = 0;
                a.Crossings = 0;
                a.Face = null;
            }
            bool near = Adjacent(target);
            var grind = d.Stage == "grind";
            int duration = 32 - Stat("milling");
            int progress = Stat("progress");
            if (grind && (duration <= 0 || progress < 0 || progress >= duration))
            { StopForReview("Invalid milling progress"); return; }
            if (a.Intent == null && a.Choice == null)
            {
                string order = d.Order, observed = d.Stage;
                Write("activity","Considering " + Read("freight"));
                a.Choice = Task.Run(() => a.Engine.NextMill(order,observed,grind ? duration-progress : duration));
                return;
            }
            if (a.Choice != null && !AcceptChoice(a)) return;
            a.Time += dt * Pace(a);
            var verb = a.Intent.Offer.Verb;
            if (verb == "walk")
            {
                if (PassageStep(a,owner,dt)) return;
                if (!near)
                {
                    Approach(target,dt);
                    Write("activity", Assigned ? Read("freight") : "No route. " + Read("freight"));
                    if (!Assigned) Acknowledge(false,true);
                    return;
                }
                Halt();
                if (a.Time >= .25f) Acknowledge(true,false);
                return;
            }
            if (a.Time < .25f) return;
            a.Time = 0;
            a.Ticks++;
            if (verb == "rest")
            {
                Write("activity","Resting");
                if (a.Ticks == a.Intent.Offer.Duration)
                {
                    Acknowledge(true,false);
                }
                return;
            }
            if (!near || verb != d.Stage) { Decline("Position or delivery step changed"); return; }
            switch (verb)
            {
                case "fetch": Transfer(d.Spelt,d.Hand,d.Source,"load"); break;
                case "load": Transfer(d.Hand,d.Quern[0],d.Mill,"grind"); break;
                case "grind":
                    var product = d.Batch.Collectible.GetGrindingProperties(World,d.Batch)?.GroundStack?.ResolvedItemstack;
                    if (product?.Collectible.Code.ToString() != d.Flour || product.StackSize != 1)
                    { Decline("Milling recipe changed"); return; }
                    MillTick(d.Mill,d.Quern,d.Grain,product);
                    break;
                case "collect": Transfer(d.Quern[1],d.Hand,d.Mill,"deposit"); break;
                case "deposit":
                    var free = d.Destination.FirstOrDefault(s => s.CanTakeFrom(d.Hand));
                    Transfer(d.Hand,free,d.Store,"done");
                    break;
                default: Decline("Unknown delivery step"); break;
            }
        }
    }
}
