using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        static string KindOf(BlockEntity be) => be switch
        {
            BlockEntityAnvil => "anvil",
            BlockEntityForge => "forge",
            BlockEntityFirepit => "firepit",
            BlockEntityIngotMold => "mold",
            BlockEntityOven => "oven",
            BlockEntityBloomery => "bloomery",
            BlockEntityTrough => "trough",
            BlockEntityQuern => "quern",
            BlockEntityPitKiln => "pit",
            BlockEntityGenericTypedContainer => "chest",
            _ => null
        };

        // Evaluates live profession needs, updates synced attributes for the Needs tab, and clarifies vague builder chest callouts.
        internal const string TradeNeedsKey = "tradeneeds"; // #864. The levels of a child are its "needs".

        // #865. Only somebody who stands beside them can have the page open. For all others now and then is enough.
        readonly Dictionary<long, (long Next, string Lacking)> needsTold = new();
        const int NeedsAgain = 30000;
        bool NeedsDue(Resident resident)
        {
            long now = api.World.ElapsedMilliseconds;
            string lacking = resident.Read("lacking");
            if (needsTold.TryGetValue(resident.EntityId, out var told) && now < told.Next && told.Lacking == lacking &&
                !api.World.AllOnlinePlayers.Any(p => p.Entity?.Pos is { } at && at.Dimension == resident.Pos.Dimension && at.SquareDistanceTo(resident.Pos) < 100)) return false;
            if (needsTold.Count > 200) needsTold.Clear();
            needsTold[resident.EntityId] = (now + NeedsAgain, lacking);
            return true;
        }

        internal void ReportNeeds(Resident resident, Register v)
        {
            if (!NeedsDue(resident)) return;
            try
            {
                string id = resident.Read("identity");
                var lodging = v?.Active(id, Hour)?.Terms;
                string tradeTitle = resident.Read("trade");
                string duty = lodging?.Duty ?? TradeNeeds.ResolveDuty(tradeTitle);
                var owner = v != null ? Rights(v) : null;
                var home = v?.Home(id) is { } own && own.Duty == duty ? own : null;
                string displayTrade = tradeTitle != ""
                    ? tradeTitle
                    : Crafters.Of(duty)?.Title ?? (TradeNeeds.Capital(Duties.Role(duty)) is { Length: > 0 } r ? r : "Villager");
                string homeText = lodging?.Bed is { } bed ? Location(new BlockPos(bed.X, bed.Y, bed.Z, bed.Dimension)) : "";
                string lacking = resident.Read("lacking");
                bool tired = duty != "" && resident.Tired(duty);
                bool hungry = resident.Read("hungry") != "";

                var living = new List<TradeNeeds.NeedLine>
                {
                    new("Bed", homeText != "" ? "ok" : "missing", homeText != "" ? homeText : "Assign a bed in a village")
                };
                if (tired) living.Add(new("Rest", "busy", "Too tired today — needs a night in bed"));
                if (hungry) living.Add(new("Food", "missing", "Hungry — needs food"));

                var stations = new List<TradeNeeds.NeedLine>();
                var chests = new List<TradeNeeds.NeedLine>();
                var supplies = new List<TradeNeeds.NeedLine>();
                string note = "", project = "";

                if (duty == "builder")
                {
                    EvalBuilderNeeds(v, resident, home, owner, homeText, lacking, stations, chests, supplies, out project, out note);
                }
                else if (Trade.All.TryGetValue(duty, out var baseTrade))
                {
                    EvalTradeNeeds(v, resident, duty, baseTrade, home, owner, stations, chests, supplies);
                }
                else
                {
                    var fallback = TradeNeeds.Catalog(duty != "" ? duty : displayTrade, homeText, home != null ? Location(new BlockPos(home.Sign().At.X, home.Sign().At.Y, home.Sign().At.Z, home.Sign().At.Dimension)) : "", lacking, tired, hungry);
                    stations.AddRange(fallback.Stations);
                    chests.AddRange(fallback.Chests);
                    supplies.AddRange(fallback.Supplies);
                    note = fallback.Note;
                }

                var modWork = EvalModWork(v, resident, duty, home, owner);
                if (duty != "builder" && modWork.Count > 0 && !Trade.All.ContainsKey(duty) && chests.All(c => c.Label != "Work chest"))
                    chests.Add(new("Work chest", home != null ? "ok" : "missing", "Holds inputs and tools for mod crafts"));

                var snap = TradeNeeds.Finalize(duty, displayTrade, living, stations, chests, supplies, modWork, note, project, lacking);
                resident.Write(TradeNeedsKey, TradeNeeds.Serialize(snap));
            }
            catch (Exception ex)
            {
                api.Logger.Warning("Village needs report unavailable: {0}", ex.GetType().Name);
            }
        }

        void EvalBuilderNeeds(
            Register v,
            Resident resident,
            Workshop home,
            IPlayer owner,
            string homeText,
            string lacking,
            List<TradeNeeds.NeedLine> stations,
            List<TradeNeeds.NeedLine> chests,
            List<TradeNeeds.NeedLine> supplies,
            out string project,
            out string note)
        {
            string id = resident.Read("identity");
            var house = v?.Buildings?.FirstOrDefault(b => !b.Done && !b.Room && b.Person == id);
            if (house == null)
            {
                var cat = TradeNeeds.Catalog("builder", homeText, home != null ? Location(new BlockPos(home.Sign().At.X, home.Sign().At.Y, home.Sign().At.Z, home.Sign().At.Dimension)) : "");
                stations.AddRange(cat.Stations);
                chests.AddRange(cat.Chests);
                supplies.AddRange(cat.Supplies);
                project = "";
                note = cat.Note;
                return;
            }

            var plan = Standing(house);
            var missingPieces = Resident.Missing(api.World, house, plan);
            int total = plan.Pieces.Length, placed = Math.Max(0, total - missingPieces.Length);
            project = $"{plan.Name} ({placed}/{total} blocks placed)";
            note = "";

            var frontPos = Front(house, plan);
            stations.Add(new("Building site", "ok", Location(frontPos)));

            Site supplySite = home?.Places.GetValueOrDefault("supply") ?? (Alone ? Trunk : null);
            IInventory supplyChest = supplySite != null && owner != null ? ChestAt(supplySite, owner) : null;
            if (supplyChest != null)
                chests.Add(new("Supply chest", "ok", Location(new BlockPos(supplySite.X, supplySite.Y, supplySite.Z, supplySite.Dimension))));
            else
                chests.Add(new("Supply chest", "missing", "Place a chest with the building materials below"));

            var chestContents = new Dictionary<string, int>();
            if (supplyChest != null)
            {
                foreach (var slot in supplyChest)
                {
                    if (Resident.Plain(slot) is { } code &&
                        Material.Plainly(code, slot.Itemstack.Attributes?.Select(a => a.Key) ?? Array.Empty<string>()))
                        chestContents[code] = chestContents.GetValueOrDefault(code) + slot.StackSize;
                }
            }

            int soil = 0;
            foreach (var p in missingPieces)
            {
                if (!p.Digs) continue;
                var bp = new BlockPos(p.At.X, p.At.Y, p.At.Z, house.At.Dimension);
                if (api.World.BlockAccessor.GetChunkAtBlockPos(bp) != null && Resident.Soil(api.World.BlockAccessor.GetBlock(bp)))
                    soil++;
            }

            var emptyChest = new Dictionary<string, int>();
            System.Func<string, bool> grows = house.Land ? c => resident.Makes(c, plan.Style) : null;
            bool keepGlass = Glasshouse.Is(house.Plan);
            var fullNeed = Load.Of(missingPieces, house.Used, emptyChest, resident.StackOf, plan.Style, soil, grows, keepGlass: keepGlass);
            var stillNeed = supplyChest == null ? fullNeed : Load.Of(missingPieces, house.Used, chestContents, resident.StackOf, plan.Style, soil, grows, keepGlass: keepGlass);

            var stillByRole = stillNeed.Lacks
                .GroupBy(l => l.Key.Split('.')[0])
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Value));

            var fullGroups = fullNeed.Lacks
                .GroupBy(l => (Role: l.Key.Split('.')[0], Code: fullNeed.Kinds.GetValueOrDefault(l.Key) ?? stillNeed.Kinds.GetValueOrDefault(l.Key)))
                .Select(g => (Role: g.Key.Role, Code: g.Key.Code, Need: g.Sum(l => l.Value)))
                .ToArray();

            var roleCounts = fullGroups.GroupBy(g => g.Role).ToDictionary(g => g.Key, g => g.Count());
            foreach (var group in fullGroups)
            {
                int still = roleCounts.GetValueOrDefault(group.Role) == 1
                    ? stillByRole.GetValueOrDefault(group.Role)
                    : stillNeed.Lacks
                        .Where(l => l.Key.Split('.')[0] == group.Role && (stillNeed.Kinds.GetValueOrDefault(l.Key) ?? fullNeed.Kinds.GetValueOrDefault(l.Key)) == group.Code)
                        .Sum(l => l.Value);
                still = Math.Min(group.Need, Math.Max(0, still));

                string suffix = group.Code != null
                    ? $" ({resident.NameOf(group.Code)})"
                    : Material.Example(group.Role) is { Length: > 0 } ex ? $" ({ex.Replace("such as ", "e.g. ")})" : "";
                string label = $"{group.Need} {Material.Name(group.Role, group.Need)}{suffix}";
                string state = still == 0 ? "ok" : "missing";
                string detail = still == 0
                    ? "Ready in chest"
                    : still < group.Need ? $"Have {group.Need - still}/{group.Need} — need {still} more" : $"Need {still}";
                supplies.Add(new(label, state, detail));
            }

            if (supplies.Count == 0 && missingPieces.Length == 0)
                supplies.Add(new("All parts placed", "ok", "Finishing up"));

            // Replace vague "no chest with building materials" notices with the exact plan bill of materials.
            if (stillNeed.Lacks.Count > 0 &&
                (lacking.Contains("has no chest with building materials", StringComparison.OrdinalIgnoreCase) ||
                 lacking.Contains("still needs building materials", StringComparison.OrdinalIgnoreCase)))
            {
                string exactList = stillNeed.Wanting(resident.NameOf);
                string key = house.Id + "|" + exactList;
                if (resident.Attributes.GetString("village:needsSaid", "") != key)
                {
                    resident.Attributes.SetString("village:needsSaid", key);
                    if (owner != null) Say(owner, $"{resident.GetName()}: For the {plan.Name}, I need a chest with {exactList}.");
                }
            }
            else if (string.IsNullOrEmpty(lacking))
            {
                if (resident.Attributes.GetString("village:needsSaid", "") != "")
                    resident.Attributes.SetString("village:needsSaid", "");
            }
        }

        void EvalTradeNeeds(
            Register v,
            Resident resident,
            string duty,
            Trade baseTrade,
            Workshop home,
            IPlayer owner,
            List<TradeNeeds.NeedLine> stations,
            List<TradeNeeds.NeedLine> chests,
            List<TradeNeeds.NeedLine> supplies)
        {
            var needsTrade = duty is "smith" or "potter" ? resident.Needs(duty) : baseTrade;
            var goodsTrade = duty == "potter" ? needsTrade : baseTrade;
            bool isMod = Crafters.Has(duty);

            (BlockPos At, string Kind)[] nearby = null;
            bool FoundNearby(string kind)
            {
                if (v == null) return false;
                nearby ??= SettlementScan.Stations(api, v.Centre)
                    .Select(s => (s.At, Kind: KindOf(s.Entity)))
                    .Where(s => s.Kind != null)
                    .ToArray();
                return nearby.Any(s => s.Kind == kind);
            }

            foreach (var (place, kind, name) in baseTrade.Stations.Prepend((baseTrade.Place, baseTrade.Kind, baseTrade.Name)))
            {
                if (isMod && kind == "chest") continue;
                string title = TradeNeeds.Capital(name);
                if (kind == "tree")
                {
                    bool treeless = resident.Read("treeless") == "yes";
                    stations.Add(new(title, treeless ? "missing" : "ok", treeless ? "No reachable grown tree nearby" : "Grown trees in village"));
                    continue;
                }
                if (kind == "floor")
                {
                    if (home?.Places.TryGetValue(place, out var floorSite) == true)
                        stations.Add(new(title, "ok", Location(new BlockPos(floorSite.X, floorSite.Y, floorSite.Z, floorSite.Dimension))));
                    else
                        stations.Add(new(title, home != null ? "missing" : "info", "Clear floor near kiln pit"));
                    continue;
                }
                if (home?.Places.TryGetValue(place, out var at) == true)
                {
                    bool gone = place == baseTrade.Place ? resident.StationGone(duty, at) == true : resident.Lost(kind, at);
                    stations.Add(new(title, gone ? "missing" : "ok", gone ? "Missing or unusable" : Location(new BlockPos(at.X, at.Y, at.Z, at.Dimension))));
                }
                else if (FoundNearby(kind))
                {
                    stations.Add(new(title, "info", "Found nearby (not assigned yet)"));
                }
                else
                {
                    string hint = place == baseTrade.Place ? "Place in village" : $"Place within {baseTrade.Reach} blocks of {baseTrade.Name}";
                    stations.Add(new(title, "missing", hint));
                }
            }

            var chestPlaces = goodsTrade.Goods.Select(g => g.Place).Distinct().ToList();
            if (isMod && !chestPlaces.Contains(Trade.Chest)) chestPlaces.Insert(0, Trade.Chest);
            foreach (string place in chestPlaces)
            {
                string title = TradeNeeds.ChestName(place, isMod);
                if (home?.Places.TryGetValue(place, out var at) == true)
                {
                    var box = owner != null ? ChestAt(at, owner) : null;
                    chests.Add(new(title, box != null ? "ok" : "missing", box != null ? Location(new BlockPos(at.X, at.Y, at.Z, at.Dimension)) : "Missing or locked"));
                }
                else
                {
                    chests.Add(new(title, "missing", $"Place chest for {title.ToLowerInvariant()} items"));
                }
            }

            if (baseTrade.Stores)
            {
                if (home?.Places.TryGetValue("store", out var storeAt) == true)
                {
                    var box = owner != null ? ChestAt(storeAt, owner) : null;
                    if (box == null)
                    {
                        chests.Add(new("Store chest", "missing", "Missing or locked"));
                    }
                    else
                    {
                        int freeSlots = box.Count(s => s.Empty);
                        bool ok = freeSlots >= baseTrade.Free;
                        string loc = Location(new BlockPos(storeAt.X, storeAt.Y, storeAt.Z, storeAt.Dimension));
                        chests.Add(new("Store chest", ok ? "ok" : "busy", ok ? $"{loc} ({freeSlots} free)" : $"Needs {baseTrade.Free} free slots (has {freeSlots})"));
                    }
                }
                else
                {
                    chests.Add(new("Store chest", "missing", $"Needs chest with {baseTrade.Free}+ free {(baseTrade.Free == 1 ? "slot" : "slots")}"));
                }
            }

            var suppliesByPlace = home != null && owner != null ? Supplies(goodsTrade, home, owner) : new Dictionary<string, Stock[]>();
            var pack = resident.Carried.ToArray();
            bool CarriedInPack(Good g) =>
                (duty == "smith" && Enumerable.Range(0, pack.Length).Any(i =>
                    i >= 3 && !pack[i].Empty && pack[i].Itemstack?.Collectible?.Code != null &&
                    Trade.Stays("smith", i, pack[i].Itemstack.Collectible.Code.ToString()) &&
                    TradePlaces.Is(Resident.Stocked(pack[i]), g))) ||
                (resident.OpenOrder != null && pack.Any(slot => !slot.Empty &&
                    TradePlaces.Is(Resident.Stocked(slot), g) && Resident.Stocked(slot).Count >= Math.Max(1, g.Count) && Resident.Stocked(slot).Left > g.Uses));

            foreach (var g in goodsTrade.Goods.Where(g => g.Count >= 0))
            {
                string label = g.Count == 0 ? $"Room for {g.Room} {g.Name}" : $"{g.Count} {g.Name}";
                if (CarriedInPack(g))
                {
                    supplies.Add(new(label, "carried", "In villager pack"));
                    continue;
                }

                if (!suppliesByPlace.TryGetValue(g.Place, out var stocks))
                {
                    supplies.Add(new(label, "missing", $"Put in {TradeNeeds.ChestName(g.Place, isMod).ToLowerInvariant()}"));
                    continue;
                }

                if (g.Count == 0)
                {
                    bool roomOk = stocks.Any(s => s.Code == null || (TradePlaces.Is(s, g) && s.Room >= g.Room));
                    supplies.Add(new(label, roomOk ? "ok" : "missing", roomOk ? "Room available" : $"Needs room for {g.Room} {g.Name}"));
                    continue;
                }

                var matching = stocks.Where(s => TradePlaces.Is(s, g)).ToArray();
                if (matching.Any(s => s.Count >= g.Count && s.Left > g.Uses))
                {
                    supplies.Add(new(label, "ok", "Ready in chest"));
                    continue;
                }

                int total = matching.Sum(s => s.Count);
                if (matching.Length > 0 && g.Holds == null && g.Uses > 0 && matching.All(s => s.Left <= g.Uses))
                    supplies.Add(new(label, "missing", "Tool too worn — replace it"));
                else if (total >= g.Count && g.Count > 1)
                    supplies.Add(new(label, "missing", $"Have {total}, need {g.Count} in one stack"));
                else
                {
                    string alt = g.Or != null ? $" (or {resident.NameOf(Codes.Short(g.Or))})" : "";
                    string detail = total > 0 ? $"Have {total}/{g.Count}{alt}" : $"Need {g.Count}{alt}";
                    supplies.Add(new(label, "missing", detail));
                }
            }
        }

        List<TradeNeeds.NeedLine> EvalModWork(Register v, Resident resident, string duty, Workshop home, IPlayer owner)
        {
            if (string.IsNullOrEmpty(duty) || !Crafters.Makes(duty).Any()) return new List<TradeNeeds.NeedLine>();
            if (v == null || owner == null) return TradeNeeds.CatalogModWork(duty, "info", resident.NameOf);

            var mine = home?.Places.GetValueOrDefault(Crafters.Has(duty) ? Trade.Chest : "store");
            var chestSites = new[] { mine }
                .Concat(Piles)
                .Concat(Stores(v, owner).Select(s => s.At))
                .Concat((v.Workplaces ?? Array.Empty<Workshop>()).Select(w => w.Places.GetValueOrDefault("tools")))
                .Concat(Alone ? Nobodys(v) : Array.Empty<Site>())
                .Where(p => p != null)
                .Distinct()
                .Select(p => ChestAt(p, owner))
                .Where(c => c != null)
                .ToArray();

            var have = new Dictionary<string, int>();
            foreach (var chest in chestSites)
                foreach (var stock in Resident.Contents(chest))
                    if (stock.Code != null)
                    {
                        string sCode = Codes.Short(stock.Code);
                        have[sCode] = have.GetValueOrDefault(sCode) + stock.Count;
                    }

            var lines = new List<TradeNeeds.NeedLine>();
            foreach (var prod in Crafters.Makes(duty))
            {
                string shortCode = Codes.Short(prod.Code);
                string productName = resident.NameOf(shortCode);
                int inStock = have.GetValueOrDefault(shortCode);
                var work = Handwork.Of(shortCode, have: have);
                if (work == null)
                {
                    lines.Add(new(productName, inStock >= prod.Keep ? "ok" : "info", $"Stock {inStock}/{prod.Keep}"));
                    continue;
                }

                var missingTools = work.Tools.Where(t => ToolChest(v, t, owner) == null).ToArray();
                var missingInputs = work.From
                    .Where(f => have.GetValueOrDefault(f.Code) < f.Count)
                    .Select(f => $"{f.Count - have.GetValueOrDefault(f.Code)} {resident.NameOf(f.Code)}")
                    .ToArray();

                if (inStock >= prod.Keep)
                    lines.Add(new(productName, "ok", $"Stock {inStock}/{prod.Keep}"));
                else if (missingTools.Length == 0 && missingInputs.Length == 0)
                    lines.Add(new(productName, "ok", $"Ready ({inStock}/{prod.Keep})"));
                else
                {
                    var gaps = new List<string>();
                    if (missingTools.Length > 0) gaps.Add("tools: " + string.Join(", ", missingTools));
                    if (missingInputs.Length > 0) gaps.Add("needs: " + string.Join(", ", missingInputs));
                    lines.Add(new(productName, "missing", $"Stock {inStock}/{prod.Keep} · " + string.Join("; ", gaps)));
                }
            }
            return lines;
        }
    }
}
