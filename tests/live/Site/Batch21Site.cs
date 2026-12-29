using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    public sealed partial class Site : ModSystem
    {
        static long b21ListenerId;
        static bool b21Armed;
        static bool b21Fired;
        static string b21ResultJson;

        static void DisarmB21(ICoreServerAPI api)
        {
            if (b21ListenerId != 0)
            {
                api.Event.UnregisterGameTickListener(b21ListenerId);
                b21ListenerId = 0;
            }
            b21Armed = false;
        }

        static TextCommandResult Batch21Drops(ICoreServerAPI api, string arg)
        {
            var parts = arg.Split(',');
            int x = int.Parse(parts[0]), y = int.Parse(parts[1]), z = int.Parse(parts[2]);
            double radius = double.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture);
            string prefix = parts.Length > 4 ? parts[4] : "";
            double rSq = radius * radius;
            var items = new Dictionary<string, int>(StringComparer.Ordinal);
            int entities = 0, total = 0;

            foreach (var ent in api.World.LoadedEntities.Values)
            {
                if (ent is not EntityItem ei || !ei.Alive || ei.Slot.Empty) continue;
                double dx = ei.Pos.X - (x + 0.5), dy = ei.Pos.Y - (y + 0.5), dz = ei.Pos.Z - (z + 0.5);
                if (dx * dx + dy * dy + dz * dz > rSq) continue;
                string path = ei.Slot.Itemstack?.Collectible?.Code?.Path ?? "";
                if (prefix.Length > 0 && !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                entities++;
                total += ei.Slot.StackSize;
                items[path] = items.GetValueOrDefault(path) + ei.Slot.StackSize;
            }
            return TextCommandResult.Success("Batch21Drops " + JsonSerializer.Serialize(new { entities, total, items }));
        }

        static TextCommandResult Batch21Block(ICoreServerAPI api, string arg)
        {
            var parts = arg.Split(',');
            var pos = new BlockPos(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), 0);
            string code = api.World.BlockAccessor.GetBlock(pos)?.Code?.ToString() ?? "game:air";
            return TextCommandResult.Success("Batch21Block " + code);
        }

        static TextCommandResult Batch21Reset(ICoreServerAPI api)
        {
            DisarmB21(api);
            b21Fired = false;
            b21ResultJson = null;
            ResetWorldEntities(api, killAllVillages: true);
            ClearRegion(api.World, 512056, 512082, 3, 20, 512006, 512026);
            foreach (var ent in api.World.LoadedEntities.Values.OfType<EntityItem>().ToArray())
            {
                if (ent.Pos.X is >= 512050 and <= 512088 && ent.Pos.Z is >= 512000 and <= 512032)
                    ent.Die(EnumDespawnReason.Removed);
            }
            return TextCommandResult.Success("Site ready.");
        }

        static string FindActiveTicket(ICoreServerAPI api, Vintagestory.API.Common.Entities.Entity res)
        {
            string ticket = (string)res.GetType().GetMethod("Read", AllFlags)?.Invoke(res, new object[] { "ticket" }) ?? "";
            if (!string.IsNullOrEmpty(ticket)) return ticket;
            var mem = ActiveMembership(api);
            if (mem == null) return "";
            var reg = mem.GetType().GetMethod("Read", AllFlags)?.Invoke(mem, null);
            string id = (string)res.GetType().GetMethod("Read", AllFlags)?.Invoke(res, new object[] { "identity" }) ?? "";
            if (reg?.GetType().GetProperty("History", AllFlags)?.GetValue(reg) is not System.Collections.IEnumerable hist) return "";
            foreach (var g in hist)
            {
                var terms = g.GetType().GetProperty("Terms", AllFlags)?.GetValue(g);
                string p = (string)terms?.GetType().GetProperty("Person", AllFlags)?.GetValue(terms);
                bool awaiting = (bool)(g.GetType().GetProperty("AwaitingReceipt", AllFlags)?.GetValue(g) ?? false);
                if (p == id && !awaiting)
                    ticket = (string)terms?.GetType().GetProperty("Ticket", AllFlags)?.GetValue(terms) ?? ticket;
            }
            return ticket;
        }

        static TextCommandResult Batch21ArmAbort(ICoreServerAPI api, IPlayer player, string arg)
        {
            var parts = arg.Split(',');
            string resCode = parts[0].Trim();
            string targetStage = parts[1].Trim();
            DisarmB21(api);
            b21Fired = false;
            b21ResultJson = null;
            b21Armed = true;

            b21ListenerId = api.Event.RegisterGameTickListener(_ =>
            {
                if (!b21Armed) return;
                var res = api.World.LoadedEntities.Values.FirstOrDefault(e =>
                    e.Alive && e.GetType().Name == "Resident" &&
                    (e.Code?.ToString() == resCode || string.Equals(e.GetName(), resCode, StringComparison.OrdinalIgnoreCase)));
                if (res == null) return;
                var openOrder = res.GetType().GetProperty("OpenOrder", AllFlags)?.GetValue(res);
                if (openOrder == null) return;
                string stage = (string)openOrder.GetType().GetProperty("Stage", AllFlags)?.GetValue(openOrder) ?? "";
                if (!string.Equals(stage, targetStage, StringComparison.Ordinal)) return;

                int entities = 0, total = 0;
                var items = new Dictionary<string, int>(StringComparer.Ordinal);
                int benchX = 0, benchY = 0, benchZ = 0;

                if (targetStage == "collect")
                {
                    var drops = openOrder.GetType().GetProperty("Drops", AllFlags)?.GetValue(openOrder) as Array;
                    if (drops == null || drops.Length == 0) return;
                    var loaded = api.World.LoadedEntities;
                    foreach (var d in drops)
                    {
                        long id = (long)d.GetType().GetProperty("Id", AllFlags).GetValue(d);
                        if (!loaded.TryGetValue(id, out var ent) || ent is not EntityItem ei || !ei.Alive || ei.Slot.Empty) continue;
                        string path = ei.Slot.Itemstack?.Collectible?.Code?.Path ?? "";
                        entities++;
                        total += ei.Slot.StackSize;
                        items[path] = items.GetValueOrDefault(path) + ei.Slot.StackSize;
                    }
                    if (entities == 0) return;
                }
                else if (targetStage == "form")
                {
                    if (openOrder.GetType().GetProperty("Places", AllFlags)?.GetValue(openOrder) is not System.Collections.IDictionary places ||
                        !places.Contains("bench")) return;
                    var benchSite = places["bench"];
                    var st = benchSite.GetType();
                    benchX = (int)st.GetProperty("X", AllFlags).GetValue(benchSite);
                    benchY = (int)st.GetProperty("Y", AllFlags).GetValue(benchSite);
                    benchZ = (int)st.GetProperty("Z", AllFlags).GetValue(benchSite);
                    int dim = (int)st.GetProperty("Dimension", AllFlags).GetValue(benchSite);
                    if (api.World.BlockAccessor.GetBlockEntity(new BlockPos(benchX, benchY, benchZ, dim)) is not BlockEntityClayForm)
                        return;
                }

                string ticket = FindActiveTicket(api, res);
                var mem = ActiveMembership(api);
                if (string.IsNullOrEmpty(ticket) || mem == null) return;
                string reply = (string)mem.GetType().GetMethod("Handle", AllFlags)
                    ?.Invoke(mem, new object[] { player, new[] { "end", ticket }, null }) ?? "";

                b21ResultJson = JsonSerializer.Serialize(new
                {
                    fired = true,
                    stage,
                    ticket,
                    reply,
                    entities,
                    total,
                    items,
                    benchX,
                    benchY,
                    benchZ
                });
                b21Fired = true;
                DisarmB21(api);
            }, 20);

            return TextCommandResult.Success("Batch21ArmedWait ok");
        }

        static TextCommandResult Batch21ArmedResult() =>
            TextCommandResult.Success("Batch21Armed " + (b21Fired && b21ResultJson != null ? b21ResultJson : "{\"fired\":false}"));
    }
}
