using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using VillageSample;

// #703. Which bay people close off for a fishpond, and whether the gate then says that it is one.
static class BayTests
{
    // A coast that nobody has drawn: hills and hollows of three sizes. 0 is land.
    static Func<int,int,int?> Coast(int seed)
    {
        double Spot(int x,int z) { unchecked { uint h=(uint)(x*374761393+z*668265263+seed*1274126177); h=(h^(h>>13))*1274126177; return ((h^(h>>16))&0xffff)/65535.0; } }
        double Hill(double x,double z)
        {
            int i=(int)Math.Floor(x), j=(int)Math.Floor(z); double a=x-i, b=z-j; a=a*a*(3-2*a); b=b*b*(3-2*b);
            return (Spot(i,j)*(1-a)+Spot(i+1,j)*a)*(1-b)+(Spot(i,j+1)*(1-a)+Spot(i+1,j+1)*a)*b;
        }
        return (x,z)=>(int)Math.Clamp(Math.Round((Hill(x/60.0,z/60.0)*.6+Hill(x/21.0+50,z/21.0)*.3+Hill(x/7.0,z/7.0+90)*.1-.5)*34),0,30);
    }
    static Func<int,int,int?> Drawn(params string[] rows) => (x,z)=>z<0 ? 5 : z>=rows.Length || x<0 || x>=rows[z].Length ? 0 : rows[z][x] switch { 'L'=>0, 'f'=>null, var c=>c-'0' };

    // A gate turns with its wall, and gets weeds and ice, and a wall gets cracks. A builder still sees that the part is there, and not something in its place.
    static void Forms(Action<bool,string> check)
    {
        var unseen=new List<string>(); int forms=0;
        foreach (var (file,role) in new[] {("makaha",PondPlan.Gate),("kuapa",PondPlan.Wall)})
        {
            using var block=JsonDocument.Parse(File.ReadAllText($"Villagers/assets/kinandcraft/blocktypes/{file}.json"));
            IEnumerable<string> codes=new[] {"kinandcraft:"+file};
            foreach (var group in block.RootElement.GetProperty("variantgroups").EnumerateArray())
            {
                var states=group.GetProperty("states").EnumerateArray().Select(s=>s.GetString()).ToArray();
                codes=codes.SelectMany(c=>states.Select(s=>c+"-"+s)).ToArray();
            }
            foreach (string code in codes) { forms++; if (!Material.Ours(code) || !Material.Stands(role,code)) unseen.Add(code); }
        }
        check(forms==36+128 && unseen.Count==0,$"a builder knows all {forms} forms of the wall and the gate where they stand ({string.Join(", ",unseen.Take(4))})");
        check(!Material.Ours("kinandcraft:pondalgae-0") && !Material.Stands(PondPlan.Gate,"kinandcraft:kuapa-loose-whole-granite"),"algae are no part of it, and a stone is no gate");
    }

    // Somebody thinks the whole work through, block by block, by the same rules as at a house.
    static void Build(Action<bool,string> check)
    {
        const int Top=109; int walls=0, stones=0, none=0; var stuck=new List<string>(); var wrong=new List<string>(); double longest=0;
        for (int seed=0;seed<40;seed++)
        {
            var depth=Coast(seed);
            foreach (var found in BaySearch.Find((0,0),88,depth,3,PondPlan.Down))
            {
                if (PondPlan.Fit(found,Top,depth) is not { } bay) { none++; continue; }
                Fill Land(Cell c) => c.Y>Top ? new(true,float.NaN) : c.Y>Top-(depth(c.X,c.Z) ?? 0) ? new(false,float.NaN,false,true) : new(false,1);
                foreach (bool first in new[] {true,false})
                {
                    walls++;
                    var time=Stopwatch.StartNew(); var g=bay.Wall[bay.Gate];
                    var pieces=PondPlan.Pieces(bay,Top).Concat(PondPlan.Bridge(bay,Top,depth)).ToArray();
                    if (PondPlan.Shores(bay,Top,first,(x,y,z)=>y==Top+1 && depth(x,z)==0).Cast<Cell?>().FirstOrDefault() is not { } shore) { wrong.Add($"{seed} {g}: no shore"); continue; }
                    var (_,plan)=PondPlan.Draw(pieces,shore);
                    if (!plan.Pieces.ToHashSet().SetEquals(pieces)) wrong.Add($"{seed} {g}: the drawing is not the plan");
                    // Before they begin, nothing may be in the way of the wall, or of the place where the builder stands at the start.
                    if (plan.Space.Where(c=>c.Y<=Top-(depth(c.X,c.Z) ?? 0)).Cast<Cell?>().FirstOrDefault() is { } firm) wrong.Add($"{seed} {g}: the shore at {firm} is in its way");
                    var mind=new Rehearsal(Land,(p,f,more,from)=>Construction.Around(p,f,more,from),_=>false) {Rank=PondPlan.Rows(bay,first)};
                    if (mind.Build(plan,plan.Front[1],out int left) is { } no) { stuck.Add($"{seed} {g} {(first ? "first" : "last")}: {no.Role} at {no.At}, {left} of {pieces.Length} left"); continue; }
                    longest=Math.Max(longest,time.Elapsed.TotalMilliseconds);
                    if (mind.Order.Length!=pieces.Length || plan.Pieces[mind.Order[^1]].Role!=PondPlan.Gate) wrong.Add($"{seed} {g}: the gate is not the last one");
                    stones+=pieces.Count(p=>p.Role==PondPlan.Wall);
                    // What the gate says when it stands.
                    var stands=pieces.ToDictionary(p=>p.At,p=>p.Role);
                    Matter At(int x,int y,int z) => stands.TryGetValue(new(x,y,z),out var role) ? new(role==PondPlan.Gate ? Matter.Gate : Matter.Solid,1,1) : y>Top ? new(Matter.Air) : y>Top-(depth(x,z) ?? 0) ? new(Matter.Sea) : new(Matter.Solid,.05f,3);
                    var pond=PondScan.Look(new[] {(g.X,Top,g.Z)},bay.Along,At);
                    if (pond.Problem!="" || pond.Volume<bay.Volume*.9) wrong.Add($"{seed} {g}: '{pond.Problem}' {pond.Volume} of {bay.Volume}");
                }
            }
        }
        check(wrong.Count==0,$"what they build is the pond that was planned ({string.Join("; ",wrong.Take(4))})");
        Console.WriteLine($"TIME thinking one wall through: {longest:0} ms at most. {none} bays have no room for the piers. {stuck.Count} of {walls} are stuck: {string.Join("; ",stuck.Take(6))}");
        check(none*10<walls,"nearly every bay has a place for the gate");
        check(stuck.Count==0,$"{walls} walls of {(double)stones/walls:0} blocks can be built from either shore, without anything else to stand on");
    }

    internal static void Run(Action<bool,string> check)
    {
        string land=new('L',60);
        string[] Bay(string mouth,int deep=12) => new[] {land.Remove(20,mouth.Length).Insert(20,mouth)}.Concat(Enumerable.Range(0,deep).Select(_=>land.Remove(16,15).Insert(16,"233333333333332"))).ToArray();
        var one=BaySearch.Find((23,6),44,Drawn(Bay("2333332")));
        check(one.Length==1 && one[0] is { Along: true, Side: 1, Wall.Length: 7, Volume: 12*43, Floor: 12*15, Deepest: 3 } b && b.Wall.All(w=>w.Z==0) && b.Wall[b.Gate].X==23,$"a bay with a narrow mouth is found, with the gate in the middle of its mouth ({string.Join("; ",one.Select(o=>$"{o.Wall.Length} {o.Volume} {o.Wall[o.Gate]}"))})");
        check(BaySearch.Find((23,6),44,Drawn(Bay("2666662"))) is [{ Along: true } c] && c.Wall.All(w=>w.Z==1),"where the mouth is too deep the wall stands right behind it");
        check(BaySearch.Find((23,6),44,Drawn(Bay("2333332").Select(r=>r.Replace("233333333333332","2f33333333333f2")).ToArray())).Length==0,"nor where fresh water runs into the bay");
        check(BaySearch.Find((23,30),44,(x,z)=>z<0 ? 0 : Drawn(Bay("2333332"))(x,z)).Length==0,"nor at a lake without a way to the sea");
        var puddle=Drawn(new[] {land,land.Remove(22,3).Insert(22,"222")}.Concat(Bay("2333332")).ToArray());
        check(BaySearch.Find((23,6),44,puddle).Length==0,"nor where only a puddle lies outside");
        check(BaySearch.Find((23,6),44,(x,z)=>0).Length==0 && BaySearch.Find((23,6),44,(x,z)=>null).Length==0 && BaySearch.Find((23,6),44,(x,z)=>9).Length==0,"without a coast there is no bay");

        int coasts=0, bays=0, large=0; var wrong=new List<string>(); double longest=0;
        for (int seed=0;seed<40;seed++)
        {
            var depth=Coast(seed); var time=Stopwatch.StartNew();
            var found=BaySearch.Find((0,0),88,depth); longest=Math.Max(longest,time.Elapsed.TotalMilliseconds);
            if (found.Length>0) coasts++;
            bays+=found.Length;
            var again=BaySearch.Find((0,0),88,depth);
            if (!again.Select(a=>a.Wall[0]).SequenceEqual(found.Select(a=>a.Wall[0]))) wrong.Add($"{seed}: not the same twice");
            if (found.Zip(found.Skip(1)).Any(p=>BaySearch.Worth(p.First)<BaySearch.Worth(p.Second))) wrong.Add($"{seed}: not the best first");
            foreach (var bay in found)
            {
                large=Math.Max(large,bay.Volume);
                // The wall as the builder would put it up, and the gate says what it has.
                var wall=bay.Wall.ToDictionary(w=>(w.X,w.Z)); var g=bay.Wall[bay.Gate];
                Matter At(int x,int y,int z)
                {
                    int d=depth(x,z) ?? 0;
                    if (wall.ContainsKey((x,z)) && y<=109 && y>109-d) return y==109 && (x,z)==(g.X,g.Z) ? new(Matter.Gate) : new(Matter.Solid,1,1);
                    return y>109 ? new(Matter.Air) : y>109-d ? new(Matter.Sea) : new(Matter.Solid,.05f,3);
                }
                var pond=PondScan.Look(new[] {(g.X,109,g.Z)},bay.Along,At);
                if (pond.Problem!="" || pond.Volume!=bay.Volume || pond.Floor!=bay.Floor) wrong.Add($"{seed} at {g}: '{pond.Problem}' {pond.Volume} and not {bay.Volume}");
            }
        }
        check(coasts>=20 && bays>=60,$"{coasts} of 40 coasts have a bay for it, {bays} in all, the largest with {large} blocks of water");
        check(wrong.Count==0,$"at each of them the gate finds just the pond that was planned ({string.Join("; ",wrong.Take(4))})");
        Build(check);
        Forms(check);
        Console.WriteLine($"TIME the search within 88 blocks: {longest:0} ms at most");
        check(longest<1500,"the search ends in a bearable time");
    }
}
