using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // A place for a building on uneven land. Everything that has to be dug out or filled up counts, and the place with the
    // least of it wins. This is what villagers would do before they begin.
    internal static class Spot
    {
        // The land as seen from the building, best places first. Only what can already be told from the ground plans.
        static IEnumerable<(Land Land,int Work)> Places(Building b,Land land,int reach)
        {
            var plan=b.Modules.SelectMany(m=>m.M.Ground.Select(g=>(M:m,X:g.X+m.X,Z:g.Z+m.Z))).ToArray();
            var lowest=plan.Where(p=>p.M.M.Storey is not ("under" or "rock")).GroupBy(p=>(p.X,p.Z)).Select(g=>(g.Key.X,g.Key.Z,Y:g.Min(p=>p.M.Y+p.M.M.Level),Top:g.Max(p=>p.M.Ceiling))).ToArray();
            var rock=plan.Where(p=>p.M.M.Storey is "rock" or "under").ToArray();
            var needs=b.Modules.SelectMany(m=>m.M.Needs.Select(n=>(X:n.Key.X+m.X,Y:m.Y+m.M.Level+1,Z:n.Key.Z+m.Z,n.Value))).ToArray();
            var pits=b.Modules.SelectMany(m=>m.M.Below.Where(p=>p.Role=="pit").Select(p=>m.To(p.At))).ToArray(); // They lie in real ground.
            // The ground a few steps before every door, so that the way in is neither a climb nor a ditch.
            var doors=b.Joins.Where(j=>j.B==-1).Select(j=>Dir.Step(j.From.Feet[0],j.From.Side,3)).Concat(b.Parts.Values.Where(p=>p.Role=="biggate").Select(p=>Dir.Step(p.At,p.Side,3))).ToArray();
            var (mx,mz)=((plan.Min(p=>p.X)+plan.Max(p=>p.X))/2,(plan.Min(p=>p.Z)+plan.Max(p=>p.Z))/2);
            // Across the slope it matters less where it stands than up and down.
            int Drop(int x,int z) => Math.Abs(land.Top(x,z)-land.Top(0,0))+Math.Abs(land.Top(-x,-z)-land.Top(0,0));
            bool along=Drop(20,0)>Drop(0,20); // It goes down to the east or west.
            reach+=(plan.Max(p=>p.Z)-plan.Min(p=>p.Z)+plan.Max(p=>p.X)-plan.Min(p=>p.X))/2;
            for (int u=-reach;u<=reach;u++)
                for (int v=-6;v<=6;v+=needs.Length>0 ? 1 : 3)
                {
                    var (dx,dz)=along ? (u,v) : (v,u);
                    var tops=lowest.Select(c=>land.Top(c.X-mx+dx,c.Z-mz+dz)+1-c.Y).OrderBy(t=>t).ToArray();
                    int middle=tops.Length>0 ? tops[tops.Length/2] : needs.Where(n=>n.Value=='a').Select(n=>land.Top(n.X-mx+dx,n.Z-mz+dz)+1).DefaultIfEmpty(land.Top(dx,dz)+1).First();
                    // On posts it can also stand level with the higher bank of a gully.
                    bool posts=b.Foot=="posts" || b.Modules.Any(m=>m.M.Spans);
                    foreach (int dy in Enumerable.Range(middle-2,5).Concat(posts && tops.Length>0 ? Enumerable.Range(tops[^1]-2,3) : Array.Empty<int>()).Distinct())
                    {
                        int work=0;
                        foreach (var n in needs) { var c=new Cell(n.X-mx+dx,n.Y+dy,n.Z-mz+dz); if (!land.Suits(n.Value,c)) { work=-1; break; } }
                        if (work<0 || pits.Any(p=>land.Top(p.X-mx+dx,p.Z-mz+dz)<p.Y+dy-1)) continue;
                        foreach (int t in tops) work+=t>dy ? t-dy : posts ? 1 : (dy-t)*2;
                        foreach (var r in rock) if (land.Top(r.X-mx+dx,r.Z-mz+dz)<r.M.Ceiling+dy) work+=4;
                        foreach (var d in doors) work+=Math.Abs(land.Top(d.X-mx+dx,d.Z-mz+dz)+1-d.Y-dy)*(land.Top(d.X-mx+dx,d.Z-mz+dz)+1>d.Y+dy ? 12 : 6);
                        if (doors.Any(d=>land.Wet(new(d.X-mx+dx,land.Top(d.X-mx+dx,d.Z-mz+dz)+1,d.Z-mz+dz)))) work+=200; // Into the water.
                        yield return (land.Moved(dx-mx,dy,dz-mz),work);
                    }
                }
        }

        // The building at the best place that the assembler and the check accept. Also has more wishes of the people who build it. Why is what most of the refused places had wrong.
        internal static (Building B,Check C)? Find(Assembler assembler,Recipe r,Style style,Land land,Shared shared,Blocks blocks,IEnumerable<int> turns,out string why,int tries=14,int reach=9,Func<Building,string[]> also=null)
        {
            var no=new List<string>(); why="there is no place";
            var all=new List<(int Turn,Land Land,int Work)>();
            foreach (int t in turns)
            {
                Building b;
                try { b=assembler.Start(r,style,t,land); } catch (Misfit e) { why=e.Message; return null; }
                all.AddRange(Places(b,land,reach).OrderBy(p=>p.Work).Take(tries*2).Select(p=>(t,p.Land,p.Work)));
            }
            foreach (var (t,at,_) in all.OrderBy(a=>a.Work).Take(tries))
                try
                {
                    var b=assembler.Make(r,style,t,at); var c=Check.Of(b,shared,blocks);
                    string[] wrong=c.Wrong.Length>0 ? c.Wrong : also?.Invoke(b) ?? c.Wrong;
                    if (wrong.Length==0) return (b,c);
                    no.Add(string.Join("; ",wrong.Take(4)));
                }
                catch (Misfit e) { no.Add(e.Message); }
            if (no.Count>0) why=no.GroupBy(n=>System.Text.RegularExpressions.Regex.Replace(n,"-?\\d+","n")).OrderByDescending(g=>g.Count()).First().First();
            return null;
        }
    }
}
