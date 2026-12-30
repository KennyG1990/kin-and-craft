using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        internal sealed record Labelled(Site At,string Kind);
        string LabelsKey => Kept("shelves");
        Dictionary<Site,string> labels;
        // What a player says about a chest: one kind of goods, or everything.
        Dictionary<Site,string> Labels
        {
            get
            {
                if (labels!=null) return labels;
                try { return labels=save.GetData(LabelsKey) is { } raw ? (JsonSerializer.Deserialize<Labelled[]>(raw) ?? Array.Empty<Labelled>()).Where(l=>l?.At!=null && Sorting.Known(l.Kind)).GroupBy(l=>l.At).ToDictionary(g=>g.Key,g=>g.First().Kind) : new(); }
                catch (JsonException e) { api.Logger.Warning("Nobody knows any more what the chests are meant for: {0}",e.Message); return labels=new(); }
            }
        }
        // Why it cannot be, or null.
        string Label(Register v,IPlayer who,int[] box,string kind)
        {
            if (!May(v,who,Right.Stock)) return "stock";
            if (box is not { Length: 3 } || !string.IsNullOrEmpty(kind) && !Sorting.Known(kind)) return "kind";
            var at=new Site(box[0],box[1],box[2],v.Centre.Dimension);
            if (!Everybodys(v).Contains(at)) return "chest";
            if (string.IsNullOrEmpty(kind)) Labels.Remove(at); else Labels[at]=kind;
            save.StoreData(LabelsKey,JsonSerializer.SerializeToUtf8Bytes(Labels.Select(l=>new Labelled(l.Key,l.Value)).ToArray()));
            tidied=double.MinValue; // Somebody sees to it at once.
            return null;
        }

        // Those that everybody uses, without the one for the materials of a building.
        HashSet<Site> Everybodys(Register v)
        {
            var worked=(v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values).Append(Trunk).ToHashSet();
            return Piles.Where(p=>!worked.Contains(p)).ToHashSet();
        }
        // The shared chests in the building at this place, or the single one that stands there.
        LandChest[] Goods(Register v,int[] at)
        {
            if (at is not { Length: >=2 }) return Array.Empty<LandChest>();
            var cells=places.It?.Where(p=>p.State!="planned" && p.Cells.Contains((at[0],at[1]))).OrderBy(p=>p.Rows.Length).FirstOrDefault()?.Cells.ToHashSet() ?? new() {(at[0],at[1])};
            var self=Rights(v);
            return Everybodys(v).Where(p=>cells.Contains((p.X,p.Z))).OrderBy(p=>p.Y).ThenBy(p=>p.Z).ThenBy(p=>p.X).Take(32).Select(p=>(p,Chest:ChestAt(p,self))).Where(c=>c.Chest!=null)
                .Select(c=>(c.p,Holds:Shelved(c.Chest))).Select(c=>new LandChest(c.p.X,c.p.Y,c.p.Z,c.Holds.Leads,Labels.GetValueOrDefault(c.p),new(c.Holds.Kinds),c.Holds.Empty)).ToArray();
        }
    }
}
