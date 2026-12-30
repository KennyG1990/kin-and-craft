using Kit=VillageSample.Membership.KilnKit;
using KGoal=VillageSample.Membership.KilnKit.Task;
using Layout=VillageSample.FirstHomesteadPotterStorage.Layout;
using View=VillageSample.FirstHomesteadPotterStorage.View;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VillageSample;

var assets=Path.Combine(args.Single(),"assets","survival");
int kitChecks=0;
int storageCount=0,batches=0,pantryFallback=0,oreFallback=0;
int checks=0;
var orders=new List<FirstHomesteadMolds>();
var volumes=new Dictionary<string,int>();
void Check(bool ok,string what)
{
    if (!ok) throw new Exception(what);
    checks++;
}
JObject Asset(string name) => JObject.Parse(File.ReadAllText(Path.Combine(assets,name+".json")));

foreach (var (file,raw,voxels,cost) in new[]{
    ("crucible","crucible-blue-raw",113,2),
    ("ingotmold","ingotmold-blue-raw",93,2),
    ("hammermold","toolmold-blue-raw-hammer",348,12),
    ("pickaxemold","toolmold-blue-raw-pickaxe",362,12),
    ("anvilmold","toolmold-blue-raw-anvil",750,28)})
{
    var recipe=Asset("recipes/clayforming/"+file);
    var output=recipe["output"];
    var fired=raw.Replace("-raw","-fired");
    var tool=raw.Split('-').Last();
    var key=raw.StartsWith("toolmold-") ? "toolmold-blue-raw-*" : raw;
    var props=Asset("blocktypes/clay/raw/"+raw.Split('-')[0])["combustiblePropsByType"][key];
    Check(recipe["ingredient"]["allowedVariants"].Values<string>().Contains("blue"),"wrong clay");
    Check((string)output["type"]=="block" && output["code"].ToString().Replace("{color}","blue")==raw,raw);
    Check(props["smeltedStack"]["code"].ToString().Replace("{tooltype}",tool)==fired,fired);
    Check(recipe["pattern"].SelectMany(layer=>layer).Sum(line=>line.ToString().Count(c=>c=='#'))==voxels,"shape changed");
    FirstHomesteadMolds Match(string r,string f,int size=1,int amount=1,int pieces=1,string clay="game:clay-blue") =>
        FirstHomesteadMolds.Match(clay,"game:"+r,"game:"+f,size,amount,voxels*pieces);
    var form=Match(raw,fired);
    volumes.Add("game:"+raw,voxels);
    Check(form?.Clay==cost && form.Raw=="game:"+raw && form.Fired=="game:"+fired,"incorrect recipe");
    Check(Match(raw,fired,size:2)==null && Match(raw,fired,amount:2)==null,"multiple outputs");
    Check(Match(raw,fired,pieces:0)==null && Match(raw,fired,pieces:2)==null,"wrong volume");
    Check(Match(raw,fired,clay:"game:clay-fire")==null && Match(raw,fired,clay:"other:clay-blue")==null,"unrelated input");
    Check(Match(raw,raw)==null && Match(fired,raw)==null,"raw or reversed result");
    Check(Match(raw,"bowl-blue-fired")==null && Match(raw,raw.Replace("blue-raw","fire-fired"))==null,"wrong output");
    Check(JsonConvert.DeserializeObject<FirstHomesteadMolds>(JsonConvert.SerializeObject(form))==form,"save identity");
    // #817. Preserve names and clay only. The next server can reuse the
    // previous recipe number for a different mold.
    var saved=JsonConvert.DeserializeObject<FirstHomesteadMolds>(JsonConvert.SerializeObject(form));
    var normal=Trade.All["potter"];
    var before=new FirstHomesteadPottery.Entry(2,form.Raw,true,form,voxels);
    var after=before with { Id=17 };
    var unrelated=new FirstHomesteadPottery.Entry(2,"game:bowl-blue-raw",false,null,0);
    FirstHomesteadPottery Choose(FirstHomesteadMolds want,params FirstHomesteadPottery.Entry[] entries) =>
        FirstHomesteadPottery.Select(want,entries,normal,false,false);
    Check(Choose(saved,before)?.RecipeId==2,"initial id");
    var reopened=Choose(saved,unrelated,after);
    Check(reopened?.RecipeId==17 && reopened.Product==saved,"rebind after renumbering");
    Check(Choose(saved,after,unrelated)?.RecipeId==17,"reordered list");
    Storage(reopened);
    var work=reopened.Work;
    Check(work.Makes.SequenceEqual(new[]{fired}) && work.Goods[0].Count==cost &&
        work.Goods[0].Code=="clay-blue" && !work.FreeInputs,"exact piece");
    Check(work.Goods.Skip(1).SequenceEqual(normal.Goods.Skip(1)) && work.Stations.SequenceEqual(normal.Stations) &&
        work.Free==normal.Free && work.Stores && work.Reach==normal.Reach,"kiln and fuel");
    Check(Choose(saved,unrelated)==null && Choose(saved,after with {Eligible=false})==null,"lost recipe");
    Check(Choose(saved,before,after)==null && Choose(saved,before,after with {Form=null})==null,"duplicate raw");
    Check(Choose(saved,before,unrelated)==null,"reused active id");
    Check(Choose(saved,after with {Id=-1})==null && Choose(saved,after with {Form=null})==null,"unresolved recipe");
    Check(Choose(null,after)==null && Choose(saved with {Clay=0},after)==null &&
        Choose(saved with {Clay=cost+1},after)==null,"invalid saved clay");
    Check(Choose(saved with {Raw="other:"+raw},after)==null &&
        Choose(saved with {Fired="other:"+fired},after)==null,"wrong domain");
    Check(Choose(saved,after with {Raw="game:bowl-blue-raw"})==null,"recipe output changed");
    Check(FirstHomesteadPottery.Select(saved,new[]{after},normal,true,false)==null &&
        FirstHomesteadPottery.Select(saved,new[]{after},normal,false,true)==null &&
        FirstHomesteadPottery.Select(saved,new[]{after},normal with {FreeInputs=true},false,false)==null,
        "no creative supplies");
    Check(FirstHomesteadPottery.Select(saved,new[]{after},normal.With(0,"stick"),false,false)==null &&
        FirstHomesteadPottery.Select(saved,new[]{after},Pottery.Pot,false,false)==null,"no substituted trade");
    Check(normal.Goods[0].Count==1 && normal.Makes.Single()=="bowl-blue-fired" &&
        Pottery.Pot.Makes.Single()=="claypot-blue-fired" && Pottery.Pot.Goods[0].Count==4,"preserve existing orders");
    var cheap=form with { Clay=1 };
    Check(Choose(cheap,after with {Form=cheap})==null,"both sides use a false cost");
    var bogus=form with { Raw="game:unknown-raw", Fired="game:unknown-fired" };
    Check(Choose(bogus,after with {Raw=bogus.Raw,Form=bogus})==null,"both sides use an unknown piece");
    Check(Choose(saved,after with {Voxels=voxels-1})==null,"live shape changed");
    Check(Choose(saved,after with {Id=0})?.RecipeId==0,"zero-based recipe");
    orders.Add(form);
    Console.WriteLine($"{file} {voxels} voxels, {cost} blue clay, {fired}");
}
Check(FirstHomesteadMolds.Match("game:clay-blue","game:toolmold-blue-raw-hammer","game:toolmold-blue-fired-anvil",1,1,348)==null,"mold switched");
Check(FirstHomesteadMolds.Match("game:clay-blue","game:toolmold-blue-hammer-raw","game:toolmold-blue-hammer-fired",1,1,348)==null,"naive suffix");
Check(FirstHomesteadMolds.Match("game:clay-blue","game:bowl-blue-raw","game:bowl-blue-fired",1,1,348)==null,"cooking duties");
foreach(var a in orders)
foreach(var b in orders.Where(b=>b!=a))
{
    var current=new FirstHomesteadPottery.Entry(0,b.Raw,true,b,volumes[b.Raw]);
    Check(FirstHomesteadPottery.Select(a,new[]{current},Trade.All["potter"],false,false)==null,
        "same id cannot change product");
    Check(FirstHomesteadPottery.Select(a with {Fired=b.Fired},new[]{current with {Raw=a.Raw}},Trade.All["potter"],false,false)==null,
        "saved pair switched");
}
Check(orders.Sum(x=>x.Clay)==56,"five separate orders");
Console.WriteLine($"PASS {checks} molding checks");

// #854. Inspect the installed pit output independently of the mod tables.
int previous=checks;
var baseline=Trade.All["potter"];
string prior=JsonConvert.SerializeObject(baseline);
var pairs=new List<(FirstHomesteadMolds Form,int Volume)>();
foreach(var (recipeFile,shape,tool,slices,cost) in new[]{
    ("crucible","crucible","",113,2),("ingotmold","ingotmold","",93,2),
    ("hammermold","toolmold","hammer",348,12),("pickaxemold","toolmold","pickaxe",362,12),
    ("anvilmold","toolmold","anvil",750,28)})
{
    var recipe=Asset("recipes/clayforming/"+recipeFile);
    Check(recipe["ingredient"]["allowedVariants"].Values<string>().Contains("red"),"No red ingredient");
    Check(recipe["pattern"].SelectMany(layer=>layer).Sum(line=>line.ToString().Count(c=>c=='#'))==slices,"new volume");
    var raw=recipe["output"]["code"].ToString().Replace("{color}","red");
    var path=tool=="" ? raw : "toolmold-red-raw-*";
    var props=Asset("blocktypes/clay/raw/"+shape)["combustiblePropsByType"][path];
    string fired=props["smeltedStack"]["code"].ToString().Replace("{tooltype}",tool);
    Check(props["smeltingType"].ToString()=="fire" && ((int?)props["smeltedRatio"]??1)==1 &&
        props["smeltedStack"]["type"].ToString()=="block" && fired.Contains("-earthyorange-fired"),"native firing");
    string material="game:clay-red";
    string input="game:"+raw, output="game:"+fired;
    var piece=FirstHomesteadMolds.Match(material,input,output,1,1,slices);
    Check(piece?.Clay==cost && piece.Raw==input && piece.Fired==output,"red piece "+raw);
    pairs.Add((piece,slices));
    foreach(string wrong in new[]{null,"","game:clay-blue","game:clay-fire","other:clay-red","clay-red"})
        Check(FirstHomesteadMolds.Match(wrong,input,output,1,1,slices)==null,"crossed inputs");
    foreach(string wrong in new[]{"red","blue","cream","orange","brown","tan","fire"})
        Check(FirstHomesteadMolds.Match(material,input,output.Replace("earthyorange",wrong),1,1,slices)==null,"pit color");
    Check(FirstHomesteadMolds.Match(material,input,output,1,1,slices-1)==null &&
        FirstHomesteadMolds.Match(material,input,output,4,1,slices)==null &&
        FirstHomesteadMolds.Match(material,input,output,1,4,slices)==null,"wrong yield");
    var current=new FirstHomesteadPottery.Entry(9,input,true,piece,slices);
    var old=new FirstHomesteadPottery.Entry(42,input.Replace("-red-","-blue-"),false,null,0);
    var saved=JsonConvert.DeserializeObject<FirstHomesteadMolds>(JsonConvert.SerializeObject(piece));
    var bound=FirstHomesteadPottery.Select(saved,new[]{old,current},baseline,false,false);
    Check(bound?.Product==piece && bound.RecipeId==9, "lost after renumber");
    Storage(bound);
    var trade=bound.Work;
    Check(trade.Goods[0]==new Good("supply","clay-red",cost,"red clay") &&
        trade.Goods.Skip(1).SequenceEqual(baseline.Goods.Skip(1)) && trade.Makes.SequenceEqual(new[]{fired}) &&
        !trade.FreeInputs && trade.Stations.SequenceEqual(baseline.Stations),"mixed order");
    Check(FirstHomesteadPottery.Select(saved,new[]{current,current with {Id=7}},baseline,false,false)==null &&
        FirstHomesteadPottery.Select(saved,new[]{current,old with {Id=9}},baseline,false,false)==null,"duplicate");
    Check(FirstHomesteadPottery.Select(saved,new[]{current},baseline,true,false)==null &&
        FirstHomesteadPottery.Select(saved,new[]{current},baseline,false,true)==null,"supplied");
    foreach(var stale in new[]{saved with {Clay=cost-1},saved with {Clay=cost+1},saved with {Fired=output.Replace("earthyorange","red")},
        saved with {Raw=saved.Raw.Replace("-red-","-blue-")},saved with {Raw="other:"+raw},saved with {Fired="other:"+fired}})
        Check(FirstHomesteadPottery.Select(stale,new[]{current with {Raw=stale.Raw,Form=stale}},baseline,false,false)==null,"corrupt pair");
}
pairs.AddRange(orders.Select(o=>(o,volumes[o.Raw])));
foreach(var (one,v) in pairs)
foreach(var (two,u) in pairs.Where(p=>p.Form!=one))
{
    var wrong=one with {Fired=two.Fired};
    var recipe=new FirstHomesteadPottery.Entry(9,wrong.Raw,true,wrong,v);
    Check(FirstHomesteadPottery.Select(wrong,new[]{recipe},baseline,false,false)==null,"swapped tool/color");
}
Check(JsonConvert.SerializeObject(Trade.All["potter"])==prior,"default trade mutated");
Console.WriteLine($"PASS {checks-previous} additional red clay and mixed pairing checks");

// Compare real E5 contents against hypothetical workstations. No game actions.
if(batches!=520 || pantryFallback!=0 || oreFallback!=10)
    throw new InvalidOperationException("ordinary placement changed, recheck fixture");
Console.WriteLine($"PASS {storageCount} storage checks across {batches} orders, pantry selected {pantryFallback}, ore selected {oreFallback}");
if (batches!=520 || storageCount!=10*72+510*73) throw new Exception("layout count");
Console.WriteLine($"PASS {kitChecks} dedicated input checks");
void Storage(FirstHomesteadPottery order)
{
    Exercise(order,null);
    foreach (var real in new Layout[]{
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511977,0),new Site(511974,120,511975,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511974,120,511975,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511974,120,511976,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511975,120,511975,0),new Site(511974,120,511976,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511977,0),new Site(511974,120,511976,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511974,120,511977,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511977,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511973,120,511977,0),new Site(511974,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511975,120,511975,0),new Site(511973,120,511976,0),new Site(511973,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511973,120,511976,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511974,120,511975,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511976,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511973,120,511976,0),new Site(511974,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511973,120,511977,0),new Site(511974,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511976,0),new Site(511973,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511973,120,511976,0),new Site(511974,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511974,120,511975,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511973,120,511976,0),new Site(511973,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511973,120,511976,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511973,120,511977,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511978,0),new Site(511974,120,511975,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511978,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511977,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511977,0),new Site(511973,120,511977,0),new Site(511974,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511974,120,511975,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511976,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511977,0),new Site(511973,120,511976,0),new Site(511974,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511975,120,511975,0),new Site(511973,120,511977,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511976,0),new Site(511973,120,511978,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511974,120,511977,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511978,0),new Site(511973,120,511976,0),new Site(511974,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511974,120,511975,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511973,120,511976,0),new Site(511973,120,511978,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511977,0),new Site(511973,120,511976,0),new Site(511973,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511973,120,511976,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511978,0),new Site(511973,120,511976,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511977,0),new Site(511973,120,511976,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511974,120,511977,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511975,120,511975,0),new Site(511973,120,511976,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511973,120,511978,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511973,120,511977,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511973,120,511976,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511977,0),new Site(511973,120,511976,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511974,120,511976,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511975,0),new Site(511973,120,511978,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511978,0),new Site(511974,120,511975,0),new Site(511974,120,511977,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511975,120,511975,0),new Site(511973,120,511977,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511977,0),new Site(511974,120,511976,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511974,120,511976,0),new Site(511973,120,511976,0),new Site(511975,120,511975,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511975,120,511975,0),new Site(511973,120,511976,0),new Site(511974,120,511976,0)),
        new Layout(new Site(511966,121,511989,0),new Site(511968,121,511991,0),new Site(511975,119,511980,0),new Site(511973,120,511976,0),new Site(511974,120,511976,0),new Site(511975,120,511975,0))
    }) Exercise(order,real);
}
void Exercise(FirstHomesteadPottery order,Layout terrain)
{
    void Test(bool ok,string label)
    {
        if(!ok)throw new InvalidOperationException("storage "+label);
        storageCount++;
    }
    ++batches;
    Site At(int x,int z)=>new(512000+x,121,512000+z,0);
    var sites=terrain??new Layout(At(-34,-11),At(-32,-9),At(-30,-6),At(-30,-5),At(-31,-5),At(-28,-6));
    Stock[] pantry={new Stock("game:cob-none",2),new Stock("game:slantedroofingridge-thatch-ns-free",3),default,new Stock("game:axe-flint",1),new Stock("game:stone-granite",1),new Stock("game:log-placed-pine-ud",7),new Stock("game:firewood",2),new Stock("game:mushroom-kingbolete-normal",1)};
    if(terrain!=null)pantry=new Stock[]{new Stock("game:cob-none",2),new Stock("game:slantedroofingridge-thatch-ns-free",3),default,new Stock("game:axe-flint",1),new Stock("game:stone-granite",1),new Stock("game:log-placed-pine-ud",7),new Stock("game:firewood",2),default};
    Stock[] copper={new Stock("game:nugget-nativecopper",2),default,default,default,default,default,default,default};
    View Box(Site where,Stock[] slots)=>new(new Part("chest",where,null,slots),true,new object());
    var work=order.Work;
    var loaded=work.Goods.Select(g=>new Stock("game:"+g.Code,g.Count,g.Uses>0?8:int.MaxValue))
        .Concat(new Stock[3]).Reverse().ToArray();
    var items=new View[]{new(new Part("pit",sites.Kiln),true),new(new Part("floor",sites.Bench),true),
        Box(sites.Supply,loaded),Box(sites.Outlet,new Stock[8]),Box(sites.Home,pantry),Box(sites.Ore,copper)};
    Found Search(params int[] selection)=>TradePlaces.Find(sites.Bench,work,selection.Select(i=>items[i].Part),_=>"test").Found;
    Test(Search(0,1,4,5)==null,"existing insufficient");
    Test(Search(0,1,2)==null,"cannot reuse supply");
    var opportunistic=Search(0,1,2,4,5);
    if(terrain!=null)Test(opportunistic==null,"outside stores cannot serve");
    if(opportunistic!=null) {
        if(opportunistic.Places["store"]==sites.Ore)oreFallback++;
        else if(opportunistic.Places["store"]==sites.Home)pantryFallback++;
        else throw new Exception("impossible selection");
    }
    Probe(order,sites,items);
    var reserved=FirstHomesteadPotterStorage.Match(order,sites,items);
    Test(reserved!=null && reserved.Still(order,sites,items.Reverse().ToArray()),"exact pair");
    Test(!reserved.Still(order,sites with {Home=sites.Ore,Ore=sites.Home},items),"swapped controls");
    Test(!reserved.Still(order with {RecipeId=order.RecipeId+1},sites,items),"changed recipe");
    Test(!reserved.Still(order with {Product=order.Product with {Fired="game:bowl-blue-fired"}},sites,items),"wrong output");
    Test(!reserved.Still(order with {Work=work with {Makes=new[]{"unknown"}}},sites,items),"unknown output");
    Test(!reserved.Still(order with {Work=work with {FreeInputs=true}},sites,items),"virtual");
    Test(!reserved.Still(order,sites with {Supply=sites.Outlet,Outlet=sites.Supply},items),"swap inputs");
    Test(FirstHomesteadPotterStorage.Match(order,sites with {Supply=sites.Home},items)==null,"pantry");
    Test(FirstHomesteadPotterStorage.Match(order,sites with {Outlet=sites.Ore},items)==null,"ore");
    for(int k=0;k<6;k++){
        var view=items[k];
        foreach(var changed in new[]{view with {Accessible=false},view with {Part=view.Part with {Busy="open"}},
            view with {Part=view.Part with {Barred=true}},view with {Part=view.Part with {Theirs=true}},
            view with {Part=view.Part with {At=sites.Home with {Dimension=1}}}, null}) {
            var bad=items.ToArray();bad[k]=changed;
            Test(!reserved.Still(order,sites,bad),"lost station");
        }
    }
    var far=At(0,0);
    var other=items.ToArray();other[3]=Box(far,new Stock[8]);
    Test(FirstHomesteadPotterStorage.Match(order,sites with {Outlet=far},other)==null,"distant");
    for(int k=2;k<=3;k++) {
        var bad=items.ToArray();bad[k]=items[k] with {Handle=new object()};
        Test(!reserved.Still(order,sites,bad),"replacement inventory");
        bad[k]=items[k] with {Handle=items[4].Handle};
        Test(FirstHomesteadPotterStorage.Match(order,sites,bad)==null,"shared inventory");
    }
    for(int k=3;k<8;k++){
        Stock original=loaded[k];loaded[k]=default;
        Test(!reserved.Still(order,sites,items),"missing input");
        loaded[k]=original with {Count=original.Count+1};
        Test(!reserved.Still(order,sites,items),"changed stack");
        loaded[k]=original;
    }
    var swapped=items.ToArray();
    swapped[4]=items[4] with {Handle=items[5].Handle};
    swapped[5]=items[5] with {Handle=items[4].Handle};
    Test(!reserved.Still(order,sites,swapped),"protected stores exchanged");
    foreach (int k in new[]{4,5}) {
        var changed=items.ToArray();changed[k]=items[k] with {Handle=new object()};
        Test(!reserved.Still(order,sites,changed),"protected handle lost");
        changed[k]=items[k] with {Part=items[k].Part with {Goods=items[3].Part.Goods}};
        Test(FirstHomesteadPotterStorage.Match(order,sites,changed)==null,"aliased snapshot");
    }
    var slot=items[3].Part.Goods;
    slot[6]=new Stock("game:stone-granite",1);
    Test(FirstHomesteadPotterStorage.Match(order,sites,items)==null,"contaminated output");
    slot[6]=new Stock(order.Product.Fired,1);
    Test(!reserved.Still(order,sites,items),"same product changed");
    Test(FirstHomesteadPotterStorage.Match(order,sites,items)!=null,"legitimate product");
    Array.Fill(slot,slot[6]);
    Test(FirstHomesteadPotterStorage.Match(order,sites,items)==null,"full output");
    Array.Clear(slot);
    Test(reserved.Still(order,sites,items),"no mutation");
}
void Probe(FirstHomesteadPottery order,Layout sites,View[] parts)
{
    var saved=parts.Select(q=>q.Part.Goods?.ToArray()).ToArray();
    var cells=new Stock[8];
    var view=parts.ToArray();
    view[2]=parts[2] with { Part=parts[2].Part with {Goods=cells} };
    var amount=order.Product.Clay;
    string clay=order.Product.Raw.Contains("-blue-") ? "game:clay-blue":"game:clay-red";
    var opposite=clay=="game:clay-red"?"game:clay-blue":"game:clay-red";
    var log=new Stock("game:log-placed-pine-ud",1);
    var axe=new Stock("game:axe-flint",1,2);
    var fw=System.Text.RegularExpressions.Regex.Matches(
        File.ReadAllText(Path.Combine(assets,"itemtypes","resource","firewood.json")),@"(?im)^\s*maxstacksize:\s*(\d+)\s*,");
    Require(fw.Count==1 && int.Parse(fw[0].Groups[1].Value)==32,"installed capacity");
    var split=new Stock("game:firewood",4,Room:int.Parse(fw[0].Groups[1].Value)-4);
    var spark=new Stock("game:firestarter",1,15);
    void Require(bool ok,string what)
    {
        if(!ok)throw new InvalidOperationException("kiln kit "+what);
        ++kitChecks;
    }
    Kit Read()=>Kit.Plan(order,sites,view);
    Kit At(KGoal command,string code,int n)
    {
        var choice=Read();
        Require(choice!=null && choice.Next==command && choice.Code==code && choice.Count==n,command+" "+code);
        Require(choice.Still(order,sites,view.Reverse().ToArray()),"recheck");
        Require(!choice.Still(order with {RecipeId=order.RecipeId+1},sites,view),"rebind");
        Require(!choice.Still(order,sites with {Supply=sites.Outlet,Outlet=sites.Supply},view),"role swap");
        for(int k=0;k<6;k++)
        {
            var wrong=view.ToArray();wrong[k]=wrong[k] with {Accessible=false};
            Require(!choice.Still(order,sites,wrong),"access");
            if (k<2)continue;
            wrong[k]=view[k] with {Handle=new object()};
            Require(!choice.Still(order,sites,wrong),"new inventory");
        }
        return choice;
    }
    var empty=At(KGoal.Supply,clay,amount);
    cells[3]=new(opposite,1);
    Require(Read()==null,"mixed clay");
    cells[3]=new(clay,amount-1,Room:0);
    Require(Read()==null,"no room");
    cells[3]=new(clay,amount-1,Room:1);
    At(KGoal.Supply,clay,1);
    Require(!empty.Still(order,sites,view),"arrival of clay");
    cells[3]=new(clay,amount);
    At(KGoal.Supply,"game:drygrass",11);
    cells[5]=new("game:drygrass",11);
    At(KGoal.Supply,"game:stick",10);
    cells[0]=new("game:stick",10);
    var fuel=At(KGoal.Supply,"game:firewood",4);
    cells[6]=new("game:firewood",3);
    At(KGoal.Supply,"game:firewood",1);
    cells[6]=log;
    Require(Read()==null,"logs cannot wait beside the clay");
    cells[6]=default;
    cells[7]=axe;
    Require(Read()==null,"unrelated tool");
    cells[7]=default;
    var worker=new Kit.Builder("woodworker","delivery",sites,true);
    var origin=view[4];
    var home=origin.Part.Goods.ToArray();
    home[3]=axe with {Left=50,Room=0};
    home[5]=log with {Count=7,Room=9};
    view[4]=origin with {Part=origin.Part with {Goods=home}};
    Kit.Fuel Bid()=>Kit.Fuel.Offer(worker,order,sites,view);
    var offer=Bid();
    Require(offer!=null && offer.Still(worker,order,sites,view),"split at home");
    Require(!offer.Still(worker with {Permitted=false},order,sites,view),"permission");
    Require(!offer.Still(worker with {Job="different"},order,sites,view),"wrong job");
    Require(!offer.Still(worker with {Worker="other"},order,sites,view),"wrong worker");
    Require(Kit.Fuel.Offer(worker with {Permitted=false},order,sites,view)==null,"no grant");
    var source=home.ToArray();
    foreach (var bad in new[]{default(Stock),source[3] with {Left=1},source[3] with {Count=2},
        source[3] with {Left=int.MaxValue},source[3] with {Code="game:axe-copper"}})
    {
        home[3]=bad;
        Require(Bid()==null && !offer.Still(worker,order,sites,view),"invalid axe");
    }
    home[3]=source[3];
    home[5]=source[5] with {Count=6};
    Require(Bid()==null,"reserve logs");
    home[5]=source[5];
    Require(offer.Still(worker,order,sites,view),"unchanged source");
    cells[6]=split with {Room=28};
    Require(!offer.Still(worker,order,sites,view) && Bid()==null,"do not split twice");
    Require(!offer.MatchesDeposit(worker,order,sites,view),"no log or tool change");
    home[5]=source[5] with {Count=6,Room=10};
    Require(!offer.MatchesDeposit(worker,order,sites,view),"no wear");
    home[3]=default;
    Require(!offer.MatchesDeposit(worker,order,sites,view),"missing axe");
    home[3]=source[3] with {Left=49};
    Require(offer.MatchesDeposit(worker,order,sites,view),"correct wear and deposit");
    Require(!offer.MatchesDeposit(worker with {Permitted=false},order,sites,view),"revoked");
    Require(!offer.MatchesDeposit(worker with {Job="another"},order,sites,view),"cross job");
    for (int slot=0;slot<8;slot++)
    {
        var old=home[slot];
        home[slot]=old with {Count=old.Count+1};
        Require(!offer.MatchesDeposit(worker,order,sites,view),"home mutation");
        home[slot]=old;
    }
    for (int k=2;k<6;k++)
    {
        var crossed=view.ToArray();
        crossed[k]=view[k] with {Handle=new object()};
        Require(!offer.MatchesDeposit(worker,order,sites,crossed),"changed container");
    }
    cells[6]=cells[6] with {Count=3};
    Require(!offer.MatchesDeposit(worker,order,sites,view),"short delivery");
    cells[6]=split with {Room=28};
    Require(offer.MatchesDeposit(worker,order,sites,view),"restored");
    foreach(int room in new[]{-1,0,27,29,32,int.MaxValue})
    {
        cells[6]=split with {Room=room};
        Require(!offer.MatchesDeposit(worker,order,sites,view),"firewood capacity "+room);
    }
    cells[6]=split;
    view[4]=origin;
    var make=At(KGoal.MakeStarter,"game:firestarter",1);
    Require(FirstHomesteadPotterStorage.Match(order,sites,view)==null,"no firestarter");
    cells[0]=new("game:stick",8);cells[5]=new("game:drygrass",10);
    cells[1]=spark;
    Require(!make.Still(order,sites,view),"made firestarter");
    var done=At(KGoal.Ready,order.Product.Raw,1);
    Require(FirstHomesteadPotterStorage.Match(order,sites,view)!=null,"ready for real storage");
    cells[1]=spark with {Left=1};
    Require(Read()==null,"unusable firestarter");
    cells[1]=spark;
    cells[0]=new("game:stick",9);
    Require(Read()==null,"overfilled");
    cells[0]=new("game:stick",8);
    cells[7]=new("game:stone-granite",1);
    Require(Read()==null,"unrelated goods");
    cells[7]=default;
    var other=view.ToArray();
    other[2]=view[2] with {Handle=view[3].Handle};
    Require(!done.Still(order,sites,other),"same inventory");
    other[2]=view[2] with {Part=view[2].Part with {Busy="taken"}};
    Require(!done.Still(order,sites,other),"claimed store");
    Require(!done.Still(order with {Work=order.Work with {FreeInputs=true}},sites,view),"free inputs");
    for(int k=2;k<6;k++)Require(saved[k].SequenceEqual(parts[k].Part.Goods),"source preserved");
}
// Replay partial grid. No engine, physics, claim or heat certification.
{
    int checks874=0,accepted=0,shorts=0,initial=0,both=0;
    void Verify(bool b,string note){if(!b)throw new Exception("yard "+note);checks874++;}
    bool Eligible(string duty="potter",string terms="test",string grant="test",bool assigned=false,
        bool delivery=false,bool unsettled=false,bool ordered=false) =>
        FirstHomesteadPotterYard.BeforeOrder(duty,terms,grant,assigned,delivery,unsettled,ordered);
    Verify(Eligible(),"Active agreement without job ticket");
    Verify(!Eligible(duty:"cook"),"wrong craft");
    Verify(!Eligible(grant:null),"permit lost");
    Verify(!Eligible(terms:null,grant:null),"both unknown");
    Verify(!Eligible(terms:" ",grant:" "),"empty agreement");
    Verify(!Eligible(terms:"expired"),"changed contract");
    Verify(!Eligible(assigned:true),"assigned");
    Verify(!Eligible(delivery:true),"delivery");
    Verify(!Eligible(unsettled:true),"unsettled");
    Verify(!Eligible(ordered:true),"other order");
    var data=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"yard.json")));
    Site Pt(JToken p) => new(512000+(int)p[0],(int)p[1],512000+(int)p[2],0);
    var floors=data["floor"].Select(Pt).ToHashSet();
    var next=data["steps"].ToDictionary(r=>Pt(r[0]),r=>r[1].Select(Pt).ToArray());
    var reserve=data["protected"].Select(Pt).ToArray();
    foreach(var row in data["cases"])
    {
        var c=row["points"].Select(Pt).ToArray();
        var plan=new Layout(c[0],c[1],c[2],c[3],c[4],c[5]);
        var yard=new FirstHomesteadPotterYard(plan,c[6],c[7],c[8],c[9],c[10],c[11],c[12]);
        var kiln=new Part("pit",plan.Kiln);
        var bench=new Part("floor",plan.Bench);
        var seen=new[]{kiln,bench};
        FirstHomesteadPotterYard.Result TestRoute874(FirstHomesteadPotterYard y,Part[] matches,Site blocked=null,
            Site reserved=null,Site[] keep=null,Site worker=null) => y.Check(worker??y.Hub,matches,keep??reserve,p=>p!=reserved && floors.Contains(p),
                p=>floors.Contains(p) && p!=blocked,p=>next.GetValueOrDefault(p,Array.Empty<Site>()));
        var got=TestRoute874(yard,seen);
        Verify(got!=null && got.Worst==(int)row["worst"] && got.Total==(int)row["total"],"replay "+got);
        Verify(TestRoute874(yard,seen,worker:yard.Entry)!=null,"worker by entrance");
        Verify(TestRoute874(yard,seen,worker:yard.AtOutlet)==null,"worker standing in use");
        Verify(TestRoute874(yard,seen,worker:plan.Supply)==null,"worker on site");
        Verify(TestRoute874(yard,seen,worker:yard.Hub with {Dimension=1})==null,"worker elsewhere");
        if(accepted==0)
        {
            // A spur with its only exit through the future supply basket.
            var pinch=plan.Supply with {Z=plan.Supply.Z-1};
            var original=next.ToDictionary(a=>a.Key,a=>a.Value.ToArray());
            Verify(floors.Contains(pinch) && next[pinch].Contains(plan.Supply),"connected before placement");
            foreach(var at in next.Keys.ToArray())
                if(at!=plan.Supply)next[at]=next[at].Where(x=>x!=pinch).ToArray();
            next[pinch]=new[]{plan.Supply};
            Verify(TestRoute874(yard,seen)!=null,"hub still clear");
            Verify(TestRoute874(yard,seen,worker:pinch)==null,"worker could be trapped");
            next=original;
        }
        accepted++;
        bool start=TestRoute874(yard,(bool)row["initial"]?seen:new[]{kiln})!=null;
        bool end=TestRoute874(yard,(bool)row["visible"]?seen:new[]{kiln})!=null;
        if(start)initial++;
        if(start && end)both++;
        if(end)shorts++;
        foreach(var p in new[]{yard.Primary,yard.Secondary,yard.Entry,yard.Hub,yard.AtSupply,yard.AtOutlet,yard.AtBench,
            plan.Kiln with {X=plan.Kiln.X-1},plan.Kiln with {Z=plan.Kiln.Z-1}})
            Verify(TestRoute874(yard,seen,blocked:p)==null,"blocked "+p);
        foreach(var p in new[]{plan.Bench,plan.Outlet,plan.Supply})
        {
            Verify(TestRoute874(yard,seen,reserved:p)==null,"no access");
            Verify(TestRoute874(yard,seen,keep:reserve.Append(p).ToArray())==null,"protected");
        }
        foreach(var stale in new[]{new[]{kiln},new[]{bench},new[]{kiln,bench,bench},new[]{kiln,bench with {Busy="claimed"}},
            new[]{kiln with {Busy="rain"},bench},new[]{kiln with {Busy="fire"},bench},new[]{kiln,bench with {Theirs=true}},
            new[]{kiln,bench with {Barred=true}},new[]{kiln with {Roof=plan.Bench.Y-1},bench},
            new[]{kiln,bench with {At=plan.Outlet}},new[]{kiln with {At=plan.Kiln with {Y=plan.Kiln.Y-1}},bench}})
            Verify(TestRoute874(yard,stale)==null,"unavailable");
        foreach(var changed in new[]{yard with {AtSupply=yard.AtOutlet},yard with {Entry=plan.Bench},
            yard with {AtBench=plan.Supply},yard with {Secondary=yard.Primary},yard with {Primary=yard.Entry},
            yard with {AtOutlet=yard.AtOutlet with {Dimension=1}},yard with {Plan=plan with {Supply=plan.Home}},
            yard with {Plan=plan with {Outlet=plan.Ore}},yard with {Plan=plan with {Home=null}},
            yard with {Plan=plan with {Supply=plan.Outlet}},yard with {Plan=plan with {Bench=plan.Supply}}})
            Verify(TestRoute874(changed,seen)==null,"layout mutation");
    }
    Verify(accepted==48 && shorts==7 && initial==17 && both==7,"selection totals");
    Console.WriteLine($"PASS {checks874} yard checks. {accepted} on explicit floor, {initial} before, {shorts} after, {both} on both partial automatic lists.");
}

// #888. Use the captured graph as terrain, never pass a candidate layout
// to the search. Move the entire site away from the recorded coordinates.
{
    var data=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"yard.json")));
    var count=0;
    void Require(bool ok,string note)
    {
        if(!ok)throw new Exception("Workshop search "+note);
        count++;
    }
    foreach(var rotation in Enumerable.Range(0,4))
    foreach(bool reflect in new[]{false,true})
    {
        Site Pt(JToken point)
        {
            int x=(int)point[0],z=(int)point[2];
            if(reflect)x=-x;
            for(int i=0;i<rotation;i++)(x,z)=(-z,x);
            return new(8000+x,10+(int)point[1],6000+z,0);
        }
        var map=data["steps"].ToDictionary(row=>Pt(row[0]),row=>row[1].Select(Pt).ToArray());
        var floor=data["floor"].Select(Pt).ToHashSet();
        var preserve=data["protected"].Select(Pt).ToArray();
        var benches=data["cases"].Where(c=>(bool)c["initial"]).Select(c=>Pt(c["points"][3])).Distinct().ToArray();
        var space=data["cases"].SelectMany(c=>c["points"].Skip(3).Take(3)).Select(Pt).ToHashSet();
        var basis=data["cases"][0]["points"].Select(Pt).ToArray();
        var home=basis[0]; var ore=basis[1]; var fire=basis[2]; var board=preserve[0];
        var worker=basis[9]; var entry=basis[10]; var primary=basis[11]; var other=basis[12];
        var outer=Pt(new JArray(-29,119,-20));
        var pit=new Part("pit",fire);
        var parts=benches.Select(b=>new Part("floor",b)).Append(pit).ToArray();
        FirstHomesteadPotterYard.Result Search(Part[] offered=null,Site denied=null,Site blocked=null,
            bool permit=true,bool kiln=true,bool trapping=false,Site person=null,Site[] keep=null,Site taken=null,bool noReturn=false)
        {
            var reads=new HashSet<Site>();
            Site[] Edges(Site p)
            {
                if(!reads.Add(p))throw new Exception("Repeated step survey");
                var adj=map.GetValueOrDefault(p,Array.Empty<Site>());
                if(noReturn && p==outer)return adj.Where(a=>a!=entry).ToArray();
                return trapping ? adj.Where(a=>a!=worker).ToArray() : adj;
            }
            return FirstHomesteadPotterSearch.Find(person??worker,home,ore,board,new[]{entry,outer},keep??preserve,
                offered??parts,p=>kiln && p==fire?primary:null,(p,f)=>f==fire && benches.Contains(p),
                p=>permit && p!=denied && space.Contains(p),p=>floor.Contains(p) && p!=blocked,Edges,p=>p!=taken);
        }
        var found=Search();
        Require(found!=null,"missing terrain candidate "+rotation+" "+reflect);
        var yard=found.Yard;
        Require(yard.Plan.Kiln==fire && benches.Contains(yard.Plan.Bench) &&
            space.Contains(yard.Plan.Outlet) && space.Contains(yard.Plan.Supply),"off the survey");
        Require(yard.Plan.Home==home && yard.Plan.Ore==ore && yard.Entry==entry &&
            yard.Primary==primary && yard.Secondary==other,"lost access");
        Require(Search(offered:parts.Reverse().ToArray())==found,"unordered survey");
        Require(Search(blocked:entry)==null && Search(blocked:primary)==null && Search(blocked:other)==null,"blocked access");
        Require(Search(blocked:outer)==null && Search(noReturn:true)==null,"outer step blocked");
        foreach(var stand in new[]{yard.Primary,yard.Secondary})
        {
            var rim=fire with {X=fire.X+(stand.X-fire.X)/2,Z=fire.Z+(stand.Z-fire.Z)/2};
            Require(Search(taken:rim)==null,"only remaining kiln approach has a busy rim");
        }
        foreach(var taken in new[]{yard.Primary,yard.Secondary,yard.AtSupply,yard.AtOutlet,yard.AtBench})
        {
            var changed=Search(taken:taken)?.Yard;
            Require(changed==null || !new[]{changed.Primary,changed.Secondary,changed.AtSupply,changed.AtOutlet,
                changed.AtBench}.Contains(taken),"occupied standing place");
        }
        Require(Search(permit:false)==null && Search(kiln:false)==null,"denied ground or missing pit");
        Require(Search(trapping:true)==null && Search(person:worker with {Dimension=1})==null,"one-way trap");
        Require(Search(keep:preserve.Skip(1).ToArray())==null && Search(keep:preserve.Append(board).ToArray())==null,"incomplete reserves");
        foreach(var cell in new[]{yard.Plan.Bench,yard.Plan.Outlet,yard.Plan.Supply})
        {
            var next=Search(denied:cell);
            Require(next==null || !new[]{next.Yard.Plan.Bench,next.Yard.Plan.Outlet,next.Yard.Plan.Supply}.Contains(cell),"changed permission");
        }
        foreach(var refused in new[]{pit with {Barred=true},pit with {Theirs=true},pit with {Busy="taken"},
            pit with {Order=Trade.All["potter"]},pit with {Roof=fire.Y}})
            Require(Search(parts.Where(p=>p!=pit).Append(refused).ToArray())==null,"busy or invalid pit");
        Require(Search(parts.Where(p=>p!=pit).ToArray())==null && Search(new[]{pit})==null,"station gone");
    }
    Console.WriteLine($"PASS {count} automatic workshop checks across eight hillside orientations");
}
