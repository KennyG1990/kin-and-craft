using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    // Builds what the live trials need: a bed, and the workplace of one trade.
    // It works only in the disposable world of this run.
    public sealed class Site : ModSystem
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
        static void Watch(ICoreServerAPI api) => api.Event.RegisterGameTickListener(dt =>
        {
            foreach (var who in api.World.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident"))
            {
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
                _ => TextCommandResult.Error("Use build, plant, clear, smithy, second, restock, cook, baker, potter, glass, village, hills, floors, hole, time, yard, home, more, door, wall or open.")
            };
        }

        // #286. The player puts down a hiring board, which then looks at them. It says what a board is made of, and whether it is two blocks high.
        static TextCommandResult Board(ICoreServerAPI api, IPlayer player, int[] n)
        {
            var block = api.World.GetBlock(new AssetLocation("villagersample:hiringboard-north"));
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
        static TextCommandResult Plant(IWorldAccessor world, BlockPos tree)
        {
            var plan = new List<(BlockPos, string)>();
            for (int y = 0; y < 5; y++)
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        if (x == 0 && z == 0 && y < 4) plan.Add((tree.AddCopy(0, y, 0), "log-grown-pine-ud"));
                        else if (y >= 2) plan.Add((tree.AddCopy(x, y, z), "leaves-grown1-pine"));
            return Place(world, plan, false) ?? TextCommandResult.Success("Site ready.");
        }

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
    }
}
