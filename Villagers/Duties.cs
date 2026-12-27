using System.Linq;

namespace VillageSample
{
    // Training is an eligibility fact. Only the engine may select an alternative.
    internal static class Duties
    {
        internal static string Training(string trade) => Known(trade) ?? Crafters.Duty(trade); // #425
        internal static string Known(string trade) => trade switch {
            "Miller" => "mill", "Botanist" => "garden", "Smith" => "smith",
            "Carpenter" => "carpentry", "Weaver" => "weave", "Arborist" => "arborist",
            "Potter" => "potter", "Glassmaker" => "glass", "Cook" => "cook",
            "Baker" => "baker", "Builder" => "builder", "Guard" => "guard", "Breeder" => "breeder", "Farmer" => "farmer", "Butcher" => "butcher", _ => null
        };
        internal static string Label(string duty) => duty switch {
            "mill" => "milling", "garden" => "gardening", "smith" => "smithing",
            "carpentry" => "carpentry", "weave" => "weaving", "arborist" => "forestry",
            "potter" => "pottery", "glass" => "glassmaking", "cook" => "cooking",
            "baker" => "baking", "builder" => "building", "guard" => "keeping watch", "breeder" => "looking after animals", "farmer" => "farming", "butcher" => "slaughtering", _ => Crafters.Of(duty)?.Doing
        };
        internal static string Role(string duty) => duty switch {
            "mill" => "miller", "garden" => "gardener", "carpentry" => "carpenter", "weave" => "weaver",
            "arborist" => "wood cutter", "glass" => "glassmaker", "breeder" => "animal breeder", "smith" or "potter" or "cook" or "baker" or "builder" or "guard" or "farmer" or "butcher" => duty, _ => Crafters.Of(duty)?.Name
        };
        // As it is said of somebody.
        internal static string A(string duty) => (Role(duty) is { } role && "aeiou".Contains(role[0]) ? "an " : "a ")+Role(duty);
        // What this mod has itself.
        internal static bool Own(string duty) => duty is "home" or "workshop" || Crafters.Of(duty)==null && Label(duty)!=null;
        internal static bool Specialist(string duty) =>
            duty is "smith" or "arborist" or "glass" or "potter" or "cook" or "baker" or "builder" or "breeder" or "farmer" or "butcher" || Crafters.Has(duty);
        // One that this mod or another one has, or had. When a mod is not there any more, whoever learned its trade goes on living here.
        internal static bool Word(string duty) => duty is { Length: >0 and <=24 } && duty.All(c=>c is >='a' and <='z');
        // Words for how it stands with an order, and for somebody who has no trade yet.
        internal static bool Taken(string word) => word is "done" or "blocked" or "child";
        static readonly string[] own={"mill","garden","smith","carpentry","weave","arborist","potter","glass","cook","baker","builder","guard","breeder","farmer","butcher"};
        // Whether somebody would take a trade with this name for another one.
        internal static bool Named(string name) => Known(char.ToUpperInvariant(name[0])+name[1..].ToLowerInvariant())!=null || Taken(name.ToLowerInvariant()) || own.Any(d=>name.Equals(d,System.StringComparison.OrdinalIgnoreCase) || name.Equals(Role(d),System.StringComparison.OrdinalIgnoreCase));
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
