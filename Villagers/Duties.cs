namespace VillageSample
{
    // Training is an eligibility fact. Only the engine may select an alternative.
    internal static class Duties
    {
        internal static string Training(string trade) => trade switch {
            "Miller" => "mill", "Botanist" => "garden", "Smith" => "smith",
            "Carpenter" => "carpentry", "Weaver" => "weave", "Arborist" => "arborist",
            "Potter" => "potter", "Glassmaker" => "glass", "Cook" => "cook",
            "Baker" => "baker", "Builder" => "builder", _ => null
        };
        internal static string Label(string duty) => duty switch {
            "mill" => "milling", "garden" => "gardening", "smith" => "smithing",
            "carpentry" => "carpentry", "weave" => "weaving", "arborist" => "forestry",
            "potter" => "pottery", "glass" => "glassmaking", "cook" => "cooking",
            "baker" => "baking", "builder" => "building", _ => null
        };
        internal static bool Specialist(string duty) =>
            duty is "smith" or "arborist" or "glass" or "potter" or "cook" or "baker" or "builder";
        internal static bool Day(string duty) => duty=="mill" || Specialist(duty);
        internal static string Offered(string trade,string request,bool test,out bool day)
        {
            day=request?.EndsWith("-day",System.StringComparison.Ordinal)==true;
            string duty=day ? request[..^4] : request;
            return CanOffer(trade,duty,test) && (!day || Day(duty)) ? duty : null;
        }
        internal static bool CanOffer(string trade,string duty,bool test) =>
            duty=="home" || (duty!=null && Training(trade)==duty && (test || duty is "mill" or "garden"));
    }
}
