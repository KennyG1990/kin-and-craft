using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestStage
{
    // #530. Puts one moment of a recording (Journal.cs) back into the land that it comes from, with everybody who was there. Then somebody takes a picture, and
    // the next moment follows. Nobody on this stage thinks or moves by themselves. Only for a disposable test world.
    //   /stage open <file>      /stage show <moment> [hour of the day]      /stage end
    public sealed class Stage : ModSystem
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static bool playing;
        ICoreServerAPI api; Harmony still;
        string[] lines; int[] low; int wide, tall, shown = -1;
        int[] land; readonly Dictionary<int, Block> blocks = new(); readonly Dictionary<int, string> things = new(); readonly Dictionary<long, string> looks = new();
        readonly Dictionary<long, (string Path, Entity Who)> cast = new();

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI sapi)
        {
            api = sapi;
            if (!api.WorldManager.SaveGame.WorldName.StartsWith("vs-live-test-", StringComparison.Ordinal)) throw new InvalidOperationException("Only for a disposable test world.");
            still = new Harmony("villageteststage");
            var mine = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("VillageSample.Resident")).First(t => t != null);
            foreach (var kind in new[] { mine, typeof(EntityAgent) })
                still.Patch(kind.GetMethod("OnGameTick", All | BindingFlags.DeclaredOnly), prefix: new HarmonyMethod(typeof(Stage).GetMethod(nameof(Rests), All)));
            var parse = api.ChatCommands.Parsers;
            var command = api.ChatCommands.Create("stage").WithDescription("Shows a recording of a village").RequiresPrivilege(Privilege.controlserver);
            command.BeginSubCommand("open").WithArgs(parse.All("file")).HandleWith(a => Say(() => Open((string)a[0]))).EndSubCommand();
            command.BeginSubCommand("show").WithArgs(parse.Int("moment"), parse.OptionalFloat("hour", -1)).HandleWith(a => Say(() => Show((int)a[0], (float)a[1]))).EndSubCommand();
            command.BeginSubCommand("end").HandleWith(_ => Say(End)).EndSubCommand();
        }
        static TextCommandResult Say(System.Func<string> what)
        {
            try { return TextCommandResult.Success(what()); }
            catch (Exception e) { return TextCommandResult.Error(e.GetType().Name + ": " + e.Message); }
        }

        static bool Rests(Entity __instance) => !playing || __instance.Api.Side != EnumAppSide.Server || __instance is EntityPlayer;

        static byte[] Unpacked(string text)
        {
            using var all = new MemoryStream();
            using (var zip = new ZLibStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress)) zip.CopyTo(all);
            return all.ToArray();
        }
        static int[] Numbers(string text) => MemoryMarshal.Cast<byte, int>(Unpacked(text)).ToArray();

        string Open(string file)
        {
            End();
            lines = File.ReadLines(file).Where(l => l.EndsWith('}')).ToArray(); // The server may have ended while it wrote.
            var head = JsonDocument.Parse(lines[0]).RootElement;
            low = head.GetProperty("Low").EnumerateArray().Select(n => n.GetInt32()).ToArray();
            (wide, tall) = (head.GetProperty("Wide").GetInt32(), head.GetProperty("Tall").GetInt32());
            playing = true;
            var time = api.World.Calendar;
            time.SetTimeSpeedModifier("stage", -time.SpeedOfTime);
            return $"{lines.Length - 1} moments of {wide} by {wide} blocks at {string.Join(',', low)}";
        }

        string End()
        {
            foreach (var (_, who) in cast.Values) api.World.DespawnEntity(who, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            cast.Clear(); things.Clear(); looks.Clear(); blocks.Clear(); land = null; shown = -1; playing = false;
            api.World.Calendar.RemoveTimeSpeedModifier("stage");
            return "over";
        }

        BlockPos At(int cell) => new(low[0] + cell % wide, low[1] + cell / wide / wide, low[2] + cell / wide % wide, 0);

        string Show(int moment, float hour)
        {
            if (lines == null) return "Nothing is open.";
            moment = GameMath.Clamp(moment, 0, lines.Length - 2);
            var changed = new HashSet<int>(); var fresh = new HashSet<int>(); var world = api.World; JsonElement now = default;
            var before = land?.ToArray();
            if (moment < shown) { shown = -1; things.Clear(); looks.Clear(); land = null; }
            for (int n = Math.Min(shown + 1, moment); n <= moment; n++)
            {
                now = JsonDocument.Parse(lines[n + 1]).RootElement;
                foreach (var code in now.GetProperty("Codes").EnumerateObject()) blocks[int.Parse(code.Name)] = world.GetBlock(new AssetLocation(code.Value.GetString())) ?? world.GetBlock(0);
                if (now.GetProperty("Whole").GetString() is { } whole) { land = Numbers(whole); changed.UnionWith(Enumerable.Range(0, land.Length)); }
                if (now.GetProperty("Changed").GetString() is { } pairs)
                {
                    var all = Numbers(pairs);
                    for (int k = 0; k < all.Length; k += 2) { land[all[k]] = all[k + 1]; changed.Add(all[k]); }
                }
                if (now.TryGetProperty("Things", out var those)) foreach (var thing in those.EnumerateArray()) { int at = thing.GetProperty("At").GetInt32(); things[at] = thing.GetProperty("Tree").GetString(); fresh.Add(at); }
                foreach (var one in now.GetProperty("Alive").EnumerateArray()) if (one.TryGetProperty("Looks", out var look) && look.GetString() is { } tree) looks[one.GetProperty("Id").GetInt64()] = tree;
            }
            int put = Build(changed, before), dressed = Furnish(changed, fresh);
            // As it was then, or at the hour that the film wants.
            var time = world.Calendar; double then = now.GetProperty("Hour").GetDouble();
            if (hour >= 0) then = Math.Floor(then / time.HoursPerDay) * time.HoursPerDay + hour;
            if (Math.Abs(then - time.TotalHours) > .001) time.Add((float)(then - time.TotalHours));
            int people = Play(now);
            shown = moment;
            return $"moment {moment}, hour {now.GetProperty("Hour").GetDouble():0.00}: {put} blocks, {dressed} things, {people} alive";
        }

        // Only what is not there already. The land is the one that the recording comes from, so that is little.
        int Build(HashSet<int> changed, int[] before)
        {
            var world = api.World; var map = world.GetBlockAccessorBulkUpdate(true, true); int put = 0;
            if (before == null)
            {
                before = new int[land.Length];
                world.BlockAccessor.WalkBlocks(new(low[0], low[1], low[2], 0), new(low[0] + wide - 1, low[1] + tall - 1, low[2] + wide - 1, 0), (block, x, y, z) => before[((y - low[1]) * wide + z - low[2]) * wide + x - low[0]] = -2 - block.Id);
            }
            foreach (int cell in changed)
            {
                if (land[cell] < 0 || !blocks.TryGetValue(land[cell], out var block)) continue; // Nobody saw it.
                var was = before[cell] <= -2 ? world.GetBlock(-2 - before[cell]) : blocks.GetValueOrDefault(before[cell]);
                if (was?.Id == block.Id) continue;
                var at = At(cell);
                if (block.ForFluidsLayer) { map.SetBlock(0, at); map.SetBlock(block.Id, at, BlockLayersAccess.Fluid); }
                else
                {
                    if (was?.ForFluidsLayer == true && !block.Code.Path.Contains("water")) map.SetBlock(0, at, BlockLayersAccess.Fluid);
                    map.SetBlock(block.Id, at);
                }
                put++;
            }
            if (put > 0) map.Commit();
            return put;
        }

        // A door that stands open, wood on a fire.
        int Furnish(HashSet<int> changed, HashSet<int> fresh)
        {
            int done = 0;
            foreach (int cell in things.Keys.Where(c => fresh.Contains(c) || changed.Contains(c)).ToArray())
            {
                if (api.World.BlockAccessor.GetBlockEntity(At(cell)) is not { } thing) continue;
                try { thing.FromTreeAttributes(TreeAttribute.CreateFromBytes(Unpacked(things[cell])), api.World); thing.MarkDirty(true); done++; }
                catch (Exception e) { api.Logger.Warning("Stage: {0} at {1} stays as it is: {2}", thing.Block?.Code, At(cell), e.Message); }
            }
            return done;
        }

        int Play(JsonElement now)
        {
            var world = api.World; var here = new HashSet<long>();
            foreach (var one in now.GetProperty("Alive").EnumerateArray())
            {
                string path = one.GetProperty("Path").GetString(); long id = one.TryGetProperty("Id", out var number) ? number.GetInt64() : one.GetProperty("Name").GetString().GetHashCode();
                if (path.StartsWith("butterfly") || path.StartsWith("fish") || path.StartsWith("grub")) continue;
                var spot = one.GetProperty("At").EnumerateArray().Select(n => n.GetDouble()).ToArray();
                here.Add(id);
                bool comes = !cast.TryGetValue(id, out var role) || role.Path != path || !role.Who.Alive;
                if (comes)
                {
                    if (role.Who != null) world.DespawnEntity(role.Who, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
                    var kind = world.GetEntityType(new AssetLocation("kinandcraft", path)) ?? world.GetEntityType(new AssetLocation("game", path));
                    if (kind == null) { here.Remove(id); continue; }
                    role = (path, world.ClassRegistry.CreateEntity(kind)); cast[id] = role;
                }
                var who = role.Who;
                if (looks.Remove(id, out string look))
                {
                    foreach (var (key, value) in TreeAttribute.CreateFromBytes(Unpacked(look))) if (key is not ("nametag" or "mountedOn" or "entityDead")) who.WatchedAttributes[key] = value;
                    who.WatchedAttributes.MarkAllDirty();
                }
                who.Pos.SetPos(spot[0], spot[1], spot[2]); who.Pos.Yaw = (float)spot[3]; who.Pos.Motion.Set(0, 0, 0);
                if (comes) world.SpawnEntity(who); else who.TeleportToDouble(spot[0], spot[1], spot[2]);
                var moves = one.TryGetProperty("Moves", out var all) && all.ValueKind == JsonValueKind.Array ? all.EnumerateArray().Select(m => m.GetString()).ToHashSet() : new();
                if (who.AnimManager is { } body && who is EntityAgent && !path.StartsWith("resident") && !path.StartsWith("child") && !path.StartsWith("baby"))
                {
                    foreach (string old in body.ActiveAnimationsByAnimCode.Keys.Where(k => !moves.Contains(k)).ToArray()) body.StopAnimation(old);
                    foreach (string next in moves) body.StartAnimation(next);
                }
            }
            foreach (long id in cast.Keys.Where(k => !here.Contains(k)).ToArray()) { world.DespawnEntity(cast[id].Who, new EntityDespawnData { Reason = EnumDespawnReason.Removed }); cast.Remove(id); }
            // Whoever this land has brought by itself does not belong here.
            var ours = cast.Values.Select(r => r.Who.EntityId).ToHashSet();
            foreach (var other in api.World.LoadedEntities.Values.Where(e => e is EntityAgent and not EntityPlayer && !ours.Contains(e.EntityId) && Math.Abs(e.Pos.X - low[0] - wide / 2) < wide && Math.Abs(e.Pos.Z - low[2] - wide / 2) < wide).ToArray())
                world.DespawnEntity(other, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            return cast.Count;
        }

        public override void Dispose() { playing = false; still?.UnpatchAll("villageteststage"); }
    }

    // .camera <eye x y z> <target x y z>, and .camera without anything lets go of it. It hides everything that is not the land.
    public sealed class Camera : ModSystem, IRenderer
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        ICoreClientAPI api; double[] view; FieldInfo yaw, pitch, overlays, control, updates; object camera;

        public double RenderOrder => .97;
        public int RenderRange => 0;
        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI capi)
        {
            api = capi;
            var game = api.World.GetType();
            (yaw, pitch, overlays, control) = (game.GetField("mouseYaw", All), game.GetField("mousePitch", All), game.GetField("ShouldRender2DOverlays", All), game.GetField("AllowCameraControl", All));
            camera = game.GetField("MainCamera", All)?.GetValue(api.World);
            updates = camera?.GetType().GetField("UpdateCameraPos", All);
            api.Event.RegisterRenderer(this, EnumRenderStage.Done, "stagecamera");
            api.ChatCommands.Create("camera").WithDescription("Where the film looks from").WithArgs(api.ChatCommands.Parsers.OptionalAll("where")).HandleWith(args =>
            {
                var words = ((args[0] as string) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                view = words.Length == 6 ? words.Select(w => double.Parse(w, CultureInfo.InvariantCulture)).ToArray() : null;
                Free(view == null);
                return TextCommandResult.Success(view == null ? "free" : "set");
            });
        }

        void Free(bool free) { overlays?.SetValue(api.World, free); control?.SetValue(api.World, free); updates?.SetValue(camera, free); }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            if (view == null) return;
            var me = api.World.Player.Entity; double eyes = me.LocalEyePos.Y, dx = view[3] - view[0], dy = view[4] - view[1], dz = view[5] - view[2];
            me.Pos.SetPos(view[0], view[1] - eyes, view[2]); me.CameraPos.Set(view[0], view[1] - eyes, view[2]);
            float turn = (float)Math.Atan2(dx, dz), tilt = (float)(Math.PI - Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)));
            (me.Pos.Yaw, me.Pos.Pitch, me.Pos.Roll) = (turn, tilt, 0);
            yaw?.SetValue(api.World, turn); pitch?.SetValue(api.World, tilt);
        }

        public override void Dispose() { if (api != null) { Free(true); api.Event.UnregisterRenderer(this, EnumRenderStage.Done); } }
    }
}
