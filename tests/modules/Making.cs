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
    // #689. Which of the styles for the land each of them takes. Not all of them the same, never one that the land has nothing for, and a new style changes nobody's mind about the others.
    internal static void Chosen(Style[] styles,Action<bool,string,IEnumerable<string>> say)
    {
        const int many=1000;
        var took=Enumerable.Range(0,many).Select(n=>Style.Chosen(styles,n,_=>true)).ToArray();
        var each=styles.Select(s=>(s.Name,Count:took.Count(t=>t==s))).ToArray();
        say(each.All(e=>e.Count>many/styles.Length/2),$"every style for the land is chosen: {string.Join(", ",each.Select(e=>$"{e.Name} {e.Count}"))} of {many}",each.Where(e=>e.Count<=many/styles.Length/2).Select(e=>e.Name));
        var wrong=new List<string>();
        foreach (var without in styles)
            for (int n=0;n<many;n++)
                if (Style.Chosen(styles,n,s=>s!=without) is var now && (now==without || took[n]!=without && now!=took[n])) wrong.Add($"{n}: {took[n].Name}, and without {without.Name} {now.Name}");
        say(wrong.Count==0,"without one of them only those choose again who wanted that one",wrong);
        say(Style.Chosen(styles,5,_=>false)!=null,"where the land has too little for any of them they still build",new[] {"nothing chosen"});
    }

    internal static void Check(string game,Shared shared,IReadOnlyDictionary<string,Module> modules,Style style,Action<bool,string,IEnumerable<string>> say)
    {
        var known=new List<(string Out,int Count,string Tool,Dictionary<string,int> In)>();
        string recipes=Path.Combine(game,"assets","survival","recipes");
        // A head of flint is knapped from one flint.
        foreach (string file in Directory.GetFiles(Path.Combine(recipes,"knapping"),"flint-*.json"))
            foreach (var r in JToken.Parse(File.ReadAllText(file)) is JArray many ? many : new JArray(JToken.Parse(File.ReadAllText(file))))
                known.Add(((string)r["output"]["code"],(int?)r["output"]["quantity"] ?? 1,null,new() {[(string)r["ingredient"]["code"]]=1}));
        // And those of this mod (#627).
        string own=Path.Combine(Directory.GetCurrentDirectory(),"Villagers","assets","kinandcraft","recipes","grid");
        foreach (string file in Directory.GetFiles(Path.Combine(recipes,"grid"),"*.json",SearchOption.AllDirectories).Concat(Directory.GetFiles(own,"*.json")))
            foreach (var r in JToken.Parse(File.ReadAllText(file)) is JArray many ? many : new JArray(JToken.Parse(File.ReadAllText(file))))
            {
                if ((bool?)r["enabled"]==false || r["output"]?["code"] is not { } made) continue;
                string pattern=((string)r["ingredientPattern"]).Replace(",","").Replace("\t","").Replace("\n","").Replace("\r","");
                var takes=new Dictionary<string,int>(); string tool=null, flint=null, clay=null; // The names of what may be flint or any clay.
                foreach (var p in ((JObject)r["ingredients"]).Properties())
                {
                    int times=pattern.Count(c=>c.ToString()==p.Name);
                    if ((bool?)p.Value["isTool"]==true) { tool=string.Join(' ',(p.Value["tags"] as JArray ?? new()).Select(t=>(string)t)); continue; }
                    string code=((string)p.Value["code"])?.Replace("game:","");
                    if (code is "spearhead-*" or "hoehead-*" or "axehead-*" or "knifeblade-*" && (p.Value["allowedVariants"] is not JArray kinds || kinds.Any(k=>(string)k=="flint"))) (code,flint)=(code.Replace("*","flint"),(string)p.Value["name"]);
                    if (code=="soil-*" && p.Value["allowedVariants"] is JArray soils && soils.All(k=>((string)k).EndsWith("-none"))) code=Handwork.Soil; // Without grass on it.
                    if (code=="clay-*") clay=(string)p.Value["name"];
                    if (code!=null) takes[code]=takes.GetValueOrDefault(code)+times*((int?)p.Value["quantity"] ?? 1);
                }
                // #608. They know every rock that the game takes for it, and no other.
                if ((string)made=="cobblestone-{rock}" && ((JObject)r["ingredients"]).Properties().Select(p=>p.Value).First(p=>(string)p["code"]=="stone-*")["allowedVariants"] is JArray rocks)
                    say(rocks.All(k=>Handwork.Rock("cobblestone-"+k)!=null) && Handwork.Rock("cobblestone-coral")==null && Handwork.Rock("cobblestone-obsidian")==null,$"cobblestone is made of {rocks.Count} rocks",null);
                known.Add((((string)made).Replace("{wood}","*").Replace("{rock}","*").Replace("{"+flint+"}","flint").Replace("{"+clay+"}","fire"),(int?)r["output"]["quantity"] ?? 1,tool,takes));
            }
        var wrong=Handwork.All.Where(w=>!known.Any(k=>k.Out==w.Makes && k.Count==w.Count && (w.Tool==null) == (k.Tool==null) && (w.Tool==null || k.Tool=="tool-"+w.Tool) &&
            k.In.Count==w.From.Length && w.From.All(f=>k.In.GetValueOrDefault(f.Code)==f.Count || w.Makes=="firewood" && k.In.GetValueOrDefault("log-*")==f.Count || Handwork.Clays.Contains(f.Code) && k.In.GetValueOrDefault("clay-*")==f.Count || f.Code==Handwork.Soil && k.In.GetValueOrDefault("soil-*")==f.Count))).Select(w=>$"{w.Count} {w.Makes} of {string.Join(" and ",w.From.Select(f=>f.Count+" "+f.Code))}").ToArray();
        say(wrong.Length==0,$"{Handwork.All.Count()} things that people make by hand are recipes of the game",wrong);

        // #518. What a camp brings along is the stone of its ground and the wood of its trees.
        var sold=new[] {"cobblestone-coral","planks-aged-ud","cobblestone-andesite","planks-acacia-ud","cobblestone-granite","planks-oak-ud"};
        string First(string rock,string wood,string kind) => Load.Local(sold,rock,wood).First(c=>c.StartsWith(kind,StringComparison.Ordinal));
        var picked=new[] {First("granite","oak","cobble"),First("granite","oak","planks"),First(null,null,"cobble"),First("chalk","ebony","planks")};
        say(picked.SequenceEqual(new[] {"cobblestone-granite","planks-oak-ud","cobblestone-andesite","planks-acacia-ud"}),"a camp brings stone and wood of its land, and coral or aged boards last",picked);

        // From an empty chest: gather what is missing, make what can be made, until the builder has everything.
        var bad=new List<string>(); var told=new List<string>(); bool earth=style.Takes(Handwork.Cob) || style.Takes("slantedroofing-sod-"); // #689
        foreach (int people in new[] {1,2,3,4}) foreach (int taste in new[] {3,58,411}) foreach (bool thatch in new[] {true,false}) foreach (bool ruin in new[] {false,true})
        {
            string what=$"{people} people, taste {taste}{(thatch ? "" : ", little grass")}{(ruin ? ", with things from a ruin" : "")}";
            var idea=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can,new()).Think(Wish.Home(people,true)).FirstOrDefault();
            if (idea==null) { bad.Add($"{what}: no idea"); continue; }
            var plan=idea.Plan; var chest=ruin ? new Dictionary<string,int> { ["packeddirt"]=24, ["planks-aged-ud"]=8, ["cobblestone-granite"]=5 } : new(); var gathered=new Dictionary<string,int>(); int made=0,rounds=0;
            for (;rounds<400;rounds++)
            {
                var load=Load.Of(plan.Pieces,Masonry.Earthen(plan),chest,_=>64,plan.Style,grows:c=>Handwork.Of(c)!=null && Handwork.Suits(c,plan.Style) && Handwork.Rock(c)==null && !c.Contains("-aged"));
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
                    if (code is not ("drygrass" or "log-placed-birch-ud") && !(earth && code==Handwork.Turf)) { bad.Add($"{what}: the land gives no {code}"); rounds=1000; }
                    int some=Math.Min(count,code=="drygrass" ? 12 : 16); // As much as comes at once.
                    chest[code]=chest.GetValueOrDefault(code)+some; gathered[code]=gathered.GetValueOrDefault(code)+some;
                }
            }
            if (rounds==400) bad.Add($"{what}: after 400 rounds it is still missing something");
            if (style.Stacks && (plan.Pieces.Where(p=>p.Role=="wall" && p.Look!="corner").FirstOrDefault(p=>!Material.Placed("wall","log-placed-birch-ud",p.Side).EndsWith(p.Side is "north" or "south" ? "-ns" : "-we") || p.Side=="") is { } stands)) bad.Add($"{what}: a log of the wall stands upright at {stands.At}");
            if (style.Stacks && gathered.GetValueOrDefault("log-placed-birch-ud")<plan.Pieces.Count(p=>p.Role=="wall" && !(p.Look=="gable" && plan.Style.GetValueOrDefault("wall.gable")?[0].StartsWith("planks")==true))) bad.Add($"{what}: the walls are not of logs");
            if (style.Takes(Handwork.Cob) && gathered.GetValueOrDefault(Handwork.Turf)*10<plan.Pieces.Count(p=>p.Role=="wall" && p.Look is "" or "gable" or "frame")*3) bad.Add($"{what}: the walls are not of cob");
            if (thatch && !ruin) told.Add($"  parts: {string.Join(", ",plan.Pieces.GroupBy(p=>p.Kind).OrderByDescending(g=>g.Count()).Select(g=>g.Count()+" "+g.Key))}");
            told.Add($"{what}: {string.Join(" and ",gathered.OrderBy(g=>g.Key).Select(g=>g.Value+" "+g.Key))}, made in {made} rounds, {plan.Pieces.Length} parts");
        }
        say(bad.Count==0,$"{style.Title}: {(earth ? "earth, logs and dry grass are" : "logs and dry grass are")} enough for a house for one to four people",bad);
        foreach (string t in told) Console.WriteLine("     "+t);
        // #608. Where stones and clay lie around the same house stands on them, and nothing else of it changes.
        var loose=new List<string>(); int fewest=int.MaxValue, most=0, most2=0;
        foreach (int people in new[] {1,2,3,4}) foreach (int taste in new[] {3,58,411})
        {
            string what=$"{people} people, taste {taste}";
            if (new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can,new()).Think(Wish.Home(people,true)).FirstOrDefault()?.Plan is not { } plan) { loose.Add($"{what}: no idea"); continue; }
            var used=Masonry.Used(plan,false,()=>new Dictionary<string,int> { ["stone-granite"]=4000, ["clay-blue"]=500 });
            if (used.GetValueOrDefault("wall.base")!="cobblestone-granite" || used.Values.Any(u=>u!="cobblestone-granite") || Masonry.Used(plan,true,()=>throw new Exception("They count stones in a hurry")).Count!=0) { loose.Add($"{what}: it stands on {string.Join(", ",used)}"); continue; }
            foreach (var (part,of) in Masonry.Earthen(plan)) used.TryAdd(part,of);
            var chest=new Dictionary<string,int>(); int stones=0, clay=0, round=0; Load load=null;
            for (;round<600 && (load=Load.Of(plan.Pieces,used,chest,_=>64,plan.Style,grows:c=>Handwork.Of(c)!=null && Handwork.Suits(c,plan.Style) && Handwork.Rock(c)==null && !c.Contains("-aged"))).Lacks.Count>0;round++)
            {
                var needs=new Dictionary<string,int>();
                foreach (var (kind,count) in load.Lacks) if (Handwork.For(kind,load.Kinds,plan.Style,"birch") is { } code) needs[code]=(needs.TryGetValue(code,out int some) ? some : chest.GetValueOrDefault(code))+count;
                var (raw,now,little)=Handwork.Plan(needs,chest,null,"birch",c=>c=="clay-blue");
                if ((now ?? (raw.Count==0 ? little : null)) is { } step)
                {
                    foreach (var (code,each) in step.Work.From) chest[code]-=each*step.Times;
                    chest[step.Work.Makes]=chest.GetValueOrDefault(step.Work.Makes)+step.Times*step.Work.Count;
                    continue;
                }
                if (raw.Keys.FirstOrDefault(c=>c is not ("drygrass" or "log-placed-birch-ud" or "stone-granite" or "clay-blue") && !(earth && c==Handwork.Turf)) is { } no) { loose.Add($"{what}: the land gives no {no}"); break; }
                foreach (var (code,count) in raw)
                {
                    int some=Math.Min(count,code=="clay-blue" ? 4 : 32); chest[code]=chest.GetValueOrDefault(code)+some;
                    if (code=="stone-granite") stones+=some; else if (code=="clay-blue") clay+=some;
                }
            }
            if (round==600) loose.Add($"{what}: after 600 rounds it is still missing something");
            used=used.Where(u=>!Handwork.OfEarth(u.Value)).ToDictionary(u=>u.Key,u=>u.Value);
            int blocks=plan.Pieces.Count(p=>used.ContainsKey(p.Kind));
            if (Load.Of(plan.Pieces,used,chest,_=>64,plan.Style).Kinds.Where(k=>used.ContainsKey(k.Key)).Any(k=>k.Value!="cobblestone-granite")) loose.Add($"{what}: something of it is not of stone");
            if (stones<blocks*4 || stones>blocks*4+16) loose.Add($"{what}: {stones} stones for {blocks} blocks");
            (fewest,most,most2)=(Math.Min(fewest,stones),Math.Max(most,stones),Math.Max(most2,clay));
        }
        say(loose.Count==0,$"with enough stones around a house stands on them, for {fewest} to {most} stones and up to {most2} clay",loose);
        // #354. The shelter for a kiln, with what is left of the first house. Some of the dirt is in its wall already.
        var stuck=new List<string>(); int tries=0;
        // #366. The same for a pen. Its fences take sticks too, which lie around everywhere.
        foreach (var plan in new[] {new Use("kiln",("pit",1),("chest",2)),new Use("pen",("manger",1),("chest",1)),new Use("bakehouse",("oven",1),("quern",1),("chest",2)),new Use(Coal.Name,("pit",Coal.Pits)),new Use("smithy",("forge",1),("anvil",1),("mold",1),("firepit",1),("chest",3)),new Use("glassworks",("bloomery",1),("flue",1),("chest",2)),new Use("garden",("tilth",Garden.Beds)),new Use(Garden.Field,("tilth",Garden.Acre))}.SelectMany(u=>new Architect(shared,modules,style,Handwork.Can,0,Builder.Can).Shelters(u)).Select(i=>i.Plan))
            foreach (int dirt in new[] {0,1,3,7,9,12,24}) foreach (bool begun in new[] {false,true}) foreach (int stands in new[] {0,9,20})
            {
                tries++;
                string what=$"{plan.Name} with {dirt} dirt{(begun ? ", begun with dirt" : "")}, {stands} parts stand";
                var chest=new Dictionary<string,int> { ["packeddirt"]=dirt, ["planks-aged-ud"]=3, ["chest-east"]=3, ["quern-granite"]=1, ["clayoven-north"]=1, ["forge"]=1, ["anvil-copper"]=1, ["ingotmold-blue-fired"]=1, ["bloomerybase-north"]=1, ["bloomerychimney"]=1 }; int logs=0, round=0;
                var used=begun ? new Dictionary<string,string> { ["wall"]="packeddirt", ["wall.corner"]="log-placed-birch-ud" } : new();
                var missing=plan.Pieces.OrderBy(p=>p.Stage).Skip(stands).ToArray();
                bool Makes(string c) => Handwork.Of(c)!=null && Handwork.Suits(c,plan.Style) && Handwork.Rock(c)==null && !c.Contains("-aged");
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
                    if (raw.Keys.FirstOrDefault(c=>c is not ("drygrass" or "log-placed-birch-ud" or "stick") && !(earth && c==Handwork.Turf)) is { } no) { stuck.Add($"{what}: the land gives no {no}"); round=1000; break; }
                    foreach (var (code,count) in raw)
                    {
                        int some=Math.Min(count,code=="drygrass" ? 64 : 8);
                        chest[code]=chest.GetValueOrDefault(code)+some; if (code.StartsWith("log-")) logs+=some;
                    }
                }
                if (round==200) stuck.Add($"{what}: after 200 rounds and {logs} logs it is still missing something");
                else if (logs>60+(style.Stacks ? plan.Pieces.Count(p=>p.Role=="wall") : 0)) stuck.Add($"{what}: {logs} logs");
            }
        say(stuck.Count==0 && tries>0,$"nobody gathers in vain for the shelter of a kiln or for a pen, whatever lies in the chest ({tries} cases)",stuck);
    }
}
