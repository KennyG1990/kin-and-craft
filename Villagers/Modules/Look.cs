using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #226. How a building differs from another one with the same rooms: its materials, its front, its roof, its windows and its
    // chimney. All of it comes from two numbers, the one of the village and the one of the house, so the same numbers always give
    // the same house. Nothing here changes a room.
    internal sealed class Look
    {
        internal int Number, Village, House; // The last two are where all of it comes from.
        internal Style Style; // With the wood, the stone and the front of this house.
        internal string Front="", Ends="gable", Glass="plain", Gable="one", Top="low";
        internal bool Across; internal int Cross, Chimney;

        internal static Look Of(Style style,int village,int number)
        {
            var town=new Random(unchecked(village*7919+17)); var own=new Random(unchecked(village*104729+number*1299709+5));
            static T One<T>(Random r,IReadOnlyList<T> all) => all[r.Next(all.Count)];
            var words=style.Vary.OrderBy(v=>v.Key,StringComparer.Ordinal).ToDictionary(v=>v.Key,v=>{ var (a,b)=(One(town,v.Value),One(own,v.Value)); return style.Village.Contains(v.Key) ? a : b; });
            var look=new Look {Number=own.Next(100000),Village=village,House=number};
            var front=style.Fronts.Length==0 ? ("",new[] {style.Frame},new Dictionary<string,string[]>()) : One(own,style.Fronts);
            look.Front=front.Item1; look.Style=style.With(words,front.Item3,One(own,front.Item2));
            look.Ends=One(own,style.Ends); look.Top=One(own,style.Tops);
            look.Across=own.Next(3)==0; look.Cross=own.Next(5) switch {0=>2,1 or 2=>1,_=>0};
            look.Glass=One(own,new[] {"plain","plain","tall","wide","large"}); look.Gable=One(own,new[] {"one","one","none","three","tall"});
            look.Chimney=own.Next(3);
            return look;
        }
        internal string Told => $"{Style.Name}, {(Front=="" ? "" : Front+", ")}{string.Join(" ",Style.Vary.Keys.OrderBy(k=>k,StringComparer.Ordinal).Select(k=>Style.Any[k]))}, {Ends}{(Across ? " across" : "")}, {Cross} cross gables, {Glass} windows";

        // Whether this block of a gable is a window. From the middle: so many halves to the side, and so many blocks above the wall, with
        // so many left up to the roof.
        internal static bool Light(Building b,int side,int up,int left,int wide) => wide>=5 && (b.Look.Gable switch
        {
            "none" => false,
            "three" when wide>=9 => Math.Abs(side)<=2 && up==1,
            "tall" when wide>=9 => Math.Abs(side)<=1 && up is 1 or 2 && left>1,
            _ => Math.Abs(side)<=1 && up==(wide>6 ? 1 : 0)
        });

        // Larger windows, where the wall beside or above them is free on the inside.
        internal static void Windows(Building b,Shared shared)
        {
            if (b.Look is not { } look || look.Glass=="plain") return;
            bool In(Cell c) => b.Modules.Any(m=>!m.M.Yard && m.Over(c.X,c.Z) && c.Y>=m.Y && c.Y<m.Ceiling);
            bool Plain(Cell c,string side) => b.Taken.TryGetValue(c,out var p) && p.Role=="wall" && !In(Dir.Step(c,side)) && !b.Natural(Dir.Step(c,side)) &&
                Dir.Step(c,Dir.Back(side)) is var inner && In(inner) && !(b.Taken.TryGetValue(inner,out var thing) && (shared.Roles[thing.Role].Hangs || shared.Roles[thing.Role].Structure)) &&
                !Enumerable.Range(1,6).Any(k=>b.Taken.TryGetValue(Dir.Step(c,side,k),out var post) && post.Role is "post" or "stone" or "wall") && // Nothing to look at but a post.
                !(b.Taken.TryGetValue(Dir.Step(c,side),out var outer) && (shared.Roles[outer.Role].Hangs || shared.Roles[outer.Role].Structure && outer.Role is not ("roof" or "lowroof" or "hip" or "valley")));
            foreach (var w in b.Parts.Values.Where(p=>p.Role=="window" && p.Look=="" && In(p.At)).OrderBy(p=>p.At.X).ThenBy(p=>p.At.Z).ThenBy(p=>p.At.Y).ToArray())
            {
                if (Dir.All.Where(d=>!In(Dir.Step(w.At,d))).ToArray() is not { Length: 1 } open) continue;
                string side=open[0], along=side is "north" or "south" ? "east" : "south";
                void Pane(Cell c) { if (Plain(c,side)) b.Parts[c]=b.Taken[c]=new(c,"window"); }
                var next=Dir.Step(w.At,along);
                // Not into a corner, and not up to the next window.
                bool room=look.Glass is "wide" or "large" && Plain(next,side) && Plain(Dir.Step(next,along),side);
                if (look.Glass is "tall" or "large") Pane(Dir.Step(w.At,"up"));
                if (room) { Pane(next); if (look.Glass=="large") Pane(Dir.Step(next,"up")); }
            }
        }

        // No smoke gathers under a flat roof, so it gets out through a pipe above the fire.
        internal static void Pots(Building b)
        {
            foreach (var f in b.Parts.Values.Where(p=>p.Role is "firepit" or "forge" or "oven").Select(p=>p.At).ToArray())
            {
                if ((from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select new Cell(f.X+dx,f.Y,f.Z+dz)).Any(c=>b.Taken.TryGetValue(c,out var p) && p.Role is "chimney" or "flue")) continue;
                var c=f; for (int n=0;n<16 && !b.Taken.ContainsKey(Dir.Step(c,"up"));n++) c=Dir.Step(c,"up");
                c=Dir.Step(c,"up");
                if (b.Taken.TryGetValue(c,out var roof) && roof.Role=="flatroof") b.Parts[c]=b.Taken[c]=new(c,"chimney");
            }
        }

        // A flat roof ends in a low wall, so that nobody falls down and the rain runs off where it should.
        internal static void Parapet(Building b)
        {
            var roof=b.Parts.Values.Where(p=>p.Role=="flatroof").Select(p=>p.At).ToHashSet();
            if (roof.Count==0) return;
            string top=b.Look?.Top ?? b.Style.Tops[0];
            bool Edge(Cell c,string d) => Dir.Step(c,d) is var n && !roof.Contains(n) && !b.Taken.ContainsKey(Dir.Step(n,"up"));
            foreach (var c in roof.Where(c=>c.Y<=b.Reach).OrderBy(c=>c.X).ThenBy(c=>c.Z))
            {
                var up=Dir.Step(c,"up"); int open=Dir.All.Count(d=>Edge(c,d));
                if (b.Taken.ContainsKey(up) || open==0 && !(from x in new[] {"east","west"} from z in new[] {"north","south"} select Dir.Step(Dir.Step(c,x),z)).Any(n=>!roof.Contains(n) && !b.Taken.ContainsKey(Dir.Step(n,"up")))) continue;
                bool corner=open==2 && !(Edge(c,"north") && Edge(c,"south")) && !(Edge(c,"east") && Edge(c,"west"));
                bool high=top=="high" || top=="corners" && corner || top=="teeth" && (corner || (c.X+c.Z)%2==0 && open>0);
                b.Parts[up]=b.Taken[up]=high ? new(up,"wall","","coping") : new(up,"coping");
            }
        }

        // The place of a wall block between the corners: a post of the frame, the beam below the roof, or the wall under a gable. Only
        // what the style has other blocks for.
        internal static string Wall(Building b,Cell c,Func<int,int,bool> inside,string look)
        {
            bool Has(string what) => b.Style.Blocks.ContainsKey("wall."+what);
            var (dx,dz)=!inside(0,-1) ? (0,-1) : !inside(0,1) ? (0,1) : !inside(-1,0) ? (-1,0) : !inside(1,0) ? (1,0) : (0,0);
            if (dx==0 && dz==0) return look; // A wall between two rooms.
            if (Has("beam") && b.Modules.Any(m=>!m.M.Yard && m.Over(c.X,c.Z) && m.Ceiling-1==c.Y)) return "beam";
            if (b.Style.Frame>0 && Has("frame"))
            {
                var (ax,az)=dx==0 ? (1,0) : (0,1);
                int Far(int way) { int n=1; while (n<40 && inside(ax*way*n,az*way*n) && !inside(ax*way*n+dx,az*way*n+dz)) n++; return n-1; }
                if (Math.Min(Far(1),Far(-1))%b.Style.Frame==0) return "frame";
            }
            return Has("front") && b.Fronts.Contains((c.X,c.Z)) ? "front" : look;
        }

        // #689. The logs of a gable lie like those of the wall below it.
        internal static void Gables(Building b)
        {
            if (!(b.Style.Blocks.GetValueOrDefault("wall.gable") ?? b.Style.Blocks.GetValueOrDefault("wall") ?? Array.Empty<string>()).Any(w=>w.Contains("{axis}"))) return;
            bool Closed(Cell c) => b.Taken.TryGetValue(c,out var p) && p.Role is "wall" or "window" or "glass";
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="wall" && p.Look=="gable" && p.Side=="").ToArray())
            {
                int Run(string way) => (Closed(Dir.Step(p.At,way)) ? 1 : 0)+(Closed(Dir.Step(p.At,Dir.Back(way))) ? 1 : 0);
                string side=Run("east")>Run("north") ? "east" : Run("north")>Run("east") ? "north" : b.Taken.TryGetValue(Dir.Step(p.At,"down"),out var under) && under.Side!="" ? under.Side : "north";
                b.Parts[p.At]=b.Taken[p.At]=p with {Side=side};
            }
        }

        // Logs lie along their wall, and cross each other at the corners.
        internal static string Lies(Building b,Cell c,Func<int,int,bool> inside,string look,bool corner)
        {
            if (!(b.Style.Blocks.GetValueOrDefault("wall."+look) ?? b.Style.Blocks["wall"]).Any(w=>w.Contains("{axis}"))) return "";
            if (corner) return c.Y%2==0 ? "north" : "east";
            return !inside(0,-1) || !inside(0,1) ? "east" : !inside(-1,0) || !inside(1,0) ? "north" : inside(1,0) && inside(-1,0) && b.Taken.TryGetValue(c with {X=c.X+1},out var n) && n.Role is "wall" or "window" or "door" ? "east" : "north";
        }
    }
}
