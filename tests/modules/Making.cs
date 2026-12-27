using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using VillageSample;
using VillageSample.Library;

// #302. What people make by hand has to agree with the recipes of the game, and logs and grass have to be enough for a house.
internal static class Making
{
    internal static void Check(string game,Shared shared,IReadOnlyDictionary<string,Module> modules,Style style,Action<bool,string,IEnumerable<string>> say)
    {
        var known=new List<(string Out,int Count,string Tool,Dictionary<string,int> In)>();
        string recipes=Path.Combine(game,"assets","survival","recipes");
        // A head of flint is knapped from one flint.
        foreach (string file in Directory.GetFiles(Path.Combine(recipes,"knapping"),"flint-*.json"))
            foreach (var r in JToken.Parse(File.ReadAllText(file)) is JArray many ? many : new JArray(JToken.Parse(File.ReadAllText(file))))
                known.Add(((string)r["output"]["code"],(int?)r["output"]["quantity"] ?? 1,null,new() {[(string)r["ingredient"]["code"]]=1}));
        foreach (string file in Directory.GetFiles(Path.Combine(recipes,"grid"),"*.json",SearchOption.AllDirectories))
            foreach (var r in JToken.Parse(File.ReadAllText(file)) is JArray many ? many : new JArray(JToken.Parse(File.ReadAllText(file))))
            {
                if ((bool?)r["enabled"]==false || r["output"]?["code"] is not { } made) continue;
                string pattern=((string)r["ingredientPattern"]).Replace(",","").Replace("\t","").Replace("\n","").Replace("\r","");
                var takes=new Dictionary<string,int>(); string tool=null, flint=null; // The name of what may be flint, among other things.
                foreach (var p in ((JObject)r["ingredients"]).Properties())
                {
                    int times=pattern.Count(c=>c.ToString()==p.Name);
                    if ((bool?)p.Value["isTool"]==true) { tool=string.Join(' ',(p.Value["tags"] as JArray ?? new()).Select(t=>(string)t)); continue; }
                    string code=(string)p.Value["code"];
                    if (code is "spearhead-*" or "hoehead-*" or "axehead-*" && (p.Value["allowedVariants"] is not JArray kinds || kinds.Any(k=>(string)k=="flint"))) (code,flint)=(code.Replace("*","flint"),(string)p.Value["name"]);
                    if (code!=null) takes[code]=takes.GetValueOrDefault(code)+times*((int?)p.Value["quantity"] ?? 1);
                }
                known.Add((((string)made).Replace("{wood}","*").Replace("{"+flint+"}","flint"),(int?)r["output"]["quantity"] ?? 1,tool,takes));
            }
        var wrong=Handwork.All.Where(w=>!known.Any(k=>k.Out==w.Makes && k.Count==w.Count && (w.Tool==null) == (k.Tool==null) && (w.Tool==null || k.Tool=="tool-"+w.Tool) &&
            k.In.Count==w.From.Length && w.From.All(f=>k.In.GetValueOrDefault(f.Code)==f.Count || w.Makes=="firewood" && k.In.GetValueOrDefault("log-*")==f.Count))).Select(w=>$"{w.Count} {w.Makes} of {string.Join(" and ",w.From.Select(f=>f.Count+" "+f.Code))}").ToArray();
        say(wrong.Length==0,$"{Handwork.All.Count()} things that people make by hand are recipes of the game",wrong);

        // #518. What a camp brings along is the stone of its ground and the wood of its trees.
        var sold=new[] {"cobblestone-coral","planks-aged-ud","cobblestone-andesite","planks-acacia-ud","cobblestone-granite","planks-oak-ud"};
        string First(string rock,string wood,string kind) => Load.Local(sold,rock,wood).First(c=>c.StartsWith(kind,StringComparison.Ordinal));
        var picked=new[] {First("granite","oak","cobble"),First("granite","oak","planks"),First(null,null,"cobble"),First("chalk","ebony","planks")};
        say(picked.SequenceEqual(new[] {"cobblestone-granite","planks-oak-ud","cobblestone-andesite","planks-acacia-ud"}),"a camp brings stone and wood of its land, and coral or aged boards last",picked);

        // From an empty chest: gather what is missing, make what can be made, until the builder has everything.
        var bad=new List<string>(); var told=new List<string>();
        foreach (int people in new[] {1,2,3,4}) foreach (int taste in new[] {3,58,411}) foreach (bool thatch in new[] {true,false}) foreach (bool ruin in new[] {false,true})
        {
            string what=$"{people} people, taste {taste}{(thatch ? "" : ", little grass")}{(ruin ? ", with things from a ruin" : "")}";
            var idea=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can,new()).Think(Wish.Home(people,true)).FirstOrDefault();
            if (idea==null) { bad.Add($"{what}: no idea"); continue; }
            var plan=idea.Plan; var chest=ruin ? new Dictionary<string,int> { ["packeddirt"]=24, ["planks-aged-ud"]=8, ["cobblestone-granite"]=5 } : new(); var gathered=new Dictionary<string,int>(); int made=0,rounds=0;
            for (;rounds<400;rounds++)
            {
                var load=Load.Of(plan.Pieces,new Dictionary<string,string>(),chest,_=>64,plan.Style,grows:c=>Handwork.Of(c)!=null && !c.Contains("-aged"));
                if (load.Lacks.Count==0) break;
                var needs=new Dictionary<string,int>();
                foreach (var (kind,count) in load.Lacks)
                {
                    if (Handwork.For(kind,load.Kinds,plan.Style,"birch",thatch) is not { } code) { bad.Add($"{what}: nobody can make {kind}"); rounds=1000; break; }
                    needs[code]=(needs.TryGetValue(code,out int some) ? some : chest.GetValueOrDefault(code))+count;
                }
                var (raw,now,little)=Handwork.Plan(needs,chest,null,"birch");
                if ((now ?? (raw.Count==0 ? little : null)) is { } step)
                {
                    foreach (var (code,each) in step.Work.From) chest[code]-=each*step.Times;
                    chest[step.Work.Makes]=chest.GetValueOrDefault(step.Work.Makes)+step.Times*step.Work.Count;
                    if (chest.Values.Any(n=>n<0)) { bad.Add($"{what}: {step.Work.Makes} came out of nothing"); break; }
                    made++;
                    continue;
                }
                foreach (var (code,count) in raw)
                {
                    if (code is not ("drygrass" or "log-placed-birch-ud")) { bad.Add($"{what}: the land gives no {code}"); rounds=1000; }
                    int some=Math.Min(count,code=="drygrass" ? 12 : 16); // As much as comes at once.
                    chest[code]=chest.GetValueOrDefault(code)+some; gathered[code]=gathered.GetValueOrDefault(code)+some;
                }
            }
            if (rounds==400) bad.Add($"{what}: after 400 rounds it is still missing something");
            if (thatch && !ruin) told.Add($"  parts: {string.Join(", ",plan.Pieces.GroupBy(p=>p.Kind).OrderByDescending(g=>g.Count()).Select(g=>g.Count()+" "+g.Key))}");
            told.Add($"{what}: {string.Join(" and ",gathered.OrderBy(g=>g.Key).Select(g=>g.Value+" "+g.Key))}, made in {made} rounds, {plan.Pieces.Length} parts");
        }
        say(bad.Count==0,"logs and dry grass are enough for a house for one to four people",bad);
        foreach (string t in told) Console.WriteLine("     "+t);
        // #354. The shelter for a kiln, with what is left of the first house. Some of the dirt is in its wall already.
        var stuck=new List<string>(); int tries=0;
        // #366. The same for a pen. Its fences take sticks too, which lie around everywhere.
        foreach (var plan in new[] {new Use("kiln",("pit",1),("chest",2)),new Use("pen",("manger",1),("chest",1)),new Use("garden",("tilth",Garden.Beds))}.SelectMany(u=>new Architect(shared,modules,style,Handwork.Can,0,Builder.Can).Shelters(u)).Select(i=>i.Plan))
            foreach (int dirt in new[] {0,1,3,7,9,12,24}) foreach (bool begun in new[] {false,true}) foreach (int stands in new[] {0,9,20})
            {
                tries++;
                string what=$"{plan.Name} with {dirt} dirt{(begun ? ", begun with dirt" : "")}, {stands} parts stand";
                var chest=new Dictionary<string,int> { ["packeddirt"]=dirt, ["planks-aged-ud"]=3, ["chest-east"]=2 }; int logs=0, round=0;
                var used=begun ? new Dictionary<string,string> { ["wall"]="packeddirt", ["wall.corner"]="log-placed-birch-ud" } : new();
                var missing=plan.Pieces.OrderBy(p=>p.Stage).Skip(stands).ToArray();
                bool Makes(string c) => Handwork.Of(c)!=null && !c.Contains("-aged");
                for (;round<200;round++)
                {
                    var load=Load.Of(missing,used,chest,_=>64,plan.Style,grows:Makes);
                    if (load.Lacks.Count==0) break;
                    var gone=used.Keys.Where(k=>load.Short(k,used) && !Makes(used[k])).ToArray();
                    if (gone.Length>0) { foreach (string k in gone) used.Remove(k); continue; }
                    var needs=new Dictionary<string,int>();
                    foreach (var (kind,count) in load.Lacks) if (Handwork.For(kind,load.Kinds,plan.Style,"birch") is { } code) needs[code]=(needs.TryGetValue(code,out int some) ? some : chest.GetValueOrDefault(code))+count;
                    var (raw,now,little)=Handwork.Plan(needs,chest,null,"birch");
                    if ((now ?? (raw.Count==0 ? little : null)) is { } step)
                    {
                        foreach (var (code,each) in step.Work.From) chest[code]-=each*step.Times;
                        chest[step.Work.Makes]=chest.GetValueOrDefault(step.Work.Makes)+step.Times*step.Work.Count;
                        continue;
                    }
                    if (raw.Keys.FirstOrDefault(c=>c is not ("drygrass" or "log-placed-birch-ud" or "stick")) is { } no) { stuck.Add($"{what}: the land gives no {no}"); round=1000; break; }
                    foreach (var (code,count) in raw)
                    {
                        int some=Math.Min(count,code=="drygrass" ? 64 : 8);
                        chest[code]=chest.GetValueOrDefault(code)+some; if (code.StartsWith("log-")) logs+=some;
                    }
                }
                if (round==200) stuck.Add($"{what}: after 200 rounds and {logs} logs it is still missing something");
                else if (logs>60) stuck.Add($"{what}: {logs} logs");
            }
        say(stuck.Count==0 && tries>0,$"nobody gathers in vain for the shelter of a kiln or for a pen, whatever lies in the chest ({tries} cases)",stuck);
    }
}
