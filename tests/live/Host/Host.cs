using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestHost
{
    // #257. Lets people play on a server without a window, and reads what is there. Every answer is one line of the server log. It
    // does nothing on a server that no trial started.
    public sealed class Host : ModSystem
    {
        int slower; long slowing; // See "slow".
        const string Asked = "VILLAGE_TRIAL_SERVER";
        static string noBed; // Who found no bed because of the command refuse.
        static bool refusing;
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        ICoreServerAPI api;
        readonly Dictionary<string, Guest> guests = new();
        readonly List<long> steps = new();
        long pace, trace, lean, waver;
        int leans;
        object leaned;
        readonly Dictionary<string, List<double[]>> tracks = new();
        long twitch;
        readonly Dictionary<string, List<double>> yaws = new();
        readonly Dictionary<string, int> twitches = new();

        sealed class Nothing : EntityBehavior
        {
            internal Nothing(Entity of) : base(of) { }
            public override string PropertyName() => "trial";
        }

        // #558. What another mod hears when it asks in its Start whether it is switched on.
        static string[] early;
        static string[] Resting(ICoreAPI api) => api.ObjectCache.TryGetValue("villagers.off", out var off) ? off as string[] : null;
        public override void Start(ICoreAPI api) { if (api.Side == EnumAppSide.Server) early = Resting(api); }

        public override void StartServerSide(ICoreServerAPI server)
        {
            if (Environment.GetEnvironmentVariable(Asked) != "1") return;
            api = server;
            api.ChatCommands.Create("host").RequiresPrivilege(Privilege.controlserver).WithDescription("Used by the server trial.")
                .WithArgs(api.ChatCommands.Parsers.Word("number"), api.ChatCommands.Parsers.All("line")).HandleWith(args =>
                {
                    string number = (string)args[0], line = (string)args[1];
                    try { Run(line, answer => Tell(number, true, answer)); }
                    catch (Exception e) { Tell(number, false, e.ToString()); }
                    return TextCommandResult.Success();
                });
        }

        void Tell(string number, bool ok, object answer) => api.Logger.Notification("HOST|" + number + "|" + JsonSerializer.Serialize(new { ok, answer }).Replace("{", "{{").Replace("}", "}}"));

        static int[] Numbers(string text) => text.Split(',').Select(int.Parse).ToArray();
        // The game tells mods about a block only when the click of a player comes in over the network.
        void Report(string what, params object[] told)
        {
            var events = api.World.GetType().GetFields(All).Select(f => f.GetValue(api.World)).First(v => v?.GetType().GetMethod(what, All) != null);
            events.GetType().GetMethod(what, All).Invoke(events, told);
        }
        static BlockPos At(string text) { var n = Numbers(text); return new BlockPos(n[0], n[1], n[2], 0); }

        void Run(string line, Action<object> tell)
        {
            string[] words = line.Split(' ');
            var map = api.World.BlockAccessor;
            switch (words[0])
            {
                case "load": // from x,z to x,z. The land stays loaded without anybody near.
                    var (a, b) = (Numbers(words[1]), Numbers(words[2]));
                    api.WorldManager.LoadChunkColumnPriority(a[0] / 32, a[1] / 32, b[0] / 32, b[1] / 32, new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => tell("loaded") });
                    return;
                case "unload": // from x,z to x,z. The land goes, as when nobody is near for a while.
                    var (since_, to_) = (Numbers(words[1]), Numbers(words[2]));
                    for (int cx = since_[0] / 32; cx <= to_[0] / 32; cx++) for (int cz = since_[1] / 32; cz <= to_[1] / 32; cz++) api.WorldManager.UnloadChunkColumn(cx, cz);
                    tell("gone");
                    return;
                case "join": // name x,y,z [role]. Somebody comes to play.
                    if (guests.TryGetValue(words[1], out var old) && old.Left == null) throw new InvalidOperationException("They are here already.");
                    var guest = guests[words[1]] = new Guest(api, words[1]);
                    var stand = At(words[2]);
                    string role = words.Length > 3 ? words[3] : null;
                    long watch = 0;
                    watch = api.Event.RegisterGameTickListener(_ =>
                    {
                        if (guest.Left == null && !guest.Playing) return;
                        api.Event.UnregisterGameTickListener(watch);
                        if (guest.Left != null) { tell("refused: " + guest.Left); return; }
                        if (role != null) api.Permissions.SetRole(guest.Player, role);
                        if (!guest.Player.Entity.Alive) guest.Player.Entity.Revive(); // They may have died in this world before.
                        // Nobody comes to a village without a living player, and in a long trial they would starve (#309).
                        api.Event.RegisterGameTickListener(_ => { if (guest.Left == null && guest.Player.Entity.WatchedAttributes.GetTreeAttribute("hunger") is { } food) food.SetFloat("currentsaturation", food.GetFloat("maxsaturation", 1500)); }, 5000);
                        guest.Player.Entity.TeleportToDouble(stand.X + .5, stand.Y, stand.Z + .5, () => tell(guest.Player.PlayerName + " " + guest.Player.Role.Code + " " + api.World.AllOnlinePlayers.Length));
                    }, 50);
                    return;
                case "leave": // name
                    guests[words[1]].Leave();
                    long gone = 0;
                    gone = api.Event.RegisterGameTickListener(_ =>
                    {
                        if (api.World.AllOnlinePlayers.Any(p => p.PlayerName == words[1])) return;
                        api.Event.UnregisterGameTickListener(gone);
                        tell(api.World.AllOnlinePlayers.Length);
                    }, 50);
                    return;
                case "move": // name x,y,z
                    var target = At(words[2]);
                    guests[words[1]].Player.Entity.TeleportToDouble(target.X + .5, target.Y, target.Z + .5, () => tell("there"));
                    return;
                case "body": // name. The entity of a player.
                    tell(guests[words[1]].Player.Entity.EntityId.ToString());
                    return;
                case "revive": // name. A player who died comes back to life where they are.
                    guests[words[1]].Player.Entity.Revive();
                    tell(guests[words[1]].Player.Entity.Alive);
                    return;
                case "bring": // id x,y,z. A villager, to land that is loaded.
                    var place = At(words[2]);
                    api.World.GetEntityById(long.Parse(words[1])).TeleportToDouble(place.X + .5, place.Y, place.Z + .5, () => tell("there"));
                    return;
                case "waver": // [entity]. The next time that they stand in a doorway they look for a new way, as when their goal has moved. Without a name: whether they did.
                    if (words.Length < 2) { tell(waver == 0); return; }
                    if (waver != 0) api.Event.UnregisterGameTickListener(waver);
                    waver = api.Event.RegisterGameTickListener(_ =>
                    {
                        var unsure = api.World.GetEntityById(long.Parse(words[1]));
                        if (unsure == null || Of(unsure, "action") is not { } route || Of(Of(route, "Gate"), "Crossing") is not true) return;
                        route.GetType().GetField("Gate", All).SetValue(route, null);
                        route.GetType().GetField("Surveyed", All).SetValue(route, false);
                        api.Event.UnregisterGameTickListener(waver);
                        waver = 0;
                    }, 20);
                    tell(true);
                    return;
                case "against": // id x y z, not whole numbers. Right beside something that stops them.
                    var spot = words.Skip(2).Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    api.World.GetEntityById(long.Parse(words[1])).TeleportToDouble(spot[0], spot[1], spot[2], () => tell("there"));
                    return;
                case "lean": // From now on builders lean over once to every part that goes right beside them, as after a walk that ended at the edge. How often so far.
                    if (lean == 0) lean = api.Event.RegisterGameTickListener(_ =>
                    {
                        foreach (var e in api.World.LoadedEntities.Values.Where(e => e.Alive && e.WatchedAttributes.HasAttribute("village:identity")))
                        {
                            if (Of(Of(e, "builderBatch"), "Move") is not { } step || Of(step, "What") is not { } piece || Of(e, "path") != null || step.Equals(leaned) || Of(step, "Away") is true || Of(piece, "Clears") is true) continue;
                            int[] Cell(object c) => new[] { "X", "Y", "Z" }.Select(axis => (int)Of(c, axis)).ToArray();
                            var from = Cell(Of(step, "From"));
                            if (!from.SequenceEqual(new[] { (int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Y), (int)Math.Floor(e.Pos.Z) })) continue;
                            foreach (var goes in ((System.Collections.IEnumerable)piece.GetType().GetMethod("Takes", All).Invoke(piece, null)).Cast<object>().Select(Cell))
                            {
                                int[] aside = { goes[0] - from[0], goes[2] - from[2] };
                                var brink = new Vec3d(from[0] + .5 + .45 * aside[0], e.Pos.Y, from[2] + .5 + .45 * aside[1]);
                                if (aside.All(n => n == 0) || aside.Any(n => n is < -1 or > 1) || goes[1] - from[1] is < 0 or > 1 ||
                                    api.World.CollisionTester.IsColliding(api.World.BlockAccessor, e.CollisionBox, brink, false)) continue;
                                (e.Pos.X, e.Pos.Z, leaned) = (brink.X, brink.Z, step);
                                leans++;
                                break;
                            }
                        }
                    }, 100);
                    tell(leans);
                    return;
                case "put": // name code x,y,z. They put a block down as with a click on the ground below.
                    var put = api.World.GetBlock(new AssetLocation(words[2]));
                    string refused = "";
                    var on = new BlockSelection { Position = At(words[3]), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5), DidOffset = true };
                    int before = map.GetBlock(on.Position).Id;
                    bool stands = put.TryPlaceBlock(api.World, guests[words[1]].Player, new ItemStack(put), on, ref refused);
                    if (stands) Report("TriggerDidPlaceBlock", guests[words[1]].Player, before, on, new ItemStack(put));
                    tell(stands ? map.GetBlock(on.Position).Code.ToString() + " " + map.GetBlock(on.Position.UpCopy()).Code : "no " + refused);
                    return;
                case "break": // name x,y,z
                    int broken = map.GetBlock(At(words[2])).Id;
                    map.BreakBlock(At(words[2]), guests[words[1]].Player);
                    Report("TriggerDidBreakBlock", guests[words[1]].Player, broken, new BlockSelection { Position = At(words[2]) });
                    tell(map.GetBlock(At(words[2])).Code.ToString() + " " + map.GetBlock(At(words[2]).Up()).Code);
                    return;
                case "look": // name x,y,z. They turn their head, and the server finds out what is in front of them.
                    var body = guests[words[1]].Player.Entity;
                    var at = At(words[2]);
                    var way = at.ToVec3d().Add(.5, .3, .5).Sub(body.Pos.XYZ.Add(body.LocalEyePos)).Normalize();
                    body.Pos.Yaw = (float)Math.Atan2(way.X, way.Z);
                    body.Pos.Pitch = (float)(Math.PI - Math.Asin(way.Y));
                    long sees = 0;
                    int turns = 0;
                    sees = api.Event.RegisterGameTickListener(_ =>
                    {
                        if (body.BlockSelection?.Position?.Equals(at) != true && ++turns < 100) return;
                        api.Event.UnregisterGameTickListener(sees);
                        tell(body.BlockSelection?.Position is { } seen ? $"{seen.X},{seen.Y},{seen.Z}" : "nothing");
                    }, 50);
                    return;
                case "say": // name words. What they type into the chat.
                    guests[words[1]].Heard.Clear();
                    guests[words[1]].Say(line[(words[0].Length + words[1].Length + 2)..]);
                    tell("said");
                    return;
                case "click": // name entity packet json. What a window sends: about a villager, or about "me".
                    guests[words[1]].Heard.Clear();
                    guests[words[1]].Click(words[2] == "me" ? guests[words[1]].Player.Entity.EntityId : long.Parse(words[2]), int.Parse(words[3]), words.Length == 5 && words[4] == "long" ? new byte[5000] : System.Text.Encoding.UTF8.GetBytes(line[Math.Min(line.Length, words.Take(4).Sum(w => w.Length) + 4)..]));
                    tell("clicked");
                    return;
                case "store": // name x,y,z code count. A player clicks this chest with so many in the hand, or with an empty hand to take them out (a number below zero). Says how it went. (#548)
                {
                    var (visitor, box) = (guests[words[1]].Player, At(words[2]));
                    var ware_ = new AssetLocation(words[3]); int many = int.Parse(words[4]);
                    ItemStack Pile_(int size) => api.World.GetItem(ware_) is { } item ? new ItemStack(item, size) : new ItemStack(api.World.GetBlock(ware_), size);
                    var hand = visitor.InventoryManager.ActiveHotbarSlot;
                    hand.Itemstack = many > 0 ? Pile_(many) : null;
                    guests[words[1]].Heard.Clear();
                    guests[words[1]].Use(box);
                    api.Event.RegisterCallback(_ =>
                    {
                        var whole = map.GetBlock(box) is Vintagestory.GameContent.BlockMultiblock part ? box.AddCopy(part.OffsetInv) : box;
                        var inside = ((Vintagestory.GameContent.BlockEntityContainer)map.GetBlockEntity(whole)).Inventory;
                        if (!inside.HasOpened(visitor)) { tell(many > 0 && hand.StackSize < many ? $"gift {many - hand.StackSize}" : "refused"); return; }
                        bool allowed = api.World.Claims.TestAccess(visitor, whole, EnumBlockAccessFlags.Use) == EnumWorldAccessResponse.Granted; // The game asks this for each thing that is moved.
                        int moved = !allowed ? 0 : many > 0 ? hand.TryPutInto(api.World, inside.First(s => s.Empty), many) : inside.First(s => s.Itemstack?.Collectible.Code.Equals(ware_) == true).TryPutInto(api.World, hand, -many);
                        if (words.Length < 6) visitor.InventoryManager.CloseInventory(inside);
                        tell($"opened {moved}");
                    }, 300);
                    return;
                }
                case "sneak": // name x,y,z. A player with a changed client asks for what lies in a chest without a click. How many of the things in it they got, and whether it is open for them now. (#850)
                {
                    var (thief, safe) = (guests[words[1]], At(words[2]));
                    var held = ((Vintagestory.GameContent.BlockEntityContainer)map.GetBlockEntity(safe)).Inventory;
                    int Lies_() => held.Sum(s => s.StackSize);
                    int first_ = held.Select((s, n) => (s, n)).First(x => !x.s.Empty).n, before_ = Lies_();
                    thief.Tell(safe, 7, Guest.Bytes(Guest.Grab(held, first_)));
                    thief.Tell(safe, 1000, null);
                    api.Event.RegisterCallback(_ => // The second time puts it back, when the first one took it.
                    {
                        int between_ = Lies_();
                        thief.Do(Guest.Grab(held, first_));
                        api.Event.RegisterCallback(_ => tell(new { Got = before_ - Math.Min(between_, Lies_()), Open = held.HasOpened(thief.Player) }), 300);
                    }, 300);
                    return;
                }
                case "build": // name x,y,z [code]. A player puts this block down there with their own hands, or breaks what stands there. Says what is there then. (#851)
                {
                    var (mason_, spot_) = (guests[words[1]], At(words[2]));
                    if (words.Length > 3) mason_.Player.InventoryManager.ActiveHotbarSlot.Itemstack = new ItemStack(api.World.GetBlock(new AssetLocation(words[3])), 1);
                    mason_.Build(spot_, words.Length < 4);
                    api.Event.RegisterCallback(_ => tell(map.GetBlock(spot_).Code.ToString()), 400);
                    return;
                }
                case "whose": // name x,y,z. Why this chest opens for a player, or does not. (#850)
                {
                    var (asks_, there_) = (guests[words[1]].Player, At(words[2]));
                    var mod_ = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Villages")).First(f => f != null);
                    var towns_ = mod_.GetMethods(All).First(m => m.Name == "Of" && m.IsStatic).Invoke(null, new object[] { api });
                    var its_ = mod_.GetMethods(All).First(m => m.Name == "Owning").Invoke(towns_, new object[] { there_, null });
                    object Ask_(string name, params object[] args) => its_?.GetType().GetMethods(All).First(m => m.Name == name && m.GetParameters().Length == args.Length && m.GetParameters().Zip(args).All(z => z.First.ParameterType.IsInstanceOfType(z.Second))).Invoke(its_, args);
                    var right_ = mod_.Assembly.GetType("VillageSample.Right");
                    tell(new { Village = its_ == null ? null : its_.GetType().GetProperty("Title", All)?.GetValue(its_), TakeOut = Ask_("May", asks_, Enum.Parse(right_, "TakeOut")), PutIn = Ask_("May", asks_, Enum.Parse(right_, "PutIn")), Whose = Ask_("Whose", there_),
                        Claims = api.World.Claims.Get(there_)?.Select(c => c.OwnedByPlayerUid + "/" + c.Description).ToArray(), Mode = asks_.WorldData.CurrentGameMode.ToString(), Entity = map.GetBlockEntity(there_)?.GetType().Name });
                    return;
                }
                case "pile": // name x,y,z code many. A player lays this on the ground, on top of the block there. Says what lies there then. (#851)
                {
                    var (layer_, floor_) = (guests[words[1]].Player, At(words[2]));
                    var lay_ = layer_.InventoryManager.ActiveHotbarSlot; lay_.Itemstack = new ItemStack(api.World.GetItem(new AssetLocation(words[3])), int.Parse(words[4]));
                    var went_ = EnumHandHandling.NotHandled;
                    layer_.Entity.Controls.ShiftKey = layer_.Entity.Controls.CtrlKey = true; // Stones only make a pile with both keys.
                    lay_.Itemstack.Collectible.OnHeldInteractStart(lay_, layer_.Entity, new BlockSelection { Position = floor_, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) }, null, true, ref went_);
                    layer_.Entity.Controls.ShiftKey = layer_.Entity.Controls.CtrlKey = false;
                    api.Event.RegisterCallback(_ => tell(map.GetBlock(floor_.UpCopy()).Code.ToString()), 400);
                    return;
                }
                case "press": // name x,y,z seconds [shift]. A player holds the right mouse button on a block.
                {
                    var (presser, pressed) = (guests[words[1]].Player, At(words[2]));
                    var press = new BlockSelection { Position = pressed, Face = BlockFacing.NORTH, HitPosition = new Vec3d(.5, .5, .5) };
                    var since = api.World.ElapsedMilliseconds; var until = since + (long)(1000 * double.Parse(words[3], System.Globalization.CultureInfo.InvariantCulture));
                    bool shift = presser.Entity.Controls.ShiftKey = words.Length > 4;
                    guests[words[1]].Heard.Clear();
                    bool took = map.GetBlock(pressed).OnBlockInteractStart(api.World, presser, press);
                    presser.Entity.Controls.ShiftKey = false;
                    long hold = 0;
                    if (took && !shift) hold = api.Event.RegisterGameTickListener(_ =>
                    {
                        if (api.World.ElapsedMilliseconds >= until) { api.Event.UnregisterGameTickListener(hold); map.GetBlock(pressed).OnBlockInteractStop((api.World.ElapsedMilliseconds - since) / 1000f, api.World, presser, press); }
                        else map.GetBlock(pressed).OnBlockInteractStep(1, api.World, presser, press);
                    }, 50);
                    tell(took);
                    return;
                }
                case "pond": // x,y,z. What the gate of a fishpond knows. (#697)
                {
                    object Get(object of, string name) => of == null ? null : (object)of.GetType().GetProperty(name, All)?.GetValue(of) ?? of.GetType().GetField(name, All)?.GetValue(of);
                    var sluice = map.GetBlockEntity(At(words[1])); if (sluice == null) { tell("nothing"); return; }
                    var (lives_, basin_) = (Get(sluice, "Life"), Get(sluice, "Basin")); var spots_ = (System.Collections.IEnumerable)Get(sluice, "where"); var chiefAt = Get(sluice, "chief") as BlockPos;
                    tell(new
                    {
                        Block = map.GetBlock(At(words[1])).Code.Path, Problem = Get(sluice, "Problem"), Where = spots_.Cast<object>().Select(p => p.ToString().Trim('(', ')').Replace(" ", "")).ToArray(), Took = Get(sluice, "Took"), Volume = Get(basin_, "Volume"), Floor = Get(basin_, "Floor"),
                        Deepest = Get(basin_, "Deepest"), Seep = Get(basin_, "Seep"), Gates = (Get(basin_, "Gates") as System.Collections.ICollection)?.Count, Chief = chiefAt == null ? null : $"{chiefAt.X},{chiefAt.Y},{chiefAt.Z}", Count = Get(lives_, "Count"), Weight = Get(lives_, "Weight"),
                        Grown = ((System.Collections.IEnumerable)Get(lives_, "Shoals")).Cast<object>().Where(f => (bool)Get(f, "Catchable")).Sum(f => (double)Get(f, "Count")), Oxygen = Get(lives_, "Oxygen"), Algae = Get(lives_, "Algae"), Clog = Get(lives_, "Clog"), Warmth = (float)Get(lives_, "Warmth") is var warm && float.IsNaN(warm) ? 0 : warm,
                        Behind = (double)Get(lives_, "At") is var lately && double.IsNaN(lately) ? 9999 : api.World.Calendar.TotalHours - lately, Troubles = Get(sluice, "troubles"), Shown = Get(sluice, "Shown"), Kept = lives_.GetType().GetMethod("Store", All).Invoke(lives_, null),
                        Gather = sluice.GetType().Assembly.GetType("VillageSample.Tide").GetMethod("Gather", All).Invoke(null, new object[] { api.World.Calendar.TotalHours })
                    });
                    return;
                }
                case "gale": // x,y,z strength luck pick. A storm at the wall of this pond, for one hour.
                    var sluice_ = map.GetBlockEntity(At(words[1])); float Num(int n) => float.Parse(words[n], System.Globalization.CultureInfo.InvariantCulture);
                    tell(sluice_.GetType().GetMethod("Storm", All).Invoke(sluice_, new object[] { Num(2), (double)Num(3), (double)Num(4) }) ?? "nothing");
                    return;
                case "notice": // x,y,z. As when a player has put a block down there or taken one away. The event of the game only comes from a real client.
                    var ponds_ = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Ponds")).First(f => f != null);
                    ponds_.GetMethod("Changed", All).Invoke(ponds_.GetMethod("Of", All).Invoke(null, new object[] { api }), new object[] { At(words[1]) });
                    tell("noticed");
                    return;
                case "pondfish": // x,z how far. The fish of ponds that can be seen there.
                    int[] pondAt = Numbers(words[1]); int pondFar = int.Parse(words[2]);
                    tell(api.World.LoadedEntities.Values.Where(f => f.WatchedAttributes.HasAttribute("kinandcraft.pond") && Math.Abs(f.Pos.X - pondAt[0]) <= pondFar && Math.Abs(f.Pos.Z - pondAt[1]) <= pondFar).Select(f => new { Id = f.EntityId, Code = f.Code.Path, f.Alive, f.Pos.X, f.Pos.Y, f.Pos.Z }).ToArray());
                    return;
                case "coast": // x,z how far. Row by row how deep the sea is there. 0 is land, -1 fresh water or a hollow, and nothing where no land is loaded.
                {
                    int[] shoreAt = Numbers(words[1]); int shoreFar = int.Parse(words[2]);
                    int? Depth(int x, int z)
                    {
                        var p = new BlockPos(x, api.World.SeaLevel - 1, z, 0); if (map.GetChunkAtBlockPos(p) == null) return null;
                        if (map.GetBlock(p, BlockLayersAccess.Fluid).LiquidCode is not { } liquid) return map.GetBlock(p).SideSolid.All ? 0 : -1; // The water would run into a hollow at the shore.
                        if (liquid != "saltwater") return -1;
                        int deep = 0; while (map.GetBlock(p, BlockLayersAccess.Fluid).LiquidCode == "saltwater" && deep < 30) { deep++; p.Y--; }
                        return deep;
                    }
                    tell(new { Top = api.World.SeaLevel - 1, Rows = Enumerable.Range(-shoreFar, 2 * shoreFar + 1).Select(z => Enumerable.Range(-shoreFar, 2 * shoreFar + 1).Select(x => Depth(shoreAt[0] + x, shoreAt[1] + z)).ToArray()).ToArray() });
                    return;
                }
                case "hold": // name [code count]. What this player has in the hand, after they were given it.
                {
                    var inHand = guests[words[1]].Player.InventoryManager.ActiveHotbarSlot;
                    if (words.Length > 2)
                    {
                        var thing_ = new AssetLocation(words[2]); inHand.Itemstack = words[2] == "nothing" ? null : api.World.GetItem(thing_) is { } item_ ? new ItemStack(item_, int.Parse(words[3])) : new ItemStack(api.World.GetBlock(thing_), int.Parse(words[3]));
                        inHand.MarkDirty();
                    }
                    tell(inHand.Itemstack is { } has_ ? new { Code = has_.Collectible.Code.ToString(), Count = has_.StackSize, Left = has_.Collectible.GetRemainingDurability(has_) } : null);
                    return;
                }
                case "bag": // name. Everything that this player carries.
                    tell(guests[words[1]].Player.InventoryManager.Inventories.Where(i => i.Key.StartsWith("hotbar") || i.Key.StartsWith("backpack")).SelectMany(i => i.Value).Where(b => b?.Itemstack != null).GroupBy(b => b.Itemstack.Collectible.Code.Path).ToDictionary(b => b.Key, b => b.Sum(n => n.StackSize)));
                    return;
                case "owner": // x,y,z name. This player has put up that winch.
                    map.GetBlockEntity(At(words[1])).GetType().GetMethod("PutBy", All).Invoke(map.GetBlockEntity(At(words[1])), new object[] { guests[words[2]].Player });
                    tell(words[2]);
                    return;
                case "winch": // x,y,z. What a gate winch knows about its gate.
                {
                    var reel = map.GetBlockEntity(At(words[1]));
                    object Part(string name) => reel.GetType().GetProperty(name, All).GetValue(reel);
                    var axle = Part("Axle");
                    tell(new { Known = Part("Known"), Raised = Part("Raised"), Up = Part("Up"), Down = Part("Down"), Barred = Part("Barred"), Wants = Part("Wants"), Stuck = Part("Stuck"), Speed = axle?.GetType().GetProperty("TrueSpeed").GetValue(axle), Block = reel.Block.Code.Path });
                    return;
                }
                case "typed": // The commands that the mod brings, and those of this trial. The mod must have none (#467).
                    var ours = api.ModLoader.Systems.Select(s => s.GetType()).First(t => t.Namespace == "VillageSample").Assembly;
                    var typed = ((System.Collections.IEnumerable)api.ChatCommands).Cast<object>().Select(c => (Name: c.GetType().GetProperty("Key")?.GetValue(c)?.ToString(), Is: c.GetType().GetProperty("Value")?.GetValue(c) ?? c)).ToArray();
                    string[] From(Assembly one) => typed.Where(c => c.Is.GetType().GetFields(All).Any(f => f.GetValue(c.Is) is Delegate act && act.Method.Module.Assembly == one)).Select(c => c.Name).ToArray();
                    tell(new { Mod = From(ours), Trial = From(GetType().Assembly) });
                    return;
                case "marks": // name. What this player has on their map.
                    tell(api.ModLoader.GetModSystem<Vintagestory.GameContent.WorldMapManager>().MapLayers.OfType<Vintagestory.GameContent.WaypointMapLayer>().First().Waypoints
                        .Where(w => w.OwningPlayerUid == guests[words[1]].Player.PlayerUID).Select(w => $"{w.Title} {w.Position.X:0},{w.Position.Z:0}").ToArray());
                    return;
                case "heard": // name
                    tell(guests[words[1]].Heard.ToArray());
                    return;
                case "spawn": // code x,y,z [asleep|released|awake [raised]]. With that it sleeps from the first moment on, or a player has let it out of a trap. Raised: it has the note of a wolf that a player has raised (#914).
                    var who = api.World.ClassRegistry.CreateEntity(api.World.GetEntityType(new AssetLocation(words[1])));
                    who.Pos.SetPos(At(words[2]).ToVec3d().Add(.5, .1, .5));
                    if (words.ElementAtOrDefault(3) == "released") who.Attributes.SetString("origin", "playerplaced");
                    if (words.ElementAtOrDefault(4) == "raised") who.WatchedAttributes.SetBool("sledwerksTrusts", true);
                    api.World.SpawnEntity(who);
                    if (words.ElementAtOrDefault(3) == "asleep")
                    {
                        var wits = who.GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>().TaskManager;
                        wits.ExecuteTask(wits.AllTasks.First(h => Of(h, "animMeta") is AnimationMetaData { Code: "sleep" }), 0);
                    }
                    tell(who.EntityId.ToString());
                    return;
                case "litter": // x,y,z. Some sticks lie there.
                    tell(api.World.SpawnItemEntity(new ItemStack(api.World.GetItem(new AssetLocation("stick")), 3), At(words[1]).ToVec3d().Add(.5, .3, .5), new Vec3d()) != null);
                    return;
                case "branch": // entity. A leaf more on the tree that this wood cutter goes to, or nothing when they go to none.
                    var cutter = api.World.GetEntityById(long.Parse(words[1]));
                    object Its(object of, string name) => of?.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(of);
                    var tree = Its(Its(cutter, "arboristBatch"), "TreeBlocks") as BlockPos[];
                    var leaf = tree?.Where(p => map.GetBlock(p).BlockMaterial == EnumBlockMaterial.Leaves && map.GetBlock(p.UpCopy()).Id == 0).MaxBy(p => p.Y);
                    if (leaf != null) map.SetBlock(map.GetBlock(leaf).Id, leaf.UpCopy());
                    tell(leaf == null ? null : new { Blocks = tree.Length, At = $"{leaf.X},{leaf.Y + 1},{leaf.Z}" });
                    return;
                case "foothold": // [x,z]. Where a builder at work within 60 blocks of it puts down the next block to stand on, as x,y,z, or why there is none.
                    object Of(object of, string name)
                    {
                        // A type does not show the private ones of the type that it comes from.
                        for (var type = of?.GetType(); type != null; type = type.BaseType)
                            if ((type.GetField(name, All)?.GetValue(of) ?? type.GetProperty(name, All)?.GetValue(of)) is { } found) return found;
                        return null;
                    }
                    var mason = api.World.LoadedEntities.Values.FirstOrDefault(e => Of(Of(e, "builderBatch"), "Exit") != null && (words.Length < 2 ||
                        Math.Abs(e.Pos.X - double.Parse(words[1].Split(',')[0])) < 60 && Math.Abs(e.Pos.Z - double.Parse(words[1].Split(',')[1])) < 60));
                    if (mason == null) { tell("nobody builds"); return; }
                    var kin = mason.GetType(); while (kin.Name != "Resident") kin = kin.BaseType;
                    object Call(string name, object on, params object[] args) => (on as Type ?? on.GetType()).GetMethods(All).First(m => m.Name == name && m.GetParameters().Length == args.Length)
                        .Invoke(on is Type ? null : on, args);
                    var site = (System.Runtime.CompilerServices.ITuple)Call("House", Of(mason, "OurVillage"), Of(Of(mason, "builderBatch"), "House"));
                    if (site[0] == null) { tell("no house"); return; }
                    var left = Call("Missing", kin, api.World, site[0], site[1]);
                    var due = ((Array)Call("Due", kin.Assembly.GetType("VillageSample.Footholds"), Of(site[0], "Order"), site[1], left)).Cast<object>();
                    var firm = ((Array)Call("Steps", kin, api.World, site[0], site[1])).Cast<object>().ToHashSet();
                    var foot = due.FirstOrDefault(c => !firm.Contains(c));
                    tell(foot == null ? $"{((Array)left).Length} parts are missing, and {firm.Count} blocks to stand on are there, of {(Of(site[0], "Order") as int[])?.Count(o => o < 0)} at any time" : $"{Of(foot, "X")},{Of(foot, "Y")},{Of(foot, "Z")}");
                    return;
                case "way": // entity limit x,y,z ... #910. How far it is for somebody to the nearest of these trees when they look at so many places at most. Without a way: how many places they have seen, and whether that is all they can reach.
                    var hiker = api.World.GetEntityById(long.Parse(words[1])); var hikes = hiker.GetType(); while (hikes.Name != "Resident") hikes = hikes.BaseType;
                    var woods = words.Skip(3).Select(w => w.Split(',').Select(int.Parse).ToArray()).Select(p => new BlockPos(p[0], p[1], p[2], hiker.Pos.Dimension)).ToArray();
                    var trail = (System.Runtime.CompilerServices.ITuple)hikes.GetMethods(All).First(m => m.Name == "Look" && m.GetParameters().Length == 5)
                        .Invoke(hiker, new object[] { api.World.AllOnlinePlayers.First(), hiker.Pos.AsBlockPos, woods, int.Parse(words[2]), true });
                    var edges = woods.SelectMany(g => ((Array)hikes.GetMethods(All).First(m => m.Name == "Faces" && m.GetParameters().Length == 1).Invoke(hiker, new object[] { g })).Cast<object>()).ToArray();
                    var rims = Array.CreateInstance(hikes.Assembly.GetType("VillageSample.Cell"), edges.Length); edges.CopyTo(rims, 0);
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var track = (System.Collections.IEnumerable)trail[0].GetType().GetMethod("To", All).Invoke(trail[0], new object[] { rims });
                    long spent = timer.ElapsedMilliseconds; var last = track?.Cast<object>().Last();
                    tell(new { Steps = last?.GetType().GetProperty("Cost", All).GetValue(last), Seen = ((System.Collections.ICollection)trail[0].GetType().GetField("known", All).GetValue(trail[0])).Count,
                        Everything = trail[0].GetType().GetField("all", All).GetValue(trail[0]) != null, Beside = edges.Length, Ms = spent });
                    return;
                case "nature": // entity trait,trait. What somebody is like from now on.
                    api.World.GetEntityById(long.Parse(words[1])).WatchedAttributes.SetString("village:traits", words[2]);
                    tell(words[2]);
                    return;
                case "identity": // entity. Who they are.
                    tell(api.World.GetEntityById(long.Parse(words[1]))?.WatchedAttributes["village:identity"]?.GetValue()?.ToString() ?? "");
                    return;
                case "twice": // entity. The same person once more, beside them, as after a sudden end of the server.
                    var one = api.World.GetEntityById(long.Parse(words[1]));
                    var written = new System.IO.MemoryStream();
                    one.ToBytes(new System.IO.BinaryWriter(written), false);
                    written.Position = 0;
                    var other = api.World.ClassRegistry.CreateEntity(one.Properties);
                    other.FromBytes(new System.IO.BinaryReader(written), false);
                    api.World.SpawnEntity(other);
                    tell(other.EntityId.ToString());
                    return;
                case "merit": // entity. What this villager has done, and what they are to the others. (#549)
                {
                    var one_ = api.World.GetEntityById(long.Parse(words[1])); var kind_ = one_.GetType();
                    string Of_(string key) => one_.WatchedAttributes.GetString("village:" + key, "");
                    var town_ = kind_.GetProperty("OurVillage", All).GetValue(one_);
                    double days_ = Of_("since").Split('|') is { Length: 2 } came_ ? (api.World.Calendar.TotalHours - double.Parse(came_[1], System.Globalization.CultureInfo.InvariantCulture)) / api.World.Calendar.HoursPerDay : -1;
                    dynamic did_ = kind_.GetMethod("Merit", All).Invoke(one_, new object[] { days_ });
                    object Its_(string name) => ((object)did_).GetType().GetProperty(name, All).GetValue((object)did_);
                    tell(new { Standing = Of_("standing"), Guide = Of_("guide"), Days = days_, Jobs = Its_("Jobs"), Homes = Its_("Homes"), Foes = Its_("Foes"), Saved = Its_("Saved"), Raised = Its_("Raised"),
                        Turn = town_ == null ? -1 : town_.GetType().GetMethod("Turn", All).Invoke(town_, new object[] { Of_("identity") }) });
                    return;
                }
                case "lived": // entity, days, jobs. As if this villager had lived here for so long and done so much. (#549)
                {
                    var attributes_ = api.World.GetEntityById(long.Parse(words[1])).WatchedAttributes;
                    attributes_.SetString("village:since", attributes_.GetString("village:since", "").Split('|')[0] + "|" + (api.World.Calendar.TotalHours - double.Parse(words[2]) * api.World.Calendar.HoursPerDay).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    attributes_.SetInt("village:orders", int.Parse(words[3]));
                    tell("lived");
                    return;
                }
                case "strike": // villager, creature. They hit it until it is dead. (#549)
                {
                    var (hits_, prey_) = (api.World.GetEntityById(long.Parse(words[1])), api.World.GetEntityById(long.Parse(words[2])));
                    var hit_ = hits_.GetType().GetMethods(All).First(m => m.Name == "Strike" && m.GetParameters() is { Length: 1 } takes && takes[0].ParameterType == typeof(Entity));
                    if (prey_.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>() is { } tough) tough.Health = .1f; // One blow is enough then.
                    hit_.Invoke(hits_, new object[] { prey_ });
                    tell(!prey_.Alive);
                    return;
                }
                case "hurt": // entity, how much, [entity or player who does it]
                    var by = words.Length > 3 ? guests.ContainsKey(words[3]) ? guests[words[3]].Player.Entity : api.World.GetEntityById(long.Parse(words[3])) : null;
                    tell(api.World.GetEntityById(long.Parse(words[1])).ReceiveDamage(new DamageSource { Source = by == null ? EnumDamageSource.Unknown : EnumDamageSource.Entity, SourceEntity = by, Type = EnumDamageType.BluntAttack },
                        float.Parse(words[2], System.Globalization.CultureInfo.InvariantCulture)));
                    return;
                case "heal": // [entity ...]. Everybody in the villages is well again, or only these.
                    foreach (var e in api.World.LoadedEntities.Values.Where(e => e.Alive && (words.Length > 1 ? words.Contains(e.EntityId.ToString()) : e.WatchedAttributes.HasAttribute("village:identity"))))
                        if (e.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>() is { } well) well.Health = well.MaxHealth;
                    tell("well");
                    return;
                case "there": // entity. Whether it is in the world, and where.
                    tell(api.World.GetEntityById(long.Parse(words[1])) is { } thing ? new { thing.Alive, thing.Pos.X, thing.Pos.Y, thing.Pos.Z, Health = thing.WatchedAttributes.GetTreeAttribute("health")?.GetFloat("currenthealth"), Pack = Pack(thing) } : null);
                    return;
                case "strange": // word. #707. Blocks and things that the game does not know, whoever carries this word in what is saved of them, and codes that begin with it.
                    System.Collections.Generic.IEnumerable<string> Texts(Vintagestory.API.Datastructures.ITreeAttribute tree) => tree.SelectMany(t => t.Value is Vintagestory.API.Datastructures.ITreeAttribute inner ? Texts(inner) : new[] { t.Key + "=" + t.Value?.GetValue() });
                    tell(new
                    {
                        Blocks = api.World.Blocks.Where(b => b?.Code != null && (b.IsMissing || b.Code.Domain == words[1])).Select(b => b.Code.ToString()).Take(20).ToArray(),
                        Items = api.World.Items.Where(i => i?.Code != null && (i.IsMissing || i.Code.Domain == words[1])).Select(i => i.Code.ToString()).Take(20).ToArray(),
                        Creatures = api.World.LoadedEntities.Values.Where(e => e.Code.Domain == words[1] || Texts(e.WatchedAttributes).Concat(Texts(e.Attributes)).Any(t => t.Contains(words[1]))).Select(e => e.Code + " " + e.GetName() + ": " + string.Join("; ", Texts(e.WatchedAttributes).Concat(Texts(e.Attributes)).Where(t => t.Contains(words[1])))).ToArray()
                    });
                    return;
                case "herd": // x,z reach. Every animal there: how tame it is, what it has eaten, and whether it will have young.
                    var (yard, about) = (Numbers(words[1]), double.Parse(words[2], System.Globalization.CultureInfo.InvariantCulture));
                    tell(api.World.LoadedEntities.Values.Where(e => e is EntityAgent and not EntityPlayer && e.Alive && !e.WatchedAttributes.HasAttribute("village:identity") && Math.Abs(e.Pos.X - yard[0]) <= about && Math.Abs(e.Pos.Z - yard[1]) <= about)
                        .Select(e => new { Id = e.EntityId, Code = e.Code.Path, e.Pos.X, e.Pos.Y, e.Pos.Z, Generation = e.WatchedAttributes.GetInt("generation"), Eaten = e.WatchedAttributes.GetTreeAttribute("hunger")?.GetFloat("saturation") ?? 0,
                            Pregnant = e.WatchedAttributes.GetTreeAttribute("multiply")?.GetBool("isPregnant") ?? false, Name = e.GetName(), With = e.WatchedAttributes.GetString("guardedName") }).ToArray());
                    return;
                case "still": // entity. It stays where it is until something scares it, and nobody pushes it aside, like one that stands in a corner.
                    var mind = api.World.GetEntityById(long.Parse(words[1])).GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>().TaskManager;
                    typeof(Vintagestory.GameContent.EntityBehaviorRepulseAgents).GetField("movable", All).SetValue(api.World.GetEntityById(long.Parse(words[1])).BHRepulseAgents, false);
                    mind.StopTasks();
                    foreach (var habit in mind.AllTasks.Where(h => h is not (Vintagestory.GameContent.AiTaskFleeEntity or Vintagestory.GameContent.AiTaskFleeEntityR)).ToArray()) mind.RemoveTask(habit);
                    tell(mind.AllTasks.Count);
                    return;
                case "hungry": // entity trough. Why it does not eat: what it does now, and each thing that the game asks before it goes to a trough.
                    var eater = api.World.GetEntityById(long.Parse(words[1]));
                    var trough = Numbers(words[2]);
                    var wants = eater.GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>().TaskManager;
                    var eats = wants.AllTasks.FirstOrDefault(h => h.GetType().Name.StartsWith("AiTaskSeekFoodAndEat"));
                    var source = api.World.BlockAccessor.GetBlockEntity(new BlockPos(trough[0], trough[1], trough[2])) as Vintagestory.GameContent.IAnimalFoodSource;
                    var diet = eats == null ? null : Of(eats, "Diet") as Vintagestory.GameContent.CreatureDiet;
                    tell(new
                    {
                        Now = wants.ActiveTasksBySlot.Where(h => h != null).Select(h => h.GetType().Name + ":" + ((Of(h, "animMeta") as AnimationMetaData)?.Code ?? "")).ToArray(),
                        Task = eats?.GetType().Name, Hours = api.World.Calendar.TotalHours, Until = eats == null ? null : Of(eats, "cooldownUntilTotalHours"), Ms = eats == null ? 0 : (long)Of(eats, "cooldownUntilMs") - api.World.ElapsedMilliseconds,
                        Looked = eats == null ? 0 : api.World.ElapsedMilliseconds - (long)Of(eats, "lastPOISearchTotalMs"), Diet = diet?.WeightedFoodTags?.Select(t => t.Code + " " + t.Weight).ToArray(),
                        Source = source?.GetType().Name, At = source?.Position?.ToString(), Suits = source != null && diet != null ? source.IsSuitableFor(eater, diet) : (bool?)null,
                        May = eats?.ShouldExecute(), Mood = eater.WatchedAttributes.GetTreeAttribute("multiply")?.ToString(),
                        Points = api.ModLoader.GetModSystem<Vintagestory.GameContent.POIRegistry>().GetNearestPoi(eater.Pos.XYZ, 48, p => p.Type == "food")?.Position?.ToString()
                    });
                    return;
                case "wanted": // What the villages ask other mods for, as those read it. (#815)
                    tell(api.ObjectCache.TryGetValue("kinandcraft.guild.commissions", out var asked) ? asked as IDictionary<string, int> : null);
                    return;
                case "asleep": // entity. Whether it sleeps.
                    tell(api.World.GetEntityById(long.Parse(words[1]))?.AnimManager.IsAnimationActive("sleep") == true);
                    return;
                case "about": // x,z how far. Every creature there, how far away it is, and whether people keep away from that place.
                    var (px, pz, reach) = (double.Parse(words[1].Split(',')[0]), double.Parse(words[1].Split(',')[1]), double.Parse(words[2]));
                    tell(api.World.LoadedEntities.Values.Where(e => e is EntityAgent && e.Alive && Math.Sqrt(Math.Pow(e.Pos.X - px, 2) + Math.Pow(e.Pos.Z - pz, 2)) <= reach)
                        .Select(e => new { Id = e.EntityId, Kind = e.Code.Path, Off = Math.Round(Math.Sqrt(Math.Pow(e.Pos.X - px, 2) + Math.Pow(e.Pos.Z - pz, 2))), Y = Math.Round(e.Pos.Y) }).OrderBy(e => e.Off).ToArray());
                    return;
                case "reads": // id times. #517. How often it breaks when a thread reads somebody, as the game does for players, while the mod adds to them.
                    var readOf = api.World.GetEntityById(long.Parse(words[1]));
                    var extra = new Nothing(readOf);
                    var adds = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Behaviours")).First(f => f != null).GetMethod("Add", All);
                    int Broken(Action change)
                    {
                        int over = 0, bad = 0;
                        var reader = new System.Threading.Thread(() =>
                        {
                            while (System.Threading.Volatile.Read(ref over) == 0)
                                try { foreach (var part in readOf.SidedProperties.Behaviors) System.Threading.Thread.SpinWait(20); }
                                catch (InvalidOperationException) { bad++; }
                        });
                        reader.Start();
                        for (int n = 0; n < int.Parse(words[2]); n++) change();
                        System.Threading.Volatile.Write(ref over, 1);
                        reader.Join();
                        readOf.RemoveBehavior(extra);
                        return bad;
                    }
                    int brokeBefore = Broken(() => { readOf.RemoveBehavior(extra); readOf.AddBehavior(extra); });
                    tell(new { Before = brokeBefore, Now = Broken(() => adds.Invoke(null, new object[] { readOf, extra, "trial" })) });
                    return;
                case "gone": // entity. It leaves the world.
                    api.World.GetEntityById(long.Parse(words[1]))?.Die(EnumDespawnReason.Removed);
                    tell("gone");
                    return;
                case "fell": // x,y,z x,y,z. No grown tree is left there.
                    var stems = new List<BlockPos>();
                    map.WalkBlocks(At(words[1]), At(words[2]), (block, bx, by, bz) => { if (block.Code?.Path is { } stem && (stem.StartsWith("log-grown-") || stem.StartsWith("leaves"))) stems.Add(new BlockPos(bx, by, bz, 0)); });
                    foreach (var stem in stems) map.SetBlock(0, stem);
                    tell(stems.Count);
                    return;
                case "barren": // x,y,z x,y,z. Nothing to eat grows there any more.
                    var eatable = new List<BlockPos>();
                    map.WalkBlocks(At(words[1]), At(words[2]), (block, bx, by, bz) => { if (block.Code?.Path is { } grows && System.Text.RegularExpressions.Regex.IsMatch(grows, "^(mushroom|fruitingbush|smallberrybush|bigberrybush|crop|beehive|skep|fruittree)")) eatable.Add(new BlockPos(bx, by, bz, 0)); });
                    foreach (var grown in eatable) map.SetBlock(0, grown);
                    tell(eatable.Count);
                    return;
                case "calm": // x,z how far [but these]. Nothing that people run from is there. Danger has trials of its own.
                    var hunters = api.World.LoadedEntities.Values.Where(e => e.Alive && !words.Skip(3).Contains(e.EntityId.ToString()) && System.Text.RegularExpressions.Regex.IsMatch(e.Code.Path, "^(wolf|bear|hyena|drifter|bowtorn|shiver|locust)") &&
                        Math.Abs(e.Pos.X - double.Parse(words[1].Split(',')[0])) <= double.Parse(words[2]) && Math.Abs(e.Pos.Z - double.Parse(words[1].Split(',')[1])) <= double.Parse(words[2])).ToArray();
                    foreach (var one_of_them in hunters) one_of_them.Die(EnumDespawnReason.Removed);
                    tell(hunters.Length);
                    return;
                case "closed": // on or off. #875. Whether a trade may want a closed workshop out of the pattern book.
                    AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.ClosedShop")).First(f => f != null).GetField("On", All).SetValue(null, words[1] == "on");
                    tell(words[1]);
                    return;
                case "only": // duty. From now on everybody in a new camp has this trade, except for the first two.
                    var listed = (Array)AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Arrivals")).First(f => f != null).GetField("trades", All).GetValue(null);
                    var picked = listed.Cast<object>().First(t => (string)t.GetType().GetField("Item1").GetValue(t) == words[1]);
                    for (int i = 2; i < listed.Length; i++) listed.SetValue(picked, i);
                    tell(listed.Length - 2);
                    return;
                case "fallen": // x,y,z x,y,z. What lies on the ground there.
                    var (least, most) = (At(words[1]), At(words[2]));
                    tell(api.World.LoadedEntities.Values.OfType<EntityItem>().Where(e => e.Alive && e.Itemstack != null && e.Pos.X >= least.X && e.Pos.X <= most.X && e.Pos.Z >= least.Z && e.Pos.Z <= most.Z)
                        .GroupBy(e => e.Itemstack.Collectible.Code.Path).ToDictionary(g => g.Key, g => g.Sum(e => e.Itemstack.StackSize)));
                    return;
                case "people":
                    tell(api.World.LoadedEntities.Values.Where(e => e.Alive && e.WatchedAttributes.HasAttribute("village:identity")).Select(e => new
                    {
                        Id = e.EntityId.ToString(), Kind = e.Code.Path, Name = e.GetName(), Notice = e.WatchedAttributes.GetString("village:notice"), Village = e.WatchedAttributes.GetString("village:village"), Home = e.WatchedAttributes.GetString("village:home"), Who = e.WatchedAttributes.GetString("village:identity") + " " + e.WatchedAttributes.GetString("village:traits"), X = e.Pos.X, Y = e.Pos.Y, Z = e.Pos.Z,
                        Now = new[] { "activity", "job", "result", "lacking", "builderProblem", "energy", "goal", "sheet", "trade", "story", "watched", "family", "needs", "helped", "duty", "hungry", "timetable" }.ToDictionary(k => k, k => e.WatchedAttributes["village:" + k]?.GetValue()?.ToString()),
                        Light = e.LightHsv?[2] ?? 0, Pack = Pack(e) // #687. The game of a player asks for it all the time.
                    }).ToArray());
                    return;
                case "tally": // x,y,z x,y,z. How many there are of each block.
                    var (from, to) = (At(words[1]), At(words[2]));
                    var found = new SortedDictionary<string, int>();
                    map.WalkBlocks(from, to, (block, _, _, _) => { if (block.Id != 0) found[block.Code.Path] = found.GetValueOrDefault(block.Code.Path) + 1; });
                    tell(found);
                    return;
                case "find": // x,y,z x,y,z code. Where the blocks are that start with this code.
                    var spots = new System.Collections.Generic.List<string>();
                    map.WalkBlocks(At(words[1]), At(words[2]), (block, bx, by, bz) => { if (block.Id != 0 && block.Code.Path.StartsWith(words[3])) spots.Add($"{bx},{by},{bz}"); });
                    tell(spots);
                    return;
                case "cells": // x,y,z x,y,z [pattern]. What stands in each place, or only the blocks whose code begins like this.
                    var only = words.Length > 3 ? new System.Text.RegularExpressions.Regex("^(" + words[3] + ")") : null;
                    var wantedBlocks = only == null ? null : api.World.Blocks.Where(b => b?.Code != null && only.IsMatch(b.Code.Path)).Select(b => b.Id).ToHashSet();
                    var placed = new SortedDictionary<string, string>();
                    map.WalkBlocks(At(words[1]), At(words[2]), (block, bx, by, bz) => { if (block.Id != 0 && wantedBlocks?.Contains(block.Id) != false) placed[$"{bx},{by},{bz}"] = block.Code.Path; });
                    tell(placed);
                    return;
                case "set": // code x,y,z x,y,z. This block everywhere there, or air. Water goes where water belongs.
                    var filling = api.World.GetBlock(new AssetLocation(words[1]));
                    var (fillFrom, fillTo) = (At(words[2]), At(words[3]));
                    for (int sx = fillFrom.X; sx <= fillTo.X; sx++)
                        for (int sy = fillFrom.Y; sy <= fillTo.Y; sy++)
                            for (int sz = fillFrom.Z; sz <= fillTo.Z; sz++)
                            {
                                var cell = new BlockPos(sx, sy, sz, 0);
                                bool flows = filling.IsLiquid() || filling.ForFluidsLayer; // Ice lies where the water was.
                                map.SetBlock(flows ? 0 : filling.Id, cell);
                                map.SetBlock(flows ? filling.Id : 0, cell, BlockLayersAccess.Fluid);
                            }
                    tell(filling.Id);
                    return;
                case "jam": // x,y,z. #670. Two stand side by side against the shut door there, and want to go through. Who they are, and where they want to go. The same two each time, and they begin no new work. While one of them is still at work it says so.
                {
                    var shut = At(words[1]); var mod = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Resident") != null); var kin_ = mod.GetType("VillageSample.Resident");
                    var footing = kin_.GetMethods(All).First(m => m.Name == "Footing" && m.IsStatic);
                    bool Stands(BlockPos p) => (bool)footing.Invoke(null, new object[] { map, p });
                    var panel = (map.GetBlock(shut).GetCollisionBoxes(map, shut) ?? Array.Empty<Cuboidf>()).First(); bool z_ = panel.XSize > panel.ZSize;
                    double middle_ = z_ ? (panel.Z1 + panel.Z2) / 2 : (panel.X1 + panel.X2) / 2;
                    var way_ = z_ ? (middle_ < .5 ? BlockFacing.SOUTH : BlockFacing.NORTH) : middle_ < .5 ? BlockFacing.EAST : BlockFacing.WEST; // They come from the side where the shut door is.
                    var goal = Enumerable.Range(1, 6).Select(n => shut.AddCopy(way_, n)).TakeWhile(Stands).LastOrDefault();
                    if (goal == null) { tell($"no room at {words[1]}: {way_.Code}"); return; }
                    object Holds_(object of, string name) => kin_.GetField(name, All) is { } field ? field.GetValue(of) : kin_.GetProperty(name, All).GetValue(of);
                    var free_ = api.World.LoadedEntities.Values.Where(e => e.GetType() == kin_ && e.Alive && e.WatchedAttributes.GetString("village:job") != "guard" && e.Pos.DistanceTo(shut.ToVec3d()) < 90).OrderBy(e => e.EntityId).Take(2).ToArray();
                    foreach (var held_ in free_) kin_.GetField("nextLook", All).SetValue(held_, api.World.ElapsedMilliseconds + 60000);
                    if (free_.Length < 2 || free_.Any(e => Holds_(e, "action") != null || Holds_(e, "MountedOn") != null)) { tell("busy: " + string.Join(", ", free_.Select(e => e.GetName() + " " + e.WatchedAttributes.GetString("village:activity")))); return; }
                    // There may be a step or a path in front of it.
                    var height_ = kin_.GetMethods(All).First(m => m.Name == "Level" && m.ReturnType == typeof(float) && m.GetParameters() is { Length: 1 } only_ && only_[0].ParameterType == typeof(BlockPos));
                    float ground_ = new[] { 0, -1, 1 }.Select(n => (float)height_.Invoke(height_.IsStatic ? null : free_[0], new object[] { shut.AddCopy(way_.Opposite).Add(0, n, 0) })).Append(float.NaN).FirstOrDefault(n => !float.IsNaN(n), float.NaN);
                    if (float.IsNaN(ground_)) { tell($"no room at {words[1]}: {way_.Code}, nobody can stand in front of it"); return; }
                    int k_ = 0;
                    foreach (var somebody_ in free_)
                    {
                        double aside_ = k_++ == 0 ? .21 : .62, near_ = -.009 * (way_.Normali.X + way_.Normali.Z) + (way_.Normali.X + way_.Normali.Z < 0 ? 1 : 0);
                        kin_.GetMethod("StopAmbient", All).Invoke(somebody_, null);
                        somebody_.TeleportToDouble(shut.X + (z_ ? aside_ : near_), ground_, shut.Z + (z_ ? near_ : aside_), () => { });
                        var service = Holds_(somebody_, "OurVillage"); var route_ = Activator.CreateInstance(kin_.GetNestedType("PassageRoute", All), true);
                        route_.GetType().GetField("Site", All).SetValue(route_, goal);
                        kin_.GetField("ambientOwner", All).SetValue(somebody_, service.GetType().GetMethods(All).First(m => m.Name == "ResolveOwner" && m.GetParameters().Length == 0).Invoke(service, null));
                        kin_.GetField("ambientLabel", All).SetValue(somebody_, "Trying the door");
                        kin_.GetField("ambientRoute", All).SetValue(somebody_, route_);
                        kin_.GetField("ambientMoving", All).SetValue(somebody_, true);
                    }
                    // Whoever has an order does not step aside when somebody asks, and it is about those. So for 20 seconds none of the two asks.
                    long asks_ = 0, until_ = api.World.ElapsedMilliseconds + 20000;
                    void Silent_()
                    {
                        foreach (var both_ in free_) kin_.GetField("askedForRoom", All).SetValue(both_, api.World.ElapsedMilliseconds);
                        if (api.World.ElapsedMilliseconds > until_) api.Event.UnregisterGameTickListener(asks_);
                    }
                    Silent_(); asks_ = api.Event.RegisterGameTickListener(_ => Silent_(), 100);
                    tell(new { Who = free_.Select(e => e.EntityId.ToString()), Goal = new[] { goal.X, goal.Y, goal.Z }, Way = way_.Code });
                    return;
                }
                case "windows": // x,z. #661. The windows of the community around that place that are closed with its wall.
                {
                    var all_ = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Villages")).First(f => f != null);
                    var near_ = words[1].Split(',').Select(int.Parse).ToArray();
                    int Away(object v, string axis, int from) => v.GetType().GetProperty("Centre", All).GetValue(v) is var c ? Math.Abs((int)c.GetType().GetProperty(axis, All).GetValue(c) - from) : 0;
                    object Reads_(object v) => v.GetType().GetMethod("Read", All, Type.EmptyTypes).Invoke(v, null);
                    var ours_ = ((System.Collections.IEnumerable)all_.GetField("all", All).GetValue(all_.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api })))
                        .Cast<object>().Where(v => Reads_(v) != null).OrderBy(v => Away(Reads_(v), "X", near_[0]) + Away(Reads_(v), "Z", near_[1])).First();
                    tell(((System.Collections.IEnumerable)ours_.GetType().GetProperty("Shut", All).GetValue(ours_)).Cast<object>().Select(w => string.Join(",", new[] { "X", "Y", "Z" }.Select(n => w.GetType().GetProperty(n, All).GetValue(w)))).ToArray());
                    return;
                }
                case "doorway": // x,y,z. A door on the ground there, if there is room for one.
                    var sill = At(words[1]);
                    bool room = map.GetBlock(sill.DownCopy()).SideSolid.All && map.GetBlock(sill).Replaceable >= 6000 && map.GetBlock(sill.UpCopy()).Replaceable >= 6000;
                    if (room) map.SetBlock(api.World.GetBlock(new AssetLocation("door-solid-oak")).Id, sill, new ItemStack(api.World.GetBlock(new AssetLocation("door-solid-oak"))));
                    tell(room);
                    return;
                case "claims":
                    tell(api.World.Claims.All.Select(c => $"{c.LastKnownOwnerName}: {string.Join("; ", c.Areas.Select(a => $"{a.X1},{a.Y1},{a.Z1} {a.X2},{a.Y2},{a.Z2}"))}").ToArray());
                    return;
                case "chest": // x,y,z
                    tell(((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory.Where(s => !s.Empty).GroupBy(s => s.Itemstack.Collectible.Code.Path).ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize)));
                    return;
                case "holds": // x,y,z. What is in the buckets and bowls of this chest, and how many litres of it.
                    tell(((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory.Where(s => s.Itemstack?.Block is Vintagestory.GameContent.BlockLiquidContainerBase).Select(s => (Vessel: (Vintagestory.GameContent.BlockLiquidContainerBase)s.Itemstack.Block, s.Itemstack))
                        .Where(s => s.Vessel.GetContent(s.Itemstack) != null).Select(s => new { In = s.Itemstack.Collectible.Code.Path, What = s.Vessel.GetContent(s.Itemstack).Collectible.Code.Path, Litres = s.Vessel.GetCurrentLitres(s.Itemstack) }).ToArray());
                    return;
                case "dig": // x,y,z x,y,z. Beds, as after a hoe.
                    var (digFrom, digTo) = (At(words[1]), At(words[2]));
                    var (turned, field) = (api.World.GetBlock(new AssetLocation("soil-medium-none")), api.World.GetBlock(new AssetLocation("farmland-dry-medium")));
                    for (int digX = digFrom.X; digX <= digTo.X; digX++)
                        for (int digZ = digFrom.Z; digZ <= digTo.Z; digZ++)
                        {
                            var bedAt = new BlockPos(digX, digFrom.Y, digZ, 0);
                            map.SetBlock(field.Id, bedAt);
                            (map.GetBlockEntity(bedAt) as Vintagestory.GameContent.BlockEntityFarmland)?.OnCreatedFromSoil(turned, null);
                            map.SetBlock(0, bedAt.UpCopy());
                        }
                    tell("dug");
                    return;
                case "ripen": // x,y,z x,y,z [yes|no|hours]. Every berry bush there is ripe now, or none is. Which ones are, or how long it takes until the next change of each.
                    var (bushFrom, bushTo, bushes) = (At(words[1]), At(words[2]), new List<string>());
                    for (int ripeX = bushFrom.X; ripeX <= bushTo.X; ripeX++)
                        for (int ripeY = bushFrom.Y; ripeY <= bushTo.Y; ripeY++)
                            for (int ripeZ = bushFrom.Z; ripeZ <= bushTo.Z; ripeZ++)
                                if (map.GetBlockEntity(new BlockPos(ripeX, ripeY, ripeZ, 0))?.GetBehavior<Vintagestory.GameContent.BEBehaviorFruitingBush>() is { } bush)
                                {
                                    if (words.Length > 3 && words[3] is "no" or "yes") { bush.BState.Growthstate = words[3] == "yes" ? Vintagestory.GameContent.EnumFruitingBushGrowthState.Ripe : Vintagestory.GameContent.EnumFruitingBushGrowthState.Mature; bush.BState.TransitionHoursLeft = 2000; }
                                    if (words.Length > 3 && words[3] == "hours") bushes.Add($"{ripeX},{ripeY},{ripeZ} {bush.BState.TransitionHoursLeft:0}");
                                    else if (bush.BState.Growthstate == Vintagestory.GameContent.EnumFruitingBushGrowthState.Ripe) bushes.Add($"{ripeX},{ripeY},{ripeZ}");
                                }
                    tell(bushes);
                    return;
                case "fed": // [level]. How everybody in the villages is fed, from 0 to 100, and in which hour they ate last. With a level they are like that now.
                    var eaters = api.World.LoadedEntities.Values.Where(e => e.Alive && e.WatchedAttributes.HasAttribute("village:identity") && e.Code.Path.StartsWith("resident")).ToArray();
                    if (words.Length > 1) foreach (var e in eaters) { e.Attributes.SetDouble("village:fed", double.Parse(words[1])); e.Attributes.SetDouble("village:ate", -1000); }
                    tell(eaters.ToDictionary(e => e.GetName(), e => new { Fed = Math.Round(e.Attributes.GetDouble("village:fed", 100), 1), Ate = Math.Round(e.Attributes.GetDouble("village:ate", -1), 2), Says = e.WatchedAttributes.GetString("village:hungry") }));
                    return;
                case "fill": // x,y,z code:count[:what is left of the tool] ... Things (mod=code for one of another mod) for the free places of a chest.
                    foreach (var (stuffCode, howMany, sharp) in words.Skip(2).Select(w => w.Split(':')).Select(w => (new AssetLocation(w[0].Replace("=", ":")), int.Parse(w[1]), w.Length > 2 ? int.Parse(w[2]) : 0)))
                    {
                        var freeSlot = ((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory.First(s => s.Empty);
                        freeSlot.Itemstack = api.World.GetItem(stuffCode) is { } stuff ? new ItemStack(stuff, howMany) : new ItemStack(api.World.GetBlock(stuffCode), howMany);
                        if (sharp > 0) freeSlot.Itemstack.Attributes.SetInt("durability", sharp);
                        freeSlot.MarkDirty();
                    }
                    tell("filled");
                    return;
                case "rests": // The mods that are switched off, as they hear it themselves, and how many recipes of the ropes are left.
                    tell(new { Early = early, Note = Resting(api), World = api.World.Config.GetString("villagersOff"),
                        Recipes = api.World.GridRecipes.Count(r => r.Enabled && r.Output?.Code?.Domain == "villagetestropes") });
                    return;
                case "hammering": // What comes of the blows that the mod has thought of, on an anvil of the game, for each shape of copper out of one ingot.
                    var shaped = new SortedDictionary<string, string>();
                    var copperBar = new ItemStack(api.World.GetItem(new AssetLocation("game:ingot-copper")));
                    foreach (var recipe in ((Vintagestory.GameContent.ItemIngot)copperBar.Item).GetMatchingRecipes(copperBar).Where(r => r.Voxels.Cast<bool>().Count(v => v) <= 42))
                    {
                        var onAnvil = new Vintagestory.GameContent.BlockEntityAnvil();
                        Vintagestory.GameContent.ItemIngot.CreateVoxelsFromIngot(api, ref onAnvil.Voxels);
                        var planner = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("VillageSample.Hammering")).Last(t => t != null);
                        var blows = ((System.Collections.IEnumerable)planner.GetMethod("Plan", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] { onAnvil.Voxels, recipe.Voxels }))?.Cast<object>().ToArray();
                        foreach (var stroke in blows ?? Array.Empty<object>())
                        {
                            int Number(string what) => (int)stroke.GetType().GetProperty(what).GetValue(stroke);
                            var hitAt = new Vec3i(Number("X"), Number("Y"), Number("Z"));
                            if (Number("East") == 0 && Number("South") == 0) onAnvil.OnSplit(hitAt); else onAnvil.OnUpset(hitAt, BlockFacing.HORIZONTALS.First(f => f.Normali.X == Number("East") && f.Normali.Z == Number("South")));
                        }
                        shaped[recipe.Output.ResolvedItemstack.Collectible.Code.Path + (shaped.ContainsKey(recipe.Output.ResolvedItemstack.Collectible.Code.Path) ? "+" + shaped.Count : "")] = blows == null ? "no way" :
                            recipe.Voxels.Cast<bool>().SequenceEqual(onAnvil.Voxels.Cast<byte>().Select(v => v == 1)) ? $"ok, {blows.Length} blows" : "another shape";
                    }
                    tell(shaped);
                    return;
                case "wear": // x,y,z code. What is left of each tool of this kind in a chest.
                    tell(((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory.Where(s => !s.Empty && s.Itemstack.Collectible.Code.Path.StartsWith(words[2])).Select(s => s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)).ToArray());
                    return;
                case "mark": // x,y,z code name number. The mod of these things has written this number on them. How many of them there are.
                    var marked = 0;
                    foreach (var slot in ((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory.Where(s => s.Itemstack?.Collectible.Code.Path.StartsWith(words[2]) == true))
                    {
                        slot.Itemstack.Attributes.SetDouble(words[3], double.Parse(words[4], System.Globalization.CultureInfo.InvariantCulture));
                        slot.MarkDirty();
                        marked += slot.StackSize;
                    }
                    tell(marked);
                    return;
                case "awake": // id [hours]. How long somebody has not slept.
                    var tired = api.World.GetEntityById(long.Parse(words[1])).Attributes;
                    if (words.Length > 2) tired.SetDouble("village:awake", double.Parse(words[2], System.Globalization.CultureInfo.InvariantCulture));
                    tell(tired.GetDouble("village:awake"));
                    return;
                case "call": // duty x,z. Somebody with this trade comes to the village around this place, as if it was their turn.
                {
                    var kinds = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Villages")).First(f => f != null);
                    var aimed = words[2].Split(',').Select(int.Parse).ToArray();
                    int Off(object v, string axis, int from) => v.GetType().GetProperty("Centre", All).GetValue(v) is var c ? Math.Abs((int)c.GetType().GetProperty(axis, All).GetValue(c) - from) : 0;
                    object Reads(object v) => v.GetType().GetMethod("Read", All, Type.EmptyTypes).Invoke(v, null);
                    var village = ((System.Collections.IEnumerable)kinds.GetField("all", All).GetValue(kinds.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api })))
                        .Cast<object>().Where(v => Reads(v) != null).OrderBy(v => Off(Reads(v), "X", aimed[0]) + Off(Reads(v), "Z", aimed[1])).First();
                    var arrive = village.GetType().GetMethods(All).First(m => m.Name == "Arrive");
                    var given = new[] { Reads(village), words[1] }.Concat(arrive.GetParameters().Skip(2).Select(p => p.DefaultValue)).ToArray();
                    tell((arrive.Invoke(village, given) as Entity)?.GetName());
                    return;
                }
                case "style": // #689. name. From now on the houses that people make of what the land gives are all of this style.
                {
                    var lib = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Villages")).First(f => f != null); int changed = 0;
                    foreach (var v in (System.Collections.IEnumerable)lib.GetField("all", All).GetValue(lib.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api })))
                    {
                        var books = v.GetType().GetMethod("ModuleBooks", All, Type.EmptyTypes).Invoke(v, null); var read = books.GetType().GetProperty("Result").GetValue(books);
                        foreach (var style in (Array)read.GetType().GetProperty("Styles", All).GetValue(read))
                            if (style.GetType().GetField("Land", All) is var land && (bool)land.GetValue(style) && (string)style.GetType().GetField("Name", All).GetValue(style) != words[1]) { land.SetValue(style, false); changed++; }
                    }
                    tell(changed);
                    return;
                }
                case "trade": // id name. As if they had learned that.
                    api.World.GetEntityById(long.Parse(words[1])).WatchedAttributes.SetString("village:trade", words[2]);
                    tell("set");
                    return;
                case "bedtime": // id hour. As if whoever manages the village had set it.
                    api.World.GetEntityById(long.Parse(words[1])).WatchedAttributes.SetString("village:bedtime", words[2]);
                    tell("set");
                    return;
                case "timetable": // id hours. As if whoever manages the village had painted it (#546). Without hours: what it is now.
                    var day_ = api.World.GetEntityById(long.Parse(words[1])).WatchedAttributes;
                    if (words.Length > 2) day_.SetString("village:timetable", words[2] == "-" ? "" : words[2]);
                    tell(day_.GetString("village:timetable", ""));
                    return;
                case "estate": // name id json. What the page with the map of the land asks for, for the community of that person, and all that it gets. (VILLAGE PLAN)
                {
                    var of_ = api.World.GetEntityById(long.Parse(words[2])); var home_ = of_.GetType().GetProperty("OurVillage", All).GetValue(of_);
                    string asks_ = line[words.Take(3).Sum(w => w.Length + 1)..];
                    var ask_ = JsonSerializer.Deserialize(asks_, home_.GetType().Assembly.GetType("VillageSample.LandAsk"));
                    var took_ = System.Diagnostics.Stopwatch.StartNew();
                    var said_ = home_.GetType().GetMethods(All).First(m => m.Name == "Survey" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == ask_.GetType()).Invoke(home_, new object[] { guests[words[1]].Player, ask_ });
                    tell(new { Took = took_.Elapsed.TotalMilliseconds, Reply = JsonSerializer.SerializeToElement(said_, said_.GetType()) });
                    return;
                }
                case "shelves": // id. What lies in the shared chests of the community of that person, by kind, and which other things of the game have no kind of their own.
                {
                    var of_ = api.World.GetEntityById(long.Parse(words[1])); var home_ = of_.GetType().GetProperty("OurVillage", All).GetValue(of_); var type_ = home_.GetType();
                    var shelved_ = type_.GetMethods(All).First(m => m.Name == "Shelved" && m.GetParameters().Length == 2); var kind_ = type_.GetMethods(All).First(m => m.Name == "KindOf" && m.GetParameters()[0].ParameterType == typeof(CollectibleObject));
                    var piles_ = ((System.Collections.IEnumerable)type_.GetProperty("Piles", All).GetValue(home_)).Cast<object>().Select(p => (dynamic)new { X = (int)p.GetType().GetProperty("X", All).GetValue(p), Y = (int)p.GetType().GetProperty("Y", All).GetValue(p), Z = (int)p.GetType().GetProperty("Z", All).GetValue(p) }).ToArray();
                    var chests_ = piles_.Select(p => { var box = map.GetBlockEntity(new BlockPos((int)p.X, (int)p.Y, (int)p.Z, 0)) as IBlockEntityContainer; var one = box == null ? null : shelved_.Invoke(home_, new object[] { box.Inventory, 0 });
                        return one == null ? null : new { At = $"{p.X},{p.Y},{p.Z}", Kinds = one.GetType().GetProperty("Kinds", All).GetValue(one), Leads = one.GetType().GetProperty("Leads", All).GetValue(one), Empty = one.GetType().GetProperty("Empty", All).GetValue(one) }; }).Where(c => c != null).ToArray();
                    var things_ = api.World.Collectibles.Where(c => c?.Code != null && !c.IsMissing && c.CreativeInventoryTabs?.Length > 0).GroupBy(c => (string)kind_.Invoke(home_, new object[] { c })).ToDictionary(g => g.Key, g => g.GroupBy(c => c.Code.FirstCodePart()).OrderByDescending(n => n.Count()).Select(n => n.Key + " " + n.Count()).ToArray());
                    tell(new { Chests = chests_, Things = things_ });
                    return;
                }
                case "openworks": // id. What is to be built in the village of that person, in the order in which they work on it, and who has no roof. (#892)
                {
                    var town = api.World.GetEntityById(long.Parse(words[1])) is { } one_ ? one_.GetType().GetProperty("OurVillage", All).GetValue(one_) : null; var kind_ = town.GetType();
                    object Ask_(string name, params object[] with) => kind_.GetMethods(All).First(m => m.Name == name && m.GetParameters() is var takes && takes.Length == with.Length && takes.Zip(with).All(p => p.Second == null || p.First.ParameterType.IsInstanceOfType(p.Second))).Invoke(town, with);
                    var record = Ask_("Read"); object Part_(object from, string name) => from.GetType().GetProperty(name, All).GetValue(from);
                    tell(new
                    {
                        Open = ((System.Collections.IEnumerable)Ask_("Open", record)).Cast<object>().Select(b => new { Id = Part_(b, "Id"), Plan = Part_(b, "Plan"), Asked = Part_(b, "Asked"), By = Part_(b, "Person") }).ToArray(),
                        Roofless = ((System.Collections.IEnumerable)Ask_("Members", record)).Cast<object>().Select(g => Part_(g, "Terms")).Where(t => !(bool)Ask_("Indoors", Part_(t, "Bed"))).Select(t => Part_(t, "Person")).ToArray()
                    });
                    return;
                }
                case "manages": // name id. From now on this player helps to manage the village of that person.
                {
                    var whose = api.World.GetEntityById(long.Parse(words[2])); var helper = guests[words[1]].Player;
                    var where_ = whose.GetType().GetProperty("OurVillage", All).GetValue(whose); var book = where_.GetType().GetMethods(All).First(m => m.Name == "Read" && m.GetParameters().Length == 0).Invoke(where_, null);
                    var one_ = book.GetType().Assembly.GetType("VillageSample.Helper"); var all_ = Array.CreateInstance(one_, 1);
                    all_.SetValue(one_.GetConstructors(All).First(c => c.GetParameters().Length == 2).Invoke(new object[] { helper.PlayerUID, helper.PlayerName }), 0);
                    where_.GetType().GetMethods(All).First(m => m.Name == "Store" && m.GetParameters().Length == 2).Invoke(where_, new[] { book, book.GetType().GetMethods(All).First(m => m.Name == "Helped").Invoke(book, new object[] { all_ }) });
                    // Whoever asked before has made it remember the ranks of that moment.
                    if (where_.GetType().GetField("charter", All) is { } ranks_) ranks_.SetValue(where_, Activator.CreateInstance(ranks_.FieldType));
                    tell("manages");
                    return;
                }
                case "wallstock": // #726. Supplied trial only. Repack the two fixture inputs, reserving delivery space.
                {
                    var box_ = ((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory;
                    var logs_ = api.World.GetBlock(new AssetLocation("game:log-placed-birch-ud"));
                    var grass_ = api.World.GetItem(new AssetLocation("game:drygrass"));
                    if (logs_ == null || grass_ == null) throw new Exception("Missing fixture inputs");
                    var room_ = box_.Where(q => q.Empty || q.Itemstack.Block == logs_ || q.Itemstack.Item == grass_).ToArray();
                    var resize_ = words.Length == 3 && words[2] == "setup";
                    var stacks_ = new List<ItemStack>();
                    foreach (var (supply_, amount_) in new[] { ((CollectibleObject)logs_, 64), (grass_, 128) })
                    {
                        if (supply_.MaxStackSize <= 0) throw new Exception("No stack size for " + supply_.Code);
                        // Only the initial conversion of legacy test stock may reduce the amount.
                        int held_ = room_.Where(q => !q.Empty && q.Itemstack.Collectible == supply_).Sum(q => q.Itemstack.StackSize);
                        for (int left_ = resize_ ? amount_ : Math.Max(amount_, held_); left_ > 0; left_ -= supply_.MaxStackSize)
                        {
                            int size_ = Math.Min(left_, supply_.MaxStackSize);
                            stacks_.Add(supply_ is Block block_ ? new ItemStack(block_, size_) : new ItemStack(grass_, size_));
                        }
                    }
                    if (room_.Length < stacks_.Count + 3) throw new Exception("No room for the gatehouse fixture and three deliveries");
                    for (int i_ = 0; i_ < room_.Length; i_++)
                    {
                        room_[i_].Itemstack = stacks_.ElementAtOrDefault(i_);
                        room_[i_].MarkDirty();
                    }
                    tell(new { Free = box_.Count(q => q.Empty), Logs = logs_.MaxStackSize, Grass = grass_.MaxStackSize });
                    return;
                }
                case "stuff": // x,y,z free code:count. As many of these as leave so many places free.
                    var stuffed = ((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory;
                    var (padCode, padCount) = (new AssetLocation(words[3].Split(':')[0]), int.Parse(words[3].Split(':')[1]));
                    foreach (var gap in stuffed.Where(s => s.Empty).Skip(int.Parse(words[2])).ToArray())
                    {
                        gap.Itemstack = api.World.GetItem(padCode) is { } pad ? new ItemStack(pad, padCount) : new ItemStack(api.World.GetBlock(padCode), padCount);
                        gap.MarkDirty();
                    }
                    tell(stuffed.Count(s => s.Empty));
                    return;
                case "pack": // id code:count ... Things for the free places in somebody's pack.
                    var bearer = api.World.GetEntityById(long.Parse(words[1]));
                    var carrier = bearer.GetType().GetMethod("Carrier", All).Invoke(bearer, null);
                    var pockets = (InventoryBase)carrier.GetType().GetProperty("Inventory").GetValue(carrier);
                    foreach (var (thingCode, thingCount) in words.Skip(2).Select(w => w.Split(':')).Select(w => (new AssetLocation(w[0]), int.Parse(w[1]))))
                        pockets.First(s => s.Empty).Itemstack = api.World.GetItem(thingCode) is { } carried ? new ItemStack(carried, thingCount) : new ItemStack(api.World.GetBlock(thingCode), thingCount);
                    carrier.GetType().GetMethod("storeInv").Invoke(carrier, null);
                    tell(Pack(bearer));
                    return;
                case "chests": // x,y,z x,y,z. What lies in all of them there.
                    var (low, high) = (At(words[1]), At(words[2]));
                    var lies = new SortedDictionary<string, int>();
                    for (int cx = low.X / 32; cx <= high.X / 32; cx++) for (int cy = low.Y / 32; cy <= high.Y / 32; cy++) for (int cz = low.Z / 32; cz <= high.Z / 32; cz++)
                        foreach (var box in api.World.BlockAccessor.GetChunk(cx, cy, cz)?.BlockEntities.Values.OfType<IBlockEntityContainer>() ?? Array.Empty<IBlockEntityContainer>())
                            foreach (var full in box.Inventory.Where(s => !s.Empty)) lies[full.Itemstack.Collectible.Code.Path] = lies.GetValueOrDefault(full.Itemstack.Collectible.Code.Path) + full.StackSize;
                    tell(lies);
                    return;
                case "take": // x,y,z code. All that starts with this code, out of a chest.
                    var taken = 0;
                    foreach (var slot in ((IBlockEntityContainer)map.GetBlockEntity(At(words[1]))).Inventory.Where(s => s.Itemstack?.Collectible.Code.Path.StartsWith(words[2]) == true))
                    {
                        taken += slot.StackSize;
                        slot.Itemstack = null;
                        slot.MarkDirty();
                    }
                    map.GetBlockEntity(At(words[1])).MarkDirty(true);
                    tell(taken);
                    return;
                case "rights": // name x,y,z. What the founder may do there, as the village sees it.
                    var known = (IPlayer)AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Founder")).First(f => f != null).GetMethod("Of", All).Invoke(null, new object[] { api.World, "trial-" + words[1].ToLowerInvariant(), 0 });
                    tell(new { Plays = api.World.AllOnlinePlayers.Contains(known), Mode = known.WorldData.CurrentGameMode.ToString(), Alive = known.Entity.Alive, Role = known.Role?.Code,
                        Use = api.World.Claims.TestAccess(known, At(words[2]), EnumBlockAccessFlags.Use).ToString(), Build = api.World.Claims.TestAccess(known, At(words[2]), EnumBlockAccessFlags.BuildOrBreak).ToString() });
                    return;
                case "refuse": // The last one who moves into a camp finds no bed, once. Says who that was, as soon as it has happened.
                    tell(noBed ?? "");
                    if (refusing) return;
                    refusing = true;
                    long looks = 0;
                    object where = null;
                    BlockPos lid = null;
                    looks = api.Event.RegisterGameTickListener(_ =>
                    {
                        object Get(object of, string name) => of.GetType().GetProperty(name, All)?.GetValue(of) ?? of.GetType().GetField(name, All)?.GetValue(of);
                        var kinds = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Villages")).First(f => f != null);
                        var every = (System.Collections.IEnumerable)kinds.GetField("all", All).GetValue(kinds.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }));
                        if (where != null)
                        {
                            if (((System.Collections.Generic.HashSet<string>)Get(where, "admitting")).Count > 0) return;
                            api.World.BlockAccessor.SetBlock(0, lid);
                            api.Event.UnregisterGameTickListener(looks);
                            return;
                        }
                        foreach (var v in every)
                        {
                            if (((System.Collections.Generic.HashSet<string>)Get(v, "admitting")).Count == 0 || v.GetType().GetMethod("Read", All, Type.EmptyTypes).Invoke(v, null) is not { } read) continue;
                            var terms = ((System.Collections.IEnumerable)Get(read, "History")).Cast<object>().Where(g => (bool)Get(g, "AwaitingReceipt") && !(bool)Get(g, "Released")).Select(g => Get(g, "Terms")).FirstOrDefault();
                            if (terms == null || ((System.Collections.IEnumerable)Get(Get(v, "Coming"), "Waiting")).Cast<object>().Any(g => (string)Get(g, "Person") != (string)Get(terms, "Person"))) continue;
                            var bed = Get(terms, "Bed");
                            (where, lid, noBed) = (v, new BlockPos((int)Get(bed, "X"), (int)Get(bed, "Y") + 1, (int)Get(bed, "Z"), (int)Get(bed, "Dimension")), (string)Get(terms, "Person"));
                            api.World.BlockAccessor.SetBlock(api.World.GetBlock(new AssetLocation("game:rock-granite")).Id, lid);
                            return;
                        }
                    }, 20);
                    return;
                case "steps": // #439. How many cells the paths of each village have, and how often somebody stepped on those that they use most.
                case "homes": // #453. In each village the house of every bed, and the couples.
                case "wed": // id id [hours], a woman and a man. They are a couple from now on, and in so many hours they have a child.
                {
                    var all = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Villages")).First(f => f != null);
                    var places = ((System.Collections.IEnumerable)all.GetField("all", All).GetValue(all.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }))).Cast<object>()
                        .Where(v => v.GetType().GetMethod("Read", All, Type.EmptyTypes).Invoke(v, null) != null).ToArray();
                    object Now(object v) => v.GetType().GetMethod("Read", All, Type.EmptyTypes).Invoke(v, null);
                    string Text(object site) => string.Join(",", new[] { "X", "Y", "Z" }.Select(n => site.GetType().GetProperty(n, All).GetValue(site)));
                    if (words[0] == "steps")
                    {
                        object Paths(object v) => v.GetType().GetProperty("Paths", All)?.GetValue(v) ?? v.GetType().GetField("Paths", All)?.GetValue(v);
                        tell(places.Select(Paths).OfType<System.Collections.IDictionary>().Where(d => d.Count > 0).Select(d => (Of: d, Often: d.Values.Cast<int>().OrderByDescending(n => n).ToArray()))
                            .Select(n => new { Cells = n.Often.Length, Most = n.Often.Take(12).ToArray(), Worn = n.Often.Count(s => s >= 40), At = words.Length > 1 ? n.Of.Keys.Cast<(int X, int Z)>().Select(c => c.X + "," + c.Z).ToArray() : null }).ToArray());
                        break;
                    }
                    if (words[0] == "homes")
                    {
                        tell(places.Select(v => new
                        {
                            Beds = ((System.Collections.IDictionary)v.GetType().GetMethod("HouseOfBed", All).Invoke(v, new[] { Now(v) })) is var beds ? beds.Keys.Cast<object>().ToDictionary(Text, k => beds[k]) : null,
                            Couples = Newtonsoft.Json.Linq.JToken.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(v.GetType().GetProperty("Families", All).GetValue(v).GetType().GetProperty("Couples", All).GetValue(v.GetType().GetProperty("Families", All).GetValue(v))))
                        }).ToArray());
                        break;
                    }
                    var (she, he) = (api.World.GetEntityById(long.Parse(words[1])), api.World.GetEntityById(long.Parse(words[2])));
                    string Who(Vintagestory.API.Common.Entities.Entity e) => e.WatchedAttributes.GetString("kinandcraft:identity") ?? (string)e.GetType().GetMethod("Read", All).Invoke(e, new object[] { "identity" });
                    var pair = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Couple")).First(f => f != null);
                    var home = places.First(v => (bool)v.GetType().GetMethod("LivesHere", All).Invoke(v, new object[] { Who(she) }));
                    var families = home.GetType().GetProperty("Families", All);
                    var make = pair.GetConstructors(All).OrderByDescending(c => c.GetParameters().Length).First();
                    var two = make.Invoke(make.GetParameters().Select(p => p.Name switch
                    {
                        "Mother" => Who(she), "Father" => Who(he), "Since" => api.World.Calendar.TotalHours, "Names" => $"{she.GetName()} and {he.GetName()}",
                        "Due" => words.Length > 3 ? api.World.Calendar.TotalHours + double.Parse(words[3], System.Globalization.CultureInfo.InvariantCulture) : 0d, _ => p.DefaultValue
                    }).ToArray());
                    families.SetValue(home, families.PropertyType.GetMethods(All).First(m => m.Name == "Now" && m.GetParameters()[0].ParameterType == pair).Invoke(families.GetValue(home), new[] { two }));
                    tell("done");
                    break;
                }
                case "arrivals": // Who waits in each village, when the next one comes, and what the village thinks of it.
                    var kind = AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Villages")).First(f => f != null);
                    var here = (System.Collections.IEnumerable)kind.GetField("all", All).GetValue(kind.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }));
                    tell(here.Cast<object>().Select(v =>
                    {
                        object Of(string name, params object[] with) => v.GetType().GetMembers(All).First(m => m.Name == name) switch
                        {
                            System.Reflection.PropertyInfo p => p.GetValue(v), System.Reflection.FieldInfo f => f.GetValue(v), System.Reflection.MethodInfo m => m.Invoke(v, with), _ => null
                        };
                        var read = Of("Read");
                        return new { Now = api.World.Calendar.TotalHours, Coming = Of("Coming").ToString(), Waiting = ((System.Collections.IEnumerable)Of("Coming").GetType().GetProperty("Waiting", All).GetValue(Of("Coming"))).Cast<object>().Select(g => g.ToString()).ToArray(),
                            Everybody = Of("Everybody"), Expected = Of("Expected"), Near = read == null ? null : Of("Somebody", read), Goal = read == null ? null : Of("Goal", read) };
                    }).ToArray());
                    return;
                case "rain": // how much, from 0 to 1, everywhere and until somebody says otherwise.
                    api.ModLoader.GetModSystem<Vintagestory.GameContent.WeatherSystemServer>().OverridePrecipitation = float.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture);
                    tell("so be it");
                    return;
                case "slow": // How many milliseconds each step of the server takes longer, as with many players.
                    slower = int.Parse(words[1]);
                    if (slowing == 0) slowing = api.Event.RegisterGameTickListener(_ => { if (slower > 0) System.Threading.Thread.Sleep(slower); }, 1);
                    tell(slower);
                    return;
                case "speed": // of the calendar. 1 makes a day of 24 minutes.
                    api.World.Calendar.CalendarSpeedMul = float.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture);
                    tell(api.World.Calendar.CalendarSpeedMul);
                    return;
                case "storm": // In how many hours the next one begins, where the world has them. Without a number, whether one is here.
                    var storms = api.ModLoader.GetModSystem<Vintagestory.GameContent.SystemTemporalStability>().StormData;
                    if (words.Length > 1) storms.nextStormTotalDays = api.World.Calendar.TotalDays + double.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture) / 24;
                    tell(new { Now = storms.nowStormActive, In = (storms.nextStormTotalDays - api.World.Calendar.TotalDays) * 24 });
                    return;
                case "may": // name x,y,z [build]. Whether they can use a block there, as the game asks before a right click, or break it.
                    int[] use = Numbers(words[2]);
                    tell(api.World.Claims.TestAccess(guests[words[1]].Player, new BlockPos(use[0], use[1], use[2], 0), words.Length > 3 ? EnumBlockAccessFlags.BuildOrBreak : EnumBlockAccessFlags.Use) == EnumWorldAccessResponse.Granted);
                    return;
                case "peace": // No creature attacks anybody. A bowtorn killed the player of a trial while they waited (#286).
                    api.World.Config.SetString("creatureHostility", "off");
                    foreach (var foe in api.World.LoadedEntities.Values.Where(e => e is not EntityPlayer && e.Properties.Server.SpawnConditions?.Runtime?.Group == "hostile").ToArray()) foe.Die(EnumDespawnReason.Removed);
                    tell("so be it");
                    return;
                case "mode": // name mode. Creative or Survival.
                    guests[words[1]].Player.WorldData.CurrentGameMode = Enum.Parse<EnumGameMode>(words[2]);
                    tell(guests[words[1]].Player.WorldData.CurrentGameMode.ToString());
                    return;
                case "claim": // x,y,z x,y,z [name]. Land of somebody who is not here, or of that player. As in the game the second corner lies just outside of it. Without places it is given up again.
                    foreach (var lot in api.World.Claims.All.Where(c => c.LastKnownOwnerName == "Neighbour").ToArray()) api.World.Claims.Remove(lot);
                    if (words.Length > 1)
                    {
                        bool own = words.Length > 3;
                        var theirs = LandClaim.CreateClaim(own ? words[3] : "Neighbour", 1);
                        theirs.OwnedByPlayerUid = own ? guests[words[3]].Player.PlayerUID : "trial-neighbour";
                        theirs.AddArea(new Cuboidi(At(words[1]), At(words[2])));
                        api.World.Claims.Add(theirs);
                    }
                    tell("claimed");
                    return;
                case "ground": // x,z. The land as it is read beside the game.
                    int[] g = Numbers(words[1]);
                    var free = api.World.GetLockFreeBlockAccessor();
                    int rain = free.GetRainMapHeightAt(g[0], g[1]);
                    tell(new { rain, Chunk = free.GetChunkAtBlockPos(new BlockPos(g[0], 0, g[1], 0)) != null, Packed = map.GetChunkAtBlockPos(new BlockPos(g[0], 0, g[1], 0)) is Vintagestory.API.Server.IServerChunk c && (bool)c.GetType().GetMethod("IsPacked").Invoke(c, null),
                        Blocks = Enumerable.Range(0, 5).Select(y => free.GetBlock(new BlockPos(g[0], y, g[1], 0)).Code.Path + " " + free.GetBlock(new BlockPos(g[0], y, g[1], 0), BlockLayersAccess.Fluid).Id + " " + map.GetBlock(new BlockPos(g[0], y, g[1], 0)).Code.Path).ToArray() });
                    return;
                case "lay": // x,z how far, how close. The height of the land there, row by row. Nothing where there is water or no land yet.
                    int[] mid = Numbers(words[1]);
                    int far = int.Parse(words[2]), each = int.Parse(words[3]);
                    int? High(int x, int z)
                    {
                        var p = new BlockPos(x, 0, z, 0);
                        if (map.GetChunkAtBlockPos(p) == null) return null;
                        p.Y = map.GetRainMapHeightAt(p);
                        if (map.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) return null; // Also when it is only one block deep. An animal there has no air.
                        if (!map.GetBlock(p).SideSolid[BlockFacing.UP.Index]) p.Y--; // Snow, or grass with snow on it.
                        return map.GetBlock(p, BlockLayersAccess.Fluid).Id != 0 || !map.GetBlock(p).SideSolid[BlockFacing.UP.Index] ? null : p.Y;
                    }
                    tell(Enumerable.Range(0, 2 * far / each + 1).Select(z => Enumerable.Range(0, 2 * far / each + 1).Select(x => High(mid[0] - far + x * each, mid[1] - far + z * each)).ToArray()).ToArray());
                    return;
                case "roofed": // x,y,z. How high the land is there by the map of the game, how high whatever keeps the rain off, and the same around it, 8 blocks away.
                    var under = At(words[1]);
                    tell(new[] { (0, 0), (8, 0), (6, 6), (0, 8), (-6, 6), (-8, 0), (-6, -6), (0, -8), (6, -6) }.Select(o => under.AddCopy(o.Item1, 0, o.Item2))
                        .Select(p => new[] { p.X, p.Z, map.GetTerrainMapheightAt(p), map.GetRainMapHeightAt(p) }).ToArray());
                    return;
                case "bright": // x,z. How high the sun is there. Below 0 it has set.
                    int[] sky = Numbers(words[1]);
                    tell(api.World.Calendar.GetSunPosition(new Vec3d(sky[0], 110, sky[1]), api.World.Calendar.TotalDays).Y);
                    return;
                case "journal": // file x,y,z reach below above hours. From now on it writes down what stands there and who is there, each so many hours.
                    var journal = new Journal(api, string.Join(' ', words[1..^5]), At(words[^5]), int.Parse(words[^4]), int.Parse(words[^3]), int.Parse(words[^2]), double.Parse(words[^1], System.Globalization.CultureInfo.InvariantCulture));
                    api.Event.RegisterGameTickListener(_ => journal.Look(), 1000);
                    tell("begun");
                    return;
                case "works": // [parts] #528. What each village builds now, in the order in which it matters, and how many parts are missing. With "parts" also what each of them is and where it goes.
                {
                    var mod = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Villages") != null);
                    var owners = mod.GetType("VillageSample.Villages");
                    var lacking = mod.GetType("VillageSample.Resident").GetMethods(All | BindingFlags.Static).First(m => m.Name == "Missing" && m.GetParameters().Length == 3);
                    var open = new List<object>();
                    foreach (var v in ((System.Collections.IEnumerable)owners.GetField("all", All).GetValue(owners.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }))).Cast<object>())
                    {
                        if (v.GetType().GetMethods(All).First(m => m.Name == "Read" && m.GetParameters().Length == 0).Invoke(v, null) is not { } holds) continue;
                        foreach (var building in (System.Collections.IEnumerable)v.GetType().GetMethods(All).First(m => m.Name == "Open" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == holds.GetType()).Invoke(v, new[] { holds }))
                        {
                            object Part(string name) => building.GetType().GetProperty(name, All).GetValue(building);
                            var shape = v.GetType().GetMethods(All | BindingFlags.Static).First(m => m.Name == "Standing" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == building.GetType()).Invoke(v, new[] { building });
                            var lacks = (Array)lacking.Invoke(null, new[] { api.World, building, shape });
                            string Piece(object piece) { object Its(object of, string name) => of.GetType().GetProperty(name, All).GetValue(of); var cell = Its(piece, "At"); return $"{Its(piece, "Role")} {Its(cell, "X")},{Its(cell, "Y")},{Its(cell, "Z")}"; }
                            open.Add(new { Id = (string)Part("Id"), Parts = words.Length > 1 ? lacks.Cast<object>().Select(Piece).ToArray() : null, Plan = (string)Part("Plan"), Person = (string)Part("Person"), Mends = (bool)Part("Mends"),
                                // Who is at it as a builder, and not as a helper.
                                By = api.World.LoadedEntities.Values.Where(e => { object of = e; var kind = e.GetType(); while (kind != null && kind.Name != "Resident") kind = kind.BaseType; var order = kind?.GetProperty("OpenOrder", All)?.GetValue(of);
                                    return order != null && Equals(order.GetType().GetProperty("House", All).GetValue(order), Part("Id")) && Equals(order.GetType().GetProperty("Duty", All).GetValue(order), "builder") && !(bool)order.GetType().GetProperty("Helps", All).GetValue(order); })
                                    .Select(e => e.WatchedAttributes.GetString("village:identity")).ToArray(), Left = lacks.Length, At = Part("At"), Used = Part("Used"), Pattern = Part("Pattern") });
                        }
                    }
                    tell(open);
                    return;
                }
                case "line": // Every village thinks at once of where its wall would go, also a small one that wants none yet. In how many pieces, or why there is no line.
                {
                    var mod = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Villages") != null);
                    var owners = mod.GetType("VillageSample.Villages");
                    var answers = new Dictionary<string, object>();
                    foreach (var v in ((System.Collections.IEnumerable)owners.GetField("all", All).GetValue(owners.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }))).Cast<object>())
                    {
                        var lives = v.GetType().GetMethods(All).First(m => m.Name == "Read" && m.GetParameters().Length == 0).Invoke(v, null);
                        if (lives == null || v.GetType().GetField("lining", All).GetValue(v) != null) continue;
                        v.GetType().GetMethod("DrawLine", All).Invoke(v, new[] { lives });
                        var drawn = v.GetType().GetField("lining", All).GetValue(v);
                        ((System.Threading.Tasks.Task)drawn).Wait();
                        var found_ = drawn.GetType().GetProperty("Result").GetValue(drawn);
                        var ring = found_.GetType().GetField("Item1").GetValue(found_);
                        answers[(string)lives.GetType().GetProperty("Name", All).GetValue(lives)] = ring == null ? found_.GetType().GetField("Item2").GetValue(found_) : ((Array)ring.GetType().GetProperty("Parts", All).GetValue(ring)).Length;
                    }
                    tell(answers);
                    return;
                }
                case "land": // file. Writes down the land around every village as whoever draws the wall sees it, and what is in the way.
                {
                    var mod = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Villages") != null);
                    var owners = mod.GetType("VillageSample.Villages"); var plain = mod.GetType("VillageSample.Membership").GetNestedType("Plain", All);
                    var lands = new List<object>(); const int span = 63;
                    foreach (var v in ((System.Collections.IEnumerable)owners.GetField("all", All).GetValue(owners.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }))).Cast<object>())
                    {
                        var lives = v.GetType().GetMethods(All).First(m => m.Name == "Read" && m.GetParameters().Length == 0).Invoke(v, null);
                        if (lives == null) continue;
                        var centre = lives.GetType().GetProperty("Centre", All).GetValue(lives);
                        int cx = (int)centre.GetType().GetProperty("X").GetValue(centre), cy = (int)centre.GetType().GetProperty("Y").GetValue(centre), cz = (int)centre.GetType().GetProperty("Z").GetValue(centre);
                        if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(cx, cy, cz, 0)) == null) continue;
                        var kept = v.GetType().GetMethod("Enclosed", All).Invoke(v, new[] { lives });
                        var parts = ((int, int)[])kept.GetType().GetField("Item1").GetValue(kept); var mines = ((Array)kept.GetType().GetField("Item2").GetValue(kept)).Cast<object>().SelectMany(m => (IEnumerable<(int, int)>)m.GetType().GetProperty("Ground", All).GetValue(m)).ToHashSet();
                        var ground = Activator.CreateInstance(plain, All, null, new object[] { map, 0 }, null); plain.GetProperty("Camp", All).SetValue(ground, true);
                        var stood = plain.GetMethod("At", All); var beneath = plain.GetMethod("Beneath", All); var wild = plain.GetMethod("Wild", All); var loam = plain.GetMethod("Loam", All); var at_ = new BlockPos(0);
                        var rows = Enumerable.Range(cz - span, 2 * span + 1).Select(z => Enumerable.Range(cx - span, 2 * span + 1).Select(x =>
                        {
                            int top = map.GetRainMapHeightAt(x, z), y = top; bool wood = false; string first = null;
                            // Down through a tree, to where its roots are.
                            for (int n = 0; n < 40; n++, y--)
                            {
                                var block = map.GetBlock(at_.Set(x, y, z));
                                if (map.GetBlock(at_, BlockLayersAccess.Fluid).Id != 0) { first ??= "water"; break; }
                                if (block.Id == 0 || block.Replaceable >= 6000) continue;
                                first ??= block.Code.Path;
                                if (block.BlockMaterial == EnumBlockMaterial.Leaves || block.Code.Path.StartsWith("log-grown") || block.Code.Path.StartsWith("log-resin")) { wood |= block.BlockMaterial != EnumBlockMaterial.Leaves; continue; }
                                break;
                            }
                            return new object[] { stood.Invoke(ground, new object[] { x, z }), loam.Invoke(ground, new object[] { x, z }), y + 1, wood ? 1 : 0, first, mines.Contains((x, z)) ? 1 : 0, beneath.Invoke(ground, new object[] { x, z }), (bool)wild.Invoke(ground, new object[] { x, z }) ? 1 : 0 };
                        }).ToArray()).ToArray();
                        lands.Add(new { Name = (string)lives.GetType().GetProperty("Name", All).GetValue(lives), Centre = new[] { cx, cy, cz }, Wide = span, Keep = parts.Select(p => new[] { p.Item1, p.Item2 }).ToArray(), Rows = rows });
                    }
                    System.IO.File.WriteAllText(string.Join(" ", words.Skip(1)), Newtonsoft.Json.JsonConvert.SerializeObject(lands));
                    tell(lands.Count);
                    return;
                }
                case "beat": // How a guard could go around on the wall, and whether somebody can stand in each of these places. Null when they do not think that it stands.
                {
                    var mod = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Villages") != null);
                    var owners = mod.GetType("VillageSample.Villages"); var footing = mod.GetType("VillageSample.Resident").GetMethods(All).First(m => m.Name == "Footing" && m.IsStatic);
                    tell(((System.Collections.IEnumerable)owners.GetField("all", All).GetValue(owners.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }))).Cast<object>()
                        .Select(v => ((BlockPos[])v.GetType().GetMethod("Beat", All).Invoke(v, null))?.Select(p => new object[] { p.X, p.Y, p.Z, footing.Invoke(null, new object[] { map, p }), map.GetBlock(p).Code?.Path, map.GetBlock(p.DownCopy()).Code?.Path }).ToArray()).ToArray());
                    return;
                }
                case "inside": // What of the village that has a wall lies behind it, and what outside. (#539)
                {
                    object Get(object from, string name) => from.GetType().GetMembers(All).First(m => m.Name == name) is System.Reflection.PropertyInfo p ? p.GetValue(from) : ((System.Reflection.FieldInfo)from.GetType().GetMembers(All).First(m => m.Name == name)).GetValue(from);
                    var mod = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Villages") != null); var owners = mod.GetType("VillageSample.Villages");
                    var village = ((System.Collections.IEnumerable)owners.GetField("all", All).GetValue(owners.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }))).Cast<object>().FirstOrDefault(v => Get(v, "TheirWall") != null);
                    if (village == null) { tell("no wall"); return; }
                    var form_ = village.GetType();
                    var state = form_.GetMethods(All).First(m => m.Name == "Read" && m.GetParameters().Length == 0).Invoke(village, null);
                    var within = (HashSet<(int X, int Z)>)form_.GetMethods(All).First(m => m.Name == "Within" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "Register").Invoke(village, new[] { state });
                    if (within == null) { tell("open"); return; }
                    var standing = form_.GetMethods(All).First(m => m.Name == "Standing" && m.GetParameters().Length == 1);
                    var there_ = new Dictionary<bool, List<string>> { [true] = new(), [false] = new() };
                    foreach (var one_ in ((System.Collections.IEnumerable)Get(state, "Buildings")).Cast<object>())
                    {
                        string plan = (string)Get(one_, "Plan");
                        if ((bool)Get(one_, "Room") || (bool)Get(one_, "Quit") || plan is "wall" or "wall gate" or "fishpond") continue;
                        var at_ = Get(one_, "At");
                        there_[((System.Collections.IEnumerable)Get(standing.Invoke(village, new[] { one_ }), "Space")).Cast<object>().All(c => within.Contains(((int)Get(c, "X"), (int)Get(c, "Z"))))].Add($"{plan} {Get(at_, "X")},{Get(at_, "Y")},{Get(at_, "Z")}");
                    }
                    var beds = ((System.Collections.IEnumerable)form_.GetMethods(All).First(m => m.Name == "Members" && m.GetParameters().Length == 1).Invoke(village, new[] { state })).Cast<object>().Select(g => Get(Get(g, "Terms"), "Bed")).ToArray();
                    tell(new { Land = within.Count, Inside = there_[true], Outside = there_[false], Beds = beds.Count(q => within.Contains(((int)Get(q, "X"), (int)Get(q, "Z")))), People = beds.Length });
                    return;
                }
                case "ring": // Puts up the whole wall that this village has thought of. Its gate, its trunks, and where a guard walks on it.
                {
                    object Get(object from, string name) => from.GetType().GetMembers(All).First(m => m.Name == name) is System.Reflection.PropertyInfo p ? p.GetValue(from) : ((System.Reflection.FieldInfo)from.GetType().GetMembers(All).First(m => m.Name == name)).GetValue(from);
                    int Number(object from, string name) => (int)Get(from, name);
                    var mod = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Villages") != null);
                    var owners = mod.GetType("VillageSample.Villages");
                    var its = ((System.Collections.IEnumerable)owners.GetField("all", All).GetValue(owners.GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api }))).Cast<object>();
                    var village = its.First(v => Get(v, "TheirWall") != null);
                    var pieces = ((System.Collections.IEnumerable)Get(Get(village, "TheirWall"), "Parts")).Cast<object>().ToArray(); bool puts = words.Length < 2; // "ring where" only tells where everything belongs.
                    var buildingKind = mod.GetType("VillageSample.Building"); var materials = mod.GetType("VillageSample.Material");
                    var read_ = village.GetType().GetMethods(All).First(m => m.Name == "Read" && m.GetParameters().Length == 0);
                    if (words.Length == 2 && words[1] == "progress")
                    {
                        var built = village.GetType().GetMethods(All).Single(m => m.Name == "Of" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType.Name == "WallPart");
                        var state = read_.Invoke(village, null);
                        var done = pieces.Where(p => built.Invoke(null, new[] { state, p }) is object building && (bool)Get(building, "Done"));
                        tell(new { Count = pieces.Length, Done = done.Select(p => Number(p, "N") + 1).ToArray() });
                        return;
                    }
                    var store_ = village.GetType().GetMethods(All).First(m => m.Name == "Store" && m.GetParameters().Length == 2);
                    var stand_ = village.GetType().GetMethods(All).First(m => m.Name == "Standing" && m.GetParameters().Length == 1);
                    var trunks = new List<int[]>(); var gates = new List<int[]>(); var plannedBars = new List<int[]>(); var walk = new List<int[]>(); var columns = new HashSet<(int, int)>();
                    var byHand = mod.GetType("VillageSample.Handwork").GetMethods(All).First(m => m.Name == "For"); // #540. A kit has more than trunks.
                    foreach (var part in pieces)
                    {
                        var building = Activator.CreateInstance(buildingKind, Guid.NewGuid().ToString("N"), Get(part, "Name"), Guid.NewGuid().ToString("N"), Get(part, "At"), 0, new Dictionary<string, string>());
                        foreach (var (name, value) in new[] { ("Drawing", Get(part, "Drawing")), ("Ground", Get(part, "Ground")), ("Land", true), ("Done", true), ("Evened", true) }) buildingKind.GetProperty(name, All).SetValue(building, value);
                        var plan_ = stand_.Invoke(village, new[] { building }); var known_ = new Dictionary<string, string>();
                        foreach (var piece in ((System.Collections.IEnumerable)Get(plan_, "Pieces")).Cast<object>())
                        {
                            var cell = Get(piece, "At"); var at_ = new BlockPos(Number(cell, "X"), Number(cell, "Y"), Number(cell, "Z"), 0);
                            string made = (string)Get(piece, "Role"); bool digs = (bool)Get(piece, "Digs");
                            var above = at_.UpCopy(); if (puts && map.GetBlock(above).Replaceable >= 6000 && map.GetBlock(above).Id != 0) map.SetBlock(0, above);
                            string kind_ = (string)Get(piece, "Kind"), side_ = (string)Get(piece, "Side");
                            if (!digs && made != "earth") columns.Add((at_.X, at_.Z));
                            if (!digs && made is not ("earth" or "palisade") && !known_.ContainsKey(kind_)) known_[kind_] = (string)byHand.Invoke(null, new[] { kind_, null, Get(plan_, "Style"), "birch", true }.Concat(new object[9]).Take(byHand.GetParameters().Length).ToArray()) ?? throw new Exception("Nobody makes " + kind_);
                            if (made == "bars") plannedBars.Add(new[] { at_.X, at_.Y, at_.Z });
                            if (!puts) { if (made is "gate" or "door" or "bars") gates.Add(new[] { at_.X, at_.Y, at_.Z }); else if (made == "palisade") trunks.Add(new[] { at_.X, at_.Y, at_.Z }); continue; }
                            if (made == "door")
                            {
                                var hung = new ItemStack(api.World.GetBlock(new AssetLocation(known_[kind_]))); map.SetBlock(hung.Block.Id, at_, hung);
                                var hinge = map.GetBlockEntity(at_).GetBehavior<Vintagestory.GameContent.BEBehaviorDoor>(); var me = api.World.AllOnlinePlayers[0]; var n_ = BlockFacing.FromCode(side_).Normali;
                                hinge.OnBlockPlaced(hung, me, new BlockSelection { Position = at_, HitPosition = new Vec3d(me.Entity.Pos.X - at_.X - n_.X, 0, me.Entity.Pos.Z - at_.Z - n_.Z) });
                                hinge.doorBh.placeMultiblockParts(api.World, at_); hinge.Blockentity.MarkDirty(true);
                                gates.Add(new[] { at_.X, at_.Y, at_.Z });
                                continue;
                            }
                            string code = digs ? "air" : made switch { "earth" => "soil-medium-none", "palisade" => "log-placed-birch-ud", _ => (string)materials.GetMethod("Placed", All).Invoke(null, new[] { made, known_[kind_], side_ }) };
                            map.SetBlock(digs ? 0 : api.World.GetBlock(new AssetLocation(code)).Id, at_);
                            if (made == "gate") gates.Add(new[] { at_.X, at_.Y, at_.Z }); else if (made == "palisade") trunks.Add(new[] { at_.X, at_.Y, at_.Z });
                        }
                        walk.Add((int[])Get(part, "Walk")); if (!puts) continue;
                        var before_ = read_.Invoke(village, null);
                        store_.Invoke(village, new[] { before_, before_.GetType().GetMethod("Build", All).Invoke(before_, new[] { building }) });
                    }
                    tell(new { Gate = gates, Bars = plannedBars, Trunks = trunks, Walk = walk, Columns = columns.Select(c => new[] { c.Item1, c.Item2 }), Kit = pieces.Select(p => (string)Get(p, "Kit")).FirstOrDefault() });
                    return;
                }
                case "forest": // n. #540. So many logs they count on for each tree that is near, when they choose a wall. With 0 it is always a bank.
                    AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.FineWalls")).First(f => f != null).GetField("Tree", All).SetValue(null, int.Parse(words[1]));
                    tell(true);
                    return;
                case "camp": // x,y,z people. A camp begins there at once, and thinks of no house. Where its fire, the chest of the builder and the one for what they find are.
                case "wantpond": // x,z. The closest village thinks of a fishpond now. What comes of it is in the log.
                {
                    var mod_ = AppDomain.CurrentDomain.GetAssemblies().First(l => l.GetType("VillageSample.Villages") != null); System.Type Kind(string n) => mod_.GetType("VillageSample." + n);
                    var both = Kind("Villages").GetMethods(All).First(m => m.Name == "Of" && m.GetParameters()[0].ParameterType.Name == "ICoreServerAPI").Invoke(null, new object[] { api });
                    object Its_(object of, string n) => of.GetType().GetProperty(n, All)?.GetValue(of) ?? of.GetType().GetField(n, All)?.GetValue(of);
                    object Known_(object v) => v.GetType().GetMethod("Read", All, System.Type.EmptyTypes).Invoke(v, null);
                    int[] near_ = Numbers(words[1]);
                    object Closest_() => ((System.Collections.IEnumerable)Kind("Villages").GetField("all", All).GetValue(both)).Cast<object>().Where(v => Known_(v) != null)
                        .OrderBy(v => Its_(Known_(v), "Centre") is var c ? Math.Abs((int)Its_(c, "X") - near_[0]) + Math.Abs((int)Its_(c, "Z") - near_[^1]) : 0).FirstOrDefault();
                    if (words[0] == "camp")
                    {
                        object Make_(string kind, params object[] first) { var how = Kind(kind).GetConstructors(All).OrderByDescending(c => c.GetParameters().Length).First(); return how.Invoke(first.Concat(how.GetParameters().Skip(first.Length).Select(p => p.DefaultValue)).ToArray()); }
                        var camp_ = Make_("Camp", Make_("Site", near_[0], near_[1], near_[2], 0)); var list_ = Array.CreateInstance(Kind("Camp"), 1); list_.SetValue(camp_, 0);
                        Kind("Villages").GetProperty("Wild", All).SetValue(both, Make_("Camps", list_, int.MaxValue));
                        Kind("Villages").GetMethod("SetUp", All).Invoke(both, new[] { camp_ });
                        var made_ = Closest_(); if (made_ == null) { tell(null); return; }
                        made_.GetType().GetField("nextHouse", All).SetValue(made_, 1e9);
                        var kept_ = Kind("Villages").GetMethod("CampOf", All).Invoke(both, new[] { Its_(Known_(made_), "Id") });
                        int[] Spot_(object p) => new[] { (int)Its_(p, "X"), (int)Its_(p, "Y"), (int)Its_(p, "Z") };
                        tell(new { Name = Its_(Known_(made_), "Name"), Fire = Spot_(Its_(Known_(made_), "Centre")), Trunk = Spot_(Its_(kept_, "Trunk")), Heap = Spot_(Its_(kept_, "Heap")), People = Its_(kept_, "People") });
                        return;
                    }
                    var home_ = Closest_(); var knows_ = Known_(home_); Kind("Membership").GetField("Fishers", All).SetValue(null, 2); Kind("Membership").GetField("nextPond", All).SetValue(home_, 0.0);
                    var lives_ = Kind("Membership").GetMethods(All).First(m => m.Name == "Members" && m.GetParameters().Length == 1).Invoke(home_, new[] { knows_ });
                    var builds_ = ((System.Collections.IEnumerable)lives_).Cast<object>().Select(g => Its_(g, "Terms")).ToArray(); var builder_ = builds_.FirstOrDefault(t => (string)Its_(t, "Duty") == "builder");
                    if (builder_ == null) { tell("nobody builds: " + string.Join(", ", builds_.Select(t => Its_(t, "Duty")))); return; }
                    var body_ = Kind("Membership").GetMethods(All).First(m => m.Name == "Loaded" && m.GetParameters().Length == 1).Invoke(home_, new[] { Its_(builder_, "Person") });
                    var rights_ = Kind("Membership").GetMethods(All).First(m => m.Name == "Rights" && m.GetParameters().Length == 1).Invoke(home_, new[] { knows_ });
                    tell(Kind("Membership").GetMethod("WantPond", All).Invoke(home_, new[] { knows_, lives_, body_, rights_ }));
                    return;
                }
                case "protects": // n. So many people of a camp want a wall.
                    AppDomain.CurrentDomain.GetAssemblies().Select(l => l.GetType("VillageSample.Membership")).First(f => f != null).GetField("Protects", All).SetValue(null, int.Parse(words[1]));
                    tell(true);
                    return;
                case "ready": // x,z how far. True once all of the land there is loaded. "find" and "cells" see nothing of the rest.
                    int[] around = Numbers(words[1]); int wider = int.Parse(words[2]);
                    tell(Enumerable.Range((around[0] - wider) / 32, (around[0] + wider) / 32 - (around[0] - wider) / 32 + 1).All(cx =>
                        Enumerable.Range((around[1] - wider) / 32, (around[1] + wider) / 32 - (around[1] - wider) / 32 + 1).All(cz => map.GetChunkAtBlockPos(new BlockPos(cx * 32, 0, cz * 32, 0)) != null)));
                    return;
                case "tops": // x,z how far. The first four blocks from the sky in each column, with the height of the first.
                    int[] top = Numbers(words[1]); int wide = int.Parse(words[2]);
                    tell(Enumerable.Range(-wide, 2 * wide + 1).Select(z => Enumerable.Range(-wide, 2 * wide + 1).Select(x =>
                    {
                        int y = map.GetRainMapHeightAt(top[0] + x, top[1] + z);
                        return y + " " + string.Join(" ", Enumerable.Range(0, 4).Select(n => new BlockPos(top[0] + x, y - n, top[1] + z, 0)).Select(b => map.GetBlock(b).Code.Path + (map.GetBlock(b, BlockLayersAccess.Fluid).Id != 0 ? "~" : "") + (map.GetBlock(b).Replaceable >= 6000 ? "+" : "")));
                    }).ToArray()).ToArray());
                    return;
                case "liesdown": // name x,y,z. A player lies down in the bed whose head is there. Without a place they get up. (#918)
                    var lying = guests[words[1]].Player.Entity;
                    tell(words.Length > 2 ? map.GetBlockEntity(At(words[2])) is IMountableSeat seatOf && lying.TryMount(seatOf) : lying.TryUnmount());
                    return;
                case "bed": // x,y,z. A bed of wood with its head there and its foot to the south. What grows there goes.
                    var pillow = At(words[1]);
                    foreach (var p in new[] { pillow, pillow.SouthCopy(), pillow.EastCopy(), pillow.WestCopy(), pillow.NorthCopy() })
                        for (int up = 0; up < 3; up++) map.SetBlock(0, p.UpCopy(up));
                    map.SetBlock(api.World.GetBlock(new AssetLocation("bed-wood-head-south")).Id, pillow);
                    map.SetBlock(api.World.GetBlock(new AssetLocation("bed-wood-feet-south")).Id, pillow.SouthCopy());
                    tell(map.GetBlockEntity(pillow)?.GetType().Name);
                    return;
                case "trace": // Where everybody in the villages was since the last call, ten times a second: seconds, x, z.
                    if (trace == 0) trace = api.Event.RegisterGameTickListener(_ =>
                    {
                        foreach (var e in api.World.LoadedEntities.Values.Where(e => e.Alive && e.WatchedAttributes.HasAttribute("village:identity")))
                        {
                            if (!tracks.TryGetValue(e.GetName(), out var track)) tracks[e.GetName()] = track = new();
                            track.Add(new[] { Math.Round(api.World.ElapsedMilliseconds / 1000.0, 2), Math.Round(e.Pos.X, 2), Math.Round(e.Pos.Z, 2) });
                        }
                    }, 100);
                    tell(tracks.ToDictionary(t => t.Key, t => t.Value.ToArray()));
                    tracks.Clear();
                    return;
                case "twitches": // How often everybody turned by more than 15 degrees in one step of the server, and back again within the next eight, since the last call.
                    if (twitch == 0) twitch = api.Event.RegisterGameTickListener(_ =>
                    {
                        foreach (var e in api.World.LoadedEntities.Values.Where(e => e.Alive && e.WatchedAttributes.HasAttribute("village:identity")))
                        {
                            static double Off(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 2 * Math.PI));
                            if (!yaws.TryGetValue(e.GetName(), out var seen)) yaws[e.GetName()] = seen = new();
                            seen.Add(e.Pos.Yaw);
                            if (seen.Count < 10) continue;
                            double jump = Off(seen[1], seen[0]);
                            if (jump > .26 && Enumerable.Range(2, 8).Any(n => Off(seen[n], seen[0]) < jump / 3))
                            {
                                twitches[e.GetName()] = twitches.GetValueOrDefault(e.GetName()) + 1;
                                seen.RemoveRange(0, 8);
                            }
                            else seen.RemoveAt(0);
                        }
                    }, 1);
                    tell(new Dictionary<string, int>(twitches));
                    twitches.Clear();
                    return;
                case "pace": // start, or how many ms each step of the server took since then. It has 33 for one.
                    if (words[1] == "start")
                    {
                        steps.Clear();
                        if (pace == 0) pace = api.Event.RegisterGameTickListener(_ =>
                        {
                            var stats = ((Vintagestory.Server.ServerMain)api.World).StatsCollector[((Vintagestory.Server.ServerMain)api.World).StatsCollectorIndex];
                            steps.Add(stats.tickTimes[(stats.tickTimeIndex + stats.tickTimes.Length - 1) % stats.tickTimes.Length]);
                        }, 1);
                    }
                    using (var me = System.Diagnostics.Process.GetCurrentProcess())
                        tell(new { Steps = steps.GroupBy(s => s).ToDictionary(g => g.Key.ToString(), g => g.Count()), Memory = me.WorkingSet64 >> 20, Seconds = me.TotalProcessorTime.TotalSeconds });
                    return;
                case "fast": // How many times as fast as a clock. Nothing or 0: how fast it went since the last call.
                    tell(Fast.Go(api, words.Length > 1 ? float.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture) : 0));
                    return;
                case "snow": // x,z how far. Snow lies on all open ground there. How many blocks of it.
                    int[] drift = Numbers(words[1]); int flakes = 0; var layer = api.World.GetBlock(new AssetLocation("game:snowlayer-2"));
                    for (int sx = drift[0] - int.Parse(words[2]); sx <= drift[0] + int.Parse(words[2]); sx++)
                        for (int sz = drift[1] - int.Parse(words[2]); sz <= drift[1] + int.Parse(words[2]); sz++)
                        {
                            var open = new BlockPos(sx, map.GetRainMapHeightAt(sx, sz), sz, 0);
                            if (map.GetBlock(open) is not { BlockMaterial: EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand or EnumBlockMaterial.Stone } bare || !bare.SideSolid[BlockFacing.UP.Index] ||
                                map.GetBlock(open.UpCopy()).Id != 0) continue;
                            map.SetBlock(layer.Id, open.UpCopy()); flakes++;
                        }
                    tell(flakes);
                    return;
                case "month": // Which part of the year it is, from 0 for the first of January to 12.
                    tell(new { Month = api.World.Calendar.TotalDays / api.World.Calendar.DaysPerMonth % 12, Days = api.World.Calendar.DaysPerMonth });
                    return;
                case "hour":
                    tell(api.World.Calendar.TotalHours);
                    return;
                default: throw new ArgumentException(line);
            }
        }

        // What somebody carries.
        static Dictionary<string, int> Pack(Entity e) => (e.WatchedAttributes.GetTreeAttribute("villagerinv")?.GetTreeAttribute("slots")?.Values ?? Array.Empty<Vintagestory.API.Datastructures.IAttribute>())
            .Select(a => a.GetValue()).OfType<ItemStack>().Where(s => s.Collectible != null || s.ResolveBlockOrItem(e.World))
            .GroupBy(s => s.Collectible.Code.Path).ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));
    }
}
