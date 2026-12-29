using System;

namespace VillageSample
{
    // #482. What a potter makes: a bowl, or a cooking pot when nobody has one.
    internal static class Pottery
    {
        internal static readonly Trade Pot=Trade.All["potter"].With(4,"clay-blue") with {Makes=new[] {"claypot-blue-fired"}};
        internal static string Of(Trade trade) => trade.Makes[0][..^"-fired".Length];
        internal static string Called(string vessel) => vessel.StartsWith("claypot-",StringComparison.Ordinal) ? "cooking pot" : "clay bowl";
        // The game forms everything out of small pieces. It begins with 64 of them, and each further clay gives 25.
        internal static int Clay(int pieces) => Math.Max(1,(int)Math.Ceiling((pieces-64)/25.0));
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
        internal static bool Takes(string path) => path is "redmeat-raw" or "poultry-raw" || Grain(path);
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
