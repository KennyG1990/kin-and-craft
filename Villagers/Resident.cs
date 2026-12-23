using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Essentials;
using Vintagestory.GameContent;

namespace VillageSample
{
    // The game rolls outfit slots on the server once and synchronizes them with the entity.
    public partial class Resident : EntityDressedHumanoid
    {
        const string Key = "village:";
        public string Read(string key) => WatchedAttributes.GetString(Key + key, "");
        void Write(string key, string value)
        {
            if (Read(key) != value) WatchedAttributes.SetString(Key + key, value);
        }
        int Stat(string key) => WatchedAttributes.GetInt(Key + key);
        void Stat(string key, int n) => WatchedAttributes.SetInt(Key + key, n);
        public override string GetName() => Read("name") == "" ? base.GetName() : Read("name");
        public override string GetInfoText() =>
            $"{Read("trade")} · {Read("activity")}\n{Read("story")}\n{(Read("trade")=="Miller" ? $"Milling {Stat("milling")}/10 · " : "")}{Read("memory")}{Read("smithProblem")}{Read("arboristProblem")}{Read("potterProblem")}{Read("glassProblem")}{Read("cookProblem")}{Read("bakerProblem")}";

        public override void OnEntitySpawn()
        {
            base.OnEntitySpawn();
            if (Api.Side != EnumAppSide.Server || Read("identity") != "") return;
            bool nell = Code.Path == "resident-nell";
            Write("identity", Guid.NewGuid().ToString("N"));
            if (SetTradeProfile(Code.Path.Substring("resident-".Length))) return;
            Write("name", nell ? "Nell" : "Orin");
            Write("trade", nell ? "Botanist" : "Miller");
            Write("story", nell
                ? "I turned a quern for nine winters. I kept the last seeds from our flooded garden and started over on higher ground."
                : "I grew up hungry. The miller let me sleep beside the flour sacks if I helped. I still set some aside for travellers.");
            Write("event", nell ? "rescued seeds" : "fed by a stranger");
            Write("opinion", nell ? "Orin shares what he has." : "Nell taught me to keep seed grain apart.");
            Stat("milling", nell ? 9 : 5);
            Stat("growing", nell ? 8 : 3);
            Stat("energy", Village.ArrivalEnergy(Api, nell ? "nell" : "orin"));
            Write("activity","Available for discussion");
        }

        public BlockPos Station => new BlockPos(Stat("x"), Stat("y"), Stat("z"), Stat("dimension"));
        public bool Assigned => Read("job") is "mill" or "workshop" or "garden" or "weave" or "carpentry" or "smith" or "arborist" or "potter" or "glass" or "cook" or "baker";
        internal Witness Capture()
        {
            int count = Stat("orders");
            if (count < 0 || count > 4096) return null;
            var work = new string[count];
            var facts = new WorkFact[count];
            for (int i = 1; i <= count; i++)
            {
                work[i - 1] = Read("work-" + i);
                var raw = Read("fact-" + i);
                if (raw!="")
                    facts[i-1]=System.Text.Json.JsonSerializer.Deserialize<WorkFact>(raw);
                // Before #223 only the last receipt existed. Never invent missing history.
                if (i == count && work[i - 1] == "") work[i - 1] = Read("memory");
            }
            return new Witness(World.SavegameIdentifier, Read("identity"), GetName(), Read("trade"),
                Read("story"), Read("opinion"), Duties.Training(Read("trade")) ?? "unassigned", Read("activity"), work,
                Appearance.Read(OutfitSlots, OutfitCodes, Vintagestory.API.Config.GameVersion.ShortGameVersion,
                    likesHair: Code.Path == "resident-nell"), facts);
        }

        void RememberWork(string duty,string product,BlockPos at,string ticket=null)
        {
            var index=Stat("orders");
            var fact=new WorkFact(duty,product,$"{duty}/{at.dimension}/{at.X}/{at.Y}/{at.Z}",
                ticket ?? ("work-"+index),World.Calendar.TotalHours);
            Write("fact-"+index,System.Text.Json.JsonSerializer.Serialize(fact));
        }
        internal void Admitted(int energy) => Stat("energy",energy);
        internal bool HasPermit(string ticket) => ticket != null && Attributes.GetString(Key+"ticket")==ticket;

        public void Assign(BlockPos pos, IPlayer owner) => AssignDuty(pos, owner, "mill");
        double dispatchAt;
        internal void AssignDuty(BlockPos pos, IPlayer owner, string duty)
        {
            if (HasDelivery) throw new InvalidOperationException("Finish the current delivery first.");
            var permit = Membership.For((ICoreServerAPI)Api)?.Permit(this,owner.PlayerUID,duty);
            if (permit == null) throw new InvalidOperationException("Missing work agreement.");
            if (action != null || Read("unsettled") != "") throw new InvalidOperationException("Previous action not settled.");
            dispatchAt=Duties.Specialist(duty) ? Membership.For((ICoreServerAPI)Api).DispatchAt : 0;
            StopAmbient();
            Halt();
            Stat("progress", 0);
            WatchedAttributes.SetBool(Key + "paused", false);
            Stat("x", pos.X);
            Stat("y", pos.Y);
            Stat("z", pos.Z);
            Stat("dimension", pos.dimension);
            Attributes.SetString(Key + "owner", owner.PlayerUID);
            Attributes.SetString(Key + "ticket", permit);
            Write("assignedDuty", duty);
            Write("job", duty);
            Write("activity", duty=="smith" ? "Checking the workshop" : duty=="arborist" ? "Inspecting timber and tools" : duty=="potter" ? "Preparing clay and pit kiln" : duty=="glass" ? "Checking quartz and bloomery" : duty=="cook" ? "Checking pot and hearth" : duty=="baker" ? "Checking flour, water and oven" : "Checking the quern");
        }

        public void Pause(bool pause)
        {
            string duty = OpenOrder?.Duty ?? (Assigned ? Read("job") : null);
            if (duty == null || !HasPermit(Membership.For((ICoreServerAPI)Api)?.Permit(this,
                    Attributes.GetString(Key+"owner"),duty))) return;
            WatchedAttributes.SetBool(Key + "paused", pause);
            if (pause)
            {
                Write("activity", "On break");
                if (!HoldGrind()) SuspendAction();
                Halt();
            }
        }

        public bool Adjacent(BlockPos p)
        {
            var at = Pos.AsBlockPos;
            return at.dimension == p.dimension && at.Y == p.Y && Math.Abs(p.X - at.X) + Math.Abs(p.Z - at.Z) == 1;
        }

        public static IInventory Quern(IWorldAccessor world, BlockPos p, IPlayer player)
        {
            if (player == null || world.Claims.TestAccess(player, p, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted)
                return null;
            var be = world.BlockAccessor.GetBlockEntity(p);
            if (be is not IBlockEntityContainer container || be.Block?.Code?.Domain != "game"
                || be.Block.Code.FirstCodePart() != "quern") return null;
            var slots = container.Inventory;
            if (slots.Count != 2 || slots.PutLocked || slots.TakeLocked || world.AllOnlinePlayers.Any(slots.HasOpened))
                return null;
            return slots;
        }

        WaypointsTraverser path;
        float elapsed;
        void Halt()
        {
            path?.Stop();
            path = null;
            elapsed = 0;
        }

        void Blocked()
        {
            Halt();
            if (action != null && ++action.Replans < BlockFacing.HORIZONTALS.Length)
            {
                Write("activity", "Checking another route");
                return;
            }
            if (action != null && action.Engine.Survey != null && action.Intent?.Offer.Verb == "walk")
            {
                ObstructWalk("No route to the work area");
                return;
            }
            if (action != null) stopReason ??= "No route to the work area";
            Write("job", "blocked");
            if (action != null) Write("activity", "No route to the work area");
            else WaitFor("No route to the quern");
        }

        // A manual break freezes the whole job. Fatigue instead suspends work until rested.
        bool RecoverEnergy()
        {
            if (!WatchedAttributes.GetBool(Key + "resting"))
            {
                if (Stat("energy") > 20) return false;
                WatchedAttributes.SetBool(Key + "resting", true);
            }
            Write("activity", "Resting at the mill");
            Stat("energy", Stat("energy") + 1);
            if (Stat("energy") >= 60)
            {
                WatchedAttributes.SetBool(Key + "resting", false);
                Stat("rests", Stat("rests") + 1);
                Write("activity", "Ready to resume milling");
            }
            return true;
        }

        // The native search may repeatedly aim through a corner where two solid
        // blocks meet. After a miss, walk cell centres on a measured clear floor.
        // Keep doors, elevation changes and long trips with their usual handlers.
        BlockPos ClearApproach(BlockPos station, BlockPos requiredFace)
        {
            var start = Pos.AsBlockPos;
            if (start.Y != station.Y || !StandingFloor(start)) return null;
            var queue = new System.Collections.Generic.Queue<(BlockPos Cell, BlockPos First)>();
            var seen = new System.Collections.Generic.HashSet<BlockPos> { start, station };
            queue.Enqueue((start,null));
            while (queue.Count>0 && seen.Count<1536)
            {
                var (cell,first) = queue.Dequeue();
                if (requiredFace != null ? cell.Equals(requiredFace) :
                    Math.Abs(cell.X-station.X)+Math.Abs(cell.Z-station.Z)==1)
                    return first ?? start;
                foreach (var side in BlockFacing.HORIZONTALS)
                {
                    var next=cell.AddCopy(side);
                    if (seen.Add(next) && Footing(next)) queue.Enqueue((next,first ?? next));
                }
            }
            return null;
        }

        // Work is attached to the station. A path is temporary and must be replanned on load.
        void Approach(BlockPos station, float dt, BlockPos requiredFace = null)
        {
            if (path != null)
            {
                elapsed += dt;
                if (action != null && path.Ready && Read("job")!="smith")
                    Write("activity", Read("job") == "mill" ? "Walking to the quern" : "Walking to the workshop");
                if (elapsed > 20) Blocked();
                else path.OnGameTick(dt);
                return;
            }
            if (action?.Replans>0 && (Duties.Specialist(Read("job")) || recovery?.Ending==true) &&
                ClearApproach(station,requiredFace) is { } cell)
            {
                var walk=path=new WaypointsTraverser(this);
                var next=new Vec3d(cell.X+.5,cell.InternalY,cell.Z+.5);
                World.Logger.Notification("Village clear approach {0} to {1} via {2}",EntityId,station,cell);
                if (!walk.WalkTowards(next,.035f,.10f,Halt,Blocked) && path==walk) Blocked();
                return;
            }
            var access = World.BlockAccessor;
            var faces = BlockFacing.HORIZONTALS.OrderBy(f => Pos.SquareDistanceTo(
                station.X + f.Normali.X + .5, station.Y, station.Z + f.Normali.Z + .5)).ToArray();
            for (int i = 0; i < faces.Length; i++)
            {
                var face = faces[(i + (action?.Replans ?? 0)) % faces.Length];
                var next = station.AddCopy(face);
                if (requiredFace != null && !next.Equals(requiredFace)) continue;
                if (access.GetChunkAtBlockPos(next) == null || access.GetBlock(next).Id != 0
                    || access.GetBlock(next.UpCopy()).Id != 0 || !access.GetBlock(next.DownCopy()).SideSolid[BlockFacing.UP.Index])
                    continue;
                var candidate = new WaypointsTraverser(this);
                var destination = new Vec3d(next.X + .5, next.InternalY, next.Z + .5);
                if (action != null)
                {
                    // #262. An entrance on the opposite side of a building can exceed the
                    // flat test's 400 nodes. Queue one bounded search per approach off-thread.
                    path = candidate;
                    Write("activity", "Finding a route");
                    if (!candidate.NavigateTo_Async(destination, .035f, requiredFace == null ? .25f : .09f, Halt, Blocked, Blocked,
                            searchDepth: 4096) && path == candidate) Blocked();
                    return;
                }
                if (candidate.NavigateTo(destination, .035f, .25f, Halt, Blocked, candidate.Stop,
                        giveUpWhenNoPath: true, searchDepth: 400))
                {
                    path = candidate;
                    Write("activity", "Walking to the quern");
                    return;
                }
                candidate.Stop();
            }
            Blocked();
        }

        float clock, reportClock;
        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            // Beds suggest the player's "lie". The adult villager rig names its pose differently.
            if (Api.Side == EnumAppSide.Client && AnimManager != null)
            {
                bool showHeld = HasDelivery ||
                    ((Read("trade") == "Smith" && Read("smithOrder") != "") ||
                     (Read("trade") == "Arborist" && Read("arboristOrder") != "") ||
                     (Read("trade") == "Potter" && Read("potterOrder") != "") ||
                     (Read("trade") == "Glassmaker" && Read("glassOrder") != "") ||
                     (Read("trade") == "Cook" && Read("cookOrder") != "") ||
                     (Read("trade") == "Baker" && Read("bakerOrder") != ""));
                if (showHeld && WatchedAttributes.HasAttribute("villagerinv"))
                {
                    var pack = Carrier();
                    if (!pack.hideClothing)
                    {
                        // This cargo container also supplies the two hand slots. Its tools
                        // must not be attached as clothing over the resident's own outfit.
                        pack.hideClothing = true;
                        typeof(EntityDressedHumanoid).GetField("ebhv",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(this, pack);
                        MarkShapeModified();
                    }
                }
                string targetAnim = Alive ? Read("animCode") : "";
                bool targetAdd = Read("animAdd") == "1";
                if (activeManagedAnim != null && activeManagedAnim != targetAnim)
                {
                    if (AnimManager.IsAnimationActive(activeManagedAnim)) AnimManager.StopAnimation(activeManagedAnim);
                    activeManagedAnim = null;
                }
                bool continuous = targetAdd || targetAnim is "balanced-walk" or "balanced-lie";
                if (!string.IsNullOrEmpty(targetAnim) &&
                    (activeManagedAnim != targetAnim || (continuous && !AnimManager.IsAnimationActive(targetAnim))))
                {
                    if (!AnimManager.IsAnimationActive(targetAnim))
                    {
                        AnimManager.StartAnimation(new AnimationMetaData {
                            Code = targetAnim,
                            Animation = targetAnim,
                            BlendMode = targetAdd ? EnumAnimationBlendMode.Add : EnumAnimationBlendMode.Average
                        }.Init());
                    }
                    activeManagedAnim = targetAnim;
                }
            }
            if (GetBehavior<PactChannel>() == null &&
                Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD")?.StartsWith("vs-live-test-") == true)
                AddBehavior(new PactChannel(this));
            if (Api.Side != EnumAppSide.Server) return;
            if (InTestWorld() && WatchedAttributes.HasAttribute("villagerinv") &&
                GetBehavior<EntityBehaviorVillagerInv>() == null) Carrier();
            if (HasDelivery && shipment == null && Assigned)
            {
                Halt();
                Write("job", "blocked");
                Write("activity", "Delivery interrupted. Review " + Read("freight") + " before resuming.");
            }
            var authority = Membership.For((ICoreServerAPI)Api);
            if (!Alive && authority != null) authority.Died(this);
            if (Alive && authority != null && (reportClock += dt) >= 2)
            {
                reportClock = 0;
                authority.Report(this);
                authority.ReportWorkplace(this);
            }
            if (action != null && !PollResult()) return;
            if (RecoverOrder(dt))
            {
                StopAmbient();
                SyncAnimation(false);
                return;
            }
            if (action == null && Read("unsettled") != "")
            {
                if (Read("activity") != "Action suspended. Review required.") StopForReview("Unconfirmed action on reload");
                SyncAnimation(false);
                return;
            }
            if (Assigned && authority != null && !HasPermit(authority.Permit(this,Attributes.GetString(Key+"owner"),Read("job"))))
            {
                Decline("Work suspended. Check the village agreement.");
                SyncAnimation(false);
                return;
            }
            bool paused = WatchedAttributes.GetBool(Key + "paused");
            bool sleeping = Alive && MountedOn is BlockEntityBed && (Read("dayAction") == "rest" || Read("ambient") == "balanced-lie");
            if (!Alive || !Assigned || paused)
            {
                if (action != null && !HoldGrind()) SuspendAction();
                if (Alive && !Assigned && !paused && !HasDelivery && !Settling &&
                    dayToken == null && Read("dayAction") == "" && MountedOn == null &&
                    authority?.DayActive != true && (Read("job") is "" or "done"))
                {
                    AmbientTick(dt, authority);
                }
                else
                {
                    StopAmbient();
                }
                SyncAnimation(sleeping);
                return;
            }
            if (dispatchAt>0)
            {
                if (World.Calendar.TotalHours<dispatchAt)
                {
                    Write("activity","Waiting for shift");
                    return;
                }
                dispatchAt=0;
            }
            string duty = Read("job");
            if (duty=="smith") SmithTick(dt);
            else if (duty=="arborist") ArboristTick(dt);
            else if (duty=="potter") PotterTick(dt);
            else if (duty=="glass") GlassTick(dt);
            else if (duty=="cook") CookTick(dt);
            else if (duty=="baker") BakerTick(dt);
            else if (InTestWorld())
            {
                if (HasDelivery) DeliveryTick(dt);
                else SimulateWork(dt);
            }
            else LegacyShift(dt);
            if (Duties.Specialist(duty)) KeepOrder(duty);
            SyncAnimation(sleeping);
        }

        void LegacyShift(float dt)
        {
            var p = Station;
            if (!Adjacent(p))
            {
                if (Pos.Dimension != p.dimension || Pos.SquareDistanceTo(p.X + .5, p.Y, p.Z + .5) > 20 * 20
                    || World.BlockAccessor.GetBlock(p).Code?.FirstCodePart() != "quern")
                {
                    Blocked();
                    return;
                }
                Approach(p, dt);
                return;
            }
            if (path != null) Halt();
            clock += dt;
            if (clock < .25f) return;
            clock = 0;
            if (RecoverEnergy()) return;
            var owner = World.PlayerByUid(Attributes.GetString(Key + "owner"));
            var slots = Adjacent(p) ? Quern(World, p, owner) : null;
            if (slots == null) { WaitFor("Quern unavailable"); return; }
            var input = slots[0].Itemstack;
            if (input == null) { WaitFor("Waiting for grain"); return; }
            if (!slots[1].Empty) { WaitFor("Collect the output first"); return; }
            var product = input.Collectible.GetGrindingProperties(World, input)?.GroundStack?.ResolvedItemstack;
            if (product == null || input.StackSize < 1 || input.Collectible.Code.Domain != "game"
                || input.Collectible.Code.FirstCodePart() != "grain")
            {
                WaitFor("Need a grain with a milling recipe");
                return;
            }
            var material = input.Collectible.Code.ToString();
            if (Read("input") != material)
            {
                Write("input", material);
                Stat("progress", 0);
            }
            MillTick(p, slots, material, product);
        }

        void MillTick(BlockPos p, IInventory slots, string material, ItemStack product)
        {
            Write("activity", "Milling");
            int progress = Stat("progress") + 1;
            int duration = 32 - Stat("milling");
            // Delivery batches settle their cost in Society Sim. The legacy
            // standalone quern has no procedure and still charges per tick.
            if (shipment == null)
            {
                int effort = progress * 8 / duration - (progress - 1) * 8 / duration;
                if (effort > 0) Stat("energy", Stat("energy") - effort);
            }
            Stat("progress", progress);
            if (progress < duration) return;

            // Complete one order on the server thread. The quern owns both stacks.
            var output = product.Clone();
            if (action != null) Write("unsettled", action.Intent.Token);
            if (slots[0].TakeOut(1) == null)
            {
                if (action != null) { Write("unsettled", ""); Decline("Input changed"); }
                return;
            }
            slots[1].Itemstack = output;
            if (shipment != null)
            {
                slots[0].MarkDirty();
                slots[1].MarkDirty();
                World.BlockAccessor.GetBlockEntity(p).MarkDirty(true);
                if (!slots[0].Empty || !ReferenceEquals(slots[1].Itemstack, output))
                {
                    StopForReview("Quern result changed");
                    return;
                }
                shipment.Batch = output;
                AdvanceDelivery("collect");
                return;
            }
            Write("job", "done");
            int prior = Stat("orders");
            // SyncedTreeAttribute treats slashes as path separators on incremental updates.
            if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
            Stat("orders", prior + 1);
            Write("memory", $"I ground {material} into {output.Collectible.Code}.");
            Write("work-" + (prior + 1), Read("memory"));
            RememberWork("mill",output.Collectible.Code.ToString().Replace(":","/"),p);
            Write("activity", "Order complete");
            slots[0].MarkDirty();
            slots[1].MarkDirty();
            World.BlockAccessor.GetBlockEntity(p).MarkDirty(true);
            if (action != null) Acknowledge(true, true);
        }

        void WaitFor(string reason)
        {
            Write("activity", reason);
            if (Stat("progress") != 0) Stat("progress", 0);
        }
    }
}
