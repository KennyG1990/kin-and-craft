using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace VillageSample.Library
{
    // Buildings and modules that have to be refused, each for its own reason. A check that never fails proves nothing.
    internal sealed partial class Wrong
    {
        readonly Shared shared; readonly Blocks blocks; readonly Style style; readonly string folder;
        readonly IReadOnlyDictionary<string,Module> modules;
        internal List<string> Bad {get;}=new();
        internal int Count {get;private set;}

        internal Wrong(Shared shared,Blocks blocks,Style style,IReadOnlyDictionary<string,Module> modules,string folder) { this.shared=shared; this.blocks=blocks; this.style=style; this.modules=modules; this.folder=folder; }

        Building Make(string parts,string outs="",string trade=null,int people=0,IReadOnlyDictionary<string,Module> with=null,string around=null) =>
            new Assembler(shared,with ?? modules).Make(new("test",parts.Split(", "),outs.Split(' ',StringSplitOptions.RemoveEmptyEntries),people,trade,Around:around?.Split(", ")),style);
        // The same on uneven land: level, a pond, a drop or whatever the example needs. Nobody looks for a better place.
        Building On(Land land,string parts,string outs="",string foot="",int people=0,IReadOnlyDictionary<string,Module> with=null) =>
            new Assembler(shared,with ?? modules).Make(new("test",parts.Split(", "),outs.Split(' ',StringSplitOptions.RemoveEmptyEntries),people,Foot:foot),style,0,land);
        // Refused with these words, by the reader, the assembler or the check.
        void Refused(string what,string why,Func<Building> make,Action<Building> damage=null)
        {
            Count++;
            string[] said;
            try { var b=make(); if (damage!=null) damage(b); said=Check.Of(b,shared,blocks).Wrong; }
            catch (Exception e) when (e is Misfit or FormatException) { said=new[] {e.Message}; }
            if (said.Length==0) Bad.Add($"{what} is not refused");
            else if (!said.Any(s=>s.Contains(why))) Bad.Add($"{what} is refused, but not because \"{why}\": {string.Join("; ",said.Take(3))}");
        }
        // A module of the library with one change.
        Dictionary<string,Module> Changed(string name,Action<JObject> change)
        {
            string file=Directory.GetFiles(Path.Combine(folder,"modules"),name+".json",SearchOption.AllDirectories).Single();
            var json=JObject.Parse(File.ReadAllText(file)); change(json);
            var all=modules.ToDictionary(m=>m.Key,m=>m.Value);
            all[name]=Module.Read(name,Path.GetFileName(Path.GetDirectoryName(file)),json.ToString(),shared);
            return all;
        }
        static void Set(JObject json,string layer,int level,int x,int z,char sign)
        {
            var map=(JArray)(layer=="levels" ? json[layer][level] : json[layer]);
            var row=((string)map[z]).ToCharArray(); row[x]=sign; map[z]=new string(row);
        }
        static void Take(Building b,Cell c) { if (b.Taken.TryGetValue(c,out var p)) { b.Parts.Remove(p.At); foreach (var t in b.Taken.Where(t=>t.Value==p).Select(t=>t.Key).ToArray()) b.Taken.Remove(t); } }
        static void Put(Building b,Cell c,string role,string side="") { Take(b,c); b.Parts[c]=b.Taken[c]=new(c,role,side); }

        internal void Examples()
        {
            // Stairs
            Refused("a landing without stairs","leads nowhere",()=>Make("a=landing","a.1"));
            Refused("a bed upstairs without stairs","nobody gets to the bed",()=>Make("a=loft-house","a.1"),b=>{ foreach (var s in b.Parts.Values.Where(p=>p.Role=="stairs").ToArray()) Take(b,s.At); });
            Refused("stairs with one step missing","nobody gets",()=>Make("a=stair-hall, c=attic-bedroom 2 to a.5","a.3"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="stairs" && p.At.Y==1).At));
            Refused("stairs that end below a beam","headroom",()=>Make("a=stair-hall, c=attic-bedroom 2 to a.5","a.3"),b=>Put(b,Dir.Step(b.Parts.Values.First(p=>p.Role=="stairs" && p.At.Y==0).At,"up",2),"wall"));
            Refused("stairs that end at a wall","nobody gets",()=>Make("a=stair-hall, c=attic-bedroom 2 to a.5","a.3"),b=>{ var top=Dir.Step(b.Parts.Values.First(p=>p.Role=="stairs" && p.At.Y==3).At,"up"); foreach (string d in Dir.All) if (!b.Taken.ContainsKey(Dir.Step(top,d))) for (int y=0;y<2;y++) Put(b,Dir.Step(Dir.Step(top,d),"up",y),"wall"); });
            // Joining
            Refused("a wide door against a narrow one","does not meet",()=>Make("a=cottage, b=storehouse 1 to a.2","a.1"));
            Refused("a room at the height of another storey","cannot be on this storey",()=>Make("s=outside-stairs, a=hearth-room 3 to s.1"));
            Refused("two rooms in one place","in the same place",()=>Make("a=hearth-room, b=couple-bedroom 3 to a.2, c=couple-bedroom 2 to a.1","a.5"));
            Refused("a port used twice","used twice",()=>Make("a=cottage, b=twin-bedroom 2 to a.2, c=pantry 2 to a.2","a.1"));
            Refused("an upper storey over half a room","covers only a part",()=>Make("a=stair-hall, b=bakery 3 to a.6, c=landing 4 to a.5, d=couple-bedroom 2 to c.5","a.3"));
            Refused("an upper room over nothing","hangs in the air",()=>Make("a=stair-hall, c=landing 4 to a.5, d=bunk-hall 2 to c.1","a.3"));
            // Doorways and floors
            Refused("a chest in a doorway","blocked by chest",()=>Make("a=cottage, b=twin-bedroom 2 to a.2","a.1"),b=>Put(b,Dir.Step(b.Joins[0].From.Cells[0],"south"),"chest","south"));
            // The reader says it before the check has to.
            Refused("a chest in a doorway of a module","in the way of port 1",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>{ Set(j,"levels",0,2,4,'c'); j["signs"]["c"]="chest east"; j["holds"]["chest"]=2; })));
            Refused("a house without a door","no door",()=>Make("a=cottage"));
            Refused("a door against a bank of furniture","blocked",()=>Make("a=hearth-room","a.5"),b=>Put(b,Dir.Step(b.Joins[0].From.Cells[0],"north"),"barrel"));
            Refused("a corner that nobody gets into","free cells",()=>Make("a=empty-room","a.2"),b=>{ Put(b,new(2,0,1),"barrel"); Put(b,new(1,0,2),"barrel"); });
            Refused("a chest with its front to the wall","front of the chest",()=>Make("a=empty-room","a.2"),b=>Put(b,new(1,0,1),"chest","west"));
            Refused("a crate in the second row of a large gate","no room behind it",()=>Make("a=barn"),b=>Put(b,Dir.Step(b.Parts.Values.First(p=>p.Role=="biggate").At,"north"),"crate"));
            Refused("a beam behind the top of a large gate","no room behind it",()=>Make("a=barn"),b=>Put(b,b.Parts.Values.First(p=>p.Role=="biggate").At with {Y=2,Z=9},"wall"));
            Refused("a module with a barrel behind its large gate","right behind its large gate",()=>Make("a=barn","",null,0,Changed("barn",j=>Set(j,"levels",0,3,9,'B'))));
            Refused("too few beds","beds for",()=>Make("a=cottage","a.1",null,2));
            Refused("a kitchen on bare earth","bare earth",()=>Make("a=hearth-room","a.5"),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="woodfloor").Take(3).ToArray()) { Take(b,p.At); } });
            Refused("boards before a hearth","sparks",()=>Make("a=hearth-room","a.5"),b=>Put(b,b.Parts.Values.First(p=>p.Role=="stonefloor" && !b.Taken.ContainsKey(Dir.Step(p.At,"up"))).At,"woodfloor"));
            Refused("a floor under a wall","where no builder gets to",()=>Make("a=hearth-room","a.5"),b=>Put(b,new(0,-1,2),"woodfloor"));
            Refused("a floor of glass","unknown kind",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>j["underfoot"]="glass")));
            Refused("a yard with a floor of boards","floor like a house",()=>Make("a=cottage, b=herb-garden 2 to a.1","b.1",null,0,Changed("herb-garden",j=>j["underfoot"]="wood")));
            // Roofs and walls
            Refused("a roof over nothing","roof covers nothing",()=>Make("a=cottage","a.1"),b=>{ for (int x=0;x<3;x++) Put(b,new(7+x,3,2),"roof","east"); Put(b,new(6,3,2),"wall"); });
            Refused("a hole in the roof","have no roof",()=>Make("a=cottage","a.1"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="ridge" && p.At.Z==2).At));
            Refused("a hole in the wall","not closed",()=>Make("a=cottage","a.1"),b=>Take(b,new(0,1,1)));
            Refused("a missing gable","not closed",()=>Make("a=cottage","a.1"),b=>Take(b,new(2,4,0)));
            Refused("two roofs with a gutter between them","gutter",()=>Make("a=parlour, b=hearth-room 4 to a.4","a.5"));
            Refused("a wing wider than the house","wider than the roof",()=>Make("a=cottage, b=hearth-room 5 to a.4","a.1"));
            Refused("two roofs that are not in one line","not in one line",()=>Make("a=cottage, b=hearth-room 5 to a.2","a.1"));
            Refused("a lean-to against a low wall","rises above",()=>Make("a=hearth-room, b=side-aisle 1 to a.3","a.5"));
            Refused("a storey that nothing covers","no roof",()=>Make("a=undercroft"));
            Refused("a block in the air","float",()=>Make("a=cottage","a.1"),b=>Put(b,new(9,5,9),"wall"));
            Refused("a shelf without a wall","hangs on nothing",()=>Make("a=empty-room","a.2"),b=>Put(b,new(3,1,3),"shelf","south"));
            Refused("a barrel in the air","stands on nothing",()=>Make("a=empty-room","a.2"),b=>Put(b,new(1,1,1),"barrel"));
            // Rooms of the game
            Refused("a cellar that is open to the stairs","warmth of the house",()=>Make("a=cellar-way, b=cold-cellar 1 to a.4","a.3"),b=>{ var c=b.Parts.Values.First(p=>p.Role=="door" && p.At.Y<0).At; Take(b,c); b.Dug.Add(c); b.Dug.Add(Dir.Step(c,"up")); });
            Refused("a cellar of wood","warm faces",()=>Make("a=cellar-way, b=cold-cellar 1 to a.4","a.3"),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="wall" && p.At.Y<0).ToArray()) Put(b,p.At,"floor"); foreach (var c in b.Dug.Where(c=>c.Y==-2).ToArray()) Put(b,Dir.Step(c,"up"),"floor"); });
            Refused("a greenhouse with a roof of planks","get daylight",()=>Make("a=greenhouse","a.2",null,0,Changed("greenhouse",j=>((JObject)j["roof"]).Remove("of"))));
            // Work
            Refused("a smithy without a forge","no smith can work here",()=>Make("a=smithy","a.3","smith"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="forge").At));
            Refused("a bakery with one chest","no baker can work here",()=>Make("a=bakery","a.3","baker"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="chest").At));
            Refused("a kiln next to something that burns","catch fire",()=>Make("a=pottery","","potter"),b=>Put(b,new(3,0,2),"chest","south"));
            Refused("a kiln in the rain","rain falls",()=>Make("a=pottery","","potter"),b=>{ foreach (var c in b.Parts.Keys.Where(c=>c.X==3 && c.Z==4 && c.Y>0).ToArray()) Take(b,c); });
            // Balconies
            const string two="a=stair-hall, b=landing 4 to a.5, c=long-table 5 to a.6, d=bunk-hall 2 to b.1";
            Refused("a balcony without a door","no door leads to gallery",()=>Make(two,"a.3",around:"gallery d all"));
            Refused("a veranda up in the air","cannot be on this storey",()=>Make(two,"a.3",around:"veranda d.1 all"));
            Refused("a gallery through the roof of the next room","is in the way of gallery",()=>Make("a=stair-hall, b=landing 4 to a.5, c=long-table 5 to a.6","a.3",around:"gallery b.2 all"));
            Refused("a balcony that is only its own railing","no room for gallery",()=>Make(two,"a.3",around:"gallery d.1 2"));
            Refused("a terrace on a roof of another height","cannot lie on the roof",()=>Make(two,"a.3",around:"roof-terrace d.1 over d"));
            Refused("a terrace under a bedroom","a storey and a terrace",()=>Make(two,"a.3",around:"roof-terrace b.2 over c"));
            Refused("a gap in the railing","an open edge",()=>Make(two,"a.3",around:"gallery d.1 all"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="fence" && p.At.Y==4 && p.At.X<0 && p.At.Z==3).At));
            Refused("a hole in the floor of a gallery","an open edge",()=>Make(two,"a.3",around:"gallery d.1 all"),b=>Take(b,new(-1,3,3)));
            Refused("a balcony whose door is walled up","nobody gets to",()=>Make(two,"a.3",around:"gallery d.1 all"),b=>{ var c=b.Joins.First(j=>j.B==-2).From.Cells[0]; Put(b,c,"wall"); Put(b,Dir.Step(c,"up"),"wall"); });
            Refused("a post before a window","stands before a window",()=>Make(two,"a.3",around:"wide-gallery d.1 all"),b=>{ var w=b.Parts.Values.First(p=>p.Role=="window" && p.At.X==0 && p.At.Y==1).At; for (int y=0;y<3;y++) Put(b,new(-3,y,w.Z),"post"); b.Edges[0].Posts.Add((-3,w.Z)); });
            Refused("a stairwell without a railing","an open edge",()=>Make(two,"a.3"),b=>Take(b,b.Parts.Values.Where(p=>p.Role=="fence" && p.At.Y==4).MaxBy(p=>p.At.Z).At));
            // Files
            Refused("a module that miscounts its beds","says it holds",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>j["holds"]["bed"]=2)));
            Refused("a module that hides its chest","does not say how many chest",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>((JObject)j["holds"]).Remove("chest"))));
            Refused("a module with a wrong roof width","wide",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>j["roof"]["width"]=7)));
            Refused("a port in the middle of a room","away from its",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>j["ports"]["1"]="door north")));
            Refused("a port with something behind it","in the way of port",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>{ Set(j,"levels",0,2,4,'B'); })));
            Refused("a tower top on a house","leave a room open",()=>Make("a=stair-hall, c=tower-top 1 to a.5","a.3"));
            Refused("a module without its roof","has no roof",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>j.Remove("roof"))));
            Refused("a bed without its foot","other half",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>Set(j,"levels",0,2,2,'.'))));
            Refused("an unknown sign","does not explain",()=>Make("a=cottage","a.1",null,0,Changed("cottage",j=>Set(j,"levels",0,2,3,'?'))));
        }

        // Ground that does not suit a building, and buildings that do harm to the ground.
        internal void Grounds()
        {
            var level=new Land("level",(_,_)=>-1,(_,_)=>3); // Like the plain, but with everything that happens on uneven land.
            var brink=new Land("brink",(_,z)=>z<4 ? -1 : -14); // Level ground that ends in a deep drop.
            var pond=new Land("pond",(x,_)=>x>2 && x<8 ? -4 : -1,null,(x,_)=>x>2 && x<8 ? -1 : -999);
            var mountain=new Land("mountain",(_,z)=>z<1 ? 12 : -1,(_,_)=>0); // A straight face of rock.
            var high=new Land("high mountain",(_,z)=>z<1 ? 40 : -1,(_,_)=>0);
            var slope=new Land("slope",(_,z)=>-z-1);
            const string hall="a=mountain-gate, b=fire-hall 1 to a.1, e=crossing-with-a-light-shaft 1 to b.2, k=rock-larder 1 to e.2";
            Land At(Land l,int x,int y,int z) => l.Moved(x,y,z);
            var front=At(mountain,0,0,-3); // The gate stands with its front row out of the rock.

            // First of all: what is right is not refused. Otherwise the examples below would prove nothing.
            Count++;
            foreach (var (what,make) in new (string,Func<Building>)[] {("a cottage on level land",()=>On(level,"a=cottage","a.1")),("a hall in the mountain",()=>On(front,hall)),("a cottage on posts over a pond",()=>On(pond,"a=cottage","a.1","posts"))})
                try { if (Check.Of(make(),shared,blocks).Wrong is { Length: >0 } no) Bad.Add($"{what} is refused: {string.Join("; ",no.Take(3))}"); } catch (Misfit e) { Bad.Add($"{what} is refused: {e.Message}"); }

            // The wrong ground
            Refused("a mountain gate on a meadow","needs rock",()=>On(level,"a=mountain-gate"));
            Refused("a dugout on a meadow","needs earth up to its roof",()=>On(level,"a=dugout","a.1"));
            Refused("a barn between two banks of the same height","needs earth or rock",()=>On(level,"a=bank-barn","a.1 a.3"));
            Refused("a bridge over dry land","needs water",()=>On(level,"a=footbridge","a.1 a.2","posts"));
            Refused("a washing place far above the water","needs water within reach",()=>On(Land.Of("gully"),"a=jetty","a.1","posts"));
            Refused("a loggia that looks into the rock","needs open air",()=>On(At(mountain,0,0,-30),"a=back-door, b=rock-steps 1 to a.2, l=loggia 1 to b.2","a.1"));
            Refused("a house in the middle of a mountain","too deep in the hill",()=>On(At(mountain,0,0,-30),"a=cottage","a.1"));
            Refused("a cellar that comes out of a hillside","does not lie in the ground",()=>On(At(slope,0,0,4),"a=cellar-way, b=cold-cellar 1 to a.4","a.3"));
            Refused("a house over a drop","hangs in the air",()=>On(brink,"a=hearth-room","a.5"));
            Refused("a house on posts over a drop that is too deep","hangs in the air",()=>On(brink,"a=hearth-room","a.5","posts"));
            Refused("a kiln on boards","needs earth for its pit",()=>On(new("step",(_,z)=>z<3 ? -1 : -4),"a=pottery"));
            Refused("a cottage of stone in a pond","would dam the water",()=>On(pond,"a=cottage","a.1"));
            Refused("a house in a pond","stands in water",()=>On(At(pond,0,-2,0),"a=cottage","a.1","posts"));
            // The way in
            Refused("a door high above the ground","too far below",()=>On(new("tower",(x,z)=>x<5 && z<6 ? -1 : -30),"a=cottage","a.1"));
            Refused("steps that end in a pond","end in the water",()=>On(new("shore",(_,z)=>z<7 ? -1 : -4,null,(_,z)=>z<7 ? -999 : -1),"a=cottage","a.1"));
            Refused("a path that goes on into nothing","leaves through port",()=>Make("a=terrace","a.1"));
            Refused("steps through the next room","in the way of the steps",()=>On(new("step",(x,z)=>Math.Abs(x-2)<9 && z<5 ? -1 : -4),"a=entry-hall, b=bakery 2 to a.3, c=parlour 2 to b.3","a.5"));
            Refused("a house in a pit","nobody gets",()=>On(new("pit",(x,z)=>Math.Abs(x-2)<5 && Math.Abs(z-3)<6 ? -1 : 9),"a=cottage","a.1"));
            // Water, gravel and rock
            Refused("a cellar beside a pond","water runs in",()=>On(new("pond",(x,_)=>x<0 ? -8 : -1,null,(x,_)=>x<0 ? -1 : -999),"a=cellar-way, b=cold-cellar 1 to a.4","a.3"),b=>{ foreach (var w in b.Parts.Values.Where(p=>p.At.Y is <0 and >-4 && p.At.X==b.Modules[1].X).ToArray()) { Take(b,w.At); b.Dug.Add(w.At); } });
            Refused("a hall under gravel","gravel would fall",()=>On(new("gravel",(_,z)=>z<4 ? 12 : -1,(_,_)=>0,null,c=>c.Y==4 && c.Z==-3 && c.X==3),hall),b=>{ foreach (var lid in b.Parts.Values.Where(p=>p.Role=="stone" && p.At.Y==4 && p.At.Z==-3).ToArray()) Take(b,lid.At); });
            Refused("a hall of pillars without its pillars","nothing carries the rock",()=>On(front,"a=mountain-gate, b=pillared-hall 1 to a.1"),b=>{ foreach (var c in b.Left.Where(c=>c.Z is < -1 and > -12 && b.Modules[1].Over(c.X,c.Z) && !b.Modules[1].Rim(c.X,c.Z)).ToArray()) { b.Left.Remove(c); b.Dug.Add(c); } });
            Refused("a mountain that is too high for a light shaft","too high above the shaft",()=>On(At(high,0,0,-3),"a=mountain-gate, b=crossing-with-a-light-shaft 1 to c.2, c=fire-hall 1 to a.1".Replace("a=mountain-gate, b=crossing-with-a-light-shaft 1 to c.2, c=fire-hall 1 to a.1","a=back-door, b=crossing-with-a-light-shaft 1 to a.2"),"a.1"));
            Refused("a mountain that is too high for a chimney","too high above a chimney",()=>On(At(high,0,0,-3),"a=mountain-gate, b=fire-hall 1 to a.1"));
            Refused("a light shaft through a bedroom","runs into another room",()=>On(front,"a=mountain-gate, b=gallery-hall 1 to a.1, s=crossing-with-a-light-shaft 1 to b.3, c=rock-niches 1 to b.6"));
            // Other buildings
            Refused("a hall that breaks into a cellar","digs into another building",()=>On(front.With(c=>c.Z==-6 && c.X==3 && c.Y is >0 and <3),hall));
            Refused("a hall right below a house","digs into another building",()=>On(front.With(c=>c.Z<-4 && c.Y is 5 or 6),hall));
            // Deep in the rock
            Refused("a hall without light","so dark",()=>On(front,hall),b=>{ foreach (var l in b.Parts.Values.Where(p=>p.Role=="sconce").ToArray()) Take(b,l.At); });
            Refused("one lamp that has gone out","so dark",()=>On(front,"a=mountain-gate, b=fire-hall 1 to a.1, c=rock-chamber 2 to b.3, e=crossing-with-a-light-shaft 1 to b.2, k=rock-larder 1 to e.2"),b=>{ foreach (var l in b.Parts.Values.Where(p=>p.Role=="sconce" && b.Modules[2].Over(p.At.X,p.At.Z)).ToArray()) Take(b,l.At); });
            Refused("a deep hall with one door","neither a second way out nor a shaft",()=>On(front,"a=mountain-gate, b=fire-hall 1 to a.1, p=rock-passage 1 to b.2, q=rock-passage 1 to p.2, r=rock-larder 1 to q.2"));
            // Edges
            Refused("a roof of turf without its low wall","an open edge",()=>On(new("bank",(_,z)=>5-z),"a=root-cellar","a.1"),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="parapet" && p.At.Y==4).ToArray()) Take(b,p.At); });
            Refused("steps down without a low wall","an open edge",()=>On(new("step",(_,z)=>z<6 ? -1 : -4),"a=cottage","a.1"),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="parapet").ToArray()) Take(b,p.At); });
            // Files
            Refused("a module that draws too little ground","in another size",()=>Make("a=dugout","a.1",with:Changed("dugout",j=>((JArray)j["ground"]).RemoveAt(0))));
            Refused("a module that asks for lava","unknown ground",()=>Make("a=dugout","a.1",with:Changed("dugout",j=>j["ground"][0]="LLLLLLLLL")));
            Refused("a shaft that is not in the ceiling","shaft below its ceiling",()=>Make("a=crossing-with-a-light-shaft","a.1",with:Changed("crossing-with-a-light-shaft",j=>Set(j,"levels",2,3,3,'¤'))));
        }

        // Rooms that go up and down, and spaces that only connect.
        internal void Levels()
        {
            const string split="s=split-stair, h=half-cellar 1 to s.2, b=couple-bedroom 3 to s.4", tower="s=spiral-stair, a=hearth-room 3 to s.2, b=master-bedroom 2 to s.4";
            Cell Stair(Building b,int nth) => b.Parts.Values.Where(p=>p.Role=="stairs").OrderBy(p=>p.At.Y).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ElementAt(nth).At;
            void Rail(Building b,int y) { foreach (var p in b.Parts.Values.Where(p=>p.Role=="fence" && p.At.Y==y).ToArray()) Take(b,p.At); }
            // Heights
            Refused("a sunken room on an upper storey","cannot be on this storey",()=>Make("s=spiral-tower, a=sunken-hearth 3 to s.4","s.1"));
            Refused("a sunken room over a cellar","in the same place",()=>Make("a=cellar-way, d=cold-cellar 1 to a.4, e=barrel-cellar 1 to d.2, b=sunken-hearth 3 to a.2","a.3"));
            Refused("a sunken smithy without its lower step","nobody gets",()=>Make("a=sunken-smithy","a.1"),b=>{ Take(b,Stair(b,0)); b.Dug.Add(new(3,-2,7)); });
            Refused("a sunken smithy without a railing","an open edge",()=>Make("a=sunken-smithy","a.1"),b=>Rail(b,0));
            Refused("a landing between half storeys without a railing","an open edge",()=>Make(split,"s.1"),b=>Rail(b,2));
            Refused("a half cellar whose window is a hole","not closed",()=>Make(split,"s.1"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="window" && b.Modules[1].Rim(p.At.X,p.At.Z) && p.At.Y==0).At));
            Refused("a gap where a higher roof meets a lower one","not closed",()=>Make("a=corner-stair, k=farm-kitchen 4 to a.4","a.1",with:Changed("corner-stair",j=>j.Remove("connects"))),b=>Take(b,new(3,6,0)));
            // Stairs
            Refused("a spiral stair with a beam over it","headroom",()=>Make(tower,"s.1"),b=>Put(b,Dir.Step(Stair(b,1),"up",2),"wall"));
            Refused("stairs with a turn and without their last step","nobody gets",()=>Make("s=turning-stair, a=hearth-room 4 to s.3, b=master-bedroom 1 to s.6","s.1"),b=>Take(b,Stair(b,3)));
            Refused("the top of a tower without a railing","an open edge",()=>Make(tower,"s.1"),b=>Rail(b,4));
            Refused("a gallery at the top of broad stairs without a railing","an open edge",()=>Make("a=grand-stairs, b=couple-bedroom 2 to a.7, c=childrens-room 2 to a.6","a.1"),b=>Rail(b,4));
            Refused("stairs to a gallery without rooms","lead to no room",()=>Make("a=corner-stair, k=farm-kitchen 4 to a.4","a.1"));
            // Above
            Refused("an upper floor that stands out without beams","hangs in the air",()=>Make("a=stair-hall, b=jettied-chamber 1 to a.5","a.3",null,0,Changed("jettied-chamber",j=>j["over"]=0)));
            Refused("two bridges one after the other","hangs in the air",()=>Make("a=stair-hall, b=landing 4 to a.5, p=closed-bridge 2 to b.1, q=closed-bridge 2 to p.1, c=landing 3 to q.1, d=stair-hall 5 to c.4","a.3 d.1"));
            Refused("a tower house without its middle floor","leads nowhere",()=>Make("a=tower-store","a.1"));
            // Below
            Refused("a dark cellar","so dark",()=>Make("a=cellar-way, d=deep-cellar 1 to a.4","a.3 a.1"),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="sconce").ToArray()) Take(b,p.At); });
            Refused("a cellar on two levels without a railing","an open edge",()=>Make("a=cellar-way, d=deep-cellar 1 to a.4","a.3 a.1"),b=>Rail(b,-4));
            Refused("a smithy below ground without a shaft for the smoke","smoke of the f",()=>Make("a=cellar-steps, b=cellar-smithy 1 to a.1","","smith"),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="chimney").ToArray()) Put(b,p.At,"stone"); });
            Refused("a hearth in a low room without a chimney","smoke of the firepit",()=>Make("a=hearth-room","a.5"),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="chimney").ToArray()) Put(b,p.At,"wall"); });
            // Ladders
            Refused("a ladder behind barrels","foot of the ladder",()=>Make("a=hayloft","a.1"),b=>{ Put(b,new(2,0,1),"barrel"); Put(b,new(1,0,2),"barrel"); });
            Refused("a ladder that ends below a floor","leads nowhere",()=>Make("a=hayloft","a.1"),b=>Put(b,new(1,3,1),"floor"));
            Refused("a bed in a loft with only a ladder","nobody gets to the bed",()=>Make("a=hayloft","a.1",null,1,Changed("hayloft",j=>{ Set(j,"levels",4,3,3,'b'); Set(j,"levels",4,3,4,'"'); (j["signs"] as JObject)["b"]="bed south"; j["holds"]["bed"]=1; })));
            // Spaces that only connect
            Refused("a hallway to one room","leads to one place",()=>Make("a=cellar-way, d=deep-cellar 1 to a.4, p=cellar-passage 3 to d.2","a.3"));
            Refused("a lobby with an open window and no light in the wall","is dark",()=>Make("a=cellar-steps, l=cellar-lobby 1 to a.1, b=half-cellar 2 to l.2","",null,0,Changed("cellar-lobby",j=>j["levels"][2]=new JArray(((JArray)j["levels"][2]).Select(r=>((string)r).Replace('→','.').Replace('←','.'))))));
            Refused("a greenhouse half a storey up","needs earth for its beds",()=>Make("a=spiral-stair, b=greenhouse 1 to a.6","a.1"));
            Refused("a gallery whose posts stand in a room","would stand in",()=>Make("a=stair-hall, b=upper-stairs 4 to a.5, c=attic-bedroom~ 2 to b.5, k=farm-kitchen 4 to a.6","a.3",around:"covered-gallery c.1 all"));
            Refused("outside stairs that start in a pit","would lie in a pit",()=>Make("a=spiral-stair, b=empty-room 3 to a.6, c=outside-stairs 1 to b.4","a.1"));
            Refused("a cloister with an open end","leads nowhere",()=>Make("a=cloister-corner, n=cloister-walk 2 to a.1, b=cloister-corner~ 1 to n.1","n.3"));
            Refused("a passage without a door to the hall","leads to one place",()=>Make("p=cross-passage, a=hearth-room 5 to p.3","a.1"));
            Refused("a hallway with an anvil in it","only connects, and has a anvil",()=>Make("a=entry-hall","a.5",null,0,Changed("entry-hall",j=>Set(j,"levels",0,((string)j["levels"][0][1]).IndexOf('.'),1,'A'))));
            Refused("a hallway without light","is dark",()=>Make("a=cellar-passage","a.1",null,0,Changed("cellar-passage",j=>j["levels"][2]=new JArray(((JArray)j["levels"][2]).Select(r=>((string)r).Replace('→','.').Replace('←','.'))))));
            Refused("a module in the folder of hallways without the mark","does not say what it connects as",()=>Make("a=entry-hall","a.5",null,0,Changed("entry-hall",j=>j.Remove("connects"))));
            Refused("a mark that nobody knows","connects as an unknown",()=>Make("a=entry-hall","a.5",null,0,Changed("entry-hall",j=>j["connects"]="tunnel")));
            Refused("a bedroom that leads to the next one","walk through a bedroom",()=>new Assembler(shared,modules).Make(new("test",new[] {"a=cottage","b=twin-bedroom 2 to a.2","c=twin-bedroom 2 to b.1"},new[] {"a.1"},Private:true),style));
        }

        // Something breaks in a building that passed. Whatever it is, the check has to see it.
        internal void Damage(IReadOnlyList<Recipe> recipes,Random random)
        {
            var assembler=new Assembler(shared,modules);
            foreach (var r in recipes)
            {
                Building New() => assembler.Make(r,style);
                T One<T>(IEnumerable<T> all) { var list=all.ToArray(); return list[random.Next(list.Length)]; }
                try { New(); } catch (Misfit) { continue; } // Said already.
                void Try(string what,Func<Building,Cell?> pick,Action<Building,Cell> damage)
                {
                    var b=New();
                    if (pick(b) is not { } at) return;
                    Count++;
                    damage(b,at);
                    if (Check.Of(b,shared,blocks).Wrong.Length==0) Bad.Add($"{r.Name}: {what} at {at.X},{at.Y},{at.Z} is not refused");
                }
                Cell? Any(IEnumerable<Cell> cells) { var l=cells.OrderBy(c=>c.Y).ThenBy(c=>c.X).ThenBy(c=>c.Z).ToArray(); return l.Length==0 ? null : One(l); }
                bool In(Building b,Cell c) => !b.Taken.ContainsKey(c) && !b.Natural(c); // Where a step is missing over solid ground, people still step up.
                bool Inside(Building b,Cell c) => b.Modules.Any(m=>m.M.Closed && m.Over(c.X,c.Z) && !m.Rim(c.X,c.Z) && c.Y>=m.Y);
                Try("a missing step",b=>Any(b.Parts.Values.Where(p=>p.Role=="stairs" && p.At.Y%4 is 1 or 2 && b.Parts.Values.Any(q=>q.Role=="stairs" && q.At.Y==p.At.Y-1) && In(b,Dir.Step(p.At,"down"))).Select(p=>p.At)),Take);
                Try("a missing piece of roof",b=>Any(b.Parts.Values.Where(p=>shared.Roles[p.Role].Fill is "slope" or "valley" or "cap" && b.Modules.Select((m,i)=>(m,i)).Any(m=>m.m.M.Closed && !m.m.Rim(p.At.X,p.At.Z) && b.Tops.TryGetValue((m.i,p.At.X,p.At.Z),out int top) && top==p.At.Y) && !(b.Taken.TryGetValue(Dir.Step(p.At,"down"),out var wall) && shared.Roles[wall.Role].Structure)).Select(p=>p.At)),Take);
                Try("a missing outer wall",b=>Any(b.Parts.Values.Where(p=>p.Role is "wall" or "stone" && p.At.Y>=0 && b.Modules.Count(m=>m.Over(p.At.X,p.At.Z))==1 && b.Modules.Any(m=>m.M.Closed && m.Rim(p.At.X,p.At.Z) && p.At.Y>=m.Y && p.At.Y<m.Ceiling) &&
                    Dir.All.Any(d=>!b.Modules.Any(m=>m.Over(Dir.Step(p.At,d).X,Dir.Step(p.At,d).Z)) && !b.Taken.ContainsKey(Dir.Step(p.At,d))) && Dir.All.All(d=>b.Modules.Any(m=>m.Over(Dir.Step(p.At,d).X,Dir.Step(p.At,d).Z)) || !b.Taken.ContainsKey(Dir.Step(p.At,d))) &&
                    Dir.All.Count(d=>Inside(b,Dir.Step(p.At,d)) && !(b.Taken.TryGetValue(Dir.Step(p.At,d),out var q) && shared.Roles[q.Role].Structure))>0).Select(p=>p.At)),Take);
                Try("a chest in a doorway",b=>Any(b.Joins.Where(j=>j.From.Kind is "door" or "wide").Select(j=>Dir.Step(j.From.Cells[0],Dir.Back(j.From.Side)))),(b,c)=>Put(b,c,"chest","north"));
                Try("a door that is walled up",b=>Any(b.Joins.Where(j=>j.B<0 && j.From.Kind=="door" && b.Joins.Count(k=>k.B<0)==1 && b.Modules.All(m=>m.M.Closed)).Select(j=>Dir.Step(j.From.Cells[0],j.From.Side))),(b,c)=>{ Put(b,c,"wall"); Put(b,Dir.Step(c,"up"),"wall"); });
            }
        }
    }
}
