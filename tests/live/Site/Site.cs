using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    // Builds what the live trials need: a bed, and the workplace of one trade.
    // It works only in the disposable world of this run.
    public sealed partial class Site : ModSystem
    {
        static readonly BlockPos tools = new(512061, 3, 512017, 0), store = new(512068, 3, 512017, 0),
            head = new(512064, 3, 512021, 0), bed = new(512062, 3, 512021, 0), tree = new(512064, 3, 512014, 0);

        public override void StartServerSide(ICoreServerAPI api)
        {
            Watch(api);
            Typed.Register(api);
            api.ChatCommands.Create("testsite").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
                .WithDescription("Prepare the village test site.").WithArgs(api.ChatCommands.Parsers.Word("op"))
                .HandleWith(args => Run(api, (string)args[0]));
            api.ChatCommands.Create("testwildlife").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
                .WithDescription("Inspect and step Aetherkin Society Sim wildlife.").WithArgs(api.ChatCommands.Parsers.Word("op"), api.ChatCommands.Parsers.OptionalWord("arg"))
                .HandleWith(args => WildlifeTest(api, (string)args[0], args[1] as string));
        }

        public override void Dispose()
        {
            DisposeBench();
            base.Dispose();
        }

        // What a player does with a right click on a villager, and with the tabs of the window that opens.
        public override void StartClientSide(Vintagestory.API.Client.ICoreClientAPI api)
        {
            api.ChatCommands.Create("testlamp").WithDescription("What light somebody gives.").WithArgs(api.ChatCommands.Parsers.Long("id")).HandleWith(args => Lamp.Shine(api.World, (long)args[0]));
            api.ChatCommands.Create("testhud").WithDescription("Hide or show what lies over the picture.").HandleWith(_ =>
            {
                api.Input.GetHotKeyByCode("togglehud").Handler(new Vintagestory.API.Client.KeyCombination());
                return TextCommandResult.Success("Site ready.");
            });
            api.ChatCommands.Create("testrooms").WithDescription("Use the page of buildings.")
                .WithArgs(api.ChatCommands.Parsers.Word("op"), api.ChatCommands.Parsers.OptionalWord("value")).HandleWith(args => Rooms.Run(api, (string)args[0], args[1] as string));
            api.ChatCommands.Create("testpeople").WithDescription("Open the list of villagers, or click on a row.")
                .WithArgs(api.ChatCommands.Parsers.OptionalInt("row", -1)).HandleWith(args => People(api, (int)args[0]));
            api.ChatCommands.Create("testclick").WithDescription("Click on the villager in view, or on a tab.")
                .WithArgs(api.ChatCommands.Parsers.OptionalInt("tab", -1), api.ChatCommands.Parsers.OptionalWord("topic"))
                .HandleWith(args =>
                {
                    const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var self = api.World.Player;
                    var window = api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "VillagerWindow");
                    if ((int)args[0] < 0)
                    {
                        // The client itself looks only while somebody plays in the view of the editor.
                        BlockSelection wall = null;
                        EntitySelection view = null;
                        api.World.RayTraceForSelection(self.Entity.Pos.XYZ.Add(self.Entity.LocalEyePos), self.Entity.Pos.Pitch, self.Entity.Pos.Yaw,
                            self.WorldData.PickingRange, ref wall, ref view, null, e => e.IsInteractable && e != self.Entity);
                        if (view?.Entity is not { } who || who.GetType().Name != "Resident")
                            return TextCommandResult.Error("No villager in view.");
                        who.OnInteract(self.Entity, self.InventoryManager.ActiveHotbarSlot, view.HitPosition, EnumInteractMode.Interact);
                        window = api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "VillagerWindow");
                        return window == null ? TextCommandResult.Error("Nothing opened.") : TextCommandResult.Success("Opened.");
                    }
                    if (window == null) return TextCommandResult.Error("The window is closed.");
                    window.GetType().GetMethod("Turn", inside).Invoke(window, new object[] { (int)args[0] });
                    if ((int)args[0] == 1 && args[1] is string hours)
                        window.GetType().GetMethod("Shift", inside).Invoke(window, new object[] { double.Parse(hours, System.Globalization.CultureInfo.InvariantCulture) });
                    return TextCommandResult.Success("Turned.");
                });
            api.ChatCommands.Create("testsay").WithDescription("Read the talk, or click on a reply that contains these words.")
                .WithArgs(api.ChatCommands.Parsers.OptionalAll("words")).HandleWith(args => Clicks.Say(api, (string)args[0] ?? ""));
            api.ChatCommands.Create("testboard").WithDescription("Open the hiring board in view, read it, pick something from its lists, or press a button.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("what"), api.ChatCommands.Parsers.OptionalInt("row", -1)).HandleWith(args => Clicks.Board(api, (string)args[0] ?? "", (int)args[1]));
            api.ChatCommands.Create("testpage").WithDescription("Open the page of the village, read it, press a button, or type into a field.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("what"), api.ChatCommands.Parsers.OptionalAll("text")).HandleWith(args => Clicks.Page(api, (string)args[0] ?? "", (string)args[1] ?? ""));
            api.ChatCommands.Create("testplace").WithDescription("Read what is said while a house is placed, or press right or escape.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("press")).HandleWith(args => Clicks.Place(api, (string)args[0] ?? ""));
            api.ChatCommands.Create("testmods").WithDescription("Inspect and test the K-menu Mods page.")
                .WithArgs(api.ChatCommands.Parsers.Word("op"), api.ChatCommands.Parsers.OptionalWord("arg"))
                .HandleWith(args => ModsTest(api, (string)args[0], args[1] as string));
        }

        // Opens or closes the list of villagers, as its key does. With a number it clicks on that row.
        static TextCommandResult People(Vintagestory.API.Client.ICoreClientAPI api, int row)
        {
            if (row < 0) return api.Input.HotKeys["village"].Handler(null) ? TextCommandResult.Success("Turned.") : TextCommandResult.Error("Nothing happened.");
            var window = api.Gui.OpenedGuis.First(g => g.GetType().Name == "VillageWindow");
            ((GuiElementFlatList)window.SingleComposer.GetElement("people")).onLeftClick(row);
            return TextCommandResult.Success("Turned.");
        }

        // How tired everybody is, for a villager who says no.
        static TextCommandResult Energy(ICoreServerAPI api, int left)
        {
            foreach (var who in api.World.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident"))
                who.WatchedAttributes.SetInt("village:energy", left);
            return TextCommandResult.Success("Site ready.");
        }

        // Gives everyone these traits, so that a trial can compare them.
        static TextCommandResult Traits(ICoreServerAPI api, string traits)
        {
            foreach (var who in api.World.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident"))
                who.WatchedAttributes.SetString("village:traits", traits);
            return TextCommandResult.Success("Site ready.");
        }

        // How many blocks there are between two corners, without the air.
        static TextCommandResult Count(IWorldAccessor world, int[] c) => TextCommandResult.Success("Count " +
            (from x in Enumerable.Range(c[0], c[3] - c[0] + 1) from y in Enumerable.Range(c[1], c[4] - c[1] + 1) from z in Enumerable.Range(c[2], c[5] - c[2] + 1)
             select world.BlockAccessor.GetBlock(new BlockPos(x, y, z, 0))).Count(b => b.Id != 0 && b.FirstCodePart() != "tallgrass")); // It grows by itself.

        // Where a chest looks, in degrees from the south. The game draws it that way, whatever its block says.
        static TextCommandResult Angle(IWorldAccessor world, int[] c) => TextCommandResult.Success("Angle " +
            (world.BlockAccessor.GetBlockEntity(new BlockPos(c[0], c[1], c[2], 0)) is BlockEntityGenericTypedContainer box ? Math.Round(box.MeshAngle * 180 / Math.PI) : "of nothing"));

        // How many seconds everyone spent on each activity since the last time somebody asked, and how fast they walked.
        static readonly Dictionary<string, float> times = new();
        static readonly Dictionary<long, (Vec3d From, float Since)> walks = new();
        static long tickLast;
        static double tickMaxMs;
        static int tickCount;
        static void Watch(ICoreServerAPI api) => api.Event.RegisterGameTickListener(dt =>
        {
            long stamp = System.Diagnostics.Stopwatch.GetTimestamp();
            if (tickLast > 0)
            {
                double ms = (stamp - tickLast) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (ms > tickMaxMs) tickMaxMs = ms;
                tickCount++;
            }
            tickLast = stamp;
            foreach (var who in api.World.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident"))
            {
                if (wallLogTracking && wallLogRelocatedExit == null && who.WatchedAttributes.GetString("village:activity") == "Building the aslant wall")
                {
                    var bb = who.GetType().GetField("builderBatch", AllFlags)?.GetValue(who);
                    var exitVal = bb?.GetType().GetField("Exit", AllFlags)?.GetValue(bb);
                    if (exitVal != null)
                    {
                        wallLogArrivedPos = who.Pos.AsBlockPos.Copy();
                        wallLogRelocatedExit = new BlockPos(
                            (int)exitVal.GetType().GetProperty("X").GetValue(exitVal),
                            (int)exitVal.GetType().GetProperty("Y").GetValue(exitVal),
                            (int)exitVal.GetType().GetProperty("Z").GetValue(exitVal),
                            0);
                    }
                }
                if (who.WatchedAttributes.GetString("village:activity") is not { } now) continue;
                times[now] = times.GetValueOrDefault(now) + dt;
                if (!now.StartsWith("Walking", StringComparison.Ordinal)) { walks.Remove(who.EntityId); continue; }
                var (from, since) = walks.TryGetValue(who.EntityId, out var walk) ? walk : (who.Pos.XYZ, -dt);
                since += dt;
                if (since < .25f) { walks[who.EntityId] = (from, since); continue; }
                double far = who.Pos.XYZ.HorizontalSquareDistanceTo(from);
                walks[who.EntityId] = (who.Pos.XYZ, 0);
                if (far < .04) continue; // They stood still, or turned round.
                times["blocks"] = times.GetValueOrDefault("blocks") + (float)Math.Sqrt(far);
                times["moving"] = times.GetValueOrDefault("moving") + since;
            }
        }, 20);
        static TextCommandResult Times()
        {
            string all = string.Join("|", times.Select(t => t.Key + "=" + t.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
            times.Clear();
            return TextCommandResult.Success("Times|" + all);
        }

        static TextCommandResult Run(ICoreServerAPI api, string op)
        {
            string name = api.WorldManager.SaveGame.WorldName;
            // On a server that a trial started, whoever asks plays for the trial.
            bool server = Environment.GetEnvironmentVariable("VILLAGE_TRIAL_SERVER") == "1";
            if (!server && (!name.StartsWith("vs-live-test-", StringComparison.Ordinal) ||
                name != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") || api.World.AllOnlinePlayers.Length != 1))
                return TextCommandResult.Error("Only for a disposable test world.");
            var player = server ? api.World.AllOnlinePlayers.First(p => p.PlayerName == "Founder") : api.World.AllOnlinePlayers[0];
            if (op.StartsWith("traits:", StringComparison.Ordinal)) return Traits(api, op[7..]);
            if (op.StartsWith("energy:", StringComparison.Ordinal)) return Energy(api, int.Parse(op[7..]));
            if (op.StartsWith("village:", StringComparison.Ordinal)) return Village(api.World, int.Parse(op[8..]));
            if (op == "times") return Times();
            if (op == "forms") return Forms.Run(api, tree);
            if (op == "steps") return Forms.Steps(api);
            if (op.StartsWith("room:", StringComparison.Ordinal)) return Room(api.World, player, op[5..]);
            if (op.StartsWith("again:", StringComparison.Ordinal)) return Again(api.World, op[6..]);
            if (op is "lamp" or "lampinbed") return Lamp.Lie(api.World, op == "lampinbed");
            if (op == "lampnonguard") return Lamp.LieNonGuard(api.World);
            if (op == "lawn") return Trodden.Lawn(api.World, player);
            if (op == "paths") return Trodden.Tell(api);
            if (op.StartsWith("cradle:", StringComparison.Ordinal)) return Cradle.Lay(api.World, int.Parse(op[7..].Split(',')[0]), int.Parse(op[7..].Split(',')[1]));
            if (op.StartsWith("path:", StringComparison.Ordinal)) return Trodden.Lay(api, op[5..].Split(',').Select(int.Parse).ToArray());
            if (op.StartsWith("tread:", StringComparison.Ordinal)) return Trodden.Walk(api, player, int.Parse(op[6..]));
            if (op.StartsWith("snow:", StringComparison.Ordinal)) return Hamlet.Snow(api.World, op[5..].Split(',').Select(int.Parse).ToArray());
            if (op.StartsWith("hut:", StringComparison.Ordinal)) return Hut(api.World, player, int.Parse(op[4..].Split(',')[0]), int.Parse(op[4..].Split(',')[1]));
            if (op.StartsWith("block:", StringComparison.Ordinal)) return Hamlet.Change(api.World, op[6..].Split(','));
            if (op.StartsWith("lock:", StringComparison.Ordinal) || op.StartsWith("unlock:", StringComparison.Ordinal))
            {
                var n = op[(op.IndexOf(':') + 1)..].Split(',').Select(int.Parse).ToArray();
                var (at, locks) = (new BlockPos(n[0], n[1], n[2], 0), api.ModLoader.GetModSystem<ModSystemBlockReinforcement>());
                if (op[0] == 'l' && !locks.TryLock(at, player, "game:padlock-iron")) return TextCommandResult.Error("It cannot be locked.");
                if (op[0] == 'u') locks.ClearReinforcement(at);
                return TextCommandResult.Success("Locked " + (locks.GetReinforcment(at)?.Locked == true));
            }
            if (op.StartsWith("board:", StringComparison.Ordinal)) return Board(api, player, op[6..].Split(',').Select(int.Parse).ToArray());
            if (op is "table" or "notable") return Table(api.World, op == "table");
            if (op.StartsWith("add:", StringComparison.Ordinal)) return Add(api.World, op[4..].Split(',').Select(a => a.Split(':')).Select(a => (a[0], 0, int.Parse(a[1]))));
            if (op.StartsWith("count:", StringComparison.Ordinal)) return Count(api.World, op[6..].Split(',').Select(int.Parse).ToArray());
            if (op.StartsWith("angle:", StringComparison.Ordinal)) return Angle(api.World, op[6..].Split(',').Select(int.Parse).ToArray());
            if (op.StartsWith("fluid:", StringComparison.Ordinal))
            {
                var n = op[6..].Split(',').Select(int.Parse).ToArray();
                var f = api.World.BlockAccessor.GetBlock(new BlockPos(n[0], n[1], n[2], 0), BlockLayersAccess.Fluid);
                return TextCommandResult.Success("Fluid " + (f?.Code?.ToString() ?? "game:air"));
            }
            return op switch
            {
                "build" => Build(api.World),
                "plant" => Plant(api.World, tree),
                "clear" => Clear(api.World),
                "smithy" => Bed(api.World) ?? Smithy(api.World, new BlockPos(512076, 3, 512021, 0), (x, z) => (x, z), true),
                // The same workshop somewhere else and turned a quarter, and a bed for someone else.
                "second" => Bed(api.World, bed) ?? Smithy(api.World, new BlockPos(512064, 3, 512028, 0), (x, z) => (-z, x), true),
                // The first workshop again has enough for one hammer. The smith already carries the tools.
                "restock" => Stock(api.World, new BlockPos(512075, 3, 512013, 0), "firewood:1 charcoal:10 nugget-nativecopper:20") ??
                    Stock(api.World, new BlockPos(512077, 3, 512021, 0), "hammer-copper:1 stick:1") ?? TextCommandResult.Success("Site ready."),
                "cook" or "baker" or "potter" or "glass" => Bed(api.World) ?? Workplace(api.World, op),
                "village" => Village(api.World, 1),
                "share" => Share(api.World),
                "quartz" => Stock(api.World, store, "- - - - - - - - ore-quartz:4") ?? TextCommandResult.Success("Site ready."),
                "talk" => Bed(api.World) ?? Bed(api.World, bed) ?? Woods(api.World),
                "hills" => Hills(api.World, player),
                "floors" => Floors(api.World),
                "hole" => Hole(api.World),
                "time" => Time(api.World, player),
                "survey" => Land.Survey(api, player),
                "helps" => Helps.Give((ICoreServerAPI)api, (IServerPlayer)player),
                "settle" => Land.Settle(api, player, new Land.Wanted[]
                    {
                        new("smith", at => SmithyPlan(at, (x, z) => (x, z)), at => Smithy(api.World, at, (x, z) => (x, z), true)),
                        new("smith", at => SmithyPlan(at, (x, z) => (-z, x)), at => Smithy(api.World, at, (x, z) => (-z, x), true)),
                        new("arborist", at => WoodsPlan(at), at => Place(api.World, WoodsPlan(at), true) ?? Stock(api.World, at, "axe-felling-copper:1"), Land.Wooded(api, player))
                    }.Concat(new[] { "cook", "baker", "glass", "potter" }.Select(kind =>
                        new Land.Wanted(kind, at => WorkplacePlan(kind, at), at => Workplace(api.World, kind, at),
                            at => kind != "potter" || Land.Level(api.World.BlockAccessor, at))))
                    .Concat(Enumerable.Range(0, 7).Select(n => new Land.Wanted("bed", BedPlan, at => Bed(api.World, at))))),
                "yard" => Yard(api.World),
                "home" => Materials(api.World),
                "more" => More(api),
                "chest" => Bed(api.World) ?? Place(api.World, new() { (yard, "chest-south") }, true) ?? TextCommandResult.Success("Site ready."),
                "hamlet" => Hamlet.Build(api.World, player),
                "door" => Add(api.World, new[] { ("door-solid-oak", 0, 1) }), // In a free slot. There may be something in any other.
                "wall" => Wall(api.World, true),
                "open" => Wall(api.World, false),
                "footbeds" => FootBeds(api.World),
                "cookswap" => CookSwap(api.World),
                "cookcloser" => Place(api.World, new() { (new BlockPos(512075, 3, 512011, 0), "chest-south") }, true) ?? TextCommandResult.Success("Site ready."),
                "fillcookstore" => FillChest(api.World, new BlockPos(512071, 3, 512011, 0)),
                "filltools" => FillChest(api.World, tools),
                "freetool" => FreeSlot(api.World, tools, 5),
                "wearfire" => WearFire(api.World, player),
                "takefire" => TakeFire(api.World),
                "putfire" => PutFire(api.World, player),
                "restockcook" => RestockCook(api.World),
                "doublegate" => DoubleGate(api.World, player),
                "dousefire" => DouseFire(api.World),
                "addfirewood" => AddFirewood(api.World),
                "staircellar" => StairCellar(api.World, player),
                "glassbase" => GlassBase(api.World),
                "wallkinds" => WallKinds(api.World),
                "wolftimber" => WolfTimber(api),
                "calmwolves" => CalmWolves(api),
                "freshcoil" => FreshCoil(api),
                "moretwine" => MoreTwine(api.World),
                "ropemaker" => RopeMaker(api),
                "brook" => Brook(api),
                "longshelter" => LongShelter(api),
                "shove" => Shove(api),
                "dry" => Dry(api),
                "tickwatch" => TickWatch(),
                "tickmax" => TextCommandResult.Success($"TickMax {tickMaxMs:0.0} ms over {tickCount} ticks"),
                "grandhall" => GrandHall(api),
                "crooked" => Crooked(api),
                "farmfold" => FarmFold(api),
                "hollow" => Hollow(api, player),
                "hollowfill" => HollowFill(api.World),
                "goatpen" => GoatPen(api),
                "arborstore" => ArborStore(api),
                "clogstore" => ClogStore(api.World),
                "campworkplaces" => CampWorkplaces(api),
                "staleload" => StaleLoad(api),
                "placefoothold" => PlaceFoothold(api),
                "restockroof" => RestockRoof(api.World),
                "crashdead" => CrashDeadSetup(api),
                "crashdead_arm" => CrashDeadArm(api),
                "crashdead_status" => CrashDeadStatus(api),
                "walled" => WalledSetup(api, player),
                "walled_trap" => WalledTrap(api),
                "walled_bench" => WalledBenchStart(api, 38f),
                "walled_bench_read" => WalledBenchRead(api),
                "walled_break" => WalledBreak(api),
                "walled_status" => WalledStatus(api),
                "guardcost" => GuardCostSetup(api, player),
                "guardcost_spawn_reachable" => GuardCostSpawn(api, true),
                "guardcost_spawn_unreachable" => GuardCostSpawn(api, false),
                "guardcost_step" => GuardCostStep(api),
                "guardcost_bench_12" => GuardCostBenchStart(api, 12f),
                "guardcost_bench_10" => GuardCostBenchStart(api, 10f),
                "guardcost_bench_read" => GuardCostBenchRead(api),
                "zerostock_saw" => ZeroStockSetup(api, withSaw: true),
                "zerostock_bare" => ZeroStockSetup(api, withSaw: false),
                "zerostock_status" => ZeroStockStatus(api),
                "glasshouse_setup" => GlasshouseSetup(api),
                "glasshouse_stock_glass" => GlasshouseStockGlass(api.World),
                "glasshouse_clear_glass" => GlasshouseClearGlass(api.World),
                "glasshouse_check" => GlasshouseCheck(api),
                "bathhalf_place" => BathHalfPlace(api),
                "bathhalf_check" => BathHalfCheck(api),
                "walllog_setup" => WallLogSetup(api),
                "walllog_boulder" => WallLogBoulder(api),
                "walllog_check" => WallLogCheck(api),
                "batch11_place" => Batch11Place(api),
                "batch11_check" => Batch11Check(api),
                "batch12_storage" => Batch12Storage(api, player),
                "batch12_glass_setup" => Batch12GlassSetup(api),
                "batch12_glass_plan" => Batch12GlassPlan(api),
                "batch12_glass_status" => Batch12GlassStatus(api),
                "batch12_arborist_setup" => Batch12ArboristSetup(api),
                "batch12_arborist_errand" => Batch12ArboristErrand(api, player),
                "batch12_arborist_43" => Batch12Arborist43(api),
                "batch12_arborist_status" => Batch12ArboristStatus(api),
                "batch12_campwall_setup" => Batch12CampWallSetup(api, player),
                "batch12_campwall_arm" => Batch12CampWallArm(api),
                "batch12_finish_wall0" => Batch12FinishWall0(api),
                "batch12_campwall_status" => Batch12CampWallStatus(api),
                "batch13_hearth_setup" => Batch13HearthSetup(api, player),
                "batch13_hearth_check" => Batch13HearthCheck(api, player),
                "batch13_hearth_excess" => Batch13HearthExcess(api, player),
                "batch13_wooded60_check" => Batch13Wooded60Check(api, player),
                "batch13_ahead685_setup" => Batch13Ahead685Setup(api, player),
                "batch13_ahead685_check" => Batch13Ahead685Check(api, player),
                "batch13_charcoal_setup" => Batch13CharcoalSetup(api, player),
                "batch13_charcoal_p1" => Batch13CharcoalCheck(api, player, 1),
                "batch13_charcoal_p2" => Batch13CharcoalCheck(api, player, 2),
                "batch13_charcoal_p3" => Batch13CharcoalCheck(api, player, 3),
                "batch13_glass36_check" => Batch13Glass36Check(api),
                "batch13_glass_low_setup" => Batch13GlassLowSetup(api),
                "batch13_glass_low_arm" => Batch13GlassLowArm(api),
                "batch13_glass_low_status" => Batch13GlassLowStatus(api),
                "batch13_glass_dead_setup" => Batch13GlassDeadSetup(api),
                "batch13_glass_dead_status" => Batch13GlassDeadStatus(api),
                "batch13_glass_prep_hire2" => Batch13GlassPrepHire2(api),
                "batch13_pit_setup" => Batch13PitSetup(api),
                "batch13_pit_spawn_foe" => Batch13PitSpawnFoe(api),
                "batch13_pit_status" => Batch13PitStatus(api),
                "batch13_walker_hazard" => Batch13WalkerHazard(api),
                "batch16_door_setup" => Batch16DoorSetup(api, player),
                "batch16_jam_single" => Batch16JamSingle(api),
                "batch16_jam_gate" => Batch16JamGate(api),
                "batch16_jam_bridge" => Batch16JamBridge(api),
                "batch16_jam_status" => Batch16JamStatus(api),
                "batch14_setup" => Batch14Setup(api),
                "batch14_synth_setup" => Batch14SynthSetup(api),
                "batch14_status" => Batch14Status(api),
                "batch18_depleted" => Batch18Depleted(api),
                "batch18_mixed" => Batch18Mixed(api),
                "batch18_survival_replant" => Batch18SurvivalReplant(api),
                "batch18_wake" => Batch18Wake(api),
                "batch18_status" => Batch18Status(api),
                "batch19_setup" => Batch19Setup(api),
                "batch19_plan" => Batch19Plan(api),
                "batch19_status" => Batch19Status(api),
                "batch19_raise" => Batch19GateOp(api, "raise"),
                "batch19_lower" => Batch19GateOp(api, "lower"),
                "batch19_bar" => Batch19GateOp(api, "bar"),
                "batch19_empty_yard" => Batch19EmptyYard(api),
                "batch20_push_sighting" => Batch20PushSighting(api),
                "batch20_check_resting" => Batch20CheckResting(api),
                "batch21_reset" => Batch21Reset(api),
                "batch21_armed" => Batch21ArmedResult(),
                "batch23_bits" => Batch23Bits(api.World),
                "batch23_fallback" => Batch23Fallback(api.World),
                _ when op.StartsWith("batch21_drops:", StringComparison.Ordinal) => Batch21Drops(api, op[14..]),
                _ when op.StartsWith("batch21_block:", StringComparison.Ordinal) => Batch21Block(api, op[14..]),
                _ when op.StartsWith("batch21_arm:", StringComparison.Ordinal) => Batch21ArmAbort(api, player, op[12..]),
                _ => TextCommandResult.Error("Use build, plant, clear, smithy, second, restock, cook, baker, potter, glass, village, hills, floors, hole, time, yard, home, more, door, wall or open.")
            };
        }

        // #180. Three beds side by side against a wall so the middle one is only free at its foot.
        static TextCommandResult FootBeds(IWorldAccessor world)
        {
            var plan = new List<(BlockPos At, string Code)>();
            for (int x = 512062; x <= 512066; x++)
                for (int y = 3; y <= 4; y++)
                    plan.Add((new BlockPos(x, y, 512020, 0), "rock-granite"));
            for (int x = 512063; x <= 512065; x++)
                plan.AddRange(BedPlan(new BlockPos(x, 3, 512021, 0)));
            return Place(world, plan, false) ?? TextCommandResult.Success("Site ready.");
        }

        // #181. One firepit, two supply chests, and a store chest away from the firepit.
        static TextCommandResult CookSwap(IWorldAccessor world)
        {
            var firepit = new BlockPos(512074, 3, 512014, 0);
            var supplyA = new BlockPos(512077, 3, 512012, 0);
            var supplyB = new BlockPos(512078, 3, 512014, 0);
            var storeS = new BlockPos(512071, 3, 512011, 0);
            const string goods = "- firestarter:1 grain-spelt:6 - firewood:5 bowl-blue-fired:1 claypot-blue-fired:1";
            return Place(world, new() { (firepit, "firepit-cold"), (supplyA, "chest-south"), (supplyB, "chest-south"), (storeS, "chest-south") }, true) ??
                Stock(world, supplyA, goods) ?? Stock(world, supplyB, goods) ?? TextCommandResult.Success("Site ready.");
        }

        // Fills every slot of one chest with stones so no tool or product fits inside (#181, #586).
        static TextCommandResult FillChest(IWorldAccessor world, BlockPos at)
        {
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            var name = new AssetLocation("game", "stone-granite");
            if (((CollectibleObject)world.GetItem(name) ?? world.GetBlock(name)) is not { } item || item.Id == 0)
                return TextCommandResult.Error("Unknown item stone-granite");
            foreach (var slot in box.Inventory)
            {
                slot.Itemstack = new ItemStack(item, 1);
                slot.MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // Frees one named chest slot for a returning tool without clearing the rest of the chest (#586).
        static TextCommandResult FreeSlot(IWorldAccessor world, BlockPos at, int index)
        {
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            box.Inventory[index].Itemstack = null;
            box.Inventory[index].MarkDirty();
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #442. Wears the cook supply chest's firestarter by 2 and moves it to another empty slot.
        static TextCommandResult WearFire(IWorldAccessor world, IPlayer player)
        {
            var at = new BlockPos(512077, 3, 512012, 0);
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            var src = Enumerable.Range(0, box.Inventory.Count).FirstOrDefault(i => box.Inventory[i].Itemstack?.Collectible.Code.Path == "firestarter", -1);
            if (src < 0) return TextCommandResult.Error("No firestarter in cook supply chest.");
            int dest = box.Inventory[12].Empty ? 12 : Enumerable.Range(0, box.Inventory.Count).FirstOrDefault(i => i != src && box.Inventory[i].Empty, -1);
            if (dest < 0) return TextCommandResult.Error("No spare slot for moved firestarter.");
            box.Inventory[src].Itemstack.Collectible.DamageItem(world, player.Entity, box.Inventory[src], 2);
            box.Inventory[dest].Itemstack = box.Inventory[src].Itemstack;
            box.Inventory[src].Itemstack = null;
            box.Inventory[src].MarkDirty();
            box.Inventory[dest].MarkDirty();
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult TakeFire(IWorldAccessor world)
        {
            var at = new BlockPos(512077, 3, 512012, 0);
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            foreach (var slot in box.Inventory.Where(s => s.Itemstack?.Collectible.Code.Path == "firestarter"))
            {
                slot.Itemstack = null;
                slot.MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult PutFire(IWorldAccessor world, IPlayer player)
        {
            var at = new BlockPos(512077, 3, 512012, 0);
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            var item = world.GetItem(new AssetLocation("game", "firestarter"));
            if (item == null || item.Id == 0) return TextCommandResult.Error("Unknown item firestarter.");
            int dest = box.Inventory[14].Empty ? 14 : Enumerable.Range(0, box.Inventory.Count).FirstOrDefault(i => box.Inventory[i].Empty, -1);
            if (dest < 0) return TextCommandResult.Error("No free slot for firestarter.");
            box.Inventory[dest].Itemstack = new ItemStack(item, 1);
            box.Inventory[dest].Itemstack.Collectible.DamageItem(world, player.Entity, box.Inventory[dest], 3);
            box.Inventory[dest].MarkDirty();
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult RestockCook(IWorldAccessor world)
        {
            var pitAt = new BlockPos(512074, 3, 512014, 0);
            var cold = world.GetBlock(new AssetLocation("game", "firepit-cold"));
            if (cold != null && cold.Id != 0) world.BlockAccessor.SetBlock(cold.Id, pitAt);
            var at = new BlockPos(512077, 3, 512012, 0);
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            foreach (var slot in box.Inventory) { slot.Itemstack = null; slot.MarkDirty(); }
            return Stock(world, at, "- - grain-spelt:6 - firewood:5 bowl-blue-fired:1 claypot-blue-fired:1") ?? TextCommandResult.Success("Site ready.");
        }

        // #299. Walled bedroom with a double solid oak door opening onto the chests, and an enclosed tree behind a 2x3 oak gate.
        static TextCommandResult DoubleGate(IWorldAccessor world, IPlayer player)
        {
            var plan = new List<(BlockPos At, string Code)>();
            for (int x = 512062; x <= 512066; x++)
                for (int z = 512019; z <= 512023; z++)
                    for (int y = 3; y <= 5; y++)
                    {
                        bool wall = x == 512062 || x == 512066 || z == 512019 || z == 512023;
                        if (!wall || (z == 512019 && x is 512063 or 512064 && y < 5)) continue;
                        plan.Add((new BlockPos(x, y, z, 0), "rock-granite"));
                    }
            for (int x = 512058; x <= 512070; x++)
                for (int z = 512008; z <= 512016; z++)
                    for (int y = 3; y <= 6; y++)
                    {
                        bool wall = x == 512058 || x == 512070 || z == 512008 || z == 512016;
                        if (!wall || (z == 512016 && x is >= 512063 and <= 512065 && y < 6)) continue;
                        plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                    }
            var treeAt = new BlockPos(512064, 3, 512012, 0);
            var problem = Bed(world) ?? Place(world, WoodsPlan(tools), true) ?? Stock(world, tools, "axe-felling-copper:1");
            if (problem != null) return problem;
            if (Plant(world, treeAt) is { Status: EnumCommandStatus.Error } plantProblem) return plantProblem;
            problem = Place(world, plan, false);
            if (problem != null) return problem;
            var doorBlock = world.GetBlock(new AssetLocation("game", "door-solid-oak"));
            var gateBlock = world.GetBlock(new AssetLocation("game", "door-2x3gate-oak"));
            if (doorBlock == null || gateBlock == null) return TextCommandResult.Error("Missing door or gate block.");
            BlockPos dLeft = new(512063, 3, 512019, 0), dRight = new(512064, 3, 512019, 0), gAt = new(512064, 3, 512016, 0);
            var own = player.Entity.Pos;
            BlockSelection Sel(BlockPos at) => new() { Position = at, Face = BlockFacing.UP, HitPosition = new Vec3d(own.X - at.X, 0, own.Z - at.Z - 1) };
            string err = "";
            if (!doorBlock.TryPlaceBlock(world, player, new ItemStack(doorBlock), Sel(dLeft), ref err) ||
                !doorBlock.TryPlaceBlock(world, player, new ItemStack(doorBlock), Sel(dRight), ref err))
                return TextCommandResult.Error("No double door. " + err);
            var leftDoor = world.BlockAccessor.GetBlockEntity(dLeft)?.GetBehavior<BEBehaviorDoor>();
            var rightDoor = world.BlockAccessor.GetBlockEntity(dRight)?.GetBehavior<BEBehaviorDoor>();
            if (leftDoor == null || rightDoor == null || !ReferenceEquals(leftDoor.RightDoor ?? leftDoor.LeftDoor, rightDoor))
                return TextCommandResult.Error("Double door did not pair.");
            if (!gateBlock.TryPlaceBlock(world, player, new ItemStack(gateBlock), Sel(gAt), ref err))
                return TextCommandResult.Error("No 2x3 gate. " + err);
            var large = world.BlockAccessor.GetBlockEntity(gAt)?.GetBehavior<BEBehaviorDoor>();
            if (large == null || large.doorBh.width != 2 || large.doorBh.height != 3)
                return TextCommandResult.Error("Large gate missing.");
            var cobble = world.GetBlock(new AssetLocation("game", "cobblestone-granite"));
            foreach (int gx in new[] { 512063, 512065 })
                if (BlockBehaviorDoor.getDoorAt(world, new BlockPos(gx, 3, 512016, 0)) == null)
                    for (int y = 3; y <= 5; y++) world.BlockAccessor.SetBlock(cobble.Id, new BlockPos(gx, y, 512016, 0));
            return TextCommandResult.Success("Site ready.");
        }

        // #157. Cools the cook firepit immediately while keeping its pot and grain inside.
        static TextCommandResult DouseFire(IWorldAccessor world)
        {
            var at = new BlockPos(512074, 3, 512014, 0);
            if (world.BlockAccessor.GetBlockEntity(at) is not BlockEntityFirepit pit)
                return TextCommandResult.Error("No firepit at " + at);
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (var (name, val) in new (string, object)[] {
                ("fuelBurnTime", 0f), ("maxFuelBurnTime", 0f), ("furnaceTemperature", 20f),
                ("canIgniteFuel", false), ("extinguishedTotalHours", -100d)
            })
                typeof(BlockEntityFirepit).GetField(name, all)?.SetValue(pit, val);
            var cold = world.GetBlock(new AssetLocation("game", "firepit-cold"));
            if (cold != null && cold.Id != 0) world.BlockAccessor.ExchangeBlock(cold.Id, at);
            pit.MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #157. Tops up firewood in the cook supply chest so a second cook order can start right after cleanup.
        static TextCommandResult AddFirewood(IWorldAccessor world)
        {
            var at = new BlockPos(512077, 3, 512012, 0);
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box)
                return TextCommandResult.Error("No chest at " + at);
            var wood = world.GetItem(new AssetLocation("game", "firewood"));
            if (wood == null || wood.Id == 0) return TextCommandResult.Error("Unknown item firewood.");
            var slot = box.Inventory.FirstOrDefault(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "firewood" && s.StackSize < 8)
                ?? box.Inventory.FirstOrDefault(s => s.Empty);
            if (slot == null) return TextCommandResult.Error("No firewood slot in cook supply chest.");
            slot.Itemstack = new ItemStack(wood, 4);
            slot.MarkDirty();
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #577. A cellar whose stairs descend immediately behind the outer door beside an upper entry room.
        static TextCommandResult StairCellar(IWorldAccessor world, IPlayer player)
        {
            var rock = world.GetBlock(new AssetLocation("game", "rock-granite"));
            var stair = world.GetBlock(new AssetLocation("game", "cobblestonestairs-granite-up-north-free"));
            var chest = world.GetBlock(new AssetLocation("game", "chest-south"));
            if (rock == null || stair == null || chest == null)
                return TextCommandResult.Error("Missing cellar blocks.");
            var map = world.BlockAccessor;
            for (int x = 512038; x <= 512046; x++)
                for (int z = 512010; z <= 512018; z++)
                {
                    bool wall = x == 512038 || x == 512046 || z == 512010 || z == 512018;
                    for (int y = 0; y <= 5; y++)
                    {
                        bool upperRoom = x is >= 512039 and <= 512041 && z is >= 512011 and <= 512013;
                        bool lowerRoom = x is >= 512039 and <= 512045 && z is >= 512014 and <= 512017;
                        bool shaft = x == 512042 && z is 512011 or 512012 or 512013;
                        int id = 0;
                        if (wall || y == 0 || y == 5) id = rock.Id;
                        else if (upperRoom && y <= 2) id = rock.Id;
                        else if (!upperRoom && !lowerRoom && !shaft) id = rock.Id;
                        if (x == 512042 && z == 512010 && y is 3 or 4) id = 0;
                        if (x == 512041 && z is 512012 or 512013 && y is 3 or 4) id = rock.Id; // Partition leaving opening beside top stair only.
                        map.SetBlock(id, new BlockPos(x, y, z, 0));
                    }
                }
            map.SetBlock(stair.Id, new BlockPos(512042, 2, 512011, 0));
            map.SetBlock(stair.Id, new BlockPos(512042, 1, 512012, 0));
            map.SetBlock(chest.Id, new BlockPos(512039, 3, 512012, 0));
            map.SetBlock(chest.Id, new BlockPos(512044, 1, 512016, 0));
            return Hang(world, player, new BlockPos(512042, 3, 512010, 0)) ?? TextCommandResult.Success("Site ready.");
        }

        // #674. Puts 1 finished bloomerybase-north, 4 firebricks, quartz and charcoal in glassmaker supply chest while keeping existing tools.
        static TextCommandResult GlassBase(IWorldAccessor world)
        {
            var supply = new BlockPos(512077, 3, 512012, 0);
            if (world.BlockAccessor.GetBlockEntity(supply) is not IBlockEntityContainer box)
                return TextCommandResult.Error("No chest at " + supply);
            foreach (var slot in box.Inventory)
                if (slot.Itemstack?.Collectible.Code.Path is "burnedbrick-fire" or "bloomerybase-north" or "bloomerychimney" or "ore-quartz" or "charcoal")
                {
                    slot.Itemstack = null;
                    slot.MarkDirty();
                }
            foreach (var (code, count) in new[] { ("bloomerybase-north", 1), ("ore-quartz", 4), ("charcoal", 1), ("burnedbrick-fire", 4) })
            {
                var empty = box.Inventory.FirstOrDefault(s => s.Empty);
                if (empty == null) return TextCommandResult.Error("No empty slot in glass supply chest.");
                var loc = new AssetLocation("game", code);
                CollectibleObject item = (CollectibleObject)world.GetItem(loc) ?? world.GetBlock(loc);
                if (item == null || item.Id == 0) return TextCommandResult.Error("Unknown item " + code);
                empty.Itemstack = new ItemStack(item, count);
                empty.MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(supply).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #561. Bed and yard chest stocked with rammed earth as the largest wall stack plus clay bricks, plaster and cobble.
        static TextCommandResult WallKinds(IWorldAccessor world) => Bed(world) ?? Place(world, new() { (yard, "chest-south") }, true) ??
            Stock(world, yard, "rammed-light-plain:64 claybricks-uneven-four-running-red:16 plaster-plain:16 cobblestone-granite:20 " +
                "slantedroofing-thatch-east-free:60 slantedroofingridge-thatch-ns-free:10 glass-plain:3 bed-wood-head-north:1 " +
                "chest-east:1 door-solid-oak:1 planks-oak-ud:20") ?? TextCommandResult.Success("Site ready.");

        // #448. Bed, woods chests, nearby pine inside the village, and a distant pine outside.
        static TextCommandResult WolfTimber(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var problem = Bed(world) ?? Place(world, WoodsPlan(tools), true) ?? Stock(world, tools, "axe-felling-copper:1");
            if (problem != null) return problem;
            foreach (var p in new[] { new BlockPos(512064, 3, 512008, 0), new BlockPos(512064, 3, 511955, 0) })
                if (Plant(world, p) is { Status: EnumCommandStatus.Error } plantErr) return plantErr;
            return TextCommandResult.Success("Site ready.");
        }

        // #448. Removes all loaded wild wolves so the arborist can fell the nearby tree.
        static TextCommandResult CalmWolves(ICoreServerAPI api)
        {
            foreach (var wolf in api.World.LoadedEntities.Values.Where(e => e.Alive && e.Code?.Path?.StartsWith("wolf-", StringComparison.Ordinal) == true).ToArray())
                wolf.Die(EnumDespawnReason.Removed);
            return TextCommandResult.Success("Site ready.");
        }

        // #607. Bed and tools chest with flax twine, copper knife, and three short flax coils (length=3).
        static TextCommandResult FreshCoil(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var problem = Bed(world) ?? Place(world, new() { (tools, "chest-south") }, true) ??
                Stock(world, tools, "flaxtwine:12 knife-generic-copper:1");
            if (problem != null) return problem;
            if (world.BlockAccessor.GetBlockEntity(tools) is not IBlockEntityContainer box)
                return TextCommandResult.Error("No chest at " + tools);
            var coil = world.GetItem(new AssetLocation("villagetestropes", "coil-flax"));
            if (coil == null || coil.Id == 0)
                return TextCommandResult.Error("Unknown item villagetestropes:coil-flax");
            for (int n = 0; n < 3; n++)
            {
                var slot = box.Inventory.FirstOrDefault(s => s.Empty);
                if (slot == null) return TextCommandResult.Error("No empty slot for short flax coil.");
                var stack = new ItemStack(coil, 1);
                stack.Attributes.SetInt("length", 3);
                slot.Itemstack = stack;
                slot.MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(tools).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #607. Adds 4 flax twine into the first empty slot of the tools chest to confirm fresh coils satisfy keep=3.
        static TextCommandResult MoreTwine(IWorldAccessor world)
        {
            if (world.BlockAccessor.GetBlockEntity(tools) is not IBlockEntityContainer box)
                return TextCommandResult.Error("No chest at " + tools);
            var twine = world.GetItem(new AssetLocation("game", "flaxtwine"));
            if (twine == null || twine.Id == 0)
                return TextCommandResult.Error("Unknown item game:flaxtwine");
            var slot = box.Inventory.FirstOrDefault(s => s.Empty);
            if (slot == null) return TextCommandResult.Error("No empty slot for flax twine.");
            slot.Itemstack = new ItemStack(twine, 4);
            slot.MarkDirty();
            world.BlockAccessor.GetBlockEntity(tools).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #607. Sets the most recently spawned alive resident's trade to Rope maker.
        static TextCommandResult RopeMaker(ICoreServerAPI api)
        {
            var who = api.World.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident")
                .OrderByDescending(e => e.EntityId).FirstOrDefault();
            if (who == null) return TextCommandResult.Error("No alive resident found.");
            who.WatchedAttributes.SetString("village:trade", "Rope maker");
            return TextCommandResult.Success("Site ready.");
        }

        // #560. Bed, yard chest with iron fence bars, a 9-wide 2-deep brook with water flowing south, and an oak plank bridge above it.
        static TextCommandResult Brook(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var map = world.BlockAccessor;
            var rock = world.GetBlock(new AssetLocation("game", "rock-granite"));
            var water = world.GetBlock(new AssetLocation("game", "water-still-7"));
            var planks = world.GetBlock(new AssetLocation("game", "planks-oak-ns"));
            if (rock == null || water == null || planks == null)
                return TextCommandResult.Error("Missing brook blocks.");
            var problem = Bed(world) ?? Place(world, new() { (yard, "chest-south") }, true) ??
                Stock(world, yard, "ironfence-base-ew:24");
            if (problem != null) return problem;
            for (int x = 512042; x <= 512050; x++)
                for (int z = 512026; z <= 512034; z++)
                {
                    map.SetBlock(rock.Id, new BlockPos(x, 0, z, 0));
                    for (int y = 1; y <= 2; y++)
                    {
                        var p = new BlockPos(x, y, z, 0);
                        map.SetBlock(0, p);
                        map.SetBlock(z <= 512029 ? water.Id : 0, p, BlockLayersAccess.Fluid);
                    }
                }
            for (int x = 512042; x <= 512050; x++)
                for (int y = 1; y <= 2; y++)
                    map.TriggerNeighbourBlockUpdate(new BlockPos(x, y, 512029, 0));
            for (int x = 512041; x <= 512051; x++)
                map.SetBlock(planks.Id, new BlockPos(x, 3, 512029, 0));
            return TextCommandResult.Success("Site ready.");
        }

        // #597. Bed and a 24x6 open-sided roofed shelter with posts, roof overhang, chest and firepit at the west end.
        static TextCommandResult LongShelter(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var map = world.BlockAccessor;
            var rock = world.GetBlock(new AssetLocation("game", "rock-granite"));
            var log = world.GetBlock(new AssetLocation("game", "log-placed-oak-ud"));
            var roof = world.GetBlock(new AssetLocation("game", "planks-oak-ns"));
            var chest = world.GetBlock(new AssetLocation("game", "chest-south"));
            var firepit = world.GetBlock(new AssetLocation("game", "firepit-cold"));
            if (rock == null || log == null || roof == null || chest == null || firepit == null)
                return TextCommandResult.Error("Missing long shelter blocks.");
            var problem = Bed(world);
            if (problem != null) return problem;
            for (int x = 512030; x <= 512053; x++)
                for (int z = 512010; z <= 512015; z++)
                    map.SetBlock(rock.Id, new BlockPos(x, 2, z, 0));
            foreach (int x in new[] { 512030, 512036, 512042, 512048, 512053 })
                foreach (int z in new[] { 512010, 512015 })
                    for (int y = 3; y <= 5; y++)
                        map.SetBlock(log.Id, new BlockPos(x, y, z, 0));
            for (int x = 512029; x <= 512054; x++)
                for (int z = 512009; z <= 512016; z++)
                    map.SetBlock(roof.Id, new BlockPos(x, 6, z, 0));
            map.SetBlock(chest.Id, new BlockPos(512032, 3, 512012, 0));
            map.SetBlock(firepit.Id, new BlockPos(512033, 3, 512012, 0));
            return TextCommandResult.Success("Site ready.");
        }

        // #222. Moves an active resident onto a clear footing cell 1-2 blocks away to trigger standing-position recovery mid-work.
        static TextCommandResult Shove(ICoreServerAPI api)
        {
            var residents = api.World.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident").ToArray();
            var who = residents.FirstOrDefault(r => r.WatchedAttributes.GetString("village:job") is { Length: > 0 } j && j != "done")
                ?? residents.FirstOrDefault();
            if (who == null) return TextCommandResult.Error("No alive resident found.");
            var map = api.World.BlockAccessor;
            var here = who.Pos.AsBlockPos;
            bool Clear(BlockPos p) => map.GetBlock(p).Id == 0 && map.GetBlock(p.UpCopy()).Id == 0 &&
                map.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index];
            var offsets = new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (1, 1), (-1, 1), (1, -1), (-1, -1), (1, 0), (-1, 0), (0, 1), (0, -1) };
            var dest = offsets.Select(o => new BlockPos(here.X + o.Item1, here.Y, here.Z + o.Item2, here.dimension)).FirstOrDefault(Clear);
            if (dest == null) return TextCommandResult.Error("No clear footing cell beside " + who.GetName());
            who.ServerPos.Motion.Set(0, 0, 0);
            who.TeleportTo(new Vec3d(dest.X + .5, dest.Y, dest.Z + .5));
            return TextCommandResult.Success("Shoved " + who.GetName() + ".");
        }

        // Silences precipitation in disposable flat-world trials that do not test rain (#222).
        static TextCommandResult Dry(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult TickWatch()
        {
            tickLast = System.Diagnostics.Stopwatch.GetTimestamp();
            tickMaxMs = 0;
            tickCount = 0;
            return TextCommandResult.Success("Tick watch reset.");
        }

        // #243. Bed, yard chest stocked for grand-hall, plus a granite pillar obstacle and a deep pit for refusal checks.
        static TextCommandResult GrandHall(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var map = world.BlockAccessor;
            var problem = Bed(world) ?? Place(world, new() { (yard, "chest-south") }, true) ??
                Stock(world, yard, "cobblestone-granite:64 cobblestone-granite:64 cobblestone-granite:64 cobblestone-granite:64 " +
                    "planks-oak-ud:64 planks-oak-ud:64 slantedroofing-thatch-east-free:64 slantedroofing-thatch-east-free:64 " +
                    "slantedroofingridge-thatch-ns-free:24 glass-plain:16 door-solid-oak:1 bed-wood-head-north:1 bed-wood-head-north:1 " +
                    "chest-east:1 chest-east:1");
            if (problem != null) return problem;
            var rock = world.GetBlock(new AssetLocation("game", "rock-granite"));
            for (int y = 3; y <= 5; y++) map.SetBlock(rock.Id, new BlockPos(512036, y, 512027, 0));
            for (int x = 512024; x <= 512028; x++)
                for (int z = 512028; z <= 512032; z++)
                    for (int y = 1; y <= 2; y++) map.SetBlock(0, new BlockPos(x, y, z, 0));
            return TextCommandResult.Success("Site ready.");
        }

        // #606. Builds the equal-tie chained crooked underground passage at 0, 90, and 180 degrees so RoomFinder.Split can be compared live.
        static TextCommandResult Crooked(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var map = world.BlockAccessor;
            var rock = world.GetBlock(new AssetLocation("game", "rock-granite"));
            var door = world.GetBlock(new AssetLocation("game", "door-solid-oak"));
            if (rock == null || door == null) return TextCommandResult.Error("Missing crooked passage blocks.");
            var problem = Bed(world);
            if (problem != null) return problem;
            var baseFloor = new List<(int X, int Z)>();
            void Rect(int x0, int x1, int z0, int z1)
            {
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                        baseFloor.Add((x, z));
            }
            Rect(0, 4, 0, 0);
            baseFloor.Add((4, 1));
            Rect(4, 6, 2, 2);
            baseFloor.Add((6, 3));
            Rect(6, 8, 4, 4);
            baseFloor.Add((8, 5));
            Rect(8, 10, 6, 6);
            baseFloor.Add((10, 7));
            Rect(10, 14, 8, 8);
            baseFloor.Add((14, 9));
            Rect(14, 16, 10, 10);
            baseFloor.Add((16, 11));
            Rect(16, 17, 12, 13);
            var player = api.World.AllOnlinePlayers[0];
            var own = player.Entity.Pos;
            void BuildOne(int ox, int oz, System.Func<int, int, (int X, int Z)> turn, int outX, int outZ)
            {
                var floors = baseFloor.Select(p => turn(p.X, p.Z)).ToHashSet();
                var d = turn(16, 14);
                int minX = floors.Min(p => p.X) - 1, maxX = floors.Max(p => p.X) + 1;
                int minZ = floors.Min(p => p.Z) - 1, maxZ = floors.Max(p => p.Z) + 1;
                for (int x = minX; x <= maxX; x++)
                    for (int z = minZ; z <= maxZ; z++)
                        for (int y = 2; y <= 5; y++)
                        {
                            var at = new BlockPos(ox + x, y, oz + z, 0);
                            bool carve = y is 3 or 4 && (floors.Contains((x, z)) || (x == d.X && z == d.Z));
                            map.SetBlock(carve ? 0 : rock.Id, at);
                        }
                var doorPos = new BlockPos(ox + d.X, 3, oz + d.Z, 0);
                string err = "";
                var hit = new Vec3d(own.X - doorPos.X - outX, 0, own.Z - doorPos.Z - outZ);
                var sel = new BlockSelection { Position = doorPos, Face = BlockFacing.UP, HitPosition = hit };
                door.TryPlaceBlock(world, player, new ItemStack(door), sel, ref err);
            }
            BuildOne(512022, 511990, (x, z) => (x, z), 0, 1);
            BuildOne(512062, 511990, (x, z) => (-z, x), -1, 0);
            BuildOne(512088, 512004, (x, z) => (-x, -z), 0, -1);
            return TextCommandResult.Success("Site ready.");
        }

        // #578. Bed and yard chest stocked with wattle fences/gate, dry stone walls, oak logs, hay, henbox, small trough, and plank stairs.
        static TextCommandResult FarmFold(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            return Bed(world) ?? Place(world, new() { (yard, "chest-south") }, true) ??
                Stock(world, yard, "wattle-sticks-ew-free:24 wattlegate-sticks-n-closed-left-free:1 drystonefence-granite-ew-free:12 " +
                    "log-placed-oak-ud:12 hay-normal-ud:24 henbox:1 trough-genericwood-small-ns:1 plankstairs-oak-up-north-free:2") ??
                TextCommandResult.Success("Site ready.");
        }

        // #551. 1-block-deep cobblestone hollow with one stepped doorway exit and a shared chest inside, plus three beds, trees, cook firepit, and bakery oven outside.
        static TextCommandResult Hollow(ICoreServerAPI api, IPlayer player)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var map = world.BlockAccessor;
            var cobble = world.GetBlock(new AssetLocation("game", "cobblestone-granite"));
            var door = world.GetBlock(new AssetLocation("game", "door-solid-oak"));
            if (cobble == null || door == null) return TextCommandResult.Error("Missing hollow blocks.");
            for (int x = 512067; x <= 512071; x++)
                for (int z = 512015; z <= 512019; z++)
                {
                    bool wall = x == 512067 || x == 512071 || z == 512015 || z == 512019;
                    map.SetBlock(cobble.Id, new BlockPos(x, 1, z, 0));
                    for (int y = 2; y <= 4; y++)
                    {
                        bool entrance = x == 512067 && z == 512017;
                        map.SetBlock(wall && !entrance ? cobble.Id : 0, new BlockPos(x, y, z, 0));
                    }
                }
            var doorAt = new BlockPos(512067, 2, 512017, 0);
            var own = player.Entity.Pos;
            string err = "";
            if (!door.TryPlaceBlock(world, player, new ItemStack(door), new BlockSelection { Position = doorAt, Face = BlockFacing.UP,
                HitPosition = new Vec3d(own.X - doorAt.X - 1, 0, own.Z - doorAt.Z) }, ref err))
                return TextCommandResult.Error("No hollow door: " + err);
            var axis = world.BlockAccessor.GetBlockEntity(doorAt)?.GetBehavior<BEBehaviorDoor>()?.facingWhenClosed.Axis;
            if (axis != EnumAxis.X) return TextCommandResult.Error("Hollow door faces " + axis);
            var bedA = new BlockPos(512060, 3, 512021, 0);
            var bedB = new BlockPos(512062, 3, 512021, 0);
            var bedC = new BlockPos(512064, 3, 512021, 0);
            var hStore = new BlockPos(512070, 2, 512017, 0);
            var cookOut = new BlockPos(512061, 3, 512018, 0);
            var ovenAt = new BlockPos(512062, 3, 512015, 0);
            var fireAt = new BlockPos(512063, 3, 512017, 0);
            return Bed(world, bedA) ?? Bed(world, bedB) ?? Bed(world, bedC) ??
                Place(world, new() { (tools, "chest-south"), (hStore, "chest-west"), (cookOut, "chest-south"), (ovenAt, "clayoven-south"), (fireAt, "firepit-cold") }, true) ??
                PlantOne(world, new BlockPos(512064, 3, 512011, 0)) ?? PlantOne(world, new BlockPos(512069, 3, 512011, 0)) ??
                PlantOne(world, new BlockPos(512074, 3, 512011, 0)) ??
                Stock(world, tools, "axe-felling-copper:1") ??
                Stock(world, hStore, "firewood:32 firestarter:1 firestarter:1 grain-spelt:16 flour-spelt:16 stick:12 bowl-blue-fired:4 claypot-blue-fired:2 woodbucket:1:1000") ??
                TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult HollowFill(IWorldAccessor world)
        {
            var hStore = new BlockPos(512070, 2, 512017, 0);
            if (world.BlockAccessor.GetBlockEntity(hStore) is not IBlockEntityContainer box) return TextCommandResult.Error("No hollow chest.");
            var stone = world.GetItem(new AssetLocation("game", "stone-granite"));
            int free = box.Inventory.Count(s => s.Empty);
            foreach (var slot in box.Inventory.Where(s => s.Empty).Take(Math.Max(0, free - 3)))
            {
                slot.Itemstack = new ItemStack(stone, 1);
                slot.MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(hStore).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #565. Goat pen (west) and sheep control pen (east), plus bed and stocked yard chest.
        static TextCommandResult GoatPen(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var plan = new List<(BlockPos At, string Code)>();
            void FenceRect(int x0, int x1, int z0, int z1, int troughX, int troughZ)
            {
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                        if (x == x0 || x == x1 || z == z0 || z == z1)
                            plan.Add((new BlockPos(x, 3, z, 0), z == z1 && x == troughX ? "roughhewnfencegate-oak-n-closed-free" : (z == z0 || z == z1) ? "roughhewnfence-oak-ew-free" : "roughhewnfence-oak-ns-free"));
                plan.Add((new BlockPos(troughX, 3, troughZ, 0), "trough-genericwood-small-ns"));
            }
            FenceRect(512036, 512040, 512026, 512030, 512038, 512028);
            FenceRect(512062, 512066, 512026, 512030, 512064, 512028);
            var yardFar = new BlockPos(512075, 3, 512026, 0);
            plan.Add((yardFar, "chest-south"));
            var problem = Bed(world, new BlockPos(512072, 3, 512021, 0)) ?? Place(world, plan, true) ??
                Stock(world, yardFar, "slantedroofing-thatch-east-free:60 cobblestone-granite:64 glass-plain:3 bed-wood-head-north:1 slantedroofingridge-thatch-ns-free:10 chest-east:1 door-solid-oak:1 planks-oak-ud:20");
            if (problem != null) return problem;
            EntityProperties FindType(params string[] prefixes) => prefixes.SelectMany(p => api.World.EntityTypes.Where(t => t.Code?.Domain == "game" && t.Code.Path.StartsWith(p, StringComparison.Ordinal) && !t.Code.Path.Contains("baby"))).FirstOrDefault();
            void SpawnInside(EntityProperties props, double x, double z)
            {
                if (props == null) throw new InvalidOperationException("Missing pen animal entity type.");
                var entity = api.World.ClassRegistry.CreateEntity(props);
                entity.ServerPos.SetPos(x, 3.1, z);
                entity.Pos.SetFrom(entity.ServerPos);
                api.World.SpawnEntity(entity);
            }
            SpawnInside(FindType("goat-", "deer-"), 512038.5, 512027.5);
            SpawnInside(FindType("sheep-"), 512064.5, 512027.5);
            return TextCommandResult.Success("Site ready.");
        }

        // #555. Autonomous camp (Alone == true) with roofed sleeping quarter, arborist store, and empty community chest.
        static TextCommandResult ArborStore(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var fire = new BlockPos(512064, 3, 512018, 0);
            var bed1 = new BlockPos(512062, 3, 512021, 0);
            var bed2 = new BlockPos(512064, 3, 512021, 0);
            var emptyDest = new BlockPos(512072, 3, 512017, 0);
            var plan = new List<(BlockPos At, string Code)>();
            for (int x = 512061; x <= 512066; x++)
                for (int z = 512020; z <= 512023; z++)
                {
                    bool wall = x == 512061 || x == 512066 || z == 512020 || z == 512023;
                    for (int y = 3; y <= 5; y++)
                        if (wall && !(x == 512063 && z == 512020 && y <= 4))
                            plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                    plan.Add((new BlockPos(x, 6, z, 0), "planks-oak-ns"));
                }
            plan.Add((fire, "firepit-cold"));
            plan.Add((yard, "chest-south"));
            plan.Add((tools, "chest-south"));
            plan.Add((store, "chest-south"));
            plan.Add((emptyDest, "chest-south"));
            var problem = Bed(world, bed1) ?? Bed(world, bed2) ?? Place(world, plan, false) ??
                PlantOne(world, new BlockPos(512064, 3, 512011, 0)) ?? PlantOne(world, new BlockPos(512070, 3, 512011, 0)) ??
                Stock(world, tools, "axe-felling-copper:1 saw-copper:1");
            if (problem != null) return problem;

            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var asm = api.World.LoadedEntities.Values.FirstOrDefault(e => e.GetType().Name == "Resident")?.GetType().Assembly
                ?? AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetType("VillageSample.Villages") != null);
            var villagesType = asm.GetType("VillageSample.Villages", true);
            var villages = villagesType.GetMethod("Of", all, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var membership = villagesType.GetProperty("Next", all).GetValue(villages);
            var siteType = asm.GetType("VillageSample.Site", true);
            object MakeSite(BlockPos p) => Activator.CreateInstance(siteType, p.X, p.Y, p.Z, p.dimension);
            var bedsArr = Array.CreateInstance(siteType, 2);
            bedsArr.SetValue(MakeSite(bed1), 0);
            bedsArr.SetValue(MakeSite(bed2), 1);
            var pairArr = new[] { ("arborist", "male"), ("cook", "female") };
            var fireSite = MakeSite(fire);
            string vid = (string)membership.GetType().GetMethod("Settle", all, null, new[] { siteType, typeof(string), typeof((string, string)[]), bedsArr.GetType() }, null)
                .Invoke(membership, new object[] { fireSite, "Pinecamp", pairArr, bedsArr });
            var campType = asm.GetType("VillageSample.Camp", true);
            var camp = Activator.CreateInstance(campType, fireSite, vid, MakeSite(yard), null, null, 2, null, 2, null);
            var wildProp = villagesType.GetProperty("Wild", all);
            var wild = wildProp.GetValue(villages);
            var campsType = wild.GetType();
            var places = ((System.Collections.IEnumerable)campsType.GetProperty("Places").GetValue(wild)).Cast<object>()
                .Where(c => !Equals(campType.GetProperty("At").GetValue(c), fireSite)).Concat(new[] { camp }).ToArray();
            var typedArr = Array.CreateInstance(campType, places.Length);
            Array.Copy(places, typedArr, places.Length);
            int tried = (int)campsType.GetProperty("Tried").GetValue(wild);
            wildProp.SetValue(villages, Activator.CreateInstance(campsType, typedArr, tried));
            return TextCommandResult.Success("Site ready.");
        }

        // #555. Read-only workplace summary across founded villages (including autonomous camps where /villagepact workplace requires founder rights).
        static TextCommandResult CampWorkplaces(ICoreServerAPI api)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var asm = api.World.LoadedEntities.Values.FirstOrDefault(e => e.GetType().Name == "Resident")?.GetType().Assembly
                ?? AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetType("VillageSample.Villages") != null);
            var villages = asm.GetType("VillageSample.Villages", true).GetMethod("Of", all, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var founded = ((System.Collections.IEnumerable)villages.GetType().GetProperty("Founded", all).GetValue(villages)).Cast<object>();
            var lines = new List<string>();
            foreach (var m in founded)
            {
                var reg = m.GetType().GetMethod("Read", all, null, Type.EmptyTypes, null).Invoke(m, null);
                var wks = (System.Collections.IEnumerable)reg?.GetType().GetProperty("Workplaces")?.GetValue(reg);
                if (wks == null) continue;
                foreach (var w in wks)
                {
                    var wt = w.GetType();
                    string name = (string)wt.GetProperty("Name").GetValue(w);
                    string duty = (string)wt.GetProperty("Duty").GetValue(w);
                    var places = (System.Collections.IDictionary)wt.GetProperty("Places").GetValue(w);
                    var spots = new List<string>();
                    foreach (System.Collections.DictionaryEntry kv in places)
                    {
                        var pt = kv.Value.GetType();
                        spots.Add($"{kv.Key}={pt.GetProperty("X").GetValue(kv.Value)},{pt.GetProperty("Y").GetValue(kv.Value)},{pt.GetProperty("Z").GetValue(kv.Value)}");
                    }
                    lines.Add($"{name} ({duty}): {string.Join(", ", spots)}");
                }
            }
            return TextCommandResult.Success(lines.Count == 0 ? "None" : string.Join("\n", lines));
        }

        // #555. Fills 14 of 16 slots in the arborist store chest with dirt, gravel, stones, and flint (leaving 2 empty slots < Tight).
        static TextCommandResult ClogStore(IWorldAccessor world)
        {
            if (world.BlockAccessor.GetBlockEntity(store) is not IBlockEntityContainer box) return TextCommandResult.Error("No store chest.");
            var items = new[] {
                ("soil-medium-none", 64, 5), ("stone-granite", 64, 4), ("gravel-granite", 64, 3), ("flint", 32, 2)
            };
            int idx = 0;
            foreach (var (code, count, slots) in items)
            {
                var loc = new AssetLocation("game", code);
                CollectibleObject obj = (CollectibleObject)world.GetItem(loc) ?? world.GetBlock(loc);
                if (obj == null) return TextCommandResult.Error("Missing " + code);
                for (int n = 0; n < slots && idx < box.Inventory.Count; n++, idx++)
                {
                    box.Inventory[idx].Itemstack = new ItemStack(obj, count);
                    box.Inventory[idx].MarkDirty();
                }
            }
            for (; idx < box.Inventory.Count; idx++) { box.Inventory[idx].Itemstack = null; box.Inventory[idx].MarkDirty(); }
            world.BlockAccessor.GetBlockEntity(store).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        // #559. Bed and yard chest with exact lower blocks for stale-tower (27 cobblestone + 1 oak door, zero roof blocks yet).
        static TextCommandResult StaleLoad(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            return Bed(world) ?? Place(world, new() { (yard, "chest-south") }, true) ??
                Stock(world, yard, "cobblestone-granite:27 door-solid-oak:1") ??
                TextCommandResult.Success("Site ready.");
        }

        // #559. Places solid granite blocks on all due foothold cells of the active tower and leaves only cobblestone in yard.
        static TextCommandResult PlaceFoothold(ICoreServerAPI api)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var asm = api.World.LoadedEntities.Values.FirstOrDefault(e => e.GetType().Name == "Resident")?.GetType().Assembly
                ?? AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetType("VillageSample.Villages") != null);
            var villages = asm.GetType("VillageSample.Villages", true).GetMethod("Of", all, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var founded = ((System.Collections.IEnumerable)villages.GetType().GetProperty("Founded", all).GetValue(villages)).Cast<object>().ToArray();
            var m = founded[0];
            var reg = m.GetType().GetMethod("Read", all, null, Type.EmptyTypes, null).Invoke(m, null);
            var buildings = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings").GetValue(reg)).Cast<object>().ToArray();
            var house = buildings[0];
            var plan = m.GetType().GetMethod("Standing", all).Invoke(m, new[] { house });
            var resType = asm.GetType("VillageSample.Resident", true);
            var missing = (Array)resType.GetMethod("Missing", all).Invoke(null, new object[] { api.World, house, plan });
            var order = (int[])house.GetType().GetProperty("Order").GetValue(house);
            var due = (Array)asm.GetType("VillageSample.Footholds", true).GetMethod("Due", all).Invoke(null, new object[] { order, plan, missing });
            if (due.Length == 0) return TextCommandResult.Error("No due foothold in remaining house order.");
            var cobble = api.World.GetBlock(new AssetLocation("game", "cobblestone-granite"));
            BlockPos first = null;
            foreach (var step in due)
            {
                var stepType = step.GetType();
                var at = new BlockPos((int)stepType.GetProperty("X").GetValue(step), (int)stepType.GetProperty("Y").GetValue(step), (int)stepType.GetProperty("Z").GetValue(step), 0);
                first ??= at;
                api.World.BlockAccessor.SetBlock(cobble.Id, at);
                api.World.BlockAccessor.MarkBlockDirty(at);
            }
            if (api.World.BlockAccessor.GetBlockEntity(yard) is IBlockEntityContainer box)
            {
                foreach (var s in box.Inventory) { s.Itemstack = null; s.MarkDirty(); }
                box.Inventory[0].Itemstack = new ItemStack(cobble, 32);
                box.Inventory[0].MarkDirty();
                api.World.BlockAccessor.GetBlockEntity(yard).MarkDirty(true);
            }
            return TextCommandResult.Success($"Foothold at {first.X},{first.Y},{first.Z} ({due.Length})");
        }

        static TextCommandResult RestockRoof(IWorldAccessor world) =>
            Stock(world, yard, "- slantedroofing-thatch-east-free:4 door-solid-oak:1 cobblestone-granite:16") ??
            TextCommandResult.Success("Site ready.");

        // #286. The player puts down a hiring board, which then looks at them. It says what a board is made of, and whether it is two blocks high.
        static TextCommandResult Board(ICoreServerAPI api, IPlayer player, int[] n)
        {
            var block = api.World.GetBlock(new AssetLocation("kinandcraft:hiringboard-north"));
            var at = new BlockSelection { Position = new BlockPos(n[0], n[1], n[2], 0), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5), DidOffset = true };
            string why = "";
            if (!block.TryPlaceBlock(api.World, player, new ItemStack(block), at, ref why)) return TextCommandResult.Error("It cannot stand there: " + why);
            var ways = api.World.GridRecipes.Where(r => r.Output.ResolvedItemStack?.Block == block).Select(r => string.Join(" and ", r.ResolvedIngredients.Where(i => i != null).GroupBy(i => i.Code.Path).Select(g => g.Sum(i => i.Quantity) + " " + g.Key))).Distinct();
            var placed = api.World.BlockAccessor.GetBlock(at.Position);
            return TextCommandResult.Success($"Board {placed.Code.Path} {at.Position.X},{at.Position.Y},{at.Position.Z}, {(api.World.BlockAccessor.GetBlock(at.Position.UpCopy()) is BlockMultiblock ? "two high" : "one high")}, gives back " +
                string.Join(" ", placed.GetDrops(api.World, at.Position, player).Select(d => d.Collectible.Code.Path)) + ". Made of " + string.Join(", or ", ways));
        }

        static TextCommandResult Build(IWorldAccessor world) => Bed(world) ?? Woods(world);

        // #163. A bed, and a chest with everything for a small house but the door.
        static readonly BlockPos yard = new(512060, 3, 512026, 0);
        static TextCommandResult Yard(IWorldAccessor world) => Bed(world) ?? Place(world, new() { (yard, "chest-south") }, true) ??
            Stock(world, yard, "slantedroofing-thatch-east-free:60 cobblestone-granite:64 glass-plain:3 bed-wood-head-north:1 " +
                "slantedroofingridge-thatch-ns-free:10 chest-east:1 planks-oak-ud:20") ?? TextCommandResult.Success("Site ready.");

        // #197. A bed, and a chest with enough of everything for a house that somebody thinks up.
        static TextCommandResult Materials(IWorldAccessor world) => Bed(world) ?? Place(world, new() { (yard, "chest-south") }, true) ??
            Stock(world, yard, "cobblestone-granite:64 cobblestone-granite:64 planks-oak-ud:64 slantedroofing-thatch-east-free:64 " +
                "slantedroofingridge-thatch-ns-free:24 slantedroofingcornerinner-thatch-east-free:16 " +
                "slantedroofingcornerouter-thatch-east-free:16 glass-plain:16 door-solid-oak:2 bed-wood-head-north:1 bed-wood-head-north:1 " +
                "chest-east:1 chest-east:1 drygrass:4 firewood:16") ?? TextCommandResult.Success("Site ready.");

        // What runs low there goes into the empty places, as a player would do who keeps an eye on it. They also take out what the house
        // does not need any more. Otherwise there is no room for what a builder brings back. (#571)
        static TextCommandResult More(ICoreServerAPI api)
        {
            var (lacks, wanted) = Forms.Needs(api, enough.Select(g => g.Code).ToArray());
            if (api.World.BlockAccessor.GetBlockEntity(yard) is IBlockEntityContainer box)
                foreach (var slot in box.Inventory.Where(s => !s.Empty && enough.Any(g => g.Code == s.Itemstack.Collectible.Code.Path) && !wanted(s.Itemstack.Collectible.Code.Path)))
                {
                    slot.Itemstack = null;
                    slot.MarkDirty();
                }
            return Add(api.World, lacks.Select(l => (l.Code, 1, l.Count)).Concat(enough.Where(g => wanted(g.Code))));
        }
        static readonly (string Code, int Least, int Stack)[] enough = { ("bed-wood-head-north", 2, 1), ("bed-wood-head-north", 2, 1), ("chest-east", 1, 1), ("door-solid-oak", 1, 2), ("cobblestone-granite", 64, 64), ("planks-oak-ud", 32, 64),
            ("slantedroofing-thatch-east-free", 64, 64), ("slantedroofingridge-thatch-ns-free", 8, 24), ("glass-plain", 6, 16), ("slantedroofingcornerinner-thatch-east-free", 4, 16),
            ("slantedroofingcornerouter-thatch-east-free", 4, 16), ("drygrass", 1, 4), ("firewood", 4, 16) };

        // Without a number for what is enough, everything goes in as long as there is room.
        static TextCommandResult Add(IWorldAccessor world, IEnumerable<(string, int, int)> goods)
        {
            if (world.BlockAccessor.GetBlockEntity(yard) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + yard);
            var added = new List<string>();
            foreach (var (code, least, stack) in goods)
            {
                if (least > 0 && box.Inventory.Where(s => s.Itemstack?.Collectible.Code.Path == code).Sum(s => s.StackSize) >= least) continue;
                // On top of what is left of it. The earth from under the floor makes room, and then what can be spared.
                ItemSlot Has(params string[] codes) => box.Inventory.FirstOrDefault(s => least > 0 && s.Itemstack is { } there && codes.Any(c => there.Collectible.Code.Path.StartsWith(c)));
                if ((box.Inventory.FirstOrDefault(s => least > 0 && s.Itemstack?.Collectible.Code.Path == code && s.StackSize < stack) ?? box.Inventory.FirstOrDefault(s => s.Empty) ??
                    Has("soil") ?? (code is "firewood" or "drygrass" ? null : Has("firewood", "drygrass")) ?? box.Inventory.Where(s => least > 0 && !s.Empty && box.Inventory.Count(o => o.Itemstack?.Collectible.Code.Path == s.Itemstack.Collectible.Code.Path) > 1 && s.Itemstack.Collectible.MaxStackSize > 1).OrderBy(s => s.StackSize).FirstOrDefault()) is not { } slot) continue;
                var name = new AssetLocation("game", code);
                if (((CollectibleObject)world.GetItem(name) ?? world.GetBlock(name)) is not { } what) return TextCommandResult.Error("The game has no " + code);
                slot.Itemstack = new ItemStack(what, stack);
                slot.MarkDirty();
                added.Add(code);
            }
            world.BlockAccessor.GetBlockEntity(yard).MarkDirty(true);
            return TextCommandResult.Success("Added " + (added.Count == 0 ? "nothing" : string.Join(" ", added)) + ".");
        }

        // #202. A bed, an empty room with a door to the south, and outside a chest with everything for this trade. The roof is
        // glass, so that a picture from above shows the whole room.
        static TextCommandResult Room(IWorldAccessor world, IPlayer player, string trade)
        {
            var door = new BlockPos(512043, 3, south, 0);
            var plan = Walls(west, east, north, south, door);
            plan.Insert(0, (yard, "chest-south"));
            return Bed(world) ?? Place(world, plan, false) ?? Hang(world, player, door) ?? Stock(world, yard, Things(trade)) ?? TextCommandResult.Success("Site ready.");
        }

        // #289. Nothing but such a room, five by five, with its corner there.
        static TextCommandResult Hut(IWorldAccessor world, IPlayer player, int x, int z)
        {
            var door = new BlockPos(x + 2, 3, z + 4, 0);
            return Place(world, Walls(x, x + 4, z, z + 4, door), false) ?? Hang(world, player, door) ?? TextCommandResult.Success("Site ready.");
        }

        static List<(BlockPos, string)> Walls(int left, int right, int back, int front, BlockPos door)
        {
            var plan = new List<(BlockPos, string)>();
            for (int x = left; x <= right; x++)
                for (int z = back; z <= front; z++)
                    for (int y = 3; y <= 6; y++)
                    {
                        var at = new BlockPos(x, y, z, 0);
                        bool wall = x == left || x == right || z == back || z == front;
                        if (y < 6 && !wall || at.Equals(door) || at.Equals(door.UpCopy())) continue;
                        plan.Add((at, y < 6 ? "cobblestone-granite" : "glass-plain"));
                    }
            return plan;
        }

        const int west = 512040, east = 512047, north = 512024, south = 512030; // The walls of that room.
        static string Things(string trade) => trade switch
            {
                "smith" => "chest-east:3 anvil-copper:1 forge:1 ingotmold-blue-fired:1 firewood:8 drygrass:1 charcoal:10 nugget-nativecopper:20 " +
                    "firestarter:1 tongs:1 crucible-blue-fired:1 hammer-copper:1 stick:1",
                "cook" => "chest-east:2 firewood:9 drygrass:1 firestarter:1 grain-spelt:6 bowl-blue-fired:1 claypot-blue-fired:1",
                "baker" => "chest-east:2 clayoven-north:1 firewood:6 firestarter:1 woodbucket:1:500 stick:3 flour-spelt:2",
                "glass" => "chest-east:2 bloomerybase-north:1 bloomerychimney:1 pickaxe-copper:1 charcoal:3 firestarter:1 ore-quartz:5",
                _ => throw new ArgumentException("Nobody makes a room for " + trade)
            };

        // The room is empty again, and everything lies in the chest once more.
        static TextCommandResult Again(IWorldAccessor world, string trade)
        {
            for (int x = west + 1; x < east; x++)
                for (int z = north + 1; z < south; z++)
                    for (int y = 3; y < 6; y++) world.BlockAccessor.SetBlock(0, new BlockPos(x, y, z, 0));
            foreach (var slot in ((IBlockEntityContainer)world.BlockAccessor.GetBlockEntity(yard)).Inventory) { slot.Itemstack = null; slot.MarkDirty(); }
            return Stock(world, yard, Things(trade)) ?? TextCommandResult.Success("Site ready.");
        }

        // A table in the room, or none.
        static TextCommandResult Table(IWorldAccessor world, bool there)
        {
            var at = new BlockPos(west + 3, 3, north + 2, 0);
            if (there) return Place(world, new() { (at, "table-normal") }, true) ?? TextCommandResult.Success("Site ready.");
            world.BlockAccessor.SetBlock(0, at);
            return TextCommandResult.Success("Site ready.");
        }

        // As if the player stood to the south of it.
        static TextCommandResult Hang(IWorldAccessor world, IPlayer player, BlockPos at)
        {
            var block = world.GetBlock(new AssetLocation("game", "door-solid-oak"));
            var own = player.Entity.Pos;
            string failure = "";
            if (!block.TryPlaceBlock(world, player, new ItemStack(block), new BlockSelection { Position = at, Face = BlockFacing.UP,
                    HitPosition = new Vec3d(own.X - at.X, 0, own.Z - at.Z - 1) }, ref failure)) return TextCommandResult.Error("No door. " + failure);
            var axis = world.BlockAccessor.GetBlockEntity(at)?.GetBehavior<BEBehaviorDoor>()?.facingWhenClosed.Axis;
            return axis == EnumAxis.Z ? null : TextCommandResult.Error("The door faces " + axis);
        }

        // The chest for the axe, and the store seven blocks further.
        static List<(BlockPos, string)> WoodsPlan(BlockPos tools) => new() { (tools, "chest-south"), (tools.AddCopy(7, 0, 0), "chest-south") };

        static TextCommandResult Woods(IWorldAccessor world, int east = 0, int south = 0)
        {
            var (tools, tree) = (Site.tools.AddCopy(east, 0, south), Site.tree.AddCopy(east, 0, south));
            return Place(world, WoodsPlan(tools), true) ?? Stock(world, tools, "axe-felling-copper:1") ?? Plant(world, tree);
        }

        // #156. The bed of a wood cutter is 80 blocks from work. The tools are on a mound with stairs, the tree grows
        // behind a wall with a door, and the store stands on a platform behind a slab. There is another axe on a
        // pillar, too high to climb. The player stands south of the door.
        static TextCommandResult Hills(IWorldAccessor world, IPlayer player)
        {
            static IEnumerable<(BlockPos, string)> Fill(int x1, int x2, int y1, int y2, int z1, int z2) =>
                from x in Enumerable.Range(x1, x2 - x1 + 1) from y in Enumerable.Range(y1, y2 - y1 + 1) from z in Enumerable.Range(z1, z2 - z1 + 1)
                select (new BlockPos(512000 + x, y, 512000 + z, 0), "cobblestone-granite");
            BlockPos At(int x, int y, int z) => new(512000 + x, y, 512000 + z, 0);
            var door = At(95, 3, 16);
            var plan = Fill(100, 104, 3, 4, 19, 23).Concat(Fill(90, 110, 3, 5, 16, 16).Where(p => p.Item1.X != door.X || p.Item1.Y == 5))
                .Concat(Fill(107, 109, 3, 3, 25, 27)).Concat(Fill(94, 94, 3, 4, 24, 24)).ToList();
            plan.Add((At(99, 3, 21), "cobblestonestairs-granite-up-east-free"));
            plan.Add((At(106, 3, 26), "cobblestoneslab-granite-down-free"));
            plan.Add((At(102, 5, 21), "chest-south"));
            plan.Add((At(108, 4, 26), "chest-south"));
            plan.Add((At(94, 5, 24), "chest-south"));
            var problem = Bed(world, At(24, 3, 21)) ?? Place(world, plan, false) ?? Stock(world, At(102, 5, 21), "axe-felling-copper:1") ??
                Stock(world, At(94, 5, 24), "axe-felling-copper:1");
            if (problem != null) return problem;
            var block = world.GetBlock(new AssetLocation("game", "door-solid-oak"));
            string failure = "";
            if (block == null || !block.TryPlaceBlock(world, player, new ItemStack(block), new BlockSelection
                    { Position = door, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref failure))
                return TextCommandResult.Error("No door. " + failure);
            var placed = world.BlockAccessor.GetBlockEntity(door)?.GetBehavior<BEBehaviorDoor>();
            if (placed?.facingWhenClosed.Axis != EnumAxis.Z) return TextCommandResult.Error("The door faces " + placed?.facingWhenClosed);
            // #167. Tall grass and flowers all around the tools, the store and the bed.
            foreach (var place in new[] { At(102, 5, 21), At(108, 4, 26), At(24, 3, 21), At(24, 3, 22) })
                foreach (var face in BlockFacing.HORIZONTALS)
                    if (world.BlockAccessor.GetBlock(place.AddCopy(face)).Id == 0)
                        world.BlockAccessor.SetBlock(world.GetBlock(new AssetLocation("game", face.Axis == EnumAxis.X ?
                            "tallgrass-tall-free" : "flower-cornflower-free")).Id, place.AddCopy(face));
            return Plant(world, At(102, 3, 12));
        }

        // #156. A firepit under a floor with low rooms, 2 blocks high. Stairs lead up. The chests upstairs are closer
        // to the firepit than the ones outside.
        static TextCommandResult Floors(IWorldAccessor world)
        {
            BlockPos At(int x, int y, int z) => new(512000 + x, y, 512000 + z, 0);
            var plan = (from x in Enumerable.Range(80, 5) from z in Enumerable.Range(38, 5) select (At(x, 5, z), "cobblestone-granite"))
                .Concat(new[] { At(78, 3, 40), At(79, 3, 40), At(79, 4, 40) }.Select(p => (p, "cobblestone-granite")))
                .Append((At(82, 3, 40), "firepit-cold")).ToList();
            var chests = new[] { At(82, 6, 41), At(83, 6, 41), At(82, 3, 45), At(84, 3, 45) };
            plan.AddRange(chests.Select(p => (p, "chest-south")));
            const string goods = "firestarter:1 grain-spelt:6 firewood:5 bowl-blue-fired:1 claypot-blue-fired:1";
            return Bed(world, At(72, 3, 40)) ?? Place(world, plan, false) ?? Stock(world, chests[0], goods) ?? Stock(world, chests[2], goods) ??
                TextCommandResult.Success("Site ready.");
        }

        // No ceiling above the firepit any more.
        static TextCommandResult Hole(IWorldAccessor world)
        {
            world.BlockAccessor.SetBlock(0, new BlockPos(512082, 5, 512040, 0));
            return TextCommandResult.Success("Site ready.");
        }

        // How long one villager needs to find the ways to work, and to see the whole village.
        static TextCommandResult Time(IWorldAccessor world, IPlayer player)
        {
            var who = ((ICoreServerAPI)world.Api).World.LoadedEntities.Values.First(e => e.Alive && e.GetType().Name == "Resident");
            var surveys = who.GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Where(m => m.Name == "SurveyFloor").ToDictionary(m => m.GetParameters()[1].ParameterType.Name == "Site" ? "village" : "work");
            var here = who.Pos.AsBlockPos;
            var centre = surveys["village"].GetParameters()[1].ParameterType.GetConstructors().First(c => c.GetParameters().Length == 4)
                .Invoke(new object[] { 512064, 3, 512018, 0 });
            BlockPos At(int x, int y, int z) => new(512000 + x, y, 512000 + z, 0);
            string Measure(string name, string kind, object target, int times)
            {
                object found = null;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int n = 0; n < times; n++) found = surveys[kind].Invoke(who, new[] { player, target });
                return $"{name} {clock.Elapsed.TotalMilliseconds / times:0.00} ms, {((System.Collections.ICollection)found).Count} found";
            }
            var work = new[] { At(102, 5, 21), At(102, 3, 12), At(108, 4, 26), At(24, 3, 21) };
            return TextCommandResult.Success($"From {here.X - 512000}, {here.Y}, {here.Z - 512000}: " + string.Join(". ",
                Measure("work", "work", work, 10), Measure("one place that is too high", "work", new[] { At(94, 5, 24) }, 10),
                Measure("village", "village", centre, 3)) + ".");
        }

        // How far each quarter of a big village is from the first one.
        static readonly (int East, int South)[] quarters = { (0, 0), (-34, 0), (34, 0), (0, 32), (-34, 32), (34, 32), (0, -32), (-34, -32), (34, -32) };

        // Seven beds in a row, with two smithies, the four other workshops and the wood cutter's chests around them.
        // A bigger village has more of the same.
        static TextCommandResult Village(IWorldAccessor world, int count)
        {
            TextCommandResult problem = null;
            foreach (var (east, south) in quarters.Take(count))
            {
                BlockPos At(int x, int z) => new(512000 + x + east, 3, 512000 + z + south, 0);
                for (int n = 0; n < 7; n++) problem ??= Bed(world, At(60 + 2 * n, 21));
                foreach (var result in new System.Func<TextCommandResult>[] {
                    () => Smithy(world, At(76, 21), (x, z) => (x, z), true), () => Smithy(world, At(64, 28), (x, z) => (-z, x), true),
                    () => Workplace(world, "cook", At(56, 14)), () => Workplace(world, "baker", At(56, 22)),
                    () => Workplace(world, "glass", At(56, 30)), () => Workplace(world, "potter", At(66, 8)), () => Woods(world, east, south) })
                    if (problem == null && result() is { Status: EnumCommandStatus.Error } wrong) problem = wrong;
            }
            return problem ?? TextCommandResult.Success("Site ready.");
        }

        // #187, #189. The baker and the potter have no firewood, and the potter has no sticks. The wood cutter has some
        // sticks from earlier, no logs, and three trees. The quartz for a second pane of glass lies in their store, too.
        static TextCommandResult Share(IWorldAccessor world)
        {
            var problem = Village(world, 1);
            if (problem.Status == EnumCommandStatus.Error) return problem;
            foreach (var chest in new[] { new BlockPos(512059, 3, 512020, 0), new BlockPos(512069, 3, 512006, 0) })
            {
                foreach (var slot in ((IBlockEntityContainer)world.BlockAccessor.GetBlockEntity(chest)).Inventory)
                    if (slot.Itemstack?.Collectible.Code.Path is "firewood" or "stick") { slot.Itemstack = null; slot.MarkDirty(); }
                world.BlockAccessor.GetBlockEntity(chest).MarkDirty(true);
            }
            foreach (var more in new[] { tree.AddCopy(6, 0, 0), tree.AddCopy(8, 0, -4) })
                if (Plant(world, more) is { Status: EnumCommandStatus.Error } full) return full;
            // A broken bloomery gives back too few bricks for the next one.
            return Stock(world, store, "stick:20") ?? Stock(world, new BlockPos(512059, 3, 512028, 0), "- - - - - burnedbrick-fire:12") ??
                TextCommandResult.Success("Site ready.");
        }

        static List<(BlockPos, string)> BedPlan(BlockPos at) => new() { (at, "bed-wood-head-south"), (at.SouthCopy(), "bed-wood-feet-south") };

        static TextCommandResult Bed(IWorldAccessor world, BlockPos at = null) => Place(world, BedPlan(at ?? head), true);

        // Everything is measured from the anvil.
        static List<(BlockPos At, string Code)> SmithyPlan(BlockPos anvil, System.Func<int, int, (int X, int Z)> turn) => new (int X, int Z, string Code)[]
            {
                (-1, -8, "chest-south"), (1, 0, "chest-south"), (0, 0, "anvil-copper"), (-2, 0, "forge"), (-2, -1, "ingotmold-blue-fired"),
                (-2, -2, "firepit-cold"), (2, -4, "chest-south")
            }.Select(p => { var (x, z) = turn(p.X, p.Z); return (anvil.AddCopy(x, 0, z), p.Code); }).ToList();

        static TextCommandResult Smithy(IWorldAccessor world, BlockPos anvil, System.Func<int, int, (int X, int Z)> turn, bool withTools)
        {
            var plan = SmithyPlan(anvil, turn);
            BlockPos yard = plan[0].At, bench = plan[1].At;
            return Place(world, plan, true) ??
                Stock(world, yard, "firewood:1 charcoal:10 nugget-nativecopper:20" + (withTools ? " firestarter:1 tongs:1 crucible-blue-fired:1" : "")) ??
                Stock(world, bench, "hammer-copper:1 stick:1") ?? TextCommandResult.Success("Site ready.");
        }

        // One station with its supplies in any order, an empty chest, and a nearer chest with other things in it.
        static List<(BlockPos At, string Code)> WorkplacePlan(string trade, BlockPos main)
        {
            var plan = new List<(BlockPos At, string Code)>
                { (main.AddCopy(3, 0, -2), "chest-south"), (main.AddCopy(1, 0, -3), "chest-south"), (main.AddCopy(-3, 0, -3), "chest-south") };
            var stations = trade switch { "cook" => "firepit-cold", "baker" => "clayoven-south", "glass" => "bloomerybase-north bloomerychimney", _ => "" };
            foreach (var (code, up) in stations.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((c, i) => (c, i)))
                plan.Add((main.UpCopy(up), code));
            // A stone roof keeps the rain off the fire in the pit.
            if (trade == "potter")
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++) plan.Add((main.AddCopy(x, 4, z), "rock-granite"));
            return plan;
        }

        static TextCommandResult Workplace(IWorldAccessor world, string trade, BlockPos main = null)
        {
            main ??= new BlockPos(512074, 3, 512014, 0);
            var plan = WorkplacePlan(trade, main);
            string goods = trade switch
            {
                "cook" => "- firestarter:1 grain-spelt:6 - firewood:5 bowl-blue-fired:1 claypot-blue-fired:1",
                "baker" => "firewood:6 - firestarter:1 woodbucket:1:500 stick:3 flour-spelt:2",
                "glass" => "pickaxe-copper:1 charcoal:3 - firestarter:1 ore-quartz:5",
                _ => "firestarter:1 - stick:12 firewood:6 drygrass:16 clay-blue:4"
            };
            if (trade == "potter") world.BlockAccessor.SetBlock(0, main.DownCopy());  // A pit in the ground.
            return Place(world, plan, false) ?? Stock(world, plan[0].At, goods) ?? Stock(world, plan[1].At, "stone-granite:1 stick:1") ??
                TextCommandResult.Success("Site ready.");
        }

        // Stones on all sides of the first workshop's store chest, or none.
        static TextCommandResult Wall(IWorldAccessor world, bool closed)
        {
            var store = new BlockPos(512078, 3, 512017, 0);
            var stones = BlockFacing.HORIZONTALS.SelectMany(f => new[] { store.AddCopy(f), store.AddCopy(f).UpCopy() }).ToList();
            if (closed) return Place(world, stones.Select(p => (p, "rock-granite")).ToList(), false) ?? TextCommandResult.Success("Site ready.");
            foreach (var stone in stones) world.BlockAccessor.SetBlock(0, stone);
            return TextCommandResult.Success("Site ready.");
        }

        // One stack in each slot, in order. A dash leaves a slot empty, and a third part fills a bucket with water.
        static TextCommandResult Stock(IWorldAccessor world, BlockPos at, string goods)
        {
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            int slot = -1;
            foreach (var parts in goods.Split(' ').Select(g => g.Split(':')))
            {
                slot++;
                if (parts[0] == "-") continue;
                var name = new AssetLocation("game", parts[0]);
                CollectibleObject item = (CollectibleObject)world.GetItem(name) ?? world.GetBlock(name);
                if (item == null || item.Id == 0) return TextCommandResult.Error("Unknown item " + parts[0]);
                var stack = new ItemStack(item, int.Parse(parts[1]));
                if (parts.Length > 2) ((BlockLiquidContainerBase)stack.Block).SetContent(stack,
                    new ItemStack(world.GetItem(new AssetLocation("game", "waterportion")), int.Parse(parts[2])));
                box.Inventory[slot].Itemstack = stack;
                box.Inventory[slot].MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return null;
        }

        // The tree is gone, and nobody gets any wood.
        static TextCommandResult Clear(IWorldAccessor world)
        {
            for (int y = 0; y < 5; y++)
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++) world.BlockAccessor.SetBlock(0, tree.AddCopy(x, y, z));
            return TextCommandResult.Success("Site ready.");
        }

        // Four logs with leaves around the top two.
        static TextCommandResult PlantOne(IWorldAccessor world, BlockPos tree)
        {
            var plan = new List<(BlockPos, string)>();
            for (int y = 0; y < 5; y++)
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        if (x == 0 && z == 0 && y < 4) plan.Add((tree.AddCopy(0, y, 0), "log-grown-pine-ud"));
                        else if (y >= 2) plan.Add((tree.AddCopy(x, y, z), "leaves-grown1-pine"));
            return Place(world, plan, false);
        }

        static TextCommandResult Plant(IWorldAccessor world, BlockPos tree) => PlantOne(world, tree) ?? TextCommandResult.Success("Site ready.");

        static TextCommandResult Place(IWorldAccessor world, List<(BlockPos At, string Code)> plan, bool floor)
        {
            var map = world.BlockAccessor;
            foreach (var (at, code) in plan)
            {
                if (map.GetChunkAtBlockPos(at) == null) return TextCommandResult.Error("Not loaded " + at);
                if (map.GetBlock(at).Id != 0) return TextCommandResult.Error("Occupied " + at);
                if ((floor || at.Equals(tree)) && !map.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index])
                    return TextCommandResult.Error("No floor under " + at);
                if (world.GetBlock(new AssetLocation("game", code)) is not { Id: > 0 }) return TextCommandResult.Error("Unknown block " + code);
            }
            foreach (var (at, code) in plan) map.SetBlock(world.GetBlock(new AssetLocation("game", code)).Id, at);
            var wrong = plan.FirstOrDefault(p => map.GetBlock(p.At).Code.Path != p.Code);
            return wrong.At == null ? null : TextCommandResult.Error("Could not place " + wrong.Code);
        }

        // ---- Batch 9 Live Harnesses (#271, #292, #446, #745) ----

        const System.Reflection.BindingFlags AllFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        static System.Reflection.Assembly VillageAsm => AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetType("VillageSample.Villages") != null);

        // #271. Crash/mod-disabled death persistence harness state.
        static string crashIdA, crashIdB, crashIdC;

        static TextCommandResult CrashDeadSetup(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            crashIdA = crashIdB = crashIdC = null;
            var world = api.World;
            return Bed(world, new BlockPos(512060, 3, 512021, 0))
                ?? Bed(world, new BlockPos(512062, 3, 512021, 0))
                ?? Bed(world, new BlockPos(512064, 3, 512021, 0))
                ?? Place(world, new() { (tools, "chest-south") }, true)
                ?? TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult CrashDeadArm(ICoreServerAPI api)
        {
            var asm = VillageAsm;
            var villagesType = asm.GetType("VillageSample.Villages", true);
            var memType = asm.GetType("VillageSample.Membership", true);
            var resType = asm.GetType("VillageSample.Resident", true);
            var settingsType = asm.GetType("VillageSample.Settings", true);
            var fallenType = asm.GetType("VillageSample.FallenLedger", true);

            var villages = villagesType.GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var m = ((System.Collections.IEnumerable)villagesType.GetProperty("Founded", AllFlags).GetValue(villages)).Cast<object>().FirstOrDefault();
            if (m == null) return TextCommandResult.Error("No founded village.");

            var readMethod = resType.GetMethod("Read", AllFlags, null, new[] { typeof(string) }, null);
            var alive = api.World.LoadedEntities.Values.Where(e => e.Alive && resType.IsInstanceOfType(e)).OrderBy(e => e.EntityId).ToArray();
            if (alive.Length < 3) return TextCommandResult.Error("Need 3 alive hired residents, got " + alive.Length);

            var entA = alive[0];
            var entB = alive[1];
            var entC = alive[2];
            crashIdA = (string)readMethod.Invoke(entA, new object[] { "identity" });
            crashIdB = (string)readMethod.Invoke(entB, new object[] { "identity" });
            crashIdC = (string)readMethod.Invoke(entC, new object[] { "identity" });

            // Snapshot live Register + PeopleKey before any death so we can replay an exact pre-save crash rollback.
            memType.GetMethod("KeepCopies", AllFlags, null, Type.EmptyTypes, null).Invoke(m, null);
            string memKey = (string)memType.GetProperty("Key", AllFlags).GetValue(m);
            string peopleKey = (string)memType.GetProperty("PeopleKey", AllFlags).GetValue(m);
            var save = api.WorldManager.SaveGame;
            byte[] savedReg = (byte[])save.GetData(memKey)?.Clone();
            byte[] savedPeople = (byte[])save.GetData(peopleKey)?.Clone();
            if (savedReg == null || savedPeople == null) return TextCommandResult.Error("Failed to snapshot Register or PeopleKey.");

            // Case 1: Resident A dies and chunk is put away before any save; crash rolls SaveGame back to pre-death snapshot.
            entA.Die(EnumDespawnReason.Death, null);
            api.World.DespawnEntity(entA, new EntityDespawnData { Reason = EnumDespawnReason.Removed });

            // Case 2: Mod is switched off in settings while Resident B is killed.
            var settingsNow = settingsType.GetProperty("Now", AllFlags).GetValue(null);
            var enabledProp = settingsType.GetProperty("Enabled", AllFlags);
            try
            {
                enabledProp.SetValue(settingsNow, false);
                entB.Die(EnumDespawnReason.Death, null);
                api.World.DespawnEntity(entB, new EntityDespawnData { Reason = EnumDespawnReason.Unload });
            }
            finally
            {
                enabledProp.SetValue(settingsNow, true);
            }

            // Control (#260): Resident C unloads cleanly while alive and never dies -> must be restored by LookForLost.
            api.World.DespawnEntity(entC, new EntityDespawnData { Reason = EnumDespawnReason.Unload });

            // Restore pre-death SaveGame blobs and clear caches to mirror a cold post-crash world reload.
            save.StoreData(memKey, savedReg);
            save.StoreData(peopleKey, savedPeople);
            memType.GetField("observed", AllFlags).SetValue(m, null);
            memType.GetField("roster", AllFlags).SetValue(m, null);
            memType.GetField("people", AllFlags).SetValue(m, null);
            var missingDict = memType.GetField("missing", AllFlags).GetValue(m);
            missingDict.GetType().GetMethod("Clear").Invoke(missingDict, null);
            fallenType.GetMethod("ClearCache", AllFlags, null, Type.EmptyTypes, null).Invoke(null, null);
            return TextCommandResult.Success($"Armed A={crashIdA} B={crashIdB} C={crashIdC}");
        }

        static TextCommandResult CrashDeadStatus(ICoreServerAPI api)
        {
            if (crashIdA == null) return TextCommandResult.Error("crashdead_arm has not run.");
            var asm = VillageAsm;
            var villagesType = asm.GetType("VillageSample.Villages", true);
            var memType = asm.GetType("VillageSample.Membership", true);
            var resType = asm.GetType("VillageSample.Resident", true);
            var fallenType = asm.GetType("VillageSample.FallenLedger", true);
            var villages = villagesType.GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var m = ((System.Collections.IEnumerable)villagesType.GetProperty("Founded", AllFlags).GetValue(villages)).Cast<object>().First();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(m, null);
            var history = ((System.Collections.IEnumerable)reg.GetType().GetProperty("History").GetValue(reg)).Cast<object>().ToArray();
            var readMethod = resType.GetMethod("Read", AllFlags, null, new[] { typeof(string) }, null);
            var isFallen = fallenType.GetMethod("IsFallen", AllFlags, null, new[] { typeof(string), typeof(string), typeof(Action<string>) }, null);
            string saveId = api.WorldManager.SaveGame.SavegameIdentifier;

            (int Alive, bool Fallen, bool ActiveGrant) Inspect(string id)
            {
                int aliveCount = api.World.LoadedEntities.Values.Count(e => e.Alive && resType.IsInstanceOfType(e) && (string)readMethod.Invoke(e, new object[] { "identity" }) == id);
                bool fallen = (bool)isFallen.Invoke(null, new object[] { saveId, id, null });
                bool activeGrant = history.Any(g =>
                {
                    var terms = g.GetType().GetProperty("Terms").GetValue(g);
                    bool released = (bool)g.GetType().GetProperty("Released").GetValue(g);
                    return !released && (string)terms.GetType().GetProperty("Person").GetValue(terms) == id;
                });
                return (aliveCount, fallen, activeGrant);
            }
            var a = Inspect(crashIdA);
            var b = Inspect(crashIdB);
            var c = Inspect(crashIdC);
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                aAlive = a.Alive, aFallen = a.Fallen, aGrant = a.ActiveGrant,
                bAlive = b.Alive, bFallen = b.Fallen, bGrant = b.ActiveGrant,
                cAlive = c.Alive, cFallen = c.Fallen, cGrant = c.ActiveGrant
            }));
        }

        // ---- Harmony CPU / Replan Bench Hook (#292 & #446) ----
        static object harmInst;
        static ICoreServerAPI harmApi;
        static long benchTickListener;
        static bool benchActive;
        static long benchEndTickMs;
        static long stepAccumTicks, fightAccumTicks, dangerAccumTicks;
        static int benchSurveyCount, benchReplanCount;
        static readonly List<double> stepMsSamples = new(), guardMsSamples = new();

        // Wake latency tracking (#292)
        static long walledBreakAtMs;
        static double walledMaxPauseSeen;
        static readonly Dictionary<long, BlockPos> walledPenInside = new();
        static readonly Dictionary<long, long> walledWokeAtMs = new();
        static readonly List<(BlockPos DoorLow, BlockPos DoorHigh)> walledDoors = new();

        static void EnsureBenchPatched(ICoreServerAPI api)
        {
            if (harmInst != null) return;
            var asm0 = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "0Harmony");
            if (asm0 == null) throw new InvalidOperationException("0Harmony assembly not loaded.");
            var vAsm = VillageAsm;
            var resType = vAsm.GetType("VillageSample.Resident", true);
            var memType = vAsm.GetType("VillageSample.Membership", true);
            var harmType = asm0.GetType("HarmonyLib.Harmony", true);
            var hmType = asm0.GetType("HarmonyLib.HarmonyMethod", true);
            harmInst = Activator.CreateInstance(harmType, "villagetestsite.bench");
            var patch = harmType.GetMethod("Patch", AllFlags, null, new[] { typeof(System.Reflection.MethodBase), hmType, hmType, hmType, hmType }, null);
            object Hm(string name) => name == null ? null : Activator.CreateInstance(hmType, typeof(Site).GetMethod(name, AllFlags));

            patch.Invoke(harmInst, new[] { resType.GetMethod("OnGameTick", AllFlags, null, new[] { typeof(float) }, null), Hm(nameof(BenchTickPre)), Hm(nameof(BenchTickPost)), null, null });
            patch.Invoke(harmInst, new[] { resType.GetMethod("Fight", AllFlags, null, new[] { typeof(float), memType }, null), Hm(nameof(BenchFightPre)), Hm(nameof(BenchFightPost)), null, null });
            patch.Invoke(harmInst, new[] { memType.GetMethod("WatchDanger", AllFlags, null, Type.EmptyTypes, null), Hm(nameof(BenchDangerPre)), Hm(nameof(BenchDangerPost)), null, null });
            patch.Invoke(harmInst, new[] { resType.GetMethod("Survey", AllFlags, null, new[] { typeof(BlockPos), typeof(BlockPos), typeof(IPlayer) }, null), Hm(nameof(BenchSurveyPre)), null, null, null });
            patch.Invoke(harmInst, new[] { resType.GetMethod("BesideOf", AllFlags, null, new[] { typeof(Entity) }, null), Hm(nameof(BenchReplanPre)), null, null, null });
            harmApi = api;
            benchTickListener = api.Event.RegisterGameTickListener(_ => OnBenchListenerTick(api), 1);
        }

        static void DisposeBench()
        {
            benchActive = false;
            if (harmApi != null && benchTickListener != 0)
            {
                harmApi.Event.UnregisterGameTickListener(benchTickListener);
                benchTickListener = 0;
            }
            if (harmInst != null)
            {
                harmInst.GetType().GetMethod("UnpatchAll", AllFlags, null, new[] { typeof(string) }, null)?.Invoke(harmInst, new object[] { "villagetestsite.bench" });
                harmInst = null;
            }
            harmApi = null;
        }

        static void BenchTickPre(ref long __state) => __state = benchActive ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        static void BenchTickPost(long __state) { if (__state != 0) stepAccumTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state; }
        static void BenchFightPre(ref long __state) => __state = benchActive ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        static void BenchFightPost(long __state) { if (__state != 0) fightAccumTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state; }
        static void BenchDangerPre(ref long __state) => __state = benchActive ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        static void BenchDangerPost(long __state) { if (__state != 0) dangerAccumTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state; }
        static void BenchSurveyPre() { if (benchActive) benchSurveyCount++; }
        static void BenchReplanPre() { if (benchActive) benchReplanCount++; }

        static void OnBenchListenerTick(ICoreServerAPI api)
        {
            if (benchActive)
            {
                stepMsSamples.Add(stepAccumTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                guardMsSamples.Add((fightAccumTicks + dangerAccumTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                stepAccumTicks = fightAccumTicks = dangerAccumTicks = 0;
                if (Environment.TickCount64 >= benchEndTickMs) benchActive = false;
            }
            if (walledBreakAtMs > 0 && walledWokeAtMs.Count < walledPenInside.Count)
            {
                var vAsm = VillageAsm;
                var resType = vAsm.GetType("VillageSample.Resident", true);
                var ambField = resType.GetField("ambientMoving", AllFlags);
                long now = Environment.TickCount64;
                foreach (var (id, pen) in walledPenInside)
                {
                    if (walledWokeAtMs.ContainsKey(id)) continue;
                    if (api.World.GetEntityById(id) is not { Alive: true } e) continue;
                    bool moving = (bool)ambField.GetValue(e);
                    var p = e.Pos.AsBlockPos;
                    if (moving || p.X != pen.X || p.Z != pen.Z) walledWokeAtMs[id] = now;
                }
            }
        }

        static (double Mean, double P95, double Max) SummarizeSamples(List<double> samples)
        {
            if (samples.Count == 0) return (0, 0, 0);
            var sorted = samples.OrderBy(v => v).ToArray();
            double mean = sorted.Average();
            double p95 = sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * 0.95))];
            return (mean, p95, sorted[^1]);
        }

        // #292. Village courtyard + central hut + 10 sealed 3x3 cobble pens for walled-in backoff & wake latency.
        static TextCommandResult WalledSetup(ICoreServerAPI api, IPlayer player)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            EnsureBenchPatched(api);
            walledDoors.Clear();
            walledPenInside.Clear();
            walledWokeAtMs.Clear();
            walledBreakAtMs = 0;
            var world = api.World;
            var plan = new List<(BlockPos At, string Code)>();
            // Central 5x5 hut with oak door and bed row so village map has rooms & courtyard paths.
            for (int x = 512058; x <= 512062; x++)
                for (int z = 512014; z <= 512018; z++)
                {
                    bool wall = x == 512058 || x == 512062 || z == 512014 || z == 512018;
                    for (int y = 3; y <= 6; y++)
                    {
                        if (x == 512060 && z == 512018 && y <= 4) continue;
                        if (wall && y <= 5 || y == 6) plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                    }
                }
            for (int i = 0; i < 10; i++)
            {
                var problem = Bed(world, new BlockPos(512046 + i * 2, 3, 512008, 0));
                if (problem != null) return problem;
                int px = 512036 + (i % 5) * 6;
                int pz = 512026 + (i / 5) * 6;
                for (int x = px; x <= px + 2; x++)
                    for (int z = pz; z <= pz + 2; z++)
                    {
                        bool rim = x == px || x == px + 2 || z == pz || z == pz + 2;
                        for (int y = 3; y <= 6; y++)
                            if (rim && y <= 5 || y == 6) plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                    }
                walledDoors.Add((new BlockPos(px + 1, 3, pz, 0), new BlockPos(px + 1, 4, pz, 0)));
            }
            return Place(world, plan, false) ?? Hang(world, player, new BlockPos(512060, 3, 512018, 0)) ?? TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult WalledTrap(ICoreServerAPI api)
        {
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var residents = api.World.LoadedEntities.Values.Where(e => e.Alive && resType.IsInstanceOfType(e)).OrderBy(e => e.EntityId).ToArray();
            if (residents.Length < 10) return TextCommandResult.Error("Need 10 residents, found " + residents.Length);
            walledPenInside.Clear();
            walledWokeAtMs.Clear();
            walledBreakAtMs = 0;
            for (int i = 0; i < 10; i++)
            {
                var r = residents[i];
                resType.GetMethod("StopAmbient", AllFlags, null, Type.EmptyTypes, null).Invoke(r, null);
                var door = walledDoors[i].DoorLow;
                var inside = new BlockPos(door.X, 3, door.Z + 1, 0);
                r.ServerPos.Motion.Set(0, 0, 0);
                r.TeleportTo(new Vec3d(inside.X + .5, 3.05, inside.Z + .5));
                walledPenInside[r.EntityId] = inside;
            }
            return TextCommandResult.Success("Trapped 10");
        }

        static TextCommandResult WalledBenchStart(ICoreServerAPI api, float secs)
        {
            EnsureBenchPatched(api);
            stepMsSamples.Clear();
            guardMsSamples.Clear();
            stepAccumTicks = fightAccumTicks = dangerAccumTicks = 0;
            benchSurveyCount = benchReplanCount = 0;
            walledBreakAtMs = 0;
            walledMaxPauseSeen = 0;
            benchEndTickMs = Environment.TickCount64 + (long)(secs * 1000);
            benchActive = true;
            return TextCommandResult.Success("Bench started.");
        }

        static TextCommandResult WalledBenchRead(ICoreServerAPI api)
        {
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var wayField = resType.GetField("wayMemory", AllFlags);
            var pauseField = resType.GetField("ambientPause", AllFlags);
            var failures = new List<int>();
            double maxPause = 0;
            foreach (long id in walledPenInside.Keys)
            {
                if (api.World.GetEntityById(id) is not { } e) continue;
                var wm = wayField.GetValue(e);
                int f = (int)wm.GetType().GetProperty("Failures", AllFlags).GetValue(wm);
                failures.Add(f);
                double p = (float)pauseField.GetValue(e);
                if (p > maxPause) maxPause = p;
            }
            if (maxPause > walledMaxPauseSeen) walledMaxPauseSeen = maxPause;
            var (mean, p95, max) = SummarizeSamples(stepMsSamples);
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                running = benchActive, ticks = stepMsSamples.Count,
                meanMs = Math.Round(mean, 4), p95Ms = Math.Round(p95, 4), maxMs = Math.Round(max, 4),
                surveys = benchSurveyCount, minFailures = failures.DefaultIfEmpty(0).Min(),
                sumFailures = failures.Sum(), maxPause = Math.Round(walledMaxPauseSeen, 2), curPause = Math.Round(maxPause, 2)
            }));
        }

        static TextCommandResult WalledBreak(ICoreServerAPI api)
        {
            var map = api.World.BlockAccessor;
            walledWokeAtMs.Clear();
            walledBreakAtMs = Environment.TickCount64;
            foreach (var (low, high) in walledDoors)
            {
                map.SetBlock(0, low);
                map.SetBlock(0, high);
                map.TriggerNeighbourBlockUpdate(low);
                map.TriggerNeighbourBlockUpdate(high);
                map.MarkBlockDirty(low);
                map.MarkBlockDirty(high);
            }
            return TextCommandResult.Success("Opened 10 pens.");
        }

        static TextCommandResult WalledStatus(ICoreServerAPI api)
        {
            long maxWakeMs = walledWokeAtMs.Count == 0 || walledBreakAtMs == 0 ? -1 : walledWokeAtMs.Values.Max(t => Math.Max(0, t - walledBreakAtMs));
            int escaped = 0;
            foreach (var (id, pen) in walledPenInside)
            {
                if (api.World.GetEntityById(id) is not { Alive: true } e) continue;
                var p = e.Pos.AsBlockPos;
                if (p.X != pen.X || p.Z != pen.Z) escaped++;
            }
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                woke = walledWokeAtMs.Count, escaped, total = walledPenInside.Count, maxWakeMs
            }));
        }

        // #446. Guard path cost setup: 4 guard beds, central hut, and 13x13 walled arena 36 blocks north.
        static long guardFoeId;
        static int guardStepIdx;

        static TextCommandResult GuardCostSetup(ICoreServerAPI api, IPlayer player)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            EnsureBenchPatched(api);
            guardFoeId = 0;
            guardStepIdx = 0;
            var world = api.World;
            var plan = new List<(BlockPos At, string Code)>();
            for (int i = 0; i < 4; i++)
                if (Bed(world, new BlockPos(512054 + i * 2, 3, 512023, 0)) is { } err) return err;
            for (int x = 512053; x <= 512067; x++)
                for (int z = 511978; z <= 511992; z++)
                {
                    bool wall = x == 512053 || x == 512067 || z == 511978 || z == 511992;
                    if (!wall) continue;
                    for (int y = 3; y <= 6; y++) plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                }
            return Place(world, plan, false) ?? TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult GuardCostSpawn(ICoreServerAPI api, bool reachable)
        {
            var world = api.World;
            if (guardFoeId != 0 && world.GetEntityById(guardFoeId) is { } old)
                world.DespawnEntity(old, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            var props = api.World.EntityTypes.FirstOrDefault(t => t.Code?.Domain == "game" && t.Code.Path.StartsWith("drifter-normal", StringComparison.Ordinal));
            if (props == null) return TextCommandResult.Error("Missing drifter-normal entity type.");
            var foe = api.World.ClassRegistry.CreateEntity(props);
            // Reachable spawns south of the walled courtyard (29+ blocks across village); unreachable spawns inside the 13x13 walled courtyard (37 blocks, within Watch.Leaves=40, >120 blocks around so Danger.Shut=false).
            double fx = 512060.5, fz = reachable ? 511993.5 : 511985.5;
            foe.ServerPos.SetPos(fx, 3.05, fz);
            foe.Pos.SetFrom(foe.ServerPos);
            api.World.SpawnEntity(foe);
            guardFoeId = foe.EntityId;
            guardStepIdx = 0;

            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var disengage = resType.GetMethod("Disengage", AllFlags, null, Type.EmptyTypes, null);
            var engage = resType.GetMethod("Engage", AllFlags, null, new[] { typeof(Entity) }, null);
            var lostField = resType.GetField("lost", AllFlags);
            var guards = world.LoadedEntities.Values.Where(e => e.Alive && resType.IsInstanceOfType(e) && e.WatchedAttributes.GetString("village:trade") == "Guard").OrderBy(e => e.EntityId).ToArray();
            if (guards.Length < 4) return TextCommandResult.Error("Need 4 guards, found " + guards.Length);
            for (int i = 0; i < guards.Length; i++)
            {
                var g = guards[i];
                disengage.Invoke(g, null);
                ((System.Collections.IDictionary)lostField.GetValue(g)).Clear();
                g.ServerPos.Motion.Set(0, 0, 0);
                g.TeleportTo(new Vec3d(512054 + i * 3 + .5, 3.05, 512022.5));
                engage.Invoke(g, new object[] { foe });
            }
            return TextCommandResult.Success($"Foe {(reachable ? "reachable" : "unreachable")} spawned.");
        }

        static TextCommandResult GuardCostStep(ICoreServerAPI api)
        {
            if (guardFoeId == 0 || api.World.GetEntityById(guardFoeId) is not { Alive: true } foe)
                return TextCommandResult.Error("No active guardcost foe.");
            guardStepIdx++;
            double fx = foe.Pos.Z > 511992
                ? (guardStepIdx % 2 == 0 ? 512050.5 : 512070.5)
                : (guardStepIdx % 2 == 0 ? 512054.5 : 512066.5);
            foe.ServerPos.Motion.Set(0, 0, 0);
            foe.TeleportTo(new Vec3d(fx, 3.05, foe.Pos.Z));
            // Keep pursuing guards at long village range (>27 blocks away) without resetting route state.
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            foreach (var g in api.World.LoadedEntities.Values.Where(e => e.Alive && resType.IsInstanceOfType(e) && e.WatchedAttributes.GetString("village:trade") == "Guard"))
                if (g.Pos.Z < 512019) g.TeleportTo(new Vec3d(g.Pos.X, 3.05, 512022.5));
            return TextCommandResult.Success("Stepped");
        }

        static TextCommandResult GuardCostBenchStart(ICoreServerAPI api, float secs)
        {
            EnsureBenchPatched(api);
            stepMsSamples.Clear();
            guardMsSamples.Clear();
            stepAccumTicks = fightAccumTicks = dangerAccumTicks = 0;
            benchSurveyCount = benchReplanCount = 0;
            benchEndTickMs = Environment.TickCount64 + (long)(secs * 1000);
            benchActive = true;
            return TextCommandResult.Success("Guard bench started.");
        }

        static TextCommandResult GuardCostBenchRead(ICoreServerAPI api)
        {
            var (gMean, gP95, gMax) = SummarizeSamples(guardMsSamples);
            var (sMean, sP95, sMax) = SummarizeSamples(stepMsSamples);
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                running = benchActive, ticks = guardMsSamples.Count,
                guardMeanMs = Math.Round(gMean, 4), guardP95Ms = Math.Round(gP95, 4), guardMaxMs = Math.Round(gMax, 4),
                allMeanMs = Math.Round(sMean, 4), replans = benchReplanCount
            }));
        }

        // #745. Autonomous Survival camp with zero starter kit (saw-only OR zero-stock bare).
        static TextCommandResult ZeroStockSetup(ICoreServerAPI api, bool withSaw)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var map = world.BlockAccessor;
            var fire = new BlockPos(512064, 3, 512018, 0);
            var bed1 = new BlockPos(512062, 3, 512021, 0);
            var bed2 = new BlockPos(512064, 3, 512021, 0);
            var campTrunk = new BlockPos(512056, 3, 512021, 0);
            var benchTools = new BlockPos(512061, 3, 512017, 0);
            var emptyExtra = new BlockPos(512072, 3, 512017, 0);
            var campHeap = new BlockPos(512068, 3, 512017, 0);
            var problem = Bed(world, bed1) ?? Bed(world, bed2) ?? Place(world, new()
            {
                (fire, "firepit-cold"),
                (campTrunk, "chest-south"),
                (benchTools, "chest-south"),
                (emptyExtra, "chest-south"),
                (campHeap, "chest-south")
            }, true);
            if (problem != null) return problem;
            if (withSaw)
            {
                problem = Stock(world, benchTools, "saw-copper:1");
                if (problem != null) return problem;
            }
            // Plant 8 pine trees (32 logs total) for self-built log-thatch cottage.
            foreach (var tp in new[]
            {
                new BlockPos(512052, 3, 512008, 0), new BlockPos(512058, 3, 512008, 0),
                new BlockPos(512064, 3, 512008, 0), new BlockPos(512070, 3, 512008, 0),
                new BlockPos(512076, 3, 512008, 0), new BlockPos(512052, 3, 512002, 0),
                new BlockPos(512064, 3, 512002, 0), new BlockPos(512076, 3, 512002, 0)
            })
                if (PlantOne(world, tp) is { } treeErr) return treeErr;

            // Place natural ground resources (loose flint, loose sticks, dry/tall grass) within Wide=40.
            var flintBlk = world.GetBlock(new AssetLocation("game", "looseflints-granite-free"))
                ?? world.Blocks.FirstOrDefault(b => b?.Code?.Domain == "game" && b.Code.Path.StartsWith("looseflints-", StringComparison.Ordinal) && b.Code.Path.EndsWith("-free", StringComparison.Ordinal));
            var stickBlk = world.GetBlock(new AssetLocation("game", "loosestick-free"));
            var grassBlk = world.GetBlock(new AssetLocation("game", "tallgrass-tall-free"));
            if (flintBlk == null || stickBlk == null || grassBlk == null)
                return TextCommandResult.Error("Missing flint/stick/tallgrass block.");
            int flintPlaced = 0, stickPlaced = 0, grassPlaced = 0;
            for (int x = 512046; x <= 512082; x++)
                for (int z = 512012; z <= 512032; z++)
                {
                    if (x >= 512054 && x <= 512074 && z >= 512015 && z <= 512023) continue; // Keep camp core clear for house plots.
                    var at = new BlockPos(x, 3, z, 0);
                    if (map.GetBlock(at).Id != 0 || !map.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                    if (flintPlaced < 16 && z <= 512014 && (x & 1) == 0) { map.SetBlock(flintBlk.Id, at); flintPlaced++; }
                    else if (stickPlaced < 16 && z <= 512014 && (x & 1) == 1) { map.SetBlock(stickBlk.Id, at); stickPlaced++; }
                    else if (grassPlaced < 180 && z >= 512024) { map.SetBlock(grassBlk.Id, at); grassPlaced++; }
                }

            // Settle autonomous camp with Brings=false (Beds == People == 2, zero brought Packs).
            var asm = VillageAsm;
            var villagesType = asm.GetType("VillageSample.Villages", true);
            var villages = villagesType.GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var membership = villagesType.GetProperty("Next", AllFlags).GetValue(villages);
            var siteType = asm.GetType("VillageSample.Site", true);
            object MakeSite(BlockPos p) => Activator.CreateInstance(siteType, p.X, p.Y, p.Z, p.dimension);
            var bedsArr = Array.CreateInstance(siteType, 2);
            bedsArr.SetValue(MakeSite(bed1), 0);
            bedsArr.SetValue(MakeSite(bed2), 1);
            var pairArr = new[] { ("arborist", "male"), ("builder", "female") };
            var fireSite = MakeSite(fire);
            string vid = (string)membership.GetType().GetMethod("Settle", AllFlags, null, new[] { siteType, typeof(string), typeof((string, string)[]), bedsArr.GetType() }, null)
                .Invoke(membership, new object[] { fireSite, "ZeroCamp", pairArr, bedsArr });
            var campType = asm.GetType("VillageSample.Camp", true);
            var camp = Activator.CreateInstance(campType, fireSite, vid, MakeSite(campTrunk), null, null, 2, null, 2, MakeSite(campHeap));
            var wildProp = villagesType.GetProperty("Wild", AllFlags);
            var wild = wildProp.GetValue(villages);
            var campsType = wild.GetType();
            var places = ((System.Collections.IEnumerable)campsType.GetProperty("Places").GetValue(wild)).Cast<object>()
                .Where(c => !Equals(campType.GetProperty("At").GetValue(c), fireSite)).Concat(new[] { camp }).ToArray();
            var typedArr = Array.CreateInstance(campType, places.Length);
            Array.Copy(places, typedArr, places.Length);
            int tried = (int)campsType.GetProperty("Tried").GetValue(wild);
            wildProp.SetValue(villages, Activator.CreateInstance(campsType, typedArr, tried));
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult ZeroStockStatus(ICoreServerAPI api)
        {
            var asm = VillageAsm;
            var villagesType = asm.GetType("VillageSample.Villages", true);
            var resType = asm.GetType("VillageSample.Resident", true);
            var readMethod = resType.GetMethod("Read", AllFlags, null, new[] { typeof(string) }, null);
            var villages = villagesType.GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var founded = ((System.Collections.IEnumerable)villagesType.GetProperty("Founded", AllFlags).GetValue(villages)).Cast<object>().ToArray();
            var items = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var p in new[] { new BlockPos(512056, 3, 512021, 0), new BlockPos(512061, 3, 512017, 0), new BlockPos(512072, 3, 512017, 0), new BlockPos(512068, 3, 512017, 0) })
                if (api.World.BlockAccessor.GetBlockEntity(p) is IBlockEntityContainer box)
                    foreach (var s in box.Inventory)
                        if (!s.Empty && s.Itemstack?.Collectible?.Code is { } code)
                            items[code.Path] = items.GetValueOrDefault(code.Path) + s.StackSize;
            var buildings = new List<object>();
            foreach (var m in founded)
            {
                var reg = m.GetType().GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(m, null);
                var blds = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings").GetValue(reg))?.Cast<object>() ?? Array.Empty<object>();
                foreach (var b in blds)
                {
                    var bt = b.GetType();
                    var plan = m.GetType().GetMethod("Standing", AllFlags).Invoke(m, new[] { b });
                    if (plan == null) continue;
                    var missing = (Array)resType.GetMethod("Missing", AllFlags).Invoke(null, new object[] { api.World, b, plan });
                    int total = ((Array)plan.GetType().GetProperty("Pieces", AllFlags).GetValue(plan)).Length;
                    buildings.Add(new { plan = (string)bt.GetProperty("Plan", AllFlags).GetValue(b), done = (bool)bt.GetProperty("Done", AllFlags).GetValue(b), standing = total - missing.Length, missing = missing.Length, total });
                }
            }
            var residents = api.World.LoadedEntities.Values.Where(e => e.Alive && resType.IsInstanceOfType(e)).Select(e => new
            {
                trade = (string)readMethod.Invoke(e, new object[] { "trade" }),
                activity = (string)readMethod.Invoke(e, new object[] { "activity" }),
                lacking = (string)readMethod.Invoke(e, new object[] { "lacking" }),
                job = (string)readMethod.Invoke(e, new object[] { "job" })
            }).ToArray();
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { items, buildings, residents }));
        }

        // ---- Batch 10 Live Harnesses (#581 Greenhouse & #617 Elevated Bath-House Basin) ----

        static TextCommandResult GlasshouseSetup(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            return Bed(world)
                ?? Bed(world, new BlockPos(512062, 3, 512021, 0))
                ?? Place(world, new() { (yard, "chest-south") }, true)
                ?? Stock(world, yard, "cobblestone-granite:64 cobblestone-granite:64 debarkedlog-oak-ud:64 door-solid-oak:4 chest-east:2 barrel:2 packeddirt:64")
                ?? TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult GlasshouseStockGlass(IWorldAccessor world)
        {
            if (world.BlockAccessor.GetBlockEntity(yard) is not IBlockEntityContainer box)
                return TextCommandResult.Error("No chest at " + yard);
            foreach (var slot in box.Inventory)
                if (slot.Itemstack?.Collectible.Code.Path?.StartsWith("glass-", StringComparison.Ordinal) == true)
                {
                    slot.Itemstack = null;
                    slot.MarkDirty();
                }
            var glass = world.GetBlock(new AssetLocation("game", "glass-plain"));
            if (glass == null || glass.Id == 0) return TextCommandResult.Error("Unknown block game:glass-plain");
            for (int n = 0; n < 2; n++)
            {
                var empty = box.Inventory.FirstOrDefault(s => s.Empty);
                if (empty == null) return TextCommandResult.Error("No empty slot for glass-plain.");
                empty.Itemstack = new ItemStack(glass, 64);
                empty.MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(yard).MarkDirty(true);
            return TextCommandResult.Success("Stocked glass.");
        }

        static TextCommandResult GlasshouseClearGlass(IWorldAccessor world)
        {
            if (world.BlockAccessor.GetBlockEntity(yard) is not IBlockEntityContainer box)
                return TextCommandResult.Error("No chest at " + yard);
            foreach (var slot in box.Inventory)
                if (slot.Itemstack?.Collectible.Code.Path?.StartsWith("glass-", StringComparison.Ordinal) == true)
                {
                    slot.Itemstack = null;
                    slot.MarkDirty();
                }
            world.BlockAccessor.GetBlockEntity(yard).MarkDirty(true);
            return TextCommandResult.Success("Cleared glass.");
        }

        static TextCommandResult GlasshouseCheck(ICoreServerAPI api)
        {
            var asm = VillageAsm;
            if (asm == null) return TextCommandResult.Error("Villagers assembly not loaded.");
            var villagesType = asm.GetType("VillageSample.Villages", true);
            var memType = asm.GetType("VillageSample.Membership", true);
            var villages = villagesType.GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var m = ((System.Collections.IEnumerable)villagesType.GetProperty("Founded", AllFlags).GetValue(villages)).Cast<object>().FirstOrDefault();
            if (m == null) return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { found = false }));

            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(m, null);
            var buildings = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))?.Cast<object>().ToArray() ?? Array.Empty<object>();
            var gh = buildings.FirstOrDefault(b =>
                string.Equals((string)b.GetType().GetProperty("Plan", AllFlags).GetValue(b), "greenhouse", StringComparison.OrdinalIgnoreCase) &&
                !(bool)b.GetType().GetProperty("Quit", AllFlags).GetValue(b));
            if (gh == null) return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { found = false }));

            bool done = (bool)gh.GetType().GetProperty("Done", AllFlags).GetValue(gh);
            var plan = memType.GetMethod("Standing", AllFlags, null, new[] { gh.GetType() }, null).Invoke(m, new[] { gh });
            var planType = plan.GetType();
            var corner = planType.GetProperty("Corner", AllFlags).GetValue(plan);
            int cx = (int)corner.GetType().GetProperty("X").GetValue(corner);
            int cy = (int)corner.GetType().GetProperty("Y").GetValue(corner);
            int cz = (int)corner.GetType().GetProperty("Z").GetValue(corner);
            int wide = (int)planType.GetProperty("Wide", AllFlags).GetValue(plan);
            int deep = (int)planType.GetProperty("Deep", AllFlags).GetValue(plan);
            var frontArr = (Array)planType.GetProperty("Front", AllFlags).GetValue(plan);
            var front0 = frontArr.GetValue(0);
            int fx = (int)front0.GetType().GetProperty("X").GetValue(front0);
            int fy = (int)front0.GetType().GetProperty("Y").GetValue(front0);
            int fz = (int)front0.GetType().GetProperty("Z").GetValue(front0);

            int paneTotal = 0, realGlassCount = 0, nonGlassPaneCount = 0, doorY = fy;
            var map = api.World.BlockAccessor;
            foreach (var p in ((System.Collections.IEnumerable)planType.GetProperty("Pieces", AllFlags).GetValue(plan)).Cast<object>())
            {
                string role = (string)p.GetType().GetProperty("Role").GetValue(p);
                var at = p.GetType().GetProperty("At").GetValue(p);
                int px = (int)at.GetType().GetProperty("X").GetValue(at);
                int py = (int)at.GetType().GetProperty("Y").GetValue(at);
                int pz = (int)at.GetType().GetProperty("Z").GetValue(at);
                if (role == "door") doorY = py;
                if (role != "glass") continue;
                paneTotal++;
                var blk = map.GetBlock(new BlockPos(px, py, pz, 0));
                if (blk.Id == 0) continue;
                if (blk.BlockMaterial == EnumBlockMaterial.Glass) realGlassCount++;
                else if (blk.Replaceable < 6000) nonGlassPaneCount++;
            }

            var interior = new BlockPos(cx + wide / 2, doorY + 1, cz + deep / 2, 0);
            var room = api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(interior);
            int roomExitCount = room?.ExitCount ?? -1;
            int roomSkylightCount = room?.SkylightCount ?? 0;
            int roomNonSkylightCount = room?.NonSkylightCount ?? 0;
            bool isGreenhouse = room != null && room.ExitCount == 0 && room.SkylightCount > room.NonSkylightCount;

            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                found = true,
                done,
                planAt = new[] { cx, doorY, cz },
                wide,
                deep,
                front = new[] { fx, fy, fz },
                interior = new[] { interior.X, interior.Y, interior.Z },
                paneTotal,
                realGlassCount,
                nonGlassPaneCount,
                roomExitCount,
                roomSkylightCount,
                roomNonSkylightCount,
                isGreenhouse
            }));
        }

        static readonly List<BlockPos> bathWaterPos = new();
        static int bathMinX, bathMaxX, bathMinZ, bathMaxZ, bathFloorY;

        sealed class ModuleLibrary
        {
            public System.Reflection.Assembly Asm;
            public Type AssemblerType, RecipeType, StyleType, MisfitType;
            public object Shared, Assembler, ModulesDict, TimberStyle;
            public System.Collections.IDictionary RolesDict;
            public object NewRecipe(string name, string[] parts, string[] outs, string[] around = null) =>
                Activator.CreateInstance(RecipeType, AllFlags, null, new object[] { name, parts, outs, 0, null, null, "", around, null, null, false }, null);
        }

        static ModuleLibrary LoadModuleLibrary(ICoreServerAPI api)
        {
            var asm = VillageAsm ?? throw new InvalidOperationException("Villagers assembly not loaded.");
            var sharedType = asm.GetType("VillageSample.Library.Shared", true);
            var moduleType = asm.GetType("VillageSample.Library.Module", true);
            var edgingType = asm.GetType("VillageSample.Library.Edging", true);
            var styleType = asm.GetType("VillageSample.Library.Style", true);
            var assemblerType = asm.GetType("VillageSample.Library.Assembler", true);
            var recipeType = asm.GetType("VillageSample.Library.Recipe", true);
            var misfitType = asm.GetType("VillageSample.Library.Misfit", true);

            var assets = api.Assets.GetMany("config/villagermodules/", "kinandcraft");
            var sharedAsset = assets.FirstOrDefault(a => a.Location.Path.EndsWith("/shared.json", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("shared.json asset not found.");
            var shared = sharedType.GetMethod("Read", AllFlags, null, new[] { typeof(string) }, null).Invoke(null, new object[] { sharedAsset.ToText() });
            var edgingsDict = (System.Collections.IDictionary)sharedType.GetField("Edgings", AllFlags).GetValue(shared);
            var rolesDict = (System.Collections.IDictionary)sharedType.GetField("Roles", AllFlags).GetValue(shared);

            var edgingIs = edgingType.GetMethod("Is", AllFlags, null, new[] { typeof(string) }, null);
            var edgingRead = edgingType.GetMethod("Read", AllFlags, null, new[] { typeof(string), typeof(string), typeof(string), sharedType }, null);
            var moduleRead = moduleType.GetMethod("Read", AllFlags, null, new[] { typeof(string), typeof(string), typeof(string), sharedType }, null);
            var styleRead = styleType.GetMethod("Read", AllFlags, null, new[] { typeof(string), typeof(string), sharedType }, null);

            var modulesDict = (System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), moduleType));
            object timberStyle = null;
            foreach (var asset in assets.OrderBy(a => a.Location.Path, StringComparer.OrdinalIgnoreCase))
            {
                string path = asset.Location.Path.Replace('\\', '/');
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (path.Contains("/edgings/", StringComparison.OrdinalIgnoreCase))
                {
                    string text = asset.ToText();
                    if ((bool)edgingIs.Invoke(null, new object[] { text }))
                        edgingsDict[name] = edgingRead.Invoke(null, new object[] { name, "balcony", text, shared });
                }
                else if (path.Contains("/modules/", StringComparison.OrdinalIgnoreCase))
                {
                    var segs = path.Split('/');
                    string cat = segs.Length >= 2 ? segs[^2] : "work";
                    modulesDict[name] = moduleRead.Invoke(null, new object[] { name, cat, asset.ToText(), shared });
                }
                else if (path.EndsWith("/styles/timber-stone.json", StringComparison.OrdinalIgnoreCase))
                {
                    timberStyle = styleRead.Invoke(null, new object[] { name, asset.ToText(), shared });
                }
            }
            if (timberStyle == null) throw new InvalidOperationException("styles/timber-stone.json not found.");
            var assembler = Activator.CreateInstance(assemblerType, AllFlags, null, new[] { shared, modulesDict }, null);
            return new ModuleLibrary
            {
                Asm = asm,
                AssemblerType = assemblerType,
                RecipeType = recipeType,
                StyleType = styleType,
                MisfitType = misfitType,
                Shared = shared,
                Assembler = assembler,
                ModulesDict = modulesDict,
                TimberStyle = timberStyle,
                RolesDict = rolesDict
            };
        }

        static (int MinX, int MaxX, int MinZ, int MaxZ, int Dx, int Dy, int Dz, int Placed) PlaceAssembledBuilding(
            ICoreServerAPI api, ModuleLibrary lib, object built, int targetMinX, int baseY, int targetMinZ, List<BlockPos> fluids = null)
        {
            var partsDict = (System.Collections.IDictionary)built.GetType().GetField("Parts", AllFlags).GetValue(built);
            var puts = new List<(int X, int Y, int Z, string Role, string Side, string Look)>();
            foreach (var put in partsDict.Values)
            {
                var at = put.GetType().GetProperty("At").GetValue(put);
                puts.Add((
                    (int)at.GetType().GetProperty("X").GetValue(at),
                    (int)at.GetType().GetProperty("Y").GetValue(at),
                    (int)at.GetType().GetProperty("Z").GetValue(at),
                    (string)put.GetType().GetProperty("Role").GetValue(put),
                    (string)put.GetType().GetProperty("Side").GetValue(put),
                    (string)put.GetType().GetProperty("Look").GetValue(put)
                ));
            }
            int minX = puts.Min(p => p.X), maxX = puts.Max(p => p.X);
            int minZ = puts.Min(p => p.Z), maxZ = puts.Max(p => p.Z);
            int dx = targetMinX - minX, dy = baseY, dz = targetMinZ - minZ;

            var map = api.World.BlockAccessor;
            var choicesMethod = lib.StyleType.GetMethod("Choices", AllFlags);
            int placed = 0;
            foreach (var p in puts.OrderBy(p => p.Role == "water" ? 1 : 0).ThenBy(p => p.Y))
            {
                if (dy + p.Y < 1) continue;
                var pos = new BlockPos(dx + p.X, dy + p.Y, dz + p.Z, 0);
                var roleObj = lib.RolesDict[p.Role];
                if (roleObj == null) continue;
                var choices = (string[])choicesMethod.Invoke(lib.TimberStyle, new[] { roleObj, p.Side == "" ? "north" : p.Side, p.Look });
                Block blk = choices.Select(c => api.World.GetBlock(new AssetLocation("game", c))).FirstOrDefault(b => b != null && b.Id != 0);
                if (blk == null) continue;
                if (p.Role == "water")
                {
                    map.SetBlock(0, pos);
                    map.SetBlock(blk.BlockId, pos, BlockLayersAccess.Fluid);
                    fluids?.Add(pos.Copy());
                }
                else
                {
                    map.SetBlock(0, pos, BlockLayersAccess.Fluid);
                    map.SetBlock(blk.BlockId, pos);
                }
                placed++;
            }
            return (targetMinX, targetMinX + (maxX - minX), targetMinZ, targetMinZ + (maxZ - minZ), dx, dy, dz, placed);
        }

        static TextCommandResult BathHalfPlace(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var lib = LoadModuleLibrary(api);
            var recipe = lib.NewRecipe("bath-half-a", new[] { "a=oven-house", "b=split-stair 2 to a.1", "c=bath-house~ 1 to b.1" }, new[] { "b.6" });
            var makeMethod = lib.AssemblerType.GetMethod("Make", AllFlags);
            var built = makeMethod.Invoke(lib.Assembler, new[] { recipe, lib.TimberStyle, 0, null, null, true });

            bathWaterPos.Clear();
            var info = PlaceAssembledBuilding(api, lib, built, 512030, 3, 512035, bathWaterPos);
            bathMinX = info.MinX;
            bathMaxX = info.MaxX;
            bathMinZ = info.MinZ;
            bathMaxZ = info.MaxZ;

            var map = api.World.BlockAccessor;
            foreach (var wp in bathWaterPos)
            {
                map.TriggerNeighbourBlockUpdate(wp);
                map.TriggerNeighbourBlockUpdate(wp.DownCopy());
                foreach (var face in BlockFacing.HORIZONTALS) map.TriggerNeighbourBlockUpdate(wp.AddCopy(face));
            }
            bathFloorY = bathWaterPos.Count > 0 ? bathWaterPos.Min(p => p.Y) : 3;
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                placed = info.Placed,
                waterCount = bathWaterPos.Count,
                bounds = new[] { bathMinX, bathMaxX, bathMinZ, bathMaxZ },
                bathFloorY,
                sampleWater = bathWaterPos.Select(p => new[] { p.X, p.Y, p.Z }).FirstOrDefault()
            }));
        }

        // ---- Batch 11 Live Harnesses (#706 Aslant Wall Log & #611/#612/#614/#618/#641 Module Fixes) ----

        static bool wallLogTracking;
        static BlockPos wallLogArrivedPos, wallLogRelocatedExit;
        static readonly BlockPos wallLogChest = new(512035, 3, 512028, 0), wallLogBoulder = new(512041, 3, 512028, 0);

        static TextCommandResult WallLogSetup(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            wallLogTracking = false;
            wallLogArrivedPos = null;
            wallLogRelocatedExit = null;
            var world = api.World;
            var map = world.BlockAccessor;
            for (int x = 512034; x <= 512047; x++)
                for (int z = 512024; z <= 512035; z++)
                    for (int y = 3; y <= 5; y++)
                    {
                        var p = new BlockPos(x, y, z, 0);
                        if (map.GetBlock(p).Id != 0) map.SetBlock(0, p);
                    }
            return Bed(world)
                ?? Place(world, new() { (wallLogChest, "chest-east") }, true)
                ?? Stock(world, wallLogChest, "log-placed-oak-ud:16")
                ?? TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult WallLogBoulder(ICoreServerAPI api)
        {
            var world = api.World;
            var map = world.BlockAccessor;
            var boulder = world.GetBlock(new AssetLocation("game", "looseboulders-granite-free"));
            if (boulder == null || boulder.Id == 0) return TextCommandResult.Error("Missing game:looseboulders-granite-free");
            map.SetBlock(boulder.Id, wallLogBoulder);
            map.TriggerNeighbourBlockUpdate(wallLogBoulder);
            map.MarkBlockDirty(wallLogBoulder);
            wallLogTracking = true;

            bool boulderAtFront = map.GetBlock(wallLogBoulder).Code?.Path == "looseboulders-granite-free";
            var resType = VillageAsm?.GetType("VillageSample.Resident", true);
            var footingMethod = resType?.GetMethod("Footing", AllFlags, null, new[] { typeof(IBlockAccessor), typeof(BlockPos) }, null);
            bool footingAtFront = footingMethod != null && (bool)footingMethod.Invoke(null, new object[] { map, wallLogBoulder });
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { boulderAtFront, footingAtFront }));
        }

        static TextCommandResult WallLogCheck(ICoreServerAPI api)
        {
            var map = api.World.BlockAccessor;
            bool boulderAtFront = map.GetBlock(wallLogBoulder).Code?.Path == "looseboulders-granite-free";
            int logsPlaced = 0;
            for (int i = 0; i < 5; i++)
                for (int y = 3; y <= 4; y++)
                    if (map.GetBlock(new BlockPos(512040 + i, y, 512028 + i, 0)).Code?.Path == "log-placed-oak-ud")
                        logsPlaced++;
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                boulderAtFront,
                logsPlaced,
                expectedLogs = 10,
                arrivedPos = wallLogArrivedPos == null ? null : new[] { wallLogArrivedPos.X, wallLogArrivedPos.Y, wallLogArrivedPos.Z },
                relocatedExit = wallLogRelocatedExit == null ? null : new[] { wallLogRelocatedExit.X, wallLogRelocatedExit.Y, wallLogRelocatedExit.Z }
            }));
        }

        static BlockPos cutCornerPos1, cutCornerPos2, postCheckPos, gableBehindPostPos, unobstructedGablePos;
        static readonly List<BlockPos> roundHallRoofCheckPos = new();

        static TextCommandResult Batch11Place(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var lib = LoadModuleLibrary(api);
            var makeMethod = lib.AssemblerType.GetMethod("Make", AllFlags);
            bool ThrowsMisfit(object assembler, object recipe, string needle)
            {
                try { makeMethod.Invoke(assembler, new[] { recipe, lib.TimberStyle, 0, null, null, true }); return false; }
                catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException?.GetType() == lib.MisfitType)
                { return ex.InnerException.Message.Contains(needle, StringComparison.Ordinal); }
            }

            bool refused618 = ThrowsMisfit(lib.Assembler,
                lib.NewRecipe("half-floor-cellar", new[] { "a=bedroom-wing", "b=split-stair~ 3 to a.1", "c=smithy~ 2 to b.6", "d=cellar-way 3 to c.4", "e=cold-cellar~ 1 to d.4" }, new[] { "b.2" }),
                "does not lie in the ground");
            bool refused614 = ThrowsMisfit(lib.Assembler,
                lib.NewRecipe("tower-shed", new[] { "a=empty-shed", "b=spiral-tower~ 2 to a.1", "c=bunk-room 1 to b.7" }, new[] { "b.6" }),
                "empty-shed");

            var moduleRead = lib.Asm.GetType("VillageSample.Library.Module", true).GetMethod("Read", AllFlags, null, new[] { typeof(string), typeof(string), typeof(string), lib.Shared.GetType() }, null);
            var withMound = (System.Collections.IDictionary)Activator.CreateInstance(lib.ModulesDict.GetType(), lib.ModulesDict);
            withMound["mound-cellar"] = moduleRead.Invoke(null, new object[]
            {
                "mound-cellar", "farm",
                "{\"name\":\"mound-cellar\",\"category\":\"farm\",\"title\":\"Mound cellar\",\"good\":\"Earth mound cellar.\",\"styles\":[\"all\"],\"storey\":\"ground\",\"edge\":\"stone\",\"underfoot\":\"earth\",\"room\":\"cellar\",\"holds\":{\"vessel\":2,\"barrel\":2},\"roof\":{\"shape\":\"flat\",\"width\":5,\"of\":\"turf\"},\"signs\":{\"L\":\"lamp south\"},\"ports\":{\"1\":\"door south\"},\"levels\":[[\"%%%%%\",\"%v.v%\",\"%B.B%\",\"%...%\",\"%%1%%\"],[\"%%%%%\",\"%...%\",\"%...%\",\"%...%\",\"%%%%%\"],[\"%%%%%\",\"%.L.%\",\"%...%\",\"%...%\",\"%%%%%\"]]}",
                lib.Shared
            });
            var moundAssembler = Activator.CreateInstance(lib.AssemblerType, AllFlags, null, new[] { lib.Shared, withMound }, null);
            var builtMound = makeMethod.Invoke(moundAssembler, new[] { lib.NewRecipe("mound", new[] { "a=mound-cellar" }, new[] { "a.1" }), lib.TimberStyle, 0, null, null, true });
            bool accepted641 = builtMound != null;

            // Place #611 cut-corner round-hall + cellar at baseY = 7 so cellars sit cleanly above bedrock without clamping.
            var built611 = makeMethod.Invoke(lib.Assembler, new[]
            {
                lib.NewRecipe("cut-corner-cellar", new[] { "a=round-hall", "b=cellar-way 2 to a.2", "c=cold-cellar 1 to b.4", "d=vaulted-cellar 2 to c.2", "e=vaulted-cellar 4 to d.1" }, new[] { "a.1" }),
                lib.TimberStyle, 0, null, null, true
            });
            var info611 = PlaceAssembledBuilding(api, lib, built611, 512014, 7, 512046);
            cutCornerPos1 = new BlockPos(info611.Dx - 1, info611.Dy + 3, info611.Dz - 1, 0);
            cutCornerPos2 = new BlockPos(info611.Dx, info611.Dy + 4, info611.Dz, 0);
            roundHallRoofCheckPos.Clear();
            var parts611 = (System.Collections.IDictionary)built611.GetType().GetField("Parts", AllFlags).GetValue(built611);
            foreach (var put in parts611.Values)
            {
                string role = (string)put.GetType().GetProperty("Role").GetValue(put);
                if (role is not ("roof" or "hip" or "valley" or "ridge" or "tip")) continue;
                var at = put.GetType().GetProperty("At").GetValue(put);
                int y = (int)at.GetType().GetProperty("Y").GetValue(at);
                if (info611.Dy + y < 1) continue;
                roundHallRoofCheckPos.Add(new BlockPos(info611.Dx + (int)at.GetType().GetProperty("X").GetValue(at), info611.Dy + y, info611.Dz + (int)at.GetType().GetProperty("Z").GetValue(at), 0));
            }

            // Place #612 gallery facing empty-hall gable at baseY = 3.
            var built612 = makeMethod.Invoke(lib.Assembler, new[]
            {
                lib.NewRecipe("gallery-facing-gable", new[] { "a=empty-hall", "b=corner-hallway 3 to a.3", "c=stair-hall 3 to b.1", "d=attic-bedroom 2 to c.5" }, new[] { "a.2" }, new[] { "covered-gallery d.1 north west" }),
                lib.TimberStyle, 0, null, null, true
            });
            var info612 = PlaceAssembledBuilding(api, lib, built612, 512054, 3, 512046);
            postCheckPos = new BlockPos(info612.Dx + 4, info612.Dy + 5, info612.Dz - 2, 0);
            gableBehindPostPos = new BlockPos(info612.Dx + 4, info612.Dy + 5, info612.Dz, 0);
            unobstructedGablePos = new BlockPos(info612.Dx + 4, info612.Dy + 5, info612.Dz + 8, 0);

            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                refused618,
                refused614,
                accepted641,
                placed611 = info611.Placed,
                placed612 = info612.Placed,
                cutCornerPos1 = new[] { cutCornerPos1.X, cutCornerPos1.Y, cutCornerPos1.Z },
                cutCornerPos2 = new[] { cutCornerPos2.X, cutCornerPos2.Y, cutCornerPos2.Z },
                postPos = new[] { postCheckPos.X, postCheckPos.Y, postCheckPos.Z },
                gableBehindPostPos = new[] { gableBehindPostPos.X, gableBehindPostPos.Y, gableBehindPostPos.Z },
                unobstructedGablePos = new[] { unobstructedGablePos.X, unobstructedGablePos.Y, unobstructedGablePos.Z }
            }));
        }

        static TextCommandResult Batch11Check(ICoreServerAPI api)
        {
            var map = api.World.BlockAccessor;
            bool cutCorner1Air = map.GetBlock(cutCornerPos1).Id == 0;
            bool cutCorner2Air = map.GetBlock(cutCornerPos2).Id == 0;
            int roundHallRoofCount = roundHallRoofCheckPos.Count(p => map.GetBlock(p).Id != 0);
            string postBlock = map.GetBlock(postCheckPos).Code?.ToString() ?? "game:air";
            string gableBehindPostBlock = map.GetBlock(gableBehindPostPos).Code?.ToString() ?? "game:air";
            string unobstructedGableBlock = map.GetBlock(unobstructedGablePos).Code?.ToString() ?? "game:air";
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                cutCorner1Air,
                cutCorner2Air,
                roundHallRoofCount,
                postBlock,
                gableBehindPostBlock,
                unobstructedGableBlock
            }));
        }

        static TextCommandResult BathHalfCheck(ICoreServerAPI api)
        {
            if (bathWaterPos.Count == 0) return TextCommandResult.Error("bathhalf_place has not run.");
            var map = api.World.BlockAccessor;
            int waterIntact = 0, supportedByStone = 0, leakedBelow = 0;
            foreach (var wp in bathWaterPos)
            {
                if (map.GetBlock(wp, BlockLayersAccess.Fluid).LiquidCode == "water") waterIntact++;
                var below = map.GetBlock(wp.DownCopy());
                if (below.Id != 0 && below.SideSolid[BlockFacing.UP.Index] &&
                    (below.BlockMaterial == EnumBlockMaterial.Stone ||
                     below.Code?.Path?.Contains("cobblestone") == true ||
                     below.Code?.Path?.Contains("stonebricks") == true))
                    supportedByStone++;
            }
            for (int y = 2; y < bathFloorY; y++)
                for (int x = bathMinX - 4; x <= bathMaxX + 4; x++)
                    for (int z = bathMinZ - 4; z <= bathMaxZ + 4; z++)
                        if (map.GetBlock(new BlockPos(x, y, z, 0), BlockLayersAccess.Fluid).LiquidCode == "water")
                            leakedBelow++;

            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                expected = bathWaterPos.Count,
                waterIntact,
                supportedByStone,
                leakedBelow
            }));
        }

        // ---- Batch 12 Live Harnesses (#686, #690, #692, #693, #694, #695, #696, #704, #776 Core follow-ups) ----

        static object SettleTestCamp(ICoreServerAPI api, string name, BlockPos fire, (string Duty, string Sex)[] people, BlockPos[] beds, BlockPos trunk, BlockPos heap)
        {
            var asm = VillageAsm;
            var villagesType = asm.GetType("VillageSample.Villages", true);
            var villages = villagesType.GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var membership = villagesType.GetProperty("Next", AllFlags).GetValue(villages);
            var siteType = asm.GetType("VillageSample.Site", true);
            object MakeSite(BlockPos p) => Activator.CreateInstance(siteType, p.X, p.Y, p.Z, p.dimension);
            var bedsArr = Array.CreateInstance(siteType, beds.Length);
            for (int i = 0; i < beds.Length; i++) bedsArr.SetValue(MakeSite(beds[i]), i);
            var fireSite = MakeSite(fire);
            string vid = (string)membership.GetType().GetMethod("Settle", AllFlags, null, new[] { siteType, typeof(string), typeof((string, string)[]), bedsArr.GetType() }, null)
                .Invoke(membership, new object[] { fireSite, name, people, bedsArr });
            var campType = asm.GetType("VillageSample.Camp", true);
            var camp = Activator.CreateInstance(campType, fireSite, vid, MakeSite(trunk), null, null, people.Length, null, people.Length, MakeSite(heap));
            var wildProp = villagesType.GetProperty("Wild", AllFlags);
            var wild = wildProp.GetValue(villages);
            var campsType = wild.GetType();
            var places = ((System.Collections.IEnumerable)campsType.GetProperty("Places").GetValue(wild)).Cast<object>()
                .Where(c => !Equals(campType.GetProperty("At").GetValue(c), fireSite)).Concat(new[] { camp }).ToArray();
            var typedArr = Array.CreateInstance(campType, places.Length);
            Array.Copy(places, typedArr, places.Length);
            int tried = (int)campsType.GetProperty("Tried").GetValue(wild);
            wildProp.SetValue(villages, Activator.CreateInstance(campsType, typedArr, tried));
            return membership;
        }

        static TextCommandResult Batch12Storage(ICoreServerAPI api, IPlayer player)
        {
            var world = api.World;
            var map = world.BlockAccessor;
            var pReed = new BlockPos(512040, 3, 512026, 0);
            var pAged = new BlockPos(512042, 3, 512026, 0);
            var pPapyrus = new BlockPos(512044, 3, 512026, 0);
            var pLocked = new BlockPos(512046, 3, 512026, 0);
            var pChestOk = new BlockPos(512048, 3, 512026, 0);
            var pChestLock = new BlockPos(512050, 3, 512026, 0);

            foreach (var p in new[] { pReed, pAged, pPapyrus, pLocked, pChestOk, pChestLock })
                map.SetBlock(0, p);

            void PutTyped(BlockPos at, string code, string typeName)
            {
                var blk = world.GetBlock(new AssetLocation("game", code)) ?? throw new InvalidOperationException("Missing block " + code);
                var stack = new ItemStack(blk);
                if (typeName != null) stack.Attributes.SetString("type", typeName);
                map.SetBlock(blk.BlockId, at, stack);
                if (typeName != null && map.GetBlockEntity(at) is BlockEntityGenericTypedContainer typed && typed.type != typeName)
                {
                    typed.OnBlockPlaced(stack);
                    typed.MarkDirty(true);
                }
                map.TriggerNeighbourBlockUpdate(at);
            }

            PutTyped(pReed, "stationarybasket-north", "reed");
            PutTyped(pAged, "stationarybasket-east", "aged");
            PutTyped(pPapyrus, "stationarybasket-south", "papyrus");
            PutTyped(pLocked, "stationarybasket-west", "reed");
            PutTyped(pChestOk, "chest-south", null);
            PutTyped(pChestLock, "chest-south", null);

            var locks = api.ModLoader.GetModSystem<ModSystemBlockReinforcement>();
            locks.ClearReinforcement(pLocked);
            locks.ClearReinforcement(pChestLock);
            if (!locks.TryLock(pLocked, player, "game:padlock-iron")) return TextCommandResult.Error("Could not lock reed basket.");
            if (!locks.TryLock(pChestLock, player, "game:padlock-iron")) return TextCommandResult.Error("Could not lock chest.");

            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var basketMethod = resType.GetMethod("Basket", AllFlags, null, new[] { typeof(IWorldAccessor), typeof(BlockPos), typeof(IPlayer) }, null);
            var storehouseMethod = resType.GetMethod("Storehouse", AllFlags, null, new[] { typeof(IWorldAccessor), typeof(BlockPos), typeof(IPlayer) }, null);

            var invReed = (IInventory)basketMethod.Invoke(null, new object[] { world, pReed, player });
            var invAged = (IInventory)basketMethod.Invoke(null, new object[] { world, pAged, player });
            var invPapyrus = (IInventory)basketMethod.Invoke(null, new object[] { world, pPapyrus, player });
            var invLocked = (IInventory)basketMethod.Invoke(null, new object[] { world, pLocked, player });
            var invChestOk = (IInventory)storehouseMethod.Invoke(null, new object[] { world, pChestOk, player });
            var invChestLock = (IInventory)storehouseMethod.Invoke(null, new object[] { world, pChestLock, player });

            // Bounds-safety test for TradeBatch.Clear and TradeBatch.From/SlotAt across an 8-slot reed chest.
            var arborBatchType = resType.GetNestedType("ArboristBatch", AllFlags);
            var tradeBatchType = resType.GetNestedType("TradeBatch", AllFlags);
            var batch = Activator.CreateInstance(arborBatchType, true);
            tradeBatchType.GetField("Supply", AllFlags).SetValue(batch, invReed);
            tradeBatchType.GetField("Slots", AllFlags).SetValue(batch, new[] { 12, 2 });
            var clearMethod = tradeBatchType.GetMethod("Clear", AllFlags);
            clearMethod.Invoke(batch, new object[] { new[] { 0 } });
            int remappedSlot = ((int[])tradeBatchType.GetField("Slots", AllFlags).GetValue(batch))[0];

            // Verify out-of-range SlotAt throws InvalidOperationException rather than ArgumentOutOfRangeException.
            tradeBatchType.GetField("Slots", AllFlags).SetValue(batch, new[] { 12 });
            bool boundsThrewInvalidOp = false;
            try { tradeBatchType.GetMethod("From", AllFlags, null, new[] { typeof(int) }, null).Invoke(batch, new object[] { 0 }); }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidOperationException)
            { boundsThrewInvalidOp = true; }

            var types = new
            {
                reed = (map.GetBlockEntity(pReed) as BlockEntityGenericTypedContainer)?.type,
                aged = (map.GetBlockEntity(pAged) as BlockEntityGenericTypedContainer)?.type,
                papyrus = (map.GetBlockEntity(pPapyrus) as BlockEntityGenericTypedContainer)?.type,
                locked = (map.GetBlockEntity(pLocked) as BlockEntityGenericTypedContainer)?.type
            };

            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                types,
                reedSlots = invReed?.Count ?? -1,
                reedAllowed = invReed != null && invReed.Count == 8,
                agedRejected = invAged == null,
                papyrusRejected = invPapyrus == null,
                lockedBasketRejected = invLocked == null,
                unlockedChestAllowed = invChestOk != null,
                lockedChestRejected = invChestLock == null,
                clearRemappedSlot = remappedSlot,
                boundsThrewInvalidOp
            }));
        }

        static object batch12GlassMem;
        static string batch12GlassHouseId;
        static readonly BlockPos batch12GlassTrunk = new(512060, 3, 512021, 0), batch12GlassHeap = new(512070, 3, 512021, 0), batch12GlassDoor = new(512044, 3, 512030, 0);

        static TextCommandResult Batch12GlassSetup(ICoreServerAPI api)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var settingsType = VillageAsm.GetType("VillageSample.Settings", true);
            settingsType.GetProperty("Enabled", AllFlags).SetValue(settingsType.GetProperty("Now", AllFlags).GetValue(null), true);
            batch12GlassHouseId = null;
            var world = api.World;
            foreach (var r in world.LoadedEntities.Values.Where(e => e.GetType().Name == "Resident").ToArray())
                r.Die(EnumDespawnReason.Removed);
            var locks = api.ModLoader.GetModSystem<ModSystemBlockReinforcement>();
            locks.ClearReinforcement(new BlockPos(512046, 3, 512026, 0));
            locks.ClearReinforcement(new BlockPos(512050, 3, 512026, 0));
            var map = world.BlockAccessor;
            for (int x = 512036; x <= 512052; x++)
                for (int z = 512022; z <= 512038; z++)
                    for (int y = 3; y <= 10; y++) map.SetBlock(0, new BlockPos(x, y, z, 0));
            map.SetBlock(0, new BlockPos(512058, 3, 512021, 0));
            map.SetBlock(0, new BlockPos(512058, 3, 512022, 0));

            var fire = new BlockPos(512064, 3, 512018, 0);
            var bed1 = new BlockPos(512062, 3, 512021, 0);
            var bed2 = new BlockPos(512064, 3, 512021, 0);
            var err = Bed(world, bed1) ?? Bed(world, bed2) ?? Place(world, new() { (fire, "firepit-cold"), (batch12GlassTrunk, "chest-south"), (batch12GlassHeap, "chest-east") }, true);
            if (err != null) return err;

            // Fill 14 of 16 slots so Clear triggers immediately while leaving full small-house stock + 2 glass-plain panes.
            var stockErr = Stock(world, batch12GlassTrunk,
                "cobblestone-granite:64 cobblestone-granite:32 planks-oak-ud:20 slantedroofing-thatch-east-free:60 slantedroofingridge-thatch-ns-free:10 " +
                "glass-plain:2 door-solid-oak:1 bed-wood-head-north:1 chest-east:1 " +
                "soil-medium-none:64 soil-medium-none:64 soil-medium-none:64 soil-medium-none:64 soil-medium-none:64");
            if (stockErr != null) return stockErr;

            batch12GlassMem = SettleTestCamp(api, "Glasscamp", fire, new[] { ("builder", "female"), ("cook", "male") }, new[] { bed1, bed2 }, batch12GlassTrunk, batch12GlassHeap);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch12GlassPlan(ICoreServerAPI api)
        {
            if (batch12GlassMem == null) return TextCommandResult.Error("batch12_glass_setup has not run.");
            var memType = batch12GlassMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch12GlassMem, null);
            var members = (Array)memType.GetMethod("Members", AllFlags).Invoke(batch12GlassMem, new[] { reg });
            string builderId = null;
            foreach (var g in members)
            {
                var terms = g.GetType().GetProperty("Terms").GetValue(g);
                if ((string)terms.GetType().GetProperty("Duty").GetValue(terms) == "builder")
                {
                    builderId = (string)terms.GetType().GetProperty("Person").GetValue(terms);
                    break;
                }
            }
            if (builderId == null) return TextCommandResult.Error("Waiting for builder grant.");

            var owner = memType.GetMethod("Rights", AllFlags).Invoke(batch12GlassMem, new[] { reg });
            var house = memType.GetMethod("HouseAt", AllFlags).Invoke(batch12GlassMem, new object[] { reg, "small-house", batch12GlassDoor, "south" });
            var standingPlan = memType.GetMethod("Standing", AllFlags).Invoke(batch12GlassMem, new[] { house });
            var hindranceMethod = memType.GetMethod("Hindrance", AllFlags);
            var hArgs = new object[] { reg, owner, standingPlan, null, null };
            string problem = (string)hindranceMethod.Invoke(batch12GlassMem, hArgs);
            if (problem != null) return TextCommandResult.Error("Hindrance: " + problem);
            var order = (int[])hArgs[3];
            var bType = house.GetType();
            bType.GetProperty("Person").SetValue(house, builderId);
            bType.GetProperty("Order").SetValue(house, order);
            batch12GlassHouseId = (string)bType.GetProperty("Id").GetValue(house);
            var buildMethod = reg.GetType().GetMethod("Build", AllFlags, null, new[] { bType }, null);
            memType.GetMethod("Store", AllFlags, null, new[] { reg.GetType(), reg.GetType() }, null)
                .Invoke(batch12GlassMem, new[] { reg, buildMethod.Invoke(reg, new[] { house }) });
            return TextCommandResult.Success("Planned " + batch12GlassHouseId);
        }

        static TextCommandResult Batch12GlassStatus(ICoreServerAPI api)
        {
            if (batch12GlassMem == null) return TextCommandResult.Error("batch12_glass_setup has not run.");
            var memType = batch12GlassMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch12GlassMem, null);
            var buildings = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))?.Cast<object>().ToArray() ?? Array.Empty<object>();
            var house = buildings.FirstOrDefault(b => (string)b.GetType().GetProperty("Id").GetValue(b) == batch12GlassHouseId);
            bool done = house != null && (bool)house.GetType().GetProperty("Done").GetValue(house);
            var usedDict = house?.GetType().GetProperty("Used", AllFlags).GetValue(house) as System.Collections.IDictionary;
            bool usedHasWindow = usedDict != null && (usedDict.Contains("window") || usedDict.Contains("glass"));
            var plan = house == null ? null : memType.GetMethod("Standing", AllFlags).Invoke(batch12GlassMem, new[] { house });

            int trunkGlass = 0, heapGlass = 0, heapSoil = 0, windowTotal = 0, glassPlaced = 0, closedWithWall = 0, placedTotal = 0;
            int SumItem(BlockPos p, string prefix) => (api.World.BlockAccessor.GetBlockEntity(p) as IBlockEntityContainer)?.Inventory
                .Where(s => !s.Empty && s.Itemstack.Collectible.Code.Path.StartsWith(prefix, StringComparison.Ordinal)).Sum(s => s.StackSize) ?? 0;
            trunkGlass = SumItem(batch12GlassTrunk, "glass-");
            heapGlass = SumItem(batch12GlassHeap, "glass-");
            heapSoil = SumItem(batch12GlassHeap, "soil-");

            if (plan != null)
            {
                var map = api.World.BlockAccessor;
                foreach (var p in ((System.Collections.IEnumerable)plan.GetType().GetProperty("Pieces", AllFlags).GetValue(plan)).Cast<object>())
                {
                    string role = (string)p.GetType().GetProperty("Role").GetValue(p);
                    bool digs = (bool)p.GetType().GetProperty("Digs", AllFlags).GetValue(p);
                    var at = p.GetType().GetProperty("At").GetValue(p);
                    var pos = new BlockPos((int)at.GetType().GetProperty("X").GetValue(at), (int)at.GetType().GetProperty("Y").GetValue(at), (int)at.GetType().GetProperty("Z").GetValue(at), 0);
                    var blk = map.GetBlock(pos);
                    if (!digs && blk.Id != 0 && blk.Replaceable < 6000) placedTotal++;
                    if (role == "window")
                    {
                        windowTotal++;
                        if (blk.BlockMaterial == EnumBlockMaterial.Glass) glassPlaced++;
                        else if (blk.Id != 0 && blk.Replaceable < 6000) closedWithWall++;
                    }
                }
            }
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                done, trunkGlass, heapGlass, heapSoil, windowTotal, glassPlaced, closedWithWall, placedTotal, usedHasWindow
            }));
        }

        static object batch12ArborMem;
        static readonly BlockPos batch12ArborTrunk = new(512060, 3, 512021, 0), batch12ArborTools = new(512061, 3, 512017, 0),
            batch12ArborStore = new(512068, 3, 512017, 0), batch12ArborHeap = new(512072, 3, 512017, 0), batch12ArborTree = new(512064, 3, 512011, 0);

        static TextCommandResult Batch12ArboristSetup(ICoreServerAPI api)
        {
            UseSurvivalPlayStyle(api);
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var fire = new BlockPos(512064, 3, 512018, 0);
            var bed1 = new BlockPos(512062, 3, 512021, 0);
            var bed2 = new BlockPos(512064, 3, 512021, 0);
            var err = Bed(world, bed1) ?? Bed(world, bed2) ?? Place(world, new()
            {
                (fire, "firepit-cold"), (batch12ArborTrunk, "chest-south"), (batch12ArborTools, "chest-south"),
                (batch12ArborStore, "chest-south"), (batch12ArborHeap, "chest-south")
            }, true) ?? PlantOne(world, batch12ArborTree) ?? PlantOne(world, new BlockPos(512070, 3, 512011, 0))
                ?? PlantOne(world, new BlockPos(512058, 3, 512011, 0))
                ?? Stock(world, batch12ArborTools, "axe-felling-copper:1 saw-copper:1");
            if (err != null) return err;

            batch12ArborMem = SettleTestCamp(api, "Pinewatch", fire, new[] { ("arborist", "male"), ("cook", "female") }, new[] { bed1, bed2 }, batch12ArborTrunk, batch12ArborHeap);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch12ArboristErrand(ICoreServerAPI api, IPlayer player)
        {
            var asm = VillageAsm;
            var resType = asm.GetType("VillageSample.Resident", true);
            var siteType = asm.GetType("VillageSample.Site", true);
            var errandType = asm.GetType("VillageSample.Errand", true);
            var parcelType = asm.GetType("VillageSample.Parcel", true);
            var ivo = api.World.LoadedEntities.Values.FirstOrDefault(e => e.Alive && resType.IsInstanceOfType(e) && (string)resType.GetMethod("Read", AllFlags).Invoke(e, new object[] { "trade" }) == "Arborist");
            if (ivo == null) return TextCommandResult.Error("No alive Arborist.");

            // Wait until Ivo has no OpenOrder so StartErrand begins cleanly.
            var openOrder = resType.GetProperty("OpenOrder", AllFlags).GetValue(ivo);
            if (openOrder != null) return TextCommandResult.Error("Arborist already busy: " + openOrder);

            var ownerProp = batch12ArborMem.GetType().GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch12ArborMem, null);
            string ownerUid = (string)ownerProp.GetType().GetProperty("Owner").GetValue(ownerProp);
            var founderType = asm.GetType("VillageSample.Founder", true);
            var owner = (IPlayer)founderType.GetMethod("Beside", AllFlags).Invoke(null, new object[] { ivo, ownerUid });

            object MakeSite(BlockPos p) => Activator.CreateInstance(siteType, p.X, p.Y, p.Z, p.dimension);
            var parcels = Array.CreateInstance(parcelType, 1);
            parcels.SetValue(Activator.CreateInstance(parcelType, "game:log-placed-pine-ud", 4, "oak logs", null), 0);
            if (Stock(api.World, batch12ArborHeap, "log-placed-pine-ud:4") is { } sErr) return sErr;
            var errand = Activator.CreateInstance(errandType, MakeSite(batch12ArborHeap), MakeSite(batch12ArborStore), "the heap chest", parcels);
            resType.GetMethod("StartErrand", AllFlags).Invoke(ivo, new object[] { "arborist", owner, errand });

            // Empty both heap and arborist store after starting the errand so SideJobs.Carry observes empty store (#695), returns Aside (#696), and Ivo immediately chops below wanted=16.
            foreach (var pos in new[] { batch12ArborHeap, batch12ArborStore })
                if (api.World.BlockAccessor.GetBlockEntity(pos) is IBlockEntityContainer box)
                {
                    foreach (var s in box.Inventory) { s.Itemstack = null; s.MarkDirty(); }
                    api.World.BlockAccessor.GetBlockEntity(pos).MarkDirty(true);
                }
            string ticket = (string)resType.GetMethod("Read", AllFlags).Invoke(ivo, new object[] { "arboristOrder" });
            PlantOne(api.World, batch12ArborTree);
            PlantOne(api.World, new BlockPos(512070, 3, 512011, 0));
            resType.GetMethod("Write", AllFlags).Invoke(ivo, new object[] { "treeless", "" });
            string resKey = (string)resType.GetField("Key", AllFlags)?.GetValue(null) ?? "village:";
            ivo.WatchedAttributes.RemoveAttribute(resKey + "finished");
            resType.GetField("nextLook", AllFlags)?.SetValue(ivo, 0L);
            (resType.GetField("failed", AllFlags)?.GetValue(ivo) as System.Collections.IDictionary)?.Clear();
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { ticket }));
        }

        static TextCommandResult Batch12Arborist43(ICoreServerAPI api)
        {
            var world = api.World;
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var ivo = api.World.LoadedEntities.Values.FirstOrDefault(e => e.Alive && resType.IsInstanceOfType(e) && (string)resType.GetMethod("Read", AllFlags).Invoke(e, new object[] { "trade" }) == "Arborist");
            if (ivo == null) return TextCommandResult.Error("No alive Arborist.");
            if (resType.GetProperty("OpenOrder", AllFlags).GetValue(ivo) != null) return TextCommandResult.Error("Arborist already busy.");
            // Plant two fresh pine trees on empty spots, stock 43 pine logs in store chest, and mark treeless="yes" (#692).
            var plantErr = PlantOne(world, new BlockPos(512052, 3, 512011, 0))
                ?? PlantOne(world, new BlockPos(512046, 3, 512011, 0));
            if (plantErr != null) return plantErr;
            if (world.BlockAccessor.GetBlockEntity(batch12ArborStore) is not IBlockEntityContainer box) return TextCommandResult.Error("No arborist store.");
            foreach (var s in box.Inventory) { s.Itemstack = null; s.MarkDirty(); }
            var err = Stock(world, batch12ArborStore, "log-placed-pine-ud:43");
            if (err != null) return err;
            resType.GetMethod("Write", AllFlags).Invoke(ivo, new object[] { "treeless", "yes" });
            string resKey = (string)resType.GetField("Key", AllFlags)?.GetValue(null) ?? "village:";
            ivo.WatchedAttributes.RemoveAttribute(resKey + "finished");
            resType.GetField("nextLook", AllFlags)?.SetValue(ivo, 0L);
            (resType.GetField("failed", AllFlags)?.GetValue(ivo) as System.Collections.IDictionary)?.Clear();
            return TextCommandResult.Success("Armed 43 logs with treeless=yes.");
        }

        static TextCommandResult Batch12ArboristStatus(ICoreServerAPI api)
        {
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var ivo = api.World.LoadedEntities.Values.FirstOrDefault(e => e.Alive && resType.IsInstanceOfType(e) && (string)resType.GetMethod("Read", AllFlags).Invoke(e, new object[] { "trade" }) == "Arborist");
            if (ivo == null) return TextCommandResult.Error("No alive Arborist.");
            string R(string k) => (string)resType.GetMethod("Read", AllFlags).Invoke(ivo, new object[] { k });
            int logs = (api.World.BlockAccessor.GetBlockEntity(batch12ArborStore) as IBlockEntityContainer)?.Inventory
                .Where(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "log-placed-pine-ud").Sum(s => s.StackSize) ?? 0;
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                job = R("job"),
                activity = R("activity"),
                result = R("result"),
                problem = R("arboristProblem"),
                returnedAside = R("returnedAside"),
                gaveUp = R("gaveUp"),
                treeless = R("treeless"),
                lacking = R("lacking"),
                order = R("arboristOrder"),
                logs
            }));
        }

        static object batch12CampWallMem;
        static readonly BlockPos batch12WallTrunk = new(512060, 3, 512026, 0), batch12WallTools = new(512062, 3, 512026, 0), batch12WallStore = new(512064, 3, 512026, 0);

        static TextCommandResult Batch12CampWallSetup(ICoreServerAPI api, IPlayer player)
        {
            UseSurvivalPlayStyle(api);
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var world = api.World;
            var map = world.BlockAccessor;
            // Clear a large clean patch so hall, chests, beds, and Ringwork wall fit cleanly.
            for (int x = 512054; x <= 512076; x++)
                for (int z = 512014; z <= 512030; z++)
                    for (int y = 3; y <= 7; y++) map.SetBlock(0, new BlockPos(x, y, z, 0));

            // 15x5 stone indoor sleeping hall with door south, containing 7 beds (1 free bed for 6 villagers, #686).
            var plan = new List<(BlockPos At, string Code)>();
            for (int x = 512057; x <= 512071; x++)
                for (int z = 512017; z <= 512021; z++)
                {
                    bool wall = x == 512057 || x == 512071 || z == 512017 || z == 512021;
                    bool doorHole = x == 512064 && z == 512021;
                    for (int y = 3; y <= 5; y++)
                        if (wall && !(doorHole && y <= 4))
                            plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                    plan.Add((new BlockPos(x, 6, z, 0), "planks-oak-ns"));
                }
            var fire = new BlockPos(512064, 3, 512024, 0);
            plan.Add((fire, "firepit-cold"));
            plan.Add((batch12WallTrunk, "chest-south"));
            plan.Add((batch12WallTools, "chest-south"));
            plan.Add((batch12WallStore, "chest-south"));

            var beds = new List<BlockPos>();
            for (int i = 0; i < 7; i++)
                beds.Add(new BlockPos(512058 + i * 2, 3, 512018, 0));
            foreach (var b in beds)
                if (Bed(world, b) is { } bErr) return bErr;
            if (Place(world, plan, false) is { } pErr) return pErr;
            if (Hang(world, player, new BlockPos(512064, 3, 512021, 0)) is { } dErr) return dErr;
            if (Stock(world, batch12WallTools, "saw-copper:1 axe-felling-copper:1 pickaxe-copper:1 shovel-copper:1") is { } tErr) return tErr;
            if (Stock(world, batch12WallStore, "log-placed-pine-ud:64 log-placed-pine-ud:64 packeddirt:64") is { } sErr) return sErr;
            // Also plant trees nearby so Arborist.Wooded is true.
            if (PlantOne(world, new BlockPos(512055, 3, 512010, 0)) is { } tr1) return tr1;
            if (PlantOne(world, new BlockPos(512072, 3, 512010, 0)) is { } tr2) return tr2;

            var people = new[] { ("builder", "female"), ("arborist", "male"), ("cook", "female"), ("guard", "male"), ("breeder", "female"), ("potter", "male") };
            batch12CampWallMem = SettleTestCamp(api, "Wallstead", fire, people, beds.ToArray(), batch12WallTrunk, batch12WallStore);
            var memType = batch12CampWallMem.GetType();
            double hourNow = (double)memType.GetProperty("Hour", AllFlags).GetValue(batch12CampWallMem);
            var shDict = (System.Collections.IDictionary)memType.GetField("sheltered", AllFlags).GetValue(batch12CampWallMem);
            foreach (string planName in new[] { "kiln", "garden", "store", "pen" }) shDict[planName] = hourNow + 48.0;
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch12CampWallArm(ICoreServerAPI api)
        {
            if (batch12CampWallMem == null) return TextCommandResult.Error("batch12_campwall_setup has not run.");
            var memType = batch12CampWallMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch12CampWallMem, null);
            var members = (Array)memType.GetMethod("Members", AllFlags).Invoke(batch12CampWallMem, new[] { reg });
            if (members.Length < 6) return TextCommandResult.Error("Waiting for 6 members: " + members.Length);
            string builderId = null;
            foreach (var g in members)
            {
                var terms = g.GetType().GetProperty("Terms").GetValue(g);
                if ((string)terms.GetType().GetProperty("Duty").GetValue(terms) == "builder")
                {
                    builderId = (string)terms.GetType().GetProperty("Person").GetValue(terms);
                    break;
                }
            }
            if (builderId == null) return TextCommandResult.Error("No builder in Wallstead.");

            // Test WatchHomes cooldown clear when a craft search yields 0 thoughts (#690).
            var thinkingType = memType.GetNestedType("Thinking", AllFlags);
            var thoughtArr = Array.CreateInstance(memType.GetNestedType("Thought", AllFlags), 0);
            var emptyThoughts = typeof(Task).GetMethod("FromResult").MakeGenericMethod(thoughtArr.GetType()).Invoke(null, new object[] { thoughtArr });
            var useType = VillageAsm.GetType("VillageSample.Library.Use", true);
            var emptyCraft = Activator.CreateInstance(useType, "pen", new[] { ("manger", 1), ("chest", 1) });
            var nextHouseField = memType.GetField("nextHouse", AllFlags);
            var shelteredField = memType.GetField("sheltered", AllFlags);
            var shDict = (System.Collections.IDictionary)shelteredField.GetValue(batch12CampWallMem);
            shDict.Remove("pen");
            double hourNow = (double)memType.GetProperty("Hour", AllFlags).GetValue(batch12CampWallMem);
            nextHouseField.SetValue(batch12CampWallMem, hourNow + 6.0);
            var failedSearch = Activator.CreateInstance(thinkingType, builderId, 0, emptyThoughts, true);
            thinkingType.GetProperty("Craft", AllFlags).SetValue(failedSearch, emptyCraft);
            memType.GetField("homeThinking", AllFlags).SetValue(batch12CampWallMem, failedSearch);
            memType.GetMethod("WatchHomes", AllFlags).Invoke(batch12CampWallMem, null);
            double nextAfterNoPlace = (double)nextHouseField.GetValue(batch12CampWallMem);
            bool penSuppressed = shDict.Contains("pen") && (double)shDict["pen"] > hourNow;
            // Suppress kiln, garden, and store so WantRoofs immediately evaluates freeBeds==1 vs WantWall (#686).
            shDict["kiln"] = hourNow + 48.0;
            shDict["garden"] = hourNow + 48.0;
            shDict["store"] = hourNow + 48.0;
            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { nextAfterNoPlace, penSuppressed }));
        }

        static TextCommandResult Batch12FinishWall0(ICoreServerAPI api)
        {
            if (batch12CampWallMem == null) return TextCommandResult.Error("batch12_campwall_setup has not run.");
            var memType = batch12CampWallMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch12CampWallMem, null);
            var blds = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))?.Cast<object>().ToArray() ?? Array.Empty<object>();
            var wall0 = blds.FirstOrDefault(b => !(bool)b.GetType().GetProperty("Done").GetValue(b) && !(bool)b.GetType().GetProperty("Quit").GetValue(b) &&
                ((string)b.GetType().GetProperty("Plan").GetValue(b) is "wall" or "wall gate"));
            if (wall0 == null) return TextCommandResult.Error("No active wall piece 0.");

            var plan = memType.GetMethod("Standing", AllFlags).Invoke(batch12CampWallMem, new[] { wall0 });
            var map = api.World.BlockAccessor;
            var dirt = api.World.GetBlock(new AssetLocation("game", "packeddirt"));
            var pale = api.World.GetBlock(new AssetLocation("game", "log-placed-pine-ud"));
            var gate = api.World.GetBlock(new AssetLocation("game", "roughhewnfencegate-oak-n-closed-free"));
            foreach (var p in ((System.Collections.IEnumerable)plan.GetType().GetProperty("Pieces", AllFlags).GetValue(plan)).Cast<object>())
            {
                bool digs = (bool)p.GetType().GetProperty("Digs", AllFlags).GetValue(p);
                string role = (string)p.GetType().GetProperty("Role").GetValue(p);
                var at = p.GetType().GetProperty("At").GetValue(p);
                var pos = new BlockPos((int)at.GetType().GetProperty("X").GetValue(at), (int)at.GetType().GetProperty("Y").GetValue(at), (int)at.GetType().GetProperty("Z").GetValue(at), 0);
                int id = digs ? 0 : role switch { "earth" => dirt.Id, "palisade" => pale.Id, "gate" => gate.Id, _ => 0 };
                if (digs || id > 0)
                {
                    map.SetBlock(id, pos);
                    map.TriggerNeighbourBlockUpdate(pos);
                }
            }
            var steps = (Array)VillageAsm.GetType("VillageSample.Resident", true).GetMethod("Steps", AllFlags).Invoke(null, new object[] { api.World, wall0, plan });
            foreach (var c in steps)
            {
                var pos = new BlockPos((int)c.GetType().GetProperty("X").GetValue(c), (int)c.GetType().GetProperty("Y").GetValue(c), (int)c.GetType().GetProperty("Z").GetValue(c), 0);
                map.SetBlock(0, pos);
            }
            return TextCommandResult.Success("Finished wall0");
        }

        static TextCommandResult Batch12CampWallStatus(ICoreServerAPI api)
        {
            if (batch12CampWallMem == null) return TextCommandResult.Error("batch12_campwall_setup has not run.");
            var memType = batch12CampWallMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch12CampWallMem, null);
            var wallObj = memType.GetProperty("TheirWall", AllFlags).GetValue(batch12CampWallMem);
            int wallParts = wallObj == null ? 0 : ((Array)wallObj.GetType().GetProperty("Parts", AllFlags).GetValue(wallObj)).Length;
            bool liningActive = memType.GetField("lining", AllFlags).GetValue(batch12CampWallMem) != null;
            bool wallThinking = memType.GetField("wallThinking", AllFlags).GetValue(batch12CampWallMem) != null;
            bool homeThinking = memType.GetField("homeThinking", AllFlags).GetValue(batch12CampWallMem) != null;
            double nextHouse = (double)memType.GetField("nextHouse", AllFlags).GetValue(batch12CampWallMem);
            double nextWall = (double)memType.GetField("nextWall", AllFlags).GetValue(batch12CampWallMem);
            double hourNow = (double)memType.GetProperty("Hour", AllFlags).GetValue(batch12CampWallMem);

            var blds = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))?.Cast<object>().ToArray() ?? Array.Empty<object>();
            var wallBlds = blds.Where(b =>
            {
                string pl = (string)b.GetType().GetProperty("Plan").GetValue(b);
                return pl == "wall" || pl == "wall gate";
            }).Select(b => new
            {
                id = (string)b.GetType().GetProperty("Id").GetValue(b),
                plan = (string)b.GetType().GetProperty("Plan").GetValue(b),
                done = (bool)b.GetType().GetProperty("Done").GetValue(b),
                quit = (bool)b.GetType().GetProperty("Quit").GetValue(b)
            }).ToArray();
            var strayNonWall = blds.Count(b =>
            {
                string pl = (string)b.GetType().GetProperty("Plan").GetValue(b);
                return pl != "wall" && pl != "wall gate" && !(bool)b.GetType().GetProperty("Quit").GetValue(b);
            });

            // Count how many free indoor beds exist (#686) to confirm free >= 1 while wall is planned.
            var rightMethod = memType.GetMethod("Rights", AllFlags);
            var self = rightMethod.Invoke(batch12CampWallMem, new[] { reg });
            int freeBeds = self == null ? -1 : (int)memType.GetMethod("FreeBeds", AllFlags).Invoke(batch12CampWallMem, new[] { reg, self });

            return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
            {
                wallParts,
                liningActive,
                wallThinking,
                homeThinking,
                nextHouseZero = nextHouse == 0,
                nextWallZero = nextWall == 0,
                nextHouseDelta = Math.Round(nextHouse - hourNow, 3),
                freeBeds,
                wallBuildings = wallBlds,
                strayNonWall
            }));
        }

        static TextCommandResult WildlifeTest(ICoreServerAPI api, string op, string arg)
        {
            string name = api.WorldManager.SaveGame.WorldName;
            bool server = Environment.GetEnvironmentVariable("VILLAGE_TRIAL_SERVER") == "1";
            if (!server && (!name.StartsWith("vs-live-test-", StringComparison.Ordinal) ||
                name != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD")))
                return TextCommandResult.Error("Only for a disposable test world.");

            var hostType = VillageAsm.GetType("VillageSample.WildlifeHost", true);
            if (op == "step")
            {
                bool ok = (bool)hostType.GetMethod("RequestStepNow", AllFlags).Invoke(null, null);
                return ok ? TextCommandResult.Success("Stepped") : TextCommandResult.Error("WildlifeHost inactive");
            }
            if (op == "status")
            {
                var stats = hostType.GetMethod("CurrentStats", AllFlags).Invoke(null, null);
                var entities = api.World.LoadedEntities.Values
                    .Where(e => e != null && e.Code != null && e.Code.Domain.Equals("aetherkin", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(e => e.EntityId)
                    .Select(e => new
                    {
                        id = e.EntityId,
                        code = e.Code.ToString(),
                        alive = e.Alive,
                        activity = e.WatchedAttributes.GetString("aetherActivity", ""),
                        directive = e.WatchedAttributes.GetString("aetherDirective", ""),
                        x = Math.Round(e.Pos.X, 1),
                        y = Math.Round(e.Pos.Y, 1),
                        z = Math.Round(e.Pos.Z, 1)
                    })
                    .ToArray();
                return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { stats, entities }));
            }
            if (op == "kill")
            {
                var target = api.World.LoadedEntities.Values.FirstOrDefault(e =>
                    e != null && e.Alive && e.Code != null &&
                    e.Code.Domain.Equals("aetherkin", StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrEmpty(e.WatchedAttributes.GetString("aetherOwnerUid", "")) &&
                    (string.IsNullOrEmpty(arg) || e.Code.Path.Equals(arg, StringComparison.OrdinalIgnoreCase)));
                if (target == null) return TextCommandResult.Error("No matching alive wild aetherkin.");
                long killedId = target.EntityId;
                string code = target.Code.ToString();
                target.Die(EnumDespawnReason.Death, new DamageSource { Type = EnumDamageType.SlashingAttack });
                return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new { killedId, code }));
            }
            return TextCommandResult.Error("Use step, status, or kill.");
        }

        static TextCommandResult ModsTest(Vintagestory.API.Client.ICoreClientAPI api, string op, string arg)
        {
            const System.Reflection.BindingFlags inside = AllFlags;
            var window = api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "VillageWindow");
            if (op == "open")
            {
                if (window == null)
                {
                    api.Input.HotKeys["village"].Handler(null);
                    window = api.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name == "VillageWindow");
                }
                if (window == null) return TextCommandResult.Error("VillageWindow failed to open.");
                window.GetType().GetMethod("Show", inside).Invoke(window, new object[] { 4 });
                return TextCommandResult.Success("Opened mods.");
            }
            if (op == "state")
            {
                var mcType = VillageAsm.GetType("VillageSample.MapChannel", true);
                var channel = mcType.GetMethod("On", inside).Invoke(null, new object[] { api.World.Player.Entity });
                var reply = mcType.GetProperty("Affairs", inside).GetValue(channel);
                return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(reply));
            }
            if (window == null) return TextCommandResult.Error("VillageWindow is closed.");
            if (op == "expand")
            {
                var affairs = window.GetType().GetField("affairs", inside).GetValue(window);
                affairs.GetType().GetMethod("ExpandMod", inside).Invoke(affairs, new object[] { arg ?? "" });
                return TextCommandResult.Success("Expanded " + (arg ?? ""));
            }
            if (op == "hover")
            {
                var hover = window.SingleComposer?.GetElement("mod-hover-" + (arg ?? "")) as Vintagestory.API.Client.GuiElementHoverText;
                if (hover == null) return TextCommandResult.Error("Missing mod-hover-" + (arg ?? ""));
                double hx = hover.Bounds.renderX + 24;
                double hy = hover.Bounds.renderY + 14;
                var game = api.Input.GetType().GetField("game", inside).GetValue(api.Input);
                game.GetType().GetField("MouseCurrentX", inside).SetValue(game, (int)hx);
                game.GetType().GetField("MouseCurrentY", inside).SetValue(game, (int)hy);
                bool insideNow = hover.IsPositionInside(api.Input.MouseX, api.Input.MouseY);
                if (!insideNow) hover.SetVisible(true);
                return TextCommandResult.Success(System.Text.Json.JsonSerializer.Serialize(new
                {
                    id = arg,
                    insideMouse = insideNow,
                    text = hover.Text,
                    x = (int)hx,
                    y = (int)hy
                }));
            }
            if (op == "hoveroff")
            {
                var hover = window.SingleComposer?.GetElement("mod-hover-" + (arg ?? "")) as Vintagestory.API.Client.GuiElementHoverText;
                hover?.SetVisible(false);
                var game = api.Input.GetType().GetField("game", inside).GetValue(api.Input);
                game.GetType().GetField("MouseCurrentX", inside).SetValue(game, 0);
                game.GetType().GetField("MouseCurrentY", inside).SetValue(game, 0);
                return TextCommandResult.Success("Hover cleared.");
            }
            return TextCommandResult.Error("Use open, state, expand, hover, or hoveroff.");
        }
    }
}
