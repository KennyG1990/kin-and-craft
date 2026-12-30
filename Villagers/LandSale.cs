using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // A plot that a player has bought for the community, what they gave for it, and when.
    internal sealed record Deed(int X,int Z,int Price,string By,double Hour);

    // Land for money. A community gets one plot for each of its people for nothing. Whoever wants more of it, or another place, pays with the rusty gears that the traders of the game take.
    internal static class LandSale
    {
        internal const string Money="game:gear-rusty";
        internal const int First=4, More=1, Most=64, Far=192; // The price of the first one, how much more the next one costs, and how many and how far from the middle there can be.
        internal static int Price(int bought) => First+More*bought;

        // Why a plot is not for sale, or null.
        internal static string Refuses(Estate own,(int X,int Z) plot,IEnumerable<Estate> others,int bought) =>
            own.Plots.Contains(plot) ? "ours" : others.Any(o=>o.Plots.Contains(plot)) ? "theirs" : !own.Touches(plot) ? "apart" : bought>=Most ? "most" : Estate.Off(own.Middle,plot)>Far ? "far" : null;

        internal static byte[] Save(Deed[] all) => JsonSerializer.SerializeToUtf8Bytes(all);
        internal static Deed[] Read(byte[] kept)
        {
            if (kept==null) return Array.Empty<Deed>();
            try { return (JsonSerializer.Deserialize<Deed[]>(kept) ?? Array.Empty<Deed>()).Where(d=>d!=null).Take(Most).ToArray(); } catch (JsonException) { return Array.Empty<Deed>(); }
        }
    }
}
