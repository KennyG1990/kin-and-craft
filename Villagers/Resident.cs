using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Essentials;
using Vintagestory.GameContent;

namespace VillageSample
{
    // The game rolls outfit slots on the server once and synchronizes them with the entity.
    public partial class Resident : EntityDressedHumanoid
    {
        internal const string Key = "village:";
        public string Read(string key) => WatchedAttributes.GetString(Key + key, "");
        internal void Write(string key, string value)
        {
            if (Read(key) != value) WatchedAttributes.SetString(Key + key, value);
        }
        int Stat(string key) => WatchedAttributes.GetInt(Key + key);
        void Stat(string key, int n) => WatchedAttributes.SetInt(Key + key, n);
        // #259. The game moves nobody who has no player near, by default within 128 blocks. They work wherever a player keeps their land loaded.
        public override void Initialize(EntityProperties properties, ICoreAPI api, long inChunk)
        {
            if (api is ICoreServerAPI server) SimulationRange = Math.Max(SimulationRange, server.Server.Config.MaxChunkRadius * GlobalConstants.ChunkSize);
            base.Initialize(properties, api, inChunk);
        }
        public override string GetName() => Read("name") == "" ? base.GetName() : Read("name");
        public override string GetInfoText() =>
            $"{Read("trade")} · {Read("activity")}\n{TraitNames()}\n{Read("story")}\n{(Read("trade")=="Miller" ? $"Milling {Stat("milling")}/10 · " : "")}{Read("memory")}{Read("smithProblem")}{Read("arboristProblem")}{Read("potterProblem")}{Read("glassProblem")}{Read("cookProblem")}{Read("bakerProblem")}{Read("builderProblem")}{Read("breederProblem")}{Read("farmerProblem")}{Read("butcherProblem")}";

        public override void OnEntitySpawn()
        {
            base.OnEntitySpawn();
            if (Api.Side != EnumAppSide.Server || Read("identity") != "") return;
            bool nell = Code.Path == "resident-nell";
            Write("identity", Born ?? Guid.NewGuid().ToString("N"));
            DrawTraits();
            if (SetTradeProfile(Code.Path.Substring("resident-".Length)))
            {
                DrawSheet();
                OwnName();
                return;
            }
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
            DrawSheet();
            OwnName();
        }

        public BlockPos Station => new BlockPos(Stat("x"), Stat("y"), Stat("z"), Stat("dimension"));
        public bool Assigned => Read("job") is "mill" or "workshop" or "garden" or "weave" or "carpentry" or "smith" or "arborist" or "potter" or "glass" or "cook" or "baker" or "builder" or "breeder" or "farmer" or "butcher" || Crafters.Has(Read("job"));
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
            var permit = OurVillage?.Permit(this,owner.PlayerUID,duty);
            if (permit == null) throw new InvalidOperationException("Missing work agreement.");
            if (action != null || Read("unsettled") != "") throw new InvalidOperationException("Previous action not settled.");
            dispatchAt=Duties.Specialist(duty) ? OurVillage.DispatchAt : 0;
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
            Write("activity", duty=="smith" ? "Checking the workshop" : duty=="builder" ? "Looking at the building site" : duty=="arborist" ? "Inspecting timber and tools" : duty=="potter" ? "Preparing clay and pit kiln" : duty=="glass" ? "Checking quartz and bloomery" : duty=="cook" ? "Checking pot and hearth" : duty=="baker" ? "Checking flour, water and oven" : duty=="breeder" ? "Looking after the animals" : duty=="farmer" ? "Looking at the beds" : duty=="butcher" ? "Sharpening the knife" : Crafters.Has(duty) ? "Looking at what is needed" : "Checking the quern");
        }

        public void Pause(bool pause)
        {
            string duty = OpenOrder?.Duty ?? (Assigned ? Read("job") : null);
            if (duty == null || !HasPermit(OurVillage?.Permit(this,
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
            return at.dimension == p.dimension && (at.Y == p.Y ? Math.Abs(p.X - at.X) + Math.Abs(p.Z - at.Z) == 1 : Wilds.Chops(at.X - p.X, at.Y - p.Y, at.Z - p.Z) && OnSlope(p));
        }
        // #910. On a slope no ground beside a tree is level with it. The place where they have just felled one counts too.
        bool OnSlope(BlockPos p) => arboristBatch?.Trunk?.Equals(p) == true || Stem(World.BlockAccessor, p);

        internal static BlockPos BedFoot(IBlockAccessor map, BlockPos head)
        {
            if (map == null || head == null || map.GetChunkAtBlockPos(head) == null) return null;
            var code = map.GetBlock(head)?.Code?.ToString();
            if (code == null || !code.StartsWith("game:bed-", StringComparison.Ordinal) ||
                !code.Contains("-head-", StringComparison.Ordinal)) return null;
            var face = BlockFacing.FromCode(code.Split('-')[^1]);
            if (face == null) return null;
            var foot = head.AddCopy(face);
            return map.GetChunkAtBlockPos(foot) != null &&
                map.GetBlock(foot)?.Code?.ToString() == code.Replace("-head-", "-feet-") ? foot : null;
        }

        // #840. The way to a bed ends at either half of it, so whoever stands at the foot has arrived, too.
        bool AtWork(BlockPos p) => BedFoot(World.BlockAccessor,p)!=null ? BesideBed(p) : Adjacent(p);

        internal bool BesideBed(BlockPos head)
        {
            if (head == null || Pos.Dimension != head.dimension) return false;
            var foot = BedFoot(World.BlockAccessor, head);
            return BedAccess.Beside(At(Pos.AsBlockPos), At(head), foot == null ? null : At(foot));
        }

        // #180. Dismounting beside a blocked head leaves them on the bed or against a wall; move onto the clear bedside cell.
        internal void StepOffBed(BlockPos head)
        {
            if (head == null) return;
            var foot = BedFoot(World.BlockAccessor, head);
            var here = At(Pos.AsBlockPos);
            Cell? footCell = foot == null ? null : At(foot);
            if (Footing(Pos.AsBlockPos) && BedAccess.Beside(here, At(head), footCell)) return;
            if (BedAccess.WakeSpot(here, At(head), footCell, c => Footing(At(c))) is not { } spot) return;
            var dest = At(spot);
            float y = Level(dest);
            double wy = float.IsNaN(y) ? dest.InternalY : y;
            ServerPos.Motion.Set(0, 0, 0);
            TeleportTo(new Vec3d(dest.X + .5, wy, dest.Z + .5));
            Halt();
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
            if (action != null && StepSettle.ShouldWait(Standing, action.StepWaits))
            {
                action.StepWaits++;
                action.Pause = StepSettle.PauseSeconds;
                ServerPos.Motion.X = 0;
                ServerPos.Motion.Z = 0;
                action.Gate = null;
                action.Surveyed = false;
                Write("activity", "Checking another route");
                return;
            }
            if (dayRoute != null)
            {
                dayRoute.Pause = 1;
                dayRoute.Missed++;
                dayRoute.Gate = null;
                dayRoute.Surveyed = false;
            }
            if (action != null && ++action.Replans < BlockFacing.HORIZONTALS.Length)
            {
                // #515. Somebody may have closed the gap that they went for. Then the next way leads through a door.
                action.Gate = null;
                action.Surveyed = false;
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

        bool Follow(WaypointsTraverser walk, List<Vec3d> way, Action fail)
        {
            walk.FollowRoute(way, Stride, .10f, Halt, fail);
            return walk.Active;
        }

        // In words that a player knows.
        static string Toward(string target) => "Walking to the "+target switch { "supply" or "yard"=>"supply chest", "store"=>"store chest",
            "tools"=>"tool chest", "fire"=>"firepit", "mold"=>"ingot mold", "pit"=>"kiln", _=>target };

        // Work is attached to the station. A path is temporary and must be replanned on load.
        void Approach(BlockPos station, float dt, BlockPos requiredFace = null)
        {
            if (path != null)
            {
                elapsed += dt;
                if (action != null && path.Ready && !Duties.Specialist(Read("job"))) // They say themselves where they go.
                    Write("activity", Read("job") == "mill" ? "Walking to the quern" : "Walking to the workshop");
                if (elapsed > 20 + ((action ?? dayRoute)?.Length ?? 0)) Blocked();
                else path.OnGameTick(dt);
                return;
            }
            var route=action ?? dayRoute;
            CheckWayWake();
            if (route?.Pause>0) { route.Pause-=dt; return; }
            if (route!=null && StepSettle.ShouldWait(Standing,route.StepWaits))
            {
                route.StepWaits++;
                route.Pause=StepSettle.PauseSeconds;
                ServerPos.Motion.X=0;
                ServerPos.Motion.Z=0;
                return;
            }
            if (dayRoute?.Lost==true && action==null)
            {
                var p=Pos.AsBlockPos;
                dayRoute.Pause=wayMemory.Fail(Environment.TickCount64,p.X,p.Y,p.Z);
                dayRoute.Surveyed=false;
                return;
            }
            wayMemory.NoteMoved(Pos.AsBlockPos.X,Pos.AsBlockPos.Y,Pos.AsBlockPos.Z);
            // The way to the nearest side can be free while the side that they need is behind a door.
            if (requiredFace!=null && action!=null && action.Face!=(action.Site,requiredFace))
            {
                action.Face=(action.Site,requiredFace.Copy());
                action.Surveyed=false;
                return;
            }
            if ((action!=null && (Read("job")=="builder" || OwnWay(action.Replans) && (action.Replans==0 || Duties.Specialist(Read("job")) || recovery?.Ending==true)) || dayRoute!=null && action==null) &&
                ClearApproach(station,requiredFace,route.Rights ?? Founder.Beside(this,Attributes.GetString(Key+"owner")),route.Missed>0 || action?.Replans>0) is { } way)
            {
                if (action!=null && toDoor) { Blocked(); return; } // It was closed between two looks.
                var walk=path=new Walker(this);
                if (action?.Replans>0) World.Logger.Notification("Village clear approach {0} to {1} via {2}",EntityId,station,way[0]);
                if (!Follow(walk,way,Blocked) && path==walk) Blocked();
                return;
            }
            var candidates = (requiredFace != null
                    ? (Footing(requiredFace) ? new[] { requiredFace } : Array.Empty<BlockPos>())
                    : Faces(station).Select(At))
                .OrderBy(c => Pos.SquareDistanceTo(c.X + .5, c.Y, c.Z + .5)).ToArray();
            for (int i = 0; i < candidates.Length; i++)
            {
                var next = candidates[(i + (action?.Replans ?? 0)) % candidates.Length];
                var candidate = new Walker(this);
                var destination = new Vec3d(next.X + .5, next.InternalY, next.Z + .5);
                if (action != null)
                {
                    // #262. An entrance on the opposite side of a building can exceed the
                    // flat test's 400 nodes. Queue one bounded search per approach off-thread.
                    path = candidate;
                    Write("activity", "Finding a route");
                    if (!candidate.NavigateTo_Async(destination, Stride, requiredFace == null ? .25f : .09f, Halt, Blocked, Blocked,
                            searchDepth: 4096) && path == candidate) Blocked();
                    return;
                }
                if (candidate.NavigateTo(destination, Stride, .25f, Halt, Blocked, candidate.Stop,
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
        BlockPos trodden; // Their last step.
        // #284. A baby does nothing by itself.
        internal virtual bool Helpless => false;

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (Api.Side == EnumAppSide.Server && State == EnumEntityState.Active) Grip();
            // Beds suggest the player's "lie". The adult villager rig names its pose differently.
            if (Api.Side == EnumAppSide.Client && AnimManager != null)
            {
                bool showHeld = HasDelivery ||
                    ((Read("trade") == "Smith" && Read("smithOrder") != "") ||
                     (Read("trade") == "Arborist" && Read("arboristOrder") != "") ||
                     (Read("trade") == "Potter" && Read("potterOrder") != "") ||
                     (Read("trade") == "Glassmaker" && Read("glassOrder") != "") ||
                     (Read("trade") == "Cook" && Read("cookOrder") != "") ||
                     (Read("trade") == "Baker" && Read("bakerOrder") != "") ||
                     (Read("trade") == "Breeder" && Read("breederOrder") != "") ||
                     (Read("trade") == "Farmer" && Read("farmerOrder") != "") || (Read("trade") == "Butcher" && Read("butcherOrder") != "") || Crafters.Duty(Read("trade")) is { } made && Read(made+"Order") != "" ||
                     (Read("trade") == "Builder" && Read("builderOrder") != "")) || Read("trade") == Guard;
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
                string targetAnim = Alive ? Movement(Read("animCode")) : "";
                bool targetAdd = Read("animAdd") == "1";
                if (activeManagedAnim != null && activeManagedAnim != targetAnim)
                {
                    if (AnimManager.IsAnimationActive(activeManagedAnim)) AnimManager.StopAnimation(activeManagedAnim);
                    activeManagedAnim = null;
                }
                bool continuous = targetAdd || targetAnim is "balanced-walk" or "balanced-run" or "balanced-lie";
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
                HoldTorch();
            }
            if (GetBehavior<PactChannel>() == null) Behaviours.Add(this, new PactChannel(this));
            if (Api.Side != EnumAppSide.Server) return;
            if (Helpless)
            {
                if (!Alive && !buried)
                {
                    buried = true;
                    NoteFallen();
                }
                if (Alive && (reportClock += dt) >= 2) { reportClock = 0; OurVillage?.ReportWorkplace(this); Feel(); }
                return;
            }
            if (!Alive && !buried)
            {
                buried = true;
                NoteFallen();
            }
            if (WatchedAttributes.HasAttribute("villagerinv") &&
                GetBehavior<EntityBehaviorVillagerInv>() == null) Carrier();
            if (!InVillageWorld()) { SyncAnimation(false); return; } // #254. Switched off. They stand where they are and keep what they hold.
            // Without anybody near no way leads anywhere. They go on where they were when somebody comes.
            if (State != EnumEntityState.Active) return;
            if (HasDelivery && shipment == null && Assigned)
            {
                Halt();
                Write("job", "blocked");
                Write("activity", "Delivery interrupted. Review " + Read("freight") + " before resuming.");
            }
            var authority = OurVillage;
            // #230. Where they walk, a path grows.
            if (Alive && authority != null && OnGround && Pos.AsBlockPos is var step && !step.Equals(trodden))
            {
                trodden = step;
                authority.Tread(step, Founder.Beside(this,Attributes.GetString(Key + "owner")));
            }
            if (Alive && authority != null && (reportClock += dt) >= 2)
            {
                reportClock = 0;
                authority.Report(this);
                authority.ReportWorkplace(this);
                Feel();
                if (!Afraid) authority.LookForWork(this);
            }
            if (action != null && !PollResult()) return;
            if (!Alive)
            {
                if (action != null && !HoldGrind()) SuspendAction();
                GetUp();
                StopAmbient();
                SyncAnimation(false);
                if (authority != null && !buried) authority.Died(this);
                buried = true;
                return;
            }
            TellNight(dt, authority);
            if (Flee(dt, authority))
            {
                SyncAnimation(false);
                return;
            }
            if (Fight(dt, authority))
            {
                SyncAnimation(false);
                return;
            }
            if (ClimbOut(dt, authority))
            {
                SyncAnimation(false);
                return;
            }
            if (RecoverOrder(dt))
            {
                StopAmbient();
                SyncAnimation(false);
                return;
            }
            if (ClearDeferredStations(dt, authority))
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
            if (paused)
            {
                // #467. Nobody can send them on a break or end one any more. This is from an older version.
                Pause(false);
                WatchedAttributes.SetBool(Key + "paused", paused = false);
            }
            bool sleeping = Alive && MountedOn is BlockEntityBed && (Read("dayAction") == "rest" || Read("ambient") == "balanced-lie");
            if (!Alive || !Assigned || paused)
            {
                if (action != null && !HoldGrind()) SuspendAction();
                if (Alive && !Assigned && !paused && !HasDelivery && !Settling &&
                    dayToken == null && Read("dayAction") == "" && MountedOn is null or BlockEntityBed &&
                    authority?.DayActive != true && (Read("job") is "" or "done"))
                {
                    AmbientTick(dt, authority);
                }
                else
                {
                    GetUp();
                    StopAmbient();
                }
                SyncAnimation(sleeping);
                return;
            }
            // Whoever walks away takes the land with them, the far end of it first. Nobody works towards a place that is not there.
            if (action?.Site is { } goal && World.BlockAccessor.GetChunkAtBlockPos(goal)==null) { Halt(); SyncAnimation(false); return; }
            GetUp();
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
            if (aside!=null) SideTick(dt);
            else if (builderBatch?.OnTheSide==true) BuilderTick(dt);
            else if (duty=="smith") SmithTick(dt);
            else if (duty=="arborist") ArboristTick(dt);
            else if (duty=="potter") PotterTick(dt);
            else if (duty=="glass") GlassTick(dt);
            else if (duty=="cook") CookTick(dt);
            else if (duty=="baker") BakerTick(dt);
            else if (duty=="builder") BuilderTick(dt);
            else if (HasDelivery) DeliveryTick(dt);
            else SimulateWork(dt);
            if (Duties.Specialist(duty)) KeepOrder(duty);
            SyncAnimation(sleeping);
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
