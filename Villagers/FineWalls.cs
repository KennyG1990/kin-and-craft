using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample.Library;

namespace VillageSample
{
    // #540. A wall out of the pieces of a kit, with a walk, towers and a gatehouse, where a community has the trees for it. Everybody else puts trunks into a bank of earth.
    internal static class FineWalls
    {
        internal static int Tree=6; // So many logs somebody gets out of a tree that is near, and those that grow again meanwhile come on top.

        internal static IEnumerable<string> Kinds(Kit kit) => kit.Pieces.Where(p=>!p.Water).SelectMany(p=>p.M.Parts.Concat(p.M.Below)).Concat(kit.Columns.Values.SelectMany(c=>c.Up.Concat(c.Crown)))
            .Select(q=>q.Look=="" ? q.Role : q.Role+"."+q.Look).Append(kit.Foot).Distinct();
        // What each part of a kit can be made of by hand, or null when somebody would have to bring one of them.
        internal static Dictionary<string,string> Made(Kit kit,IReadOnlyDictionary<string,string[]> style,string rock=null)
        {
            var made=new Dictionary<string,string>();
            foreach (string kind in Kinds(kit)) if (Handwork.For(kind,null,style,"oak",rock:rock) is { } code) made[kind]=code; else return null;
            return made;
        }
        // The kits that people have the hands for. Each community likes another one best. Ropes: how many they could twist out of what grows there. A draw gate takes some (#627).
        internal static (Kit Kit,Style Style,Dictionary<string,string> Made)[] Liked(IReadOnlyList<(Kit Kit,Style Style)> all,int village,string rock=null,int ropes=0)
        {
            var able=all.OrderBy(k=>k.Kit.Name,StringComparer.Ordinal).Select(k=>new[] {ropes>0 ? k.Kit.Gated(ropes) : null,k.Kit.Gated(0)}.Where(g=>g!=null).Select(g=>(Kit:g,k.Style,Made: Made(g,k.Style.Lying,rock))).Where(g=>g.Made!=null).ToArray()).Where(k=>k.Length>0).ToArray();
            return able.SelectMany((_,n)=>able[(village+n)%able.Length]).ToArray(); // Where the larger gatehouse has no room the other one may have.
        }
        // What all of it takes from the land: logs, dry grass and so on.
        internal static Dictionary<string,int> Price(Ramparts.Ring ring,Dictionary<string,string> made) =>
            Handwork.Plan(ring.Sections.SelectMany(s=>s.Parts).GroupBy(p=>made[p.Look=="" ? p.Role : made.ContainsKey(p.Role+"."+p.Look) ? p.Role+"."+p.Look : p.Role]).Select(g=>KeyValuePair.Create(g.Key,g.Count())),new Dictionary<string,int>()).Raw;
        internal static int Logs(Dictionary<string,int> raw) => raw.Where(r=>Handwork.Star(r.Key,Handwork.Logs)!=null).Sum(r=>r.Value);

        // What to dig out for each section, or null when there is not enough earth. One row is left between the wall and the ditch, so that the bank stays where it is. Nobody digs up a way.
        const int Rows=3, Far=6;
        internal static Dictionary<Ramparts.Section,Cell[]> Ditch(Ramparts.Ring ring,Dictionary<string,string> made,Func<int,int,int?> level,Func<int,int,int> loam,Func<int,int,bool> paved)
        {
            // A little more than that, because nobody gets to a corner here and there.
            int Needs(Ramparts.Section s) => (s.Parts.Count(p=>(made.GetValueOrDefault(p.Look=="" ? p.Role : p.Role+"."+p.Look) ?? made.GetValueOrDefault(p.Role))==Handwork.Packed)*11+9)/10;
            var order=ring.Order.ToArray(); int all=order.Sum(Needs);
            if (all==0) return null;
            var wall=ring.Sections.SelectMany(s=>s.Feet.Keys.Concat(s.Parts.Select(p=>(p.At.X,p.At.Z)))).ToHashSet(); var ways=new HashSet<(int,int)>();
            foreach (var p in ring.Sections.SelectMany(s=>s.Parts).Where(p=>Kit.Opens(p.Role)))
                for (int far=-10;far<=10;far++) for (int off=-2;off<=2;off++) { var c=Dir.Step(p.At,p.Side,far); ways.Add(p.Side is "north" or "south" ? (c.X+off,c.Z) : (c.X,c.Z+off)); }
            // How far each column outside is from the wall.
            var rows=new Dictionary<(int X,int Z),int>(); var edge=wall.ToArray();
            for (int row=1;row<=Rows+1;row++)
            {
                edge=edge.SelectMany(c=>new[] {(c.Item1+1,c.Item2),(c.Item1-1,c.Item2),(c.Item1,c.Item2+1),(c.Item1,c.Item2-1)}).Distinct().Where(c=>!wall.Contains(c) && !ring.Inside.Contains(c) && !rows.ContainsKey(c)).ToArray();
                foreach (var c in edge) rows[c]=row;
            }
            // In the middle it is two blocks deep, so everybody gets out of it.
            var open=rows.Where(r=>r.Value>1 && !ways.Contains(r.Key) && !paved(r.Key.X,r.Key.Z) && level(r.Key.X,r.Key.Z)!=null && loam(r.Key.X,r.Key.Z)>0).ToDictionary(r=>r.Key,r=>r.Value);
            bool Middle((int X,int Z) c) => open[c]==3 && loam(c.X,c.Z)>1 && new[] {(c.X+1,c.Z),(c.X-1,c.Z),(c.X,c.Z+1),(c.X,c.Z-1)}.All(o=>level(o.Item1,o.Item2) is { } y && Math.Abs(y-level(c.X,c.Z).Value)<=1);
            var free=new HashSet<(int X,int Z)>(open.Keys); var dug=order.ToDictionary(s=>s,_=>new List<Cell>(),ReferenceEqualityComparer.Instance as IEqualityComparer<Ramparts.Section>);
            void Dig(Ramparts.Section s,int many)
            {
                var feet=s.Feet.Keys.ToArray(); int west=feet.Min(c=>c.X)-Far,east=feet.Max(c=>c.X)+Far,north=feet.Min(c=>c.Z)-Far,south=feet.Max(c=>c.Z)+Far;
                // Not down a slope. Nobody would get back up from there.
                bool Close((int X,int Z) c) => feet.MinBy(f=>(f.X-c.X)*(f.X-c.X)+(f.Z-c.Z)*(f.Z-c.Z)) is var foot && Math.Abs(level(c.X,c.Z).Value-s.Feet[foot].Stand)<=2;
                foreach (var c in free.Where(c=>c.X>=west && c.X<=east && c.Z>=north && c.Z<=south && Close(c)).OrderBy(c=>feet.Min(f=>(f.X-c.X)*(f.X-c.X)+(f.Z-c.Z)*(f.Z-c.Z))).ThenBy(c=>c).ToArray())
                {
                    if (many<=0) return;
                    free.Remove(c); int y=level(c.X,c.Z).Value;
                    for (int deep=1;deep<=(Middle(c) ? 2 : 1);deep++,many--) dug[s].Add(new(c.X,y-deep,c.Z));
                }
            }
            int lacks=0;
            foreach (var s in order) { lacks+=Needs(s); int had=dug[s].Count; Dig(s,lacks); lacks-=dug[s].Count-had; }
            foreach (var s in order) if (lacks>0) { int had=dug[s].Count; Dig(s,lacks); lacks-=dug[s].Count-had; }
            return lacks>0 ? null : dug.ToDictionary(d=>d.Key,d=>d.Value.ToArray(),ReferenceEqualityComparer.Instance as IEqualityComparer<Ramparts.Section>);
        }

        // The pieces of work in the order in which somebody builds them, or null and why not.
        internal static Wall Lay(Kit kit,Style style,Dictionary<string,string> made,Shared shared,(int X,int Z)[] line,(int X,int Z) gate,int village,int dimension,int trees,Func<Cell,Fill> land,Func<int,int,int?> level,
            Func<int,int,bool> tight,Func<int,int,int> loam,Func<int,int,bool> paved,out string why,IReadOnlyDictionary<string,int> lies=null,bool creative=false)
        {
            (int Stand,int Water)? Ground(int x,int z) => level(x,z) is { } y ? (y,0) : null; // #543. Nothing goes over water yet.
            if (Ramparts.Lay(kit,shared,line,Ground,gate,village,out why,tight) is not { } ring) return null;
            // #599. The earth for the bank comes out of a ditch in front of it. Without enough of it the bank is of logs.
            IReadOnlyDictionary<string,string[]> blocks=style.Lying;
            var ditch=Ditch(ring,made,level,loam,paved);
            if (ditch==null && made.ContainsValue(Handwork.Packed))
            {
                blocks=blocks.ToDictionary(b=>b.Key,b=>b.Value.Except(new[] {Handwork.Packed}).ToArray());
                if ((made=Made(kit,blocks,made.Values.Select(Handwork.Rock).FirstOrDefault(r=>r!=null)))==null) { why="there is not enough earth for its bank"; return null; }
            }
            if (!creative && Logs(Price(ring,made)) is var logs && logs>trees*Tree) { why=$"it takes {logs} logs, and only {trees} trees stand where their wood cutter goes"; return null; }
            // #608. The stones for all of it lie around, or the wall is of something else.
            int stone=ring.Sections.SelectMany(s=>s.Parts).Count(p=>Handwork.Rock(made.GetValueOrDefault(p.Look=="" ? p.Role : p.Role+"."+p.Look) ?? made[p.Role])!=null);
            if (!creative && stone>0 && Masonry.Rock(stone,lies ?? new Dictionary<string,int>())==null) { why=$"it takes {stone} blocks of cobblestone, and there is not enough stone and clay around"; return null; }
            const int around=12; string lost=null;
            var edge=(ring.Line.Min(c=>c.X)-around,ring.Line.Min(c=>c.Z)-around,ring.Line.Max(c=>c.X)+around,ring.Line.Max(c=>c.Z)+around);
            var jobs=WallJobs.Of(ring,shared,land,Ground,edge,new(),no=>lost=no,blocks).ToArray();
            if ((why=lost)!=null) return null;
            var parts=jobs.Select((job,n)=>
            {
                // A guard goes along on it when the walk is there too.
                bool whole=n+1==jobs.Length || !ReferenceEquals(jobs[n+1].S,job.S);
                var at=job.Plan.Corner; bool first=n==0 || !ReferenceEquals(jobs[n-1].S,job.S);
                int[] digs=first && ditch?.GetValueOrDefault(job.S) is { } dug ? dug.Select(c=>-Footholds.Number(job.Plan,c)).ToArray() : Array.Empty<int>();
                return new WallPart(n,job.Parts.Any(p=>Kit.Opens(p.Role)) ? Ringwork.WallGate : Ringwork.WallPiece,new(at.X,at.Y,at.Z,dimension),job.Drawing,digs,
                    whole ? job.S.Guard.SelectMany(c=>new[] {c.X,c.Y,c.Z}).ToArray() : Array.Empty<int>()) {Kit=kit.Name,Along=Array.IndexOf(ring.Sections,job.S),First=job.Plan.Pieces.Select(job.Rank).ToArray()};
            }).ToArray();
            if (parts.FirstOrDefault(p=>Building.Drawn(p.Drawing)?.Pieces.Length!=p.First.Length) is { } bad) { why=$"piece {bad.N} cannot be drawn"; return null; }
            return new(parts);
        }
    }
}
