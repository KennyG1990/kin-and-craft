using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #203. What somebody hunts for food, and how much of it. It does not know the game, only its names.
    internal static class Meat
    {
        internal const int From=7, Until=16; // In these hours somebody sets out.
        internal const int Batch=6; // So many pieces lie over the fire at one time.
        internal const double Each=280; // What a piece of roasted meat is worth.
        // A piece of fish feeds less than one of meat. (#703)
        internal static double Worth(string code) => code?.StartsWith("fish-",StringComparison.Ordinal)==true ? 100 : Each;
        // The game calls it "Raw redmeat" and "Raw hide (Large)". Nobody says "8 raw redmeats".
        internal static string Called(string code,int count)
        {
            string path=code?.StartsWith("game:",StringComparison.Ordinal)==true ? code["game:".Length..] : "", pieces=count==1 ? "piece" : "pieces", s=count==1 ? "" : "s";
            if (Stew.Full(path)) return count==1 ? "a pot of food" : $"{count} pots of food";
            if (Stew.Meal(path)) return count==1 ? "a bowl of food" : $"{count} bowls of food";
            if (path=="fat") return $"{count} lump{s} of fat";
            if (path.StartsWith("hide-raw-",StringComparison.Ordinal)) return $"{count} {path["hide-raw-".Length..]} hide{s}";
            if (!Raw(path) && !Roasted(path)) return null;
            return $"{count} {pieces} of {(Raw(path) ? "raw" : "roasted")} {Kind(path)}";
        }
        internal static string Kind(string path) => path[..path.IndexOf('-')] is var kind && kind=="redmeat" ? "meat" : kind;

        internal static bool Raw(string code) => Of(code)=="raw";
        internal static bool Roasted(string code) => Of(code)=="cooked";
        static string Of(string code) => code?.Split('-') is [("redmeat" or "bushmeat" or "poultry" or "fish"),var how] ? how : null;
        internal static string Over(string raw) => raw[..^3]+"cooked"; // What becomes of it over a fire.

        // Those that run away. Nobody goes alone for one that fights back, and nobody eats a wolf.
        static readonly HashSet<string> game=new() {"hare","chicken","deer","elk","caribou","gazelle","goat","sheep","pig","moose"};
        internal static bool Game(string path) => game.Contains(path.Split('-')[0]) && !path.Contains("-baby",StringComparison.Ordinal);
        // The last ones of a kind stay, so that there are young ones again: a pair of those with hooves, and one of the small ones, which come back sooner.
        internal static bool Spared(string path,IEnumerable<string> around) => around.Count(o=>Herd.Kind(o)==Herd.Kind(path))<=(path.Split('-')[0] is "hare" or "chicken" ? 1 : 2);

        // Firewood for so many pieces. Burns: seconds for one log of it. The fire has to become hot first.
        internal static int Wood(int pieces,double burns) => (int)Math.Ceiling((pieces*30+30)/Math.Max(1,burns));
        internal static int Pieces(int wood,double burns) => Math.Max(0,(int)((wood*burns-30)/30)); // The other way round.
        // How much there will be to eat when the raw meat is done, for so many people and days.
        internal static double Lacks(double lacks,int raw) => lacks-raw*Each;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // With a spear out of the chest to the animal, and back with the meat.
            static readonly (string verb,string result,string site)[] HuntOps = { ("take_spear","hunt","tools"), ("hunt","stow","patch"), ("stow","deposit","tools") };
            internal static Job HuntJob(string duty,string order) => new(order,duty,"hunting","take_spear",HuntOps);
            // #205. The same way, with a knife, and into the pen.
            internal static Job SlaughterJob(string duty,string order) => new(order,duty,"slaughtering","take_spear",HuntOps);
        }
    }

    internal sealed partial record OrderNote
    {
        internal bool Stalks => Gathers && Whose is Shelf.Game or Shelf.Stock && Gathers;
        internal bool Slaughters => Gathers && Whose==Shelf.Stock; // #205
    }
}
