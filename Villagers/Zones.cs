using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // A part of the land that a player has set aside for one kind of building. Rows are its blocks: x and z where a row begins, and how long it is.
    internal sealed record Zone(int Id,string Kind,string Name,int[] Rows)
    {
        internal int Size => Rows.Where((_,n)=>n%3==2).Sum();
        internal IEnumerable<(int X,int Z)> Cells { get { for (int n=0;n+2<Rows.Length;n+=3) for (int x=0;x<Rows[n+2];x++) yield return (Rows[n]+x,Rows[n+1]); } }
    }

    // What a player wants where. It is a wish about new buildings: nothing that stands is ever taken down for it, and without any zone they build where they like.
    internal sealed class Zones
    {
        internal const string Homes="homes", Crafts="crafts", Industry="industry", Stores="stores", Fields="fields", Animals="animals", Middle="middle", Defence="defence", Free="free";
        internal static readonly string[] Kinds={Homes,Crafts,Industry,Stores,Fields,Animals,Middle,Defence,Free};
        internal const int Most=64, LongestName=32, Widest=256; // Zones of one community, letters of a name, and blocks along one side of a box.
        internal static readonly Zones None=new(Array.Empty<Zone>());
        readonly Dictionary<(int X,int Z),Zone> cells=new();
        internal IReadOnlyList<Zone> All { get; }

        internal Zones(IEnumerable<Zone> all)
        {
            All=all.Where(z=>z.Rows.Length>0).ToArray();
            foreach (var z in All) foreach (var c in z.Cells) cells[c]=z;
        }
        // The same with land on which nobody but its owner builds. Nobody has drawn that, so it is never saved.
        internal Zones With(IReadOnlyCollection<(int X,int Z)> theirs) => theirs.Count==0 ? this : new(All.Append(new(0,Free,null,Rows(theirs))));
        internal Zone At(int x,int z) => cells.GetValueOrDefault((x,z));
        internal bool Any(string kind) => All.Any(z=>z.Kind==kind);
        internal bool Kept(int x,int z) => cells.Count>0 && At(x,z)?.Kind==Free;
        // Where nobody digs a hole for clay or stone. Land that is set aside stays level, except where the smoke and the dirt belong.
        internal bool Whole(int x,int z) => cells.Count>0 && At(x,z) is { } there && there.Kind!=Industry;
        // What a wall costs more there. It runs through a zone for it where there is one, and rather not through one for something else.
        internal int Wall(int x,int z) => cells.Count==0 ? 0 : At(x,z) is not { } there ? Any(Defence) ? 4 : 0 : there.Kind==Defence ? 0 : 8;

        // Whether a building of this kind may stand on a block. Own: only in a zone that is meant for it. Otherwise also where nobody has said anything, but never in one for something else.
        internal bool Fits(string kind,int x,int z,bool own) => cells.Count==0 ? !own : At(x,z) is { } there ? there.Kind==kind : !own;

        // Where they look for a place, one after the other: in a zone for it before land that nobody has said anything about, behind the wall before the land outside of it, and close to the
        // middle before all of their land. Near and wide are how far that is.
        internal static IEnumerable<(bool Own,bool Walled,int Far)> Rounds(bool zoned,bool walled,int near,int wide)
        {
            foreach (bool own in zoned ? new[] {true,false} : new[] {false})
                foreach (bool wall in walled ? new[] {true,false} : new[] {false})
                {
                    yield return (own,wall,near);
                    if (wide>near) yield return (own,wall,wide);
                }
        }

        // What a building is mainly for. A house stays a home, whatever they do in there besides, and whatever is hot or smokes is industry.
        internal static string For(string plan) => plan switch
        {
            null or "" or "home" => Homes, "store" => Stores, "pen" => Animals, "vegetable garden" or "field" or "garden" or "greenhouse" => Fields,
            "smithy" or "glassworks" or "kiln" or "coal" or "charcoal pit" => Industry, _ => Crafts
        };

        static IEnumerable<(int X,int Z)> Box((int X,int Z) a,(int X,int Z) b)
        {
            // It counts how wide the box is, and not up to its last block: after the highest number comes the lowest one, and that would never end.
            int west=Math.Min(a.X,b.X), north=Math.Min(a.Z,b.Z), wide=Math.Max(a.X,b.X)-west, deep=Math.Max(a.Z,b.Z)-north;
            for (int z=0;z<=deep;z++) for (int x=0;x<=wide;x++) yield return (west+x,north+z);
        }
        static int[] Rows(IEnumerable<(int X,int Z)> of)
        {
            var rows=new List<int>();
            foreach (var (x,z) in of.Distinct().OrderBy(c=>c.Z).ThenBy(c=>c.X))
                if (rows.Count>0 && rows[^2]==z && rows[^3]+rows[^1]==x) rows[^1]++; else rows.AddRange(new[] {x,z,1});
            return rows.ToArray();
        }
        Zones Without(HashSet<(int X,int Z)> gone) => new(All.Select(z=>z.Cells.Any(gone.Contains) ? z with {Rows=Rows(z.Cells.Where(c=>!gone.Contains(c)))} : z));

        // A box that somebody drags over the land. It takes over what lay there, and joins those of the same kind that it touches. Null and the reason when it cannot be.
        internal (Zones Now,string Problem) Draw(string kind,(int X,int Z) a,(int X,int Z) b,Func<int,int,bool> ours)
        {
            if (kind!="" && !Kinds.Contains(kind)) return (null,"kind");
            if (Math.Abs((long)a.X-b.X)>=Widest || Math.Abs((long)a.Z-b.Z)>=Widest) return (null,"large");
            var box=Box(a,b).Where(c=>ours(c.X,c.Z)).ToHashSet();
            if (box.Count==0) return (null,"outside");
            var rest=Without(box);
            if (kind=="") return (rest,null); // The rubber.
            var touches=rest.All.Where(z=>z.Kind==kind && z.Cells.Any(c=>box.Contains((c.X+1,c.Z)) || box.Contains((c.X-1,c.Z)) || box.Contains((c.X,c.Z+1)) || box.Contains((c.X,c.Z-1)))).ToList();
            // The one below the box goes on, with its name, also when all of it lay there.
            var first=All.FirstOrDefault(z=>z.Kind==kind && z.Cells.Any(box.Contains)) ?? touches.FirstOrDefault();
            var one=new Zone(first?.Id ?? (All.Count==0 ? 1 : All.Max(z=>z.Id)+1),kind,first?.Name ?? touches.Select(t=>t.Name).FirstOrDefault(n=>n!=null),Rows(box.Concat(touches.SelectMany(t=>t.Cells)).Concat(rest.All.Where(z=>z.Id==first?.Id).SelectMany(z=>z.Cells))));
            var all=rest.All.Where(z=>z.Id!=one.Id && !touches.Contains(z)).Append(one).OrderBy(z=>z.Id).ToArray();
            return all.Length>Most ? (null,"many") : (new(all),null);
        }
        internal (Zones Now,string Problem) Turn(int id,string kind) => All.All(z=>z.Id!=id) ? (null,"gone") : !Kinds.Contains(kind) ? (null,"kind") : (new(All.Select(z=>z.Id==id ? z with {Kind=kind} : z)),null);
        internal (Zones Now,string Problem) Call(int id,string name)
        {
            name=name?.Trim() ?? "";
            return All.All(z=>z.Id!=id) ? (null,"gone") : name.Length>LongestName || name.Any(c=>char.IsControl(c) || c is '<' or '>') ? (null,"name") : (new(All.Select(z=>z.Id==id ? z with {Name=name=="" ? null : name} : z)),null);
        }
        internal (Zones Now,string Problem) Drop(int id) => All.All(z=>z.Id!=id) ? (null,"gone") : (new(All.Where(z=>z.Id!=id)),null);

        internal byte[] Save() => JsonSerializer.SerializeToUtf8Bytes(All);
        // One that nobody can read is left out. That costs a wish and no building.
        internal static Zones Read(byte[] saved)
        {
            if (saved==null) return None;
            try
            {
                var ids=new HashSet<int>();
                return new((JsonSerializer.Deserialize<Zone[]>(saved) ?? Array.Empty<Zone>()).Where(z=>z is { Rows: not null } && Kinds.Contains(z.Kind) && z.Rows.Length%3==0 && z.Rows.Length>0 &&
                    z.Rows.Where((_,n)=>n%3==2).All(n=>n is >0 and <=4*Widest) && ids.Add(z.Id)).Take(Most));
            }
            catch (JsonException) { return None; }
        }
    }
}
