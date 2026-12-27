using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestHost
{
    // #530. Writes down what stands around a village and who is where, again and again, so that somebody can make a film of it afterwards.
    // It only reads. One line of the file is one moment. "Whole" is every block, and "Changed" only what is new since the line before. "Things" is what else a block
    // looks like, such as a door that stands open, and "Looks" what somebody wears and holds. Both only when they are new.
    sealed class Journal
    {
        readonly ICoreServerAPI api; readonly string file; readonly BlockPos low; readonly int wide, tall; readonly double each;
        readonly HashSet<int> known = new(); int[] last; double next; readonly Dictionary<BlockPos, string> things = new(); readonly Dictionary<long, string> looks = new();

        internal Journal(ICoreServerAPI api, string file, BlockPos middle, int reach, int below, int above, double each)
        {
            (this.api, this.file, this.each) = (api, file, each);
            (low, wide, tall) = (new BlockPos(middle.X - reach, middle.Y - below, middle.Z - reach, 0), 2 * reach + 1, below + above + 1);
            Write(new { Low = new[] { low.X, low.Y, low.Z }, Wide = wide, Tall = tall, Each = each });
        }

        void Write(object line) => File.AppendAllText(file, JsonSerializer.Serialize(line) + "\n");
        static string Packed(int[] numbers) => Packed(MemoryMarshal.AsBytes(numbers.AsSpan()));
        static string Packed(ReadOnlySpan<byte> data)
        {
            using var all = new MemoryStream();
            using (var zip = new ZLibStream(all, CompressionLevel.Fastest)) zip.Write(data);
            return Convert.ToBase64String(all.ToArray());
        }
        // Only when it is not the same as last time.
        static string New<T>(Dictionary<T, string> before, T of, byte[] data)
        {
            string packed = Packed(data);
            if (before.GetValueOrDefault(of) == packed) return null;
            return before[of] = packed;
        }
        // Long texts are what somebody has gone through. Nobody sees them.
        static byte[] Seen(Entity e)
        {
            var tree = (TreeAttribute)e.WatchedAttributes.Clone();
            foreach (string key in tree.Where(a => a.Value is StringAttribute { value.Length: > 300 }).Select(a => a.Key).ToArray()) tree.RemoveAttribute(key);
            return tree.ToBytes();
        }
        // What lies in a chest does not show.
        IEnumerable<object> Things()
        {
            for (int x = low.X >> 5; x <= low.X + wide - 1 >> 5; x++) for (int y = low.Y >> 5; y <= low.Y + tall - 1 >> 5; y++) for (int z = low.Z >> 5; z <= low.Z + wide - 1 >> 5; z++)
                foreach (var (at, thing) in api.World.BlockAccessor.GetChunk(x, y, z)?.BlockEntities.ToArray() ?? Array.Empty<KeyValuePair<BlockPos, BlockEntity>>())
                {
                    int dx = at.X - low.X, dy = at.Y - low.Y, dz = at.Z - low.Z;
                    if (dx < 0 || dy < 0 || dz < 0 || dx >= wide || dy >= tall || dz >= wide || thing is BlockEntityGenericTypedContainer) continue;
                    var tree = new TreeAttribute(); thing.ToTreeAttributes(tree);
                    if (New(things, at.Copy(), tree.ToBytes()) is { } packed) yield return new { At = (dy * wide + dz) * wide + dx, Tree = packed };
                }
        }

        // Each second. True when it has written something.
        internal bool Look()
        {
            double hour = api.World.Calendar.TotalHours;
            if (hour < next) return false;
            next = Math.Floor(hour / each + 1) * each;
            var map = api.World.BlockAccessor;
            var now = new int[wide * wide * tall];
            Array.Fill(now, -1); // Land that is not loaded stays as it was.
            map.WalkBlocks(low, low.AddCopy(wide - 1, tall - 1, wide - 1), (block, x, y, z) => now[((y - low.Y) * wide + z - low.Z) * wide + x - low.X] = block.Id);
            for (int x = 0; x < wide; x += Math.Min(32, Math.Max(1, wide - 1 - x))) for (int z = 0; z < wide; z += Math.Min(32, Math.Max(1, wide - 1 - z)))
                if (map.GetChunkAtBlockPos(low.AddCopy(x, 0, z)) == null) { next = hour + .02; return false; } // It comes in a moment.
            var changed = new List<int>();
            if (last != null) for (int n = 0; n < now.Length; n++) if (now[n] != -1 && now[n] != last[n]) { changed.Add(n); changed.Add(now[n]); }
            var codes = (last == null ? now.Distinct() : changed.Where((_, k) => k % 2 == 1).Distinct()).Where(b => b >= 0 && known.Add(b)).ToDictionary(b => b.ToString(), b => api.World.GetBlock(b).Code.ToShortString());
            Write(new
            {
                Hour = Math.Round(hour, 3), Light = Math.Round(api.World.Calendar.GetDayLightStrength(low.X + wide / 2, low.Z + wide / 2), 3), Codes = codes,
                Things = Things().ToArray(),
                Whole = last == null ? Packed(now) : null, Changed = last == null || changed.Count == 0 ? null : Packed(changed.ToArray()),
                Alive = api.World.LoadedEntities.Values.Where(e => e is EntityAgent and not EntityPlayer && e.Alive && Math.Abs(e.Pos.X - low.X - wide / 2) <= wide / 2 && Math.Abs(e.Pos.Z - low.Z - wide / 2) <= wide / 2).Select(e => new
                {
                    Id = e.EntityId, Looks = New(looks, e.EntityId, Seen(e)), Lies = (e as EntityAgent).MountedOn != null, e.Code.Path, Name = e.GetName(), At = new[] { Math.Round(e.Pos.X, 2), Math.Round(e.Pos.Y, 2), Math.Round(e.Pos.Z, 2), Math.Round(e.Pos.Yaw, 2) },
                    Trade = e.WatchedAttributes.GetString("village:trade"), Does = e.WatchedAttributes.GetString("village:activity"), Moves = e.AnimManager?.ActiveAnimationsByAnimCode?.Keys.ToArray()
                }).ToArray()
            });
            last ??= now;
            for (int n = 0; n < now.Length; n++) if (now[n] != -1) last[n] = now[n];
            return true;
        }
    }
}
