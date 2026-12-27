using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #184. How much of each good the village wants to have. Below it somebody makes more.
    internal static class StockLevel
    {
        internal const int Most=9999;
        internal const int Spare=4; // How many times as much they make at most when somebody else needs it.
        // What the player said counts, and otherwise what the mod says.
        internal static int Wanted(IReadOnlyDictionary<string,int> said,IReadOnlyDictionary<string,int> usual,string duty) =>
            Math.Clamp(said?.TryGetValue(duty,out int n)==true ? n : usual.GetValueOrDefault(duty),0,Most);
        // What they make first is what they work for. The rest comes with it.
        internal static int Count(Trade trade,IEnumerable<(string Code,int Count)> store) =>
            trade.Makes.Length==0 ? 0 : store.Where(s=>s.Code?.StartsWith(Codes.Full(trade.Makes[0]),StringComparison.Ordinal)==true).Sum(s=>s.Count);
    }
}
