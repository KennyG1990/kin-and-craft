using System;
using System.Collections.Generic;
using System.Linq;
using Layout=VillageSample.FirstHomesteadPotterStorage.Layout;

namespace VillageSample
{
    // #888. Search the ordinary shortlist from this survey only. Do not
    // reserve a place or charge reeds until a new survey agrees.
    internal static class FirstHomesteadPotterSearch
    {
        internal const int MaxChecks=12;
        static int Distance(Site a, Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z);
        static IEnumerable<Site> Neighbours(Site at)
        {
            yield return at with {Z=at.Z-1};
            yield return at with {X=at.X+1};
            yield return at with {Z=at.Z+1};
            yield return at with {X=at.X-1};
        }

        internal static FirstHomesteadPotterYard.Result Find(Site worker,Site home,Site ore,Site board,
            Site[] entries,Site[] protect,Part[] parts,Func<Site,Site> stand,
            Func<Site,Site,bool> bench,Func<Site,bool> fits,Func<Site,bool> walk,
            Func<Site,IEnumerable<Site>> steps,Func<Site,bool> mayStand)
        {
            bool Normal(Site p) => p is {Dimension:0,X:>64 and <int.MaxValue-64,Z:>64 and <int.MaxValue-64,Y:>=9 and <=4096};
            if (!Normal(worker) || !Normal(home) || !Normal(ore) || !Normal(board) ||
                protect==null || protect.Length<4 || !protect.Contains(board) || !protect.All(Normal) ||
                entries is not {Length:2} || mayStand==null || !entries.All(Normal) || parts==null ||
                parts.Any(p=>!Normal(p?.At)) || stand==null || bench==null || fits==null || walk==null || steps==null)
                return null;
            var busy=protect.Append(home).Append(ore).Select(p=>(p.X,p.Z)).ToHashSet();
            if (busy.Count!=protect.Length+2) return null;
            bool Free(Site s)=>!busy.Contains((s.X,s.Z)) && walk(s);
            var door=entries[0];
            if(!entries.All(Free) || Distance(door,entries[1])!=1 || door.Y!=entries[1].Y)return null;
            foreach(var p in entries)busy.Add((p.X,p.Z));
            var hub=Neighbours(board).Where(Free).OrderBy(p=>Distance(p,worker)).FirstOrDefault();
            if(hub==null)return null;
            busy.Add((hub.X,hub.Z));

            // A one-way ledge is not a delivery route. Cache no game state
            // beyond this call. The existing yard check tests the routes again
            // with all proposed baskets, work spaces and stands occupied.
            var edges=new Dictionary<Site,Site[]>();
            Site[] From(Site p)
            {
                if(!edges.TryGetValue(p,out var a))
                    edges[p]=a=steps(p).Where(q=>Normal(q) && Distance(p,q)==1 &&
                        Math.Abs(q.Y-p.Y)<=1 && walk(q)).Distinct().ToArray();
                return a;
            }
            IEnumerable<Site> Both(Site p)=>From(p).Where(q=>From(q).Contains(p));
            if(!Both(door).Contains(entries[1]))return null;
            var available=new Dictionary<Site,bool>();
            bool WorkAt(Site p)
            {
                if(!available.TryGetValue(p,out bool free))
                    available[p]=free=Free(p) && mayStand(p);
                return free;
            }
            var open=parts.Where(p=>p is { Busy:null,Barred:false,Theirs:false,Order:null,Goods:null })
                .Where(p=>p.Kind is "pit" or "floor").ToArray();
            var allowed=new Dictionary<Site,bool>();
            bool Place(Site p)
            {
                if(!allowed.TryGetValue(p,out bool safe))
                    allowed[p]=safe=p!=worker && Free(p) && fits(p);
                return safe;
            }
            int checks=0;
            foreach(var pit in open.Where(s=>s.Kind=="pit").OrderBy(s=>Distance(s.At,home))
                .ThenBy(s=>s.At.X).ThenBy(s=>s.At.Z).ThenBy(s=>s.At.Y).Take(12))
            {
                Site fire=pit.At;
                if(busy.Contains((fire.X,fire.Z)) || stand(fire) is not { } primary || !Normal(primary) ||
                    primary.Y!=fire.Y || Distance(primary,fire)!=2 ||
                    primary.X!=fire.X && primary.Z!=fire.Z || !WorkAt(primary)) continue;
                Site BeyondRim(Site p)=>p with { X=p.X+(p.X-fire.X), Z=p.Z+(p.Z-fire.Z) };
                if(!WorkAt(primary with {X=fire.X+(primary.X-fire.X)/2, Z=fire.Z+(primary.Z-fire.Z)/2}))continue;
                var alternatives=Neighbours(fire).Where(WorkAt).Select(BeyondRim)
                    .Where(p=>p!=primary && WorkAt(p)).ToArray();
                if(alternatives.Length==0)continue;
                bool Away(Site p)=>Distance(p,fire) is >2 and <=6;
                var benches=open.Where(b=>b.Kind=="floor" && Away(b.At) &&
                        TradePlaces.Near(Trade.All["potter"],b.At,fire))
                    .OrderBy(b=>b.Rank).ThenBy(b=>Distance(b.At,fire))
                    .ThenBy(b=>b.At.X).ThenBy(b=>b.At.Z).ThenBy(b=>b.At.Y).Take(8);
                foreach(var surface in benches)
                {
                    Site desk=surface.At;
                    if(!bench(desk,fire) || !Place(desk))continue;
                    // Prefer a compact workshop. The two baskets stand beside
                    // each other, within two steps of the clay floor.
                    bool Close(Site p)=>p!=desk && Distance(p,desk)<=2 && Away(p) && Place(p);
                    Site[] Stands(Site p, Site a, Site b)=>Neighbours(p).Where(q=>q!=a && q!=b &&
                        q!=worker && Distance(q,fire)>2 && WorkAt(q)).OrderBy(q=>Distance(q,primary)).ToArray();
                    foreach(var supply in Neighbours(desk).SelectMany(n=>Neighbours(n).Append(n))
                        .Distinct().Where(Close).OrderBy(p=>Distance(p,primary)).ThenBy(p=>Distance(p,desk)))
                    foreach(var outlet in Neighbours(supply).Where(Close))
                    {
                        // Exchanging roles cannot repair an impassable layout.
                        if(Distance(outlet,primary)<Distance(supply,primary))continue;
                        var a=Stands(supply,outlet,desk);
                        var b=Stands(outlet,supply,desk);
                        var c=Stands(desk,supply,outlet);
                        if(a.Length==0 || b.Length==0 || c.Length==0)continue;
                        var layout=new Layout(home,ore,fire,desk,supply,outlet);
                        foreach(var atSupply in a)
                        foreach(var atOutlet in b.Where(p=>p!=atSupply))
                        foreach(var atBench in c.Where(p=>p!=atSupply && p!=atOutlet))
                        foreach(var other in alternatives)
                        {
                            if(++checks>MaxChecks)return null;
                            var proposal=new FirstHomesteadPotterYard(layout,atSupply,atOutlet,
                                atBench,hub,door,primary,other);
                            var result=proposal.Check(worker,parts,protect,Place,walk,Both);
                            if(result!=null)return result;
                        }
                    }
                }
            }
            return null;
        }
    }
}
