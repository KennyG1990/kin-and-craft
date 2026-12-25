namespace VillageSample
{
    // Training is an eligibility fact. Only the engine may select an alternative.
    internal static class Duties
    {
        internal static string Training(string trade) => trade switch {
            "Miller" => "mill", "Botanist" => "garden", "Smith" => "smith",
            "Carpenter" => "carpentry", "Weaver" => "weave", "Arborist" => "arborist",
            "Potter" => "potter", "Glassmaker" => "glass", "Cook" => "cook",
            "Baker" => "baker", "Builder" => "builder", "Guard" => "guard", "Breeder" => "breeder", _ => null
        };
        internal static string Label(string duty) => duty switch {
            "mill" => "milling", "garden" => "gardening", "smith" => "smithing",
            "carpentry" => "carpentry", "weave" => "weaving", "arborist" => "forestry",
            "potter" => "pottery", "glass" => "glassmaking", "cook" => "cooking",
            "baker" => "baking", "builder" => "building", "guard" => "keeping watch", "breeder" => "looking after animals", _ => null
        };
        internal static string Role(string duty) => duty switch {
            "mill" => "miller", "garden" => "gardener", "carpentry" => "carpenter", "weave" => "weaver",
            "arborist" => "wood cutter", "glass" => "glassmaker", "breeder" => "animal breeder", "smith" or "potter" or "cook" or "baker" or "builder" or "guard" => duty, _ => null
        };
        // As it is said of somebody.
        internal static string A(string duty) => (Role(duty) is { } role && "aeiou".Contains(role[0]) ? "an " : "a ")+Role(duty);
        internal static bool Specialist(string duty) =>
            duty is "smith" or "arborist" or "glass" or "potter" or "cook" or "baker" or "builder" or "breeder";
        internal static bool Day(string duty) => duty=="mill" || Specialist(duty);
        // Who can live here for good. Without work, or in a trade that knows when to rest. A guard has no orders, only the village.
        internal static bool Stay(string duty) => duty is "home" or "guard" || Day(duty);
        // A duty, and for how long: nothing for a shift, "day", or "stay".
        internal static string Offered(string trade,string request,bool test,out string length)
        {
            string duty=request;
            length="";
            foreach (string word in new[] {"day","stay"})
                if (request?.EndsWith("-"+word,System.StringComparison.Ordinal)==true) (duty,length)=(request[..^(word.Length+1)],word);
            return CanOffer(trade,duty,test) && Lasts(duty,length) ? duty : null;
        }
        internal static bool Lasts(string duty,string length) => length switch { ""=>true, "day"=>Day(duty), "stay"=>Stay(duty), _=>false };
        internal static bool CanOffer(string trade,string duty,bool test) =>
            duty=="home" || (duty!=null && Training(trade)==duty && (test || duty is "mill" or "garden"));
    }
}
