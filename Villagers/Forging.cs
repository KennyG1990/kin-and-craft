using System;
using System.Linq;

namespace VillageSample
{
    // #639. What a smith makes out of one ingot of copper and a stick: the tool, its head, and how many blows of the hammer that takes at most.
    internal sealed record Forging(string Tool,string Head,string Called,int Uses)
    {
        internal const int Worn=8, Copper=20; // A tool with so few uses left counts as gone. Nuggets or bits for one ingot.
        // What a village has to have, in this order. Without a hammer there is no other tool.
        internal static readonly Forging[] All=
        {
            new("hammer-copper","hammerhead-copper","copper hammer",45),
            new("axe-felling-copper","axehead-copper","copper felling axe",40),
            new("saw-copper","sawblade-copper","copper saw",66),
            new("pickaxe-copper","pickaxehead-copper","copper pickaxe",50)
        };
        internal static Forging Of(string tool) => All.FirstOrDefault(f=>f.Tool==tool) ?? All[0];
        internal Trade From(Trade hammer) => hammer with {Goods=hammer.Goods.Select(g=>g.Code==All[0].Tool ? g with {Uses=Uses} : g).ToArray(),Makes=new[] {Tool}};
        // Left: the most uses that one of this kind still has. They make the next hammer while the old one is good for another one.
        internal static Forging Next(Func<string,int> left) => All.FirstOrDefault(f=>left(f.Tool)<=(f==All[0] ? 2*All.Max(a=>a.Uses) : Worn));
    }
}
