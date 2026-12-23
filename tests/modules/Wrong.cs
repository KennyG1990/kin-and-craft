using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace VillageSample.Library
{
    // Buildings and modules that have to be refused, each for its own reason. A check that never fails proves nothing.
    internal sealed class Wrong
    {
        readonly Shared shared; readonly Blocks blocks; readonly Style style; readonly string folder;
        readonly IReadOnlyDictionary<string,Module> modules;
        internal List<string> Bad {get;}=new();
        internal int Count {get;private set;}

        internal Wrong(Shared shared,Blocks blocks,Style style,IReadOnlyDictionary<string,Module> modules,string folder) { this.shared=shared; this.blocks=blocks; this.style=style; this.modules=modules; this.folder=folder; }

        Building Make(string parts,string outs="",string trade=null,int people=0,IReadOnlyDictionary<string,Module> with=null) =>
            new Assembler(shared,with ?? modules).Make(new("test",parts.Split(", "),outs.Split(' ',StringSplitOptions.RemoveEmptyEntries),people,trade),style);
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
            Refused("stairs with one step missing","nobody gets",()=>Make("a=stair-hall, c=landing 4 to a.5","a.3"),b=>Take(b,b.Parts.Values.First(p=>p.Role=="stairs" && p.At.Y==1).At));
            Refused("stairs that end below a beam","headroom",()=>Make("a=stair-hall, c=landing 4 to a.5","a.3"),b=>Put(b,Dir.Step(b.Parts.Values.First(p=>p.Role=="stairs" && p.At.Y==0).At,"up",2),"wall"));
            Refused("stairs that end at a wall","nobody gets",()=>Make("a=stair-hall, c=landing 4 to a.5","a.3"),b=>{ var top=Dir.Step(b.Parts.Values.First(p=>p.Role=="stairs" && p.At.Y==3).At,"up"); foreach (string d in Dir.All) if (!b.Taken.ContainsKey(Dir.Step(top,d))) for (int y=0;y<2;y++) Put(b,Dir.Step(Dir.Step(top,d),"up",y),"wall"); });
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
            Refused("too few beds","beds for",()=>Make("a=cottage","a.1",null,2));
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
                bool Inside(Building b,Cell c) => b.Modules.Any(m=>m.M.Closed && m.Over(c.X,c.Z) && !m.Rim(c.X,c.Z) && c.Y>=m.Y);
                Try("a missing step",b=>Any(b.Parts.Values.Where(p=>p.Role=="stairs" && p.At.Y%4 is 1 or 2).Select(p=>p.At)),Take);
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
