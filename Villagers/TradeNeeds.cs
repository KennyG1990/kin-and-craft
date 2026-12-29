using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VillageSample
{
    // Profession needs summary shared between the server host, client character sheet, and offline tests.
    internal static class TradeNeeds
    {
        internal sealed record NeedLine(string Label, string State, string Detail = "");

        internal sealed record Snapshot(
            string Duty,
            string Trade,
            string Status,
            string[] MissingNow,
            NeedLine[] Living,
            NeedLine[] Stations,
            NeedLine[] Chests,
            NeedLine[] Supplies,
            NeedLine[] ModWork = null,
            string Note = "",
            string Project = "");

        static readonly JsonSerializerOptions Json = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        internal static string Serialize(Snapshot s) => s == null ? "" : JsonSerializer.Serialize(s, Json);

        internal static Snapshot Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var parsed = JsonSerializer.Deserialize<Snapshot>(json, Json);
                if (parsed == null || parsed.Trade == null) return null;
                return parsed with
                {
                    MissingNow = parsed.MissingNow ?? Array.Empty<string>(),
                    Living = parsed.Living ?? Array.Empty<NeedLine>(),
                    Stations = parsed.Stations ?? Array.Empty<NeedLine>(),
                    Chests = parsed.Chests ?? Array.Empty<NeedLine>(),
                    Supplies = parsed.Supplies ?? Array.Empty<NeedLine>(),
                    ModWork = parsed.ModWork ?? Array.Empty<NeedLine>(),
                    Note = parsed.Note ?? "",
                    Project = parsed.Project ?? ""
                };
            }
            catch (JsonException)
            {
                return null;
            }
        }

        internal static string ResolveDuty(string tradeOrDuty)
        {
            string raw = (tradeOrDuty ?? "").Trim();
            if (raw == "") return "";
            if (Duties.Training(raw) is { } known) return known;
            string low = raw.ToLowerInvariant();
            if (Trade.All.ContainsKey(low) || Duties.Own(low) || low == "child") return low;
            return "";
        }

        internal static string ChestName(string place, bool modTrade = false) => place switch
        {
            "bench" when modTrade => "Work chest",
            "bench" or "tools" => "Tool chest",
            "store" => "Store chest",
            _ => "Supply chest"
        };

        internal static string FriendlyCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return "";
            string shortCode = code.Split(':')[^1].Trim('*', '-');
            return shortCode.Replace('-', ' ').Replace('_', ' ').Trim();
        }

        internal static string Capital(string text) => string.IsNullOrEmpty(text) ? "" : char.ToUpperInvariant(text[0]) + text[1..];

        internal static string Plain(string text) => (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        // Builds the full baseline profession needs list when live world details are not yet reported or in offline checks.
        internal static Snapshot Catalog(string tradeOrDuty, string home = "", string workplace = "", string lacking = "", bool tired = false, bool hungry = false)
        {
            string duty = ResolveDuty(tradeOrDuty);
            string trade = !string.IsNullOrWhiteSpace(tradeOrDuty)
                ? tradeOrDuty.Trim()
                : Crafters.Of(duty)?.Title ?? (Duties.Role(duty) is { Length: > 0 } r ? Capital(r) : "Villager");
            bool hasHome = !string.IsNullOrWhiteSpace(home);
            bool hasWork = !string.IsNullOrWhiteSpace(workplace);
            string workState = hasWork ? "ok" : "missing";

            var living = new List<NeedLine>
            {
                new("Bed", hasHome ? "ok" : "missing", hasHome ? home : "Assign a bed in a village")
            };
            if (tired) living.Add(new("Rest", "busy", "Too tired today — needs a night in bed"));
            if (hungry) living.Add(new("Food", "missing", "Hungry — needs food"));

            var stations = new List<NeedLine>();
            var chests = new List<NeedLine>();
            var supplies = new List<NeedLine>();
            string note = "";

            if (duty == "builder")
            {
                stations.Add(new("Building site", hasWork ? "ok" : "missing", hasWork ? workplace : "Ask them to build a house"));
                chests.Add(new("Supply chest", hasWork ? "ok" : "missing", hasWork ? "Place materials inside for the active house" : "Chest in village holding materials below"));
                supplies.Add(new("Wall blocks", "info", "Such as cobblestone, planks or logs"));
                supplies.Add(new("Floor blocks", "info", "Planks or stone for the floor"));
                supplies.Add(new("Roof blocks, ridge, and corners", "info", "Thatch or wooden roofing"));
                supplies.Add(new("1 solid door", "missing", "1 door per house"));
                supplies.Add(new("1+ bed", "info", "One bed per resident"));
                supplies.Add(new("1+ chest", "info", "For house storage"));
                supplies.Add(new("Dry grass and 4 firewood", "info", "To build the house firepit"));
                supplies.Add(new("Windows (optional)", "info", "Plain glass blocks when glazed"));
                note = "Ask them to build a house to see the exact bill of materials.";
            }
            else if (Trade.All.TryGetValue(duty, out var spec))
            {
                bool isMod = Crafters.Has(duty);
                foreach (var (_, kind, name) in spec.Stations.Prepend((spec.Place, spec.Kind, spec.Name)))
                {
                    if (isMod && kind == "chest") continue;
                    string detail = hasWork ? workplace : kind == "tree" ? "Grown tree within the village" : $"Required {name}";
                    stations.Add(new(Capital(name), workState, detail));
                }

                var chestPlaces = spec.Goods.Select(g => g.Place).Distinct().ToList();
                if (isMod && !chestPlaces.Contains(Trade.Chest)) chestPlaces.Insert(0, Trade.Chest);
                foreach (string p in chestPlaces)
                    chests.Add(new(ChestName(p, isMod), workState, hasWork ? "Assigned chest" : $"Holds {ChestName(p, isMod).ToLowerInvariant()} items"));
                if (spec.Stores)
                    chests.Add(new("Store chest", hasWork ? "ok" : "missing", $"Needs {spec.Free} free {(spec.Free == 1 ? "slot" : "slots")} for output"));

                foreach (var g in spec.Goods.Where(g => g.Count >= 0))
                    supplies.Add(DescribeGood(g, hasWork ? "info" : "missing"));
            }
            else
            {
                FillNonSpecialist(duty, hasWork, workplace, stations, chests, supplies, ref note);
            }

            var modWork = CatalogModWork(duty, hasWork ? "info" : "missing");
            if (duty != "builder" && modWork.Count > 0 && Trade.All.ContainsKey(duty) == false && chests.All(c => c.Label != "Store chest"))
                chests.Add(new("Work chest", hasWork ? "ok" : "missing", "Holds inputs and tools for mod crafts"));

            return Finalize(duty, trade, living, stations, chests, supplies, modWork, note, "", lacking);
        }

        static NeedLine DescribeGood(Good g, string state)
        {
            if (g.Count == 0)
                return new($"Room for {g.Room} {g.Name}", state, "Keep space free in chest");

            var parts = new List<string>();
            if (g.Holds != null) parts.Add("holding " + g.Holds.Replace("portion", ""));
            if (g.Uses > 0 && g.Holds == null) parts.Add($">{g.Uses} durability");
            if (g.Or != null) parts.Add("or " + FriendlyCode(g.Or));
            string label = $"{g.Count} {g.Name}";
            return new(label, state, string.Join(" · ", parts));
        }

        static void FillNonSpecialist(string duty, bool hasWork, string workplace, List<NeedLine> stations, List<NeedLine> chests, List<NeedLine> supplies, ref string note)
        {
            string state = hasWork ? "ok" : "missing";
            switch (duty)
            {
                case "mill":
                    stations.Add(new("Quern", state, hasWork ? workplace : "Required for milling grain"));
                    chests.Add(new("Supply chest", state, "Chest with grain to grind"));
                    chests.Add(new("Store chest", state, "Chest with free space for flour"));
                    supplies.Add(new("Grain (spelt, rye, flax, or rice)", hasWork ? "info" : "missing", "Whole grain stack in supply chest"));
                    break;
                case "garden":
                    stations.Add(new("Garden beds of soil", state, hasWork ? workplace : "Irrigated tilled soil within village"));
                    chests.Add(new("Tool chest", state, "Holds hoe"));
                    chests.Add(new("Supply / store chest", state, "Holds seeds and harvested crops"));
                    supplies.Add(new("Hoe", hasWork ? "info" : "missing", "Flint, copper, or bronze hoe"));
                    supplies.Add(new("Crop seeds or oak seeds", hasWork ? "info" : "missing", "Matching climate temperature"));
                    break;
                case "carpentry":
                    stations.Add(new("Workplace chest", state, hasWork ? workplace : "No fixed station; works from chest"));
                    chests.Add(new("Supply chest", state, "Holds logs"));
                    chests.Add(new("Store chest", state, "Holds sawed planks"));
                    supplies.Add(new("Saw", hasWork ? "info" : "missing", "Copper or bronze saw"));
                    supplies.Add(new("Wood logs", hasWork ? "info" : "missing", "Placed or regular logs (1 log -> 12 planks)"));
                    break;
                case "weave":
                    stations.Add(new("Workplace chest", state, hasWork ? workplace : "No fixed station; works from chest"));
                    chests.Add(new("Supply chest", state, "Holds flax fibers"));
                    chests.Add(new("Store chest", state, "Holds plain linen"));
                    supplies.Add(new("16 flax fibers", hasWork ? "info" : "missing", "Per square of plain linen"));
                    break;
                case "guard":
                    supplies.Add(new("Spear", "info", "Optional weapon for village defense"));
                    note = "Patrols the village and keeps watch against drifters and wolves.";
                    break;
                default:
                    note = "Lives in the village without an assigned trade.";
                    break;
            }
        }

        internal static List<NeedLine> CatalogModWork(string duty, string defaultState, Func<string, string> nameOf = null)
        {
            var lines = new List<NeedLine>();
            if (string.IsNullOrEmpty(duty)) return lines;
            foreach (var prod in Crafters.Makes(duty))
            {
                string shortCode = Codes.Short(prod.Code);
                string productName = nameOf?.Invoke(shortCode) ?? FriendlyCode(shortCode);
                var work = Handwork.Of(shortCode);
                var bits = new List<string> { $"target {prod.Keep}" };
                if (work?.Tools is { Length: > 0 } tools)
                    bits.Add("tools: " + string.Join(", ", tools));
                if (work?.From is { Length: > 0 } from)
                    bits.Add("needs: " + string.Join(", ", from.Select(f => $"{f.Count} {nameOf?.Invoke(f.Code) ?? FriendlyCode(f.Code)}")));
                lines.Add(new(productName, defaultState, string.Join(" · ", bits)));
            }
            return lines;
        }

        internal static Snapshot Finalize(
            string duty,
            string trade,
            IEnumerable<NeedLine> living,
            IEnumerable<NeedLine> stations,
            IEnumerable<NeedLine> chests,
            IEnumerable<NeedLine> supplies,
            IEnumerable<NeedLine> modWork = null,
            string note = "",
            string project = "",
            string extraLacking = "")
        {
            var livingArr = living?.ToArray() ?? Array.Empty<NeedLine>();
            var stationArr = stations?.ToArray() ?? Array.Empty<NeedLine>();
            var chestArr = chests?.ToArray() ?? Array.Empty<NeedLine>();
            var supplyArr = supplies?.ToArray() ?? Array.Empty<NeedLine>();
            var modArr = modWork?.ToArray() ?? Array.Empty<NeedLine>();

            var missing = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddMiss(string text)
            {
                string clean = (text ?? "").Trim().TrimEnd('.');
                if (clean != "" && seen.Add(clean)) missing.Add(clean);
            }

            foreach (var line in livingArr.Concat(stationArr).Concat(chestArr).Concat(supplyArr))
                if (line.State is "missing" or "busy") AddMiss(line.Label);

            // Include dedicated mod-trade requirements in MissingNow; built-in trades track mod crafts separately unless stuck.
            if (Crafters.Has(duty))
                foreach (var line in modArr)
                    if (line.State is "missing" or "busy") AddMiss(line.Label);

            if (!string.IsNullOrWhiteSpace(extraLacking) &&
                !extraLacking.Contains("building materials", StringComparison.OrdinalIgnoreCase))
            {
                string cleaned = extraLacking.Trim().TrimEnd('.');
                if (missing.All(m => !cleaned.Contains(m, StringComparison.OrdinalIgnoreCase)))
                    AddMiss(cleaned);
            }

            string status = missing.Count == 0
                ? "All listed requirements are met"
                : $"{missing.Count} {(missing.Count == 1 ? "requirement" : "requirements")} missing";

            return new(duty ?? "", trade ?? "Villager", status, missing.ToArray(),
                livingArr, stationArr, chestArr, supplyArr, modArr, note ?? "", project ?? "");
        }

        internal static string FormatVtml(Snapshot s)
        {
            if (s == null) return "<strong>Profession Needs</strong>\n\nNo requirement details available yet.";

            var lines = new List<string>
            {
                $"<font size=\"20\"><strong>Profession Needs</strong></font> — {Plain(s.Trade)}"
            };

            string statusColor = s.MissingNow.Length == 0 ? "#7FCF6B" : "#F2B86B";
            lines.Add($"<font color=\"{statusColor}\"><strong>Status:</strong> {Plain(s.Status)}</font>");

            if (!string.IsNullOrWhiteSpace(s.Project))
                lines.Add($"<strong>Current Project:</strong> {Plain(s.Project)}");

            if (s.MissingNow.Length > 0)
            {
                lines.Add("");
                lines.Add("<font color=\"#E87A6A\"><strong>Needs Right Now</strong></font>");
                foreach (string item in s.MissingNow)
                    lines.Add($"• <font color=\"#F2B86B\">{Plain(item)}</font>");
            }

            void Section(string title, NeedLine[] items)
            {
                if (items == null || items.Length == 0) return;
                lines.Add("");
                lines.Add($"<strong>{Plain(title)}</strong>");
                foreach (var item in items)
                {
                    var (tag, color) = item.State switch
                    {
                        "ok" => ("[OK]", "#7FCF6B"),
                        "missing" => ("[MISSING]", "#E87A6A"),
                        "busy" => ("[BUSY]", "#F2B86B"),
                        "carried" => ("[CARRIED]", "#9AD0EC"),
                        _ => ("[INFO]", "#CFC8BC")
                    };
                    string detail = string.IsNullOrWhiteSpace(item.Detail) ? "" : $" <font color=\"#CFC8BC\">— {Plain(item.Detail)}</font>";
                    lines.Add($"<font color=\"{color}\">{tag}</font> {Plain(item.Label)}{detail}");
                }
            }

            Section("Living", s.Living);
            Section("Workstations", s.Stations);
            Section("Chests", s.Chests);
            Section(s.Duty == "builder" && !string.IsNullOrWhiteSpace(s.Project) ? "Project Materials" : "Materials and Tools", s.Supplies);
            Section("Mod Crafts", s.ModWork);

            if (!string.IsNullOrWhiteSpace(s.Note))
            {
                lines.Add("");
                lines.Add($"<i>{Plain(s.Note)}</i>");
            }

            return string.Join("\n", lines);
        }

        internal static string Spoken(string trade, string rawJson)
        {
            var s = Parse(rawJson) ?? Catalog(trade);
            if (s.MissingNow.Length > 0)
            {
                int shown = Math.Min(6, s.MissingNow.Length);
                string listed = Load.List(s.MissingNow.Take(shown));
                if (s.MissingNow.Length > shown)
                    listed += $", and {s.MissingNow.Length - shown} more";
                return $"Right now I still need {listed}. Open my Needs tab for the full list.";
            }

            string prefix = string.IsNullOrWhiteSpace(s.Project)
                ? "I have everything I need for my work right now."
                : $"For {s.Project}, everything needed right now is ready.";
            return prefix + " Open my Needs tab for the full list.";
        }
    }
}
