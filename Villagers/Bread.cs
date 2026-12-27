using System;

namespace VillageSample
{
    // #622. Flour, dough and bread of every grain that the game can bake.
    internal static class Bread
    {
        internal const int Oven=4, Logs=4, Litre=100; // As many loaves fit into a clay oven, and one fire is enough for all of them.
        internal const int Grist=32, Porridge=16; internal const float Turn=4; // So much grain at one time, and how many seconds each takes in the quern. So much grain stays for the pots of the cook.
        internal const string Water="water"; // What they make when they fill their bucket.
        static readonly string[] kinds={"spelt","rye","flax","rice","cassava","amaranth","sunflower"};

        // The grain that something is made of, or null when it is no flour, no dough and no bread.
        internal static string Kind(string code)
        {
            if (code==null) return null;
            if (code.StartsWith("game:",StringComparison.Ordinal)) code=code["game:".Length..];
            var parts=code.Split('-');
            return parts.Length>1 && parts[0] is "flour" or "dough" or "bread" && Array.IndexOf(kinds,parts[1])>=0 && parts.Length==(parts[0]=="bread" ? 3 : 2) ? parts[1] : null;
        }
        // The flour that this grain gives, when there is a bread of it.
        internal static string Ground(string grain) => grain?.Split('-') is ["grain",var kind] && Array.IndexOf(kinds,kind)>=0 ? "flour-"+kind : null;
        internal static bool Flour(string code) => Kind(code)!=null && Is(code,"flour-");
        internal static bool Raw(string code) => Kind(code)!=null && (Is(code,"dough-") || code.EndsWith("-partbaked",StringComparison.Ordinal));
        internal static bool Burnt(string code) => Kind(code)!=null && code.EndsWith("-charred",StringComparison.Ordinal);
        internal static bool Done(string code) => Kind(code)!=null && code.EndsWith("-perfect",StringComparison.Ordinal);
        static bool Is(string code,string what) => code.StartsWith(what,StringComparison.Ordinal) || code.StartsWith("game:"+what,StringComparison.Ordinal);

        // How many loaves go into the oven: as many as there is flour, water and room for, and never more than they want.
        internal static int Loaves(int flour,int water,int wanted) => Math.Max(1,Math.Min(Oven,Math.Min(Math.Min(flour,water/Litre),wanted)));
    }
}
