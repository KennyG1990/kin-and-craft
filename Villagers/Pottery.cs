using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #482, #800, #817. What a potter makes: bowls, cooking pots, and validated blue-clay smith molds.
    internal static class Pottery
    {
        internal readonly record struct ClayRecipeInfo(int RecipeId, string RawPath, int Voxels, int OutputSize, bool MatchesBlueClay);

        private sealed record VesselSpec(string RawPath, string FiredPath, string CalledName, string WorkKeyName, bool SmithMold);

        private static readonly IReadOnlyDictionary<string, VesselSpec> Vessels = new Dictionary<string, VesselSpec>(StringComparer.Ordinal)
        {
            ["bowl-blue"] = new("bowl-blue-raw", "bowl-blue-fired", "clay bowl", "blue-clay-bowl", false),
            ["claypot-blue"] = new("claypot-blue-raw", "claypot-blue-fired", "cooking pot", "blue-clay-pot", false),
            ["crucible-blue"] = new("crucible-blue-raw", "crucible-blue-fired", "crucible", "blue-clay-crucible", true),
            ["ingotmold-blue"] = new("ingotmold-blue-raw", "ingotmold-blue-fired", "ingot mold", "blue-clay-ingot-mold", true),
            ["toolmold-blue-hammer"] = new("toolmold-blue-raw-hammer", "toolmold-blue-fired-hammer", "hammer mold", "blue-clay-hammer-mold", true),
            ["toolmold-blue-pickaxe"] = new("toolmold-blue-raw-pickaxe", "toolmold-blue-fired-pickaxe", "pickaxe mold", "blue-clay-pickaxe-mold", true),
            ["toolmold-blue-anvil"] = new("toolmold-blue-raw-anvil", "toolmold-blue-fired-anvil", "anvil mold", "blue-clay-anvil-mold", true),
        };

        private static readonly IReadOnlyDictionary<string, string> RawToVessel =
            Vessels.ToDictionary(kv => kv.Value.RawPath, kv => kv.Key, StringComparer.Ordinal);

        private static readonly IReadOnlyDictionary<string, string> FiredToVessel =
            Vessels.ToDictionary(kv => kv.Value.FiredPath, kv => kv.Key, StringComparer.Ordinal);

        internal static readonly Trade Pot = Trade.All["potter"].With(4, "clay-blue") with { Makes = new[] { "claypot-blue-fired" } };

        private static VesselSpec Spec(string vessel, string context = null) =>
            vessel != null && Vessels.TryGetValue(vessel, out var spec)
                ? spec
                : throw new InvalidOperationException((context ?? "Unsupported pottery vessel") + ": " + (vessel ?? "<null>"));

        internal static bool Known(string vessel) => vessel != null && Vessels.ContainsKey(vessel);
        internal static bool IsSmithMold(string vessel) => Spec(vessel).SmithMold;
        internal static string FromRaw(string raw) => raw != null && RawToVessel.TryGetValue(raw, out var vessel) ? vessel : null;
        internal static string FromFired(string fired) => fired != null && FiredToVessel.TryGetValue(fired, out var vessel) ? vessel : null;
        internal static string Raw(string vessel) => Spec(vessel).RawPath;
        internal static string Fired(string vessel) => Spec(vessel).FiredPath;
        internal static string Called(string vessel) => Spec(vessel).CalledName;
        internal static string WorkKey(string vessel) => Spec(vessel).WorkKeyName;

        internal static string Of(Trade trade) =>
            trade?.Makes is { Length: 1 } && FromFired(trade.Makes[0]) is { } vessel
                ? vessel
                : throw new InvalidOperationException("Unsupported pottery trade");

        // The game forms everything out of small pieces. It begins with 64 of them, and each further clay gives 25.
        internal static int Clay(int pieces) => Math.Max(1, (int)Math.Ceiling((pieces - 64) / 25.0));

        internal static ClayRecipeInfo ResolveStart(IEnumerable<ClayRecipeInfo> recipes, string vessel, int tradeClay)
        {
            var spec = Spec(vessel);
            if (tradeClay <= 0) throw new InvalidOperationException("Invalid clay budget for a " + spec.CalledName);
            var all = recipes?.ToArray() ?? Array.Empty<ClayRecipeInfo>();
            var matches = all.Where(r => r.MatchesBlueClay && r.OutputSize == 1 && r.RawPath == spec.RawPath).ToArray();
            if (matches.Length == 0) throw new InvalidOperationException("Missing clayforming recipe for a " + spec.CalledName);
            if (matches.Length > 1) throw new InvalidOperationException("Ambiguous clayforming recipe for a " + spec.CalledName);
            var match = matches[0];
            if (all.Count(r => r.RecipeId == match.RecipeId) > 1)
                throw new InvalidOperationException("Ambiguous clayforming recipe id for a " + spec.CalledName);
            int needed = Clay(match.Voxels);
            if (spec.SmithMold)
            {
                if (needed != tradeClay)
                    throw new InvalidOperationException("Clay cost mismatch for a " + spec.CalledName);
            }
            else if (needed > tradeClay)
            {
                throw new InvalidOperationException("A " + spec.CalledName + " takes more clay");
            }
            return match;
        }

        internal static (string Vessel, ClayRecipeInfo Recipe) RebindReload(IEnumerable<ClayRecipeInfo> recipes, int savedRecipeId, string savedVessel, int savedClay)
        {
            var all = recipes?.ToArray() ?? Array.Empty<ClayRecipeInfo>();
            string vessel;
            if (!string.IsNullOrEmpty(savedVessel))
            {
                Spec(savedVessel, "Unsupported pottery vessel on reopen");
                vessel = savedVessel;
            }
            else
            {
                var byId = all.Where(r => r.RecipeId == savedRecipeId).ToArray();
                if (byId.Length != 1 || !byId[0].MatchesBlueClay || byId[0].OutputSize != 1 || FromRaw(byId[0].RawPath) is not { } legacy)
                    throw new InvalidOperationException("Missing or ambiguous clayforming recipe on reopen");
                vessel = legacy;
            }
            var match = ResolveStart(all, vessel, savedClay);
            return (vessel, match);
        }
    }

    // #483. The stew of the game: two pieces of meat for each serving, and mushrooms when there are some.
    internal static class Stew
    {
        internal const string Recipe="meatystew", Porridge="porridge";
        internal static bool Cooks(string makes) => makes is Recipe or Porridge;
        internal const double Mash=480; // #620. What two pieces of most kinds of grain give in a porridge. Flax gives half of it.
        internal static bool Grain(string path) => path?.StartsWith("grain-",StringComparison.Ordinal)==true;
        internal const int Most=6; // So many servings fit into one pot.
        internal const double Each=840; // What two pieces of meat give in a stew.
        internal static bool Takes(string path) => path is "redmeat-raw" or "poultry-raw" or "fish-raw" || Grain(path);
        internal static bool Beside(string path) => path?.StartsWith("mushroom-",StringComparison.Ordinal)==true || path is "vegetable-cabbage" or "vegetable-carrot" or "vegetable-onion" or "vegetable-parsnip" or "vegetable-turnip"; // #486
        internal static bool Pot(string path) => Is(path,"claypot-","-fired");
        internal static bool Full(string path) => Is(path,"claypot-","-cooked");
        internal static bool Bowl(string path) => Is(path,"bowl-","-fired");
        internal static bool Meal(string path) => Is(path,"bowl-","-meal");
        static bool Is(string path,string from,string to) => path?.StartsWith(from,StringComparison.Ordinal)==true && path.EndsWith(to,StringComparison.Ordinal);

        // For the evenings of two days, as far as the meat goes. Nobody needs a whole serving at once.
        internal static int Servings(int people,int meat,double each=Each) => Math.Min(Math.Min(Most,meat/2),Math.Max(1,(int)Math.Ceiling(people*2*Hunger.Meal/each)));
        // #620. A pot is worth the fire when at least half of them get something out of it.
        internal static bool Enough(int people,int servings,double each=Mash) => servings>0 && Portions(servings,each)*2>=people;
        // Firewood for it. Burns: seconds for one log. The game takes a third of what each piece would need alone, and 40 seconds at least.
        internal static int Wood(int servings,bool mushrooms,double burns) => (int)Math.Ceiling((Math.Max(40,servings*(60+(mushrooms ? 20 : 0))/3.0)+75)/Math.Max(1,burns));
        // How many can eat from so many servings, each until they are full.
        internal static int Portions(double servings,double each) => each<=0 ? 0 : (int)Math.Floor(servings*each/Hunger.Meal+.25);
        // What somebody takes of it, in servings. When the rest is too little for the next one they take that, too. Otherwise it would lie in the pot for days, and nobody could cook.
        internal static double Share(double servings,double each,double fed) => each<=0 ? 0 : Math.Min(servings,Math.Clamp((100-fed)*Hunger.Meal/100/each,.1,1)) is var takes && Portions(servings-takes,each)==0 ? servings : takes;
    }
}
