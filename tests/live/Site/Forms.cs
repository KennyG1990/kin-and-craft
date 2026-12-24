using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    // #238. Every part that a builder knows is put down on each side, and taken up again as a player would. What comes
    // back has to be what they take from a chest, or else nobody could ever bring it.
    static class Forms
    {
        const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        internal static TextCommandResult Run(ICoreServerAPI api, BlockPos at)
        {
            var material = AppDomain.CurrentDomain.GetAssemblies().Reverse().Select(a => a.GetType("VillageSample.Material")).First(t => t != null);
            T Ask<T>(string what, params object[] with) => (T)material.GetMethod(what, any).Invoke(null, with);
            IEnumerable<string> Keys(string field) => ((IDictionary)material.GetField(field, any).GetValue(null)).Keys.Cast<string>();
            var roles = Keys("first").Concat(Keys("more")).Except(new[] { "bed", "door", "firewood", "grass", "step" }).Distinct().ToArray();
            var takes = material.Assembly.GetType("VillageSample.Resident").GetMethod("Ordinary", any);
            var map = api.World.BlockAccessor;
            var codes = api.World.Blocks.Where(b => b?.Code?.Domain == "game" && b.Id != 0).ToArray();
            var bad = new List<string>(); var with = new HashSet<string>(); int tried = 0;
            foreach (string role in roles)
            {
                // Of each kind of block the first few.
                var fits = codes.Where(b => Ask<bool>("Fits", role, b.Code.Path)).GroupBy(b => b.Code.Path.Split('-')[0]).SelectMany(g => g.Take(3)).ToArray();
                if (fits.Length == 0) bad.Add(role + " has no block");
                foreach (var block in fits)
                    foreach (string side in new[] { "north", "east", "south", "west" })
                    {
                        tried++;
                        string name = Ask<string>("Placed", role, block.Code.Path, side);
                        if (api.World.GetBlock(new AssetLocation("game", name)) is not { } placed) { bad.Add($"{role}: {name} is unknown"); break; }
                        map.SetBlock(placed.Id, at, new ItemStack(block));
                        var there = map.GetBlock(at);
                        if (!Ask<bool>("Stands", role, there.Code.Path)) bad.Add($"{role}: {there.Code.Path} does not count as one");
                        var back = there.OnPickBlock(api.World, at);
                        if (back == null || !Ask<bool>("Fits", role, back.Collectible.Code.Path)) bad.Add($"{role}: {block.Code.Path} comes back as {back?.Collectible.Code.Path ?? "nothing"}");
                        else
                        {
                            if (back.Attributes.Count > 0) with.Add($"{role} {string.Join("+", back.Attributes.Select(a => a.Key))}");
                            if (!(bool)takes.Invoke(null, new object[] { new DummySlot(back) })) bad.Add($"{role}: they would not take {block.Code.Path} from a chest, with {string.Join("+", back.Attributes.Select(a => a.Key))}");
                        }
                        // Only what they stand on is broken again.
                        var drops = Ask<bool>("Fits", "step", block.Code.Path) ? there.GetDrops(api.World, at, null) : null;
                        if (drops?.Length > 0 && !drops.Any(d => Ask<bool>("Fits", role, d.Collectible.Code.Path))) bad.Add($"{role}: {block.Code.Path} breaks into {string.Join(" ", drops.Select(d => d.Collectible.Code.Path))}");
                        map.SetBlock(0, at);
                    }
            }
            return TextCommandResult.Success($"Forms {tried} of {roles.Length} parts. Bad {bad.Distinct().Count()}: {string.Join("; ", bad.Distinct())}. With more to them: {string.Join(", ", with)}");
        }

        // The furniture that a house still needs, as a player finds it in the creative inventory.
        // #278. The village that these trials are about: the first one of the world.
        internal static object Village(ICoreServerAPI api)
        {
            var villages = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => a.GetTypes()).Last(t => t.FullName == "VillageSample.Villages");
            return ((IEnumerable)villages.GetProperty("Founded", any).GetValue(villages.GetMethod("Of", any, new[] { typeof(ICoreServerAPI) }).Invoke(null, new object[] { api }))).Cast<object>().First();
        }

        internal static (string Code, int Count)[] Lacking(ICoreServerAPI api)
        {
            var mod = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => a.GetTypes()).Last(t => t.FullName == "VillageSample.Membership");
            Type Of(string name) => mod.Assembly.GetType("VillageSample." + name);
            object Get(object of, string name) => of.GetType().GetProperty(name, any).GetValue(of);
            var village = Village(api);
            var houses = (Array)Get(mod.GetMethod("Read", any, Type.EmptyTypes).Invoke(village, null), "Buildings");
            var fits = Of("Material").GetMethod("Fits", any);
            bool Fits(string role, string code) => (bool)fits.Invoke(null, new object[] { role, code });
            IEnumerable<string> Roles(object h)
            {
                var pair = (System.Runtime.CompilerServices.ITuple)mod.GetMethod("House", any).Invoke(village, new[] { Get(h, "Id") });
                var missing = Of("Resident").GetMethod("Missing", any, new[] { typeof(IWorldAccessor), Of("Building"), Of("Plan") });
                return ((IEnumerable)missing.Invoke(null, new[] { api.World, pair[0], pair[1] })).Cast<object>().Select(p => (string)Get(p, "Role"));
            }
            string Block(string role) => api.World.Blocks.FirstOrDefault(b => b?.Code?.Domain == "game" && b.Id != 0 && b.CreativeInventoryTabs?.Length > 0 && Fits(role, b.Code.Path))?.Code.Path;
            return (houses ?? Array.Empty<object>()).Cast<object>().Where(h => !(bool)Get(h, "Done")).SelectMany(Roles).Where(furniture.Contains)
                .GroupBy(role => role).Select(g => (Block(g.Key), g.Count())).Where(l => l.Item1 != null).ToArray();
        }
        static readonly string[] furniture = { "table", "chair", "barrel", "crate", "shelf", "rack", "lamp", "sconce", "books", "vessel", "planter", "bench" };

        // #225. The house that is being built: where its builder will stand on something, and where they do so now.
        internal static TextCommandResult Steps(ICoreServerAPI api)
        {
            var mod = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => a.GetTypes()).Last(t => t.FullName == "VillageSample.Membership");
            var village = Village(api);
            Type Of(string name) => mod.Assembly.GetType("VillageSample." + name);
            var register = mod.GetMethod("Read", any, Type.EmptyTypes).Invoke(village, null);
            var houses = (Array)Of("Register").GetProperty("Buildings").GetValue(register) ?? Array.CreateInstance(Of("Building"), 0);
            var told = new List<object>();
            foreach (var h in houses.Cast<object>().Where(h => !(bool)h.GetType().GetProperty("Done").GetValue(h)))
            {
                object Get(string name) => h.GetType().GetProperty(name).GetValue(h);
                var pair = (System.Runtime.CompilerServices.ITuple)mod.GetMethod("House", any).Invoke(village, new[] { Get("Id") });
                int[][] Cells(object found) => ((IEnumerable)found).Cast<object>().Select(c => new[] { "X", "Y", "Z" }.Select(n => (int)c.GetType().GetProperty(n).GetValue(c)).ToArray()).ToArray();
                told.Add(new
                {
                    quit = (bool)Get("Quit"),
                    places = Cells(Of("Footholds").GetMethod("Places", any).Invoke(null, new[] { Get("Order"), pair[1] })),
                    now = Cells(Of("Resident").GetMethod("Steps", any).Invoke(null, new[] { api.World, pair[0], pair[1] }))
                });
            }
            return TextCommandResult.Success("Steps " + System.Text.Json.JsonSerializer.Serialize(told));
        }
    }
}
