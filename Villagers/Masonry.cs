using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #608. Cobblestone of stones and clay, for what stands on the ground. Whoever has too little of either builds with wood, as before.
    internal static class Masonry
    {
        const string Stone="stone-*"; const int Spare=8; // A few stones more than they need, because nobody gets to all of them.
        // #875. A chimney is of stone or it is not there at all, and so is what lies below a fire. No boards do for these.
        internal static bool Must(string kind) => kind.Split('.')[0] is "chimney" or "stone" or "cobble";
        static bool Wants(string kind,IReadOnlyDictionary<string,string[]> style) => kind.Split('.')[0] is "wall" or "stonefloor" or "stone" or "cobble" or "chimney" &&
            (style?.GetValueOrDefault(kind) ?? style?.GetValueOrDefault(kind.Split('.')[0]))?.FirstOrDefault() is { } like && Handwork.Star(like,Handwork.Cobble)!=null;
        // The parts of this plan that are meant to be of it.
        internal static Dictionary<string,int> Parts(Plan plan) => plan.Pieces.Where(p=>Wants(p.Kind,plan.Style)).GroupBy(p=>p.Kind).ToDictionary(g=>g.Key,g=>g.Count());

        // The rock for so many blocks, or null when there is not enough of any. Lies: what the land and the chests have. Only: no other rock than this one.
        internal static string Rock(int blocks,IReadOnlyDictionary<string,int> lies,string only=null)
        {
            int rounds=(blocks+1)/2;
            if (Handwork.Clays.Max(c=>lies.GetValueOrDefault(c))<rounds) return null;
            return lies.Select(l=>(Rock:Handwork.Star(l.Key,Stone),l.Value)).Where(l=>!string.IsNullOrEmpty(l.Rock) && (only==null || l.Rock==only) && Handwork.Rock(Block(l.Rock))!=null && l.Value>=rounds*8+(only==null ? Spare : 0))
                .OrderByDescending(l=>l.Value).ThenBy(l=>l.Rock,StringComparer.Ordinal).Select(l=>l.Rock).FirstOrDefault();
        }
        // Which part is of which stone from the beginning. Hurry: somebody still has no roof, and nobody goes for stones first.
        internal static Dictionary<string,string> Used(Plan plan,bool hurry,Func<IReadOnlyDictionary<string,int>> lies)
        {
            var parts=Parts(plan);
            return hurry || parts.Count==0 || Rock(parts.Values.Sum(),lies()) is not { } rock ? new() : parts.ToDictionary(p=>p.Key,_=>Block(rock));
        }
        // #875. The same for a building of the pattern book. What has to be of stone comes first, and the rest is too when there is enough for all of it. Null when it is not even enough for that.
        internal static Dictionary<string,string> Needed(Plan plan,IReadOnlyDictionary<string,int> lies)
        {
            var parts=Parts(plan); var must=parts.Where(p=>Must(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
            foreach (var some in new[] {parts,must}) if (some.Count>0 && Rock(some.Values.Sum(),lies) is { } rock) return some.ToDictionary(p=>p.Key,_=>Block(rock));
            return must.Count==0 ? new() : null;
        }
        // #689. Walls that are meant to be of cob are of cob from the first block on. There are always some boards in the chest, for the floor, and they would take those.
        // The same for a roof of sod. Two pieces of thatch that are left over from the last house would decide about all of it.
        internal static Dictionary<string,string> Earthen(Plan plan)
        {
            string First(string kind) => (plan.Style?.GetValueOrDefault(kind) ?? plan.Style?.GetValueOrDefault(kind.Split('.')[0]))?.FirstOrDefault();
            return plan.Pieces.Select(p=>p.Kind).Distinct().Where(k=>First(k)==Handwork.Cob || k=="roof" && Handwork.OfEarth(First(k))).ToDictionary(k=>k,k=>k=="roof" ? Handwork.Turfed : Handwork.Cob);
        }
        internal static string Block(string rock) => Handwork.Cobble.Replace("*",rock);
    }
}
