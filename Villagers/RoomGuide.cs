using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #221. What every room needs, in words, for the handbook. It comes from the same list that the village goes by.
    internal static class RoomGuide
    {
        internal delegate string Words(string key,params object[] with);

        internal static string Text(RoomKinds kinds,Words say)
        {
            string Thing(string what,int count) => say("thing-"+what.Replace(' ','-')+(count==1 ? "" : "-many"));
            string Need(string what,int count) => what switch
            {
                "floor" or "doors" or "outside" or "sun" or "cool" or "children" or "wood" or "material" or "casks" or "stairs" or "up" => say("guide-"+what,count),
                _ => say("guide-count",count,Thing(what,count))
            };
            string Limit(string what,int count) => what switch
            {
                "side" or "narrow" or "doors" or "rooms" or "floor" or "sun" or "up" => say("guide-most-"+what,count),
                "outside" => say("guide-most-outside"),
                _ => count==0 ? say("guide-no",Thing(what,2)) : say("guide-most",count,Thing(what,count))
            };
            string Row(RoomKind kind)
            {
                bool walls=kind.Least["walls"]>0, roof=kind.Least["roof"]>0;
                var needs=kind.Least.Where(l=>l.Value>0 && l.Key is not ("walls" or "roof") && !(l.Key=="bed" && kind.Least.ContainsKey("pairs"))).Select(l=>Need(l.Key,l.Value));
                // Beds do not belong into any workroom, so that is said once for all of them.
                var limits=kind.Most.Where(l=>l.Key is not ("walls" or "roof" or "bed") || l.Key=="bed" && l.Value>0 && kind.Least.TryGetValue("bed",out int least) && l.Value!=least).Select(l=>Limit(l.Key,l.Value));
                string text=string.Join(", ",needs.Concat(limits));
                if (kind.Most.TryGetValue("walls",out int open) && open==0) return text+". "+say("guide-open");
                if (kind.Most.TryGetValue("roof",out int bare) && bare==0) return text+". "+say("guide-sky");
                return text+(walls && roof ? "" : ". "+say(roof ? "guide-nowalls" : "guide-noroof"));
            }
            var lines=new List<string> {say("guide-rooms-intro")};
            foreach (string group in kinds.All.Select(k=>k.Group).Distinct().OrderBy(g=>Array.IndexOf(order,g)))
            {
                lines.Add($"<br><strong>{say("guide-group-"+group)}</strong>");
                foreach (var room in kinds.All.Where(k=>k.Group==group).GroupBy(k=>k.Name).OrderBy(r=>say("room-"+r.Key),StringComparer.CurrentCulture))
                    lines.Add($"<i>{say("room-"+room.Key)}</i>: {string.Join(". "+say("guide-or")+" ",room.Select(r=>Row(r).TrimEnd('.')).Distinct())}.");
            }
            lines.Add("<br>"+say("guide-named",string.Join(", ",kinds.Names.Where(n=>kinds.All.All(k=>k.Name!=n)).Select(n=>say("room-"+n).ToLowerInvariant()))));
            return string.Join("<br>",lines);
        }
        static readonly string[] order={"living","food","work","storage","community","farm"};
    }
}
