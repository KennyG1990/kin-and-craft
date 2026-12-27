using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace VillageSample.Library
{
    // #540. Walls, kits and lines that have to be refused, each for its own reason. A check that never fails proves nothing.
    internal sealed class WrongWalls
    {
        readonly Shared shared; readonly Style style; readonly Kit kit; readonly string folder; readonly IReadOnlyDictionary<string,Module> modules;
        internal List<string> Bad {get;}=new();
        internal int Count {get;private set;}
        internal WrongWalls(Shared shared,Style style,Kit kit,IReadOnlyDictionary<string,Module> modules,string folder) { this.shared=shared; this.style=style; this.kit=kit; this.modules=modules; this.folder=folder; }

        void Said(string what,string why,string[] said)
        {
            Count++;
            if (said.Length==0) Bad.Add($"{kit.Name}: {what} is not refused");
            else if (!said.Any(s=>s.Contains(why))) Bad.Add($"{kit.Name}: {what} is refused, but not because \"{why}\": {string.Join("; ",said.Take(3))}");
        }
        // The first ring that chance finds on such land.
        (Rings.Site Site,Ramparts.Ring Ring) Laid(string kind,Func<Ramparts.Ring,bool> fair=null)
        {
            for (int n=0;n<40;n++) if (Rings.Think(kind,n) is { } site && Ramparts.Lay(kit,shared,site.Line,site.Ground,site.Gate,n,out _,site.Tight) is { } ring && (fair==null || fair(ring))) return (site,ring);
            throw new InvalidOperationException($"no ring of {kit.Name} on the land {kind}");
        }
        // The ring is fine, and with this damage it is not.
        void Refused(string what,string why,(Rings.Site Site,Ramparts.Ring Ring) of,Action<Rings.World> damage)
        {
            var rings=new Rings(shared,style,kit); var w=new Rings.World(of.Site,of.Ring,shared);
            if (rings.Wrong(w).FirstOrDefault() is { } before) { Count++; Bad.Add($"{kit.Name}: {what} was wrong before anybody broke it: {before}"); return; }
            damage(w); Said(what,why,rings.Wrong(w).ToArray());
        }
        void NoWall(string what,string why,Land land,params (int,int)[] line)
        {
            var ring=Ramparts.Lay(kit,shared,line,(x,z)=>land.Look(x,z) is var a ? (a.Top+1,Math.Max(0,a.Water-a.Top)) : null,line[0],1,out string said);
            Said(what,why,ring==null ? new[] {said} : Array.Empty<string>());
        }

        internal void Examples()
        {
            static bool Way(Put p) => Kit.Opens(p.Role);
            var wet=Laid("brook"); var flat=Laid("flat");
            // Whoever wants to get in
            Refused("a gap in the grate at the bed of a brook","somebody gets in",wet,w=>w.Take(w.Taken.Values.Where(p=>p.Role=="grate").OrderBy(p=>p.At.Y).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).First().At));
            Refused("a gate that is turned the wrong way","somebody gets in",flat,w=>{ foreach (var p in w.Ring.Sections[0].Parts.Where(Way)) w.Taken[p.At]=p with {Side=Dir.Turn(p.Side,1)}; });
            // A bank of earth outside goes up like a flight of steps, to two blocks below the walk. Only the parapet keeps people out there.
            var long_=flat.Ring.Sections.Where(s=>s.Kind=="straight" && s.Parts.Length>0).OrderByDescending(s=>s.Piece.Ahead).First();
            var bank=new Land("bank",(x,z)=>long_.Off(x,z) is var o && o.Along>=1 && o.Along<long_.Piece.Ahead && o.Across<0 ? Math.Max(flat.Site.Land.Top(x,z),long_.Walk-2+o.Across) : flat.Site.Land.Top(x,z));
            Refused("a wall without its parapet above a bank of earth","somebody gets in",(flat.Site with {Land=bank},flat.Ring),w=>{ foreach (var c in w.Taken.Keys.Where(c=>c.Y>=long_.Walk && long_.Off(c.X,c.Z) is var o && o.Along>=1 && o.Along<long_.Piece.Ahead && o.Across<=0).ToArray()) w.Take(c); });
            // Whoever may get in, or stands guard
            void Fill(Rings.World w,Cell c) => w.Taken[c]=new(c,"stone");
            Refused("a gate that is walled up","nobody gets in with the gates open",flat,w=>{ foreach (var c in w.Taken.Where(t=>Way(t.Value)).Select(t=>t.Key).ToArray()) Fill(w,c); });
            Refused("a wall across the walk","a guard does not get to",flat,w=>{ foreach (var c in long_.M['1'].Cells) Fill(w,long_.Placed.To(c)); });
            Refused("a wall without stairs","a guard does not get to",flat,w=>{ foreach (var s in w.Ring.Sections.Where(s=>s.Down)) foreach (var p in s.Parts.Where(p=>s.Off(p.At.X,p.At.Z).Across>kit.Lane+1)) w.Take(p.At); });
            Refused("a grate that is walled up","dams the water",wet,w=>{ foreach (var c in w.Taken.Where(t=>t.Value.Role=="grate").Select(t=>t.Key).ToArray()) Fill(w,c); });

            // Where the wall is narrow
            var slim=Laid("slants",r=>r.Sections.Any(s=>s.Narrow && s.Line.Length>4) && r.Sections.Any(s=>s.Down && s.Kind is "end" or "stub")); var thin=slim.Ring.Sections.First(s=>s.Narrow && s.Line.Length>4); var one=thin.Line[thin.Line.Length/2];
            void Cut(Rings.World w,(int X,int Z) at,int leave) { int from=thin.Feet[at].Stand; foreach (var c in w.Taken.Keys.Where(c=>(c.X,c.Z)==at && c.Y>=from+leave).ToArray()) w.Take(c); }
            Refused("a narrow wall with one column missing on a slant","somebody gets in",slim,w=>Cut(w,one,0));
            Refused("a narrow wall with one column that is only two blocks high","somebody gets in",slim,w=>Cut(w,one,2));
            var heap=new Land("heap",(x,z)=>slim.Site.Land.Top(x,z)+(!slim.Ring.Inside.Contains((x,z)) && !slim.Ring.Line.Contains((x,z)) && Math.Abs(x-one.X)+Math.Abs(z-one.Z)==1 ? 1 : 0));
            var heaped=new Rings.World(slim.Site with {Land=heap},slim.Ring,shared); Cut(heaped,one,3);
            Said("a narrow wall with a heap of earth in front of it, one block high","somebody gets in",new Rings(shared,style,kit).Wrong(heaped).ToArray());
            var hole=new Land("ditch",(x,z)=>slim.Site.Land.Top(x,z)-(slim.Ring.Inside.Contains((x,z)) && thin.Line.Any(c=>Math.Abs(x-c.X)<=2 && Math.Abs(z-c.Z)<=2) ? 9 : 0));
            Said("a narrow wall behind a ditch","behind",new Rings(shared,style,kit).Wrong(new(slim.Site with {Land=hole},slim.Ring,shared)).ToArray());
            // A bank of earth is a way up everywhere, so the slope of the whole stretch has to go.
            Refused("a stretch of full wall that has lost its steps","a guard does not get to",slim,w=>
            {
                var all=w.Ring.Sections; bool Low(int n) => all[n].Narrow || all[n].Kind=="narrow-gate"; int from=Array.FindIndex(all,s=>s.Down && s.Kind is "end" or "stub");
                while (!Low((from+all.Length-1)%all.Length)) from=(from+all.Length-1)%all.Length;
                for (int n=from;!Low(n);n=(n+1)%all.Length)
                {
                    var s=all[n]; bool ends=s.Down && s.Kind is "end" or "stub";
                    foreach (var p in s.Parts.Where(p=>s.Off(p.At.X,p.At.Z).Across>(ends ? 0 : kit.Lane+1)).ToArray()) w.Take(p.At);
                }
            });
            var trees=Laid("slants between trees",r=>r.Sections.Any(s=>s.Narrow) && r.Sections.Any(s=>!s.Narrow && s.Kind!="narrow-gate"));
            var far=trees.Ring.Sections.First(s=>!s.Narrow && s.Kind!="narrow-gate").Feet.Keys.First();
            Said("a full wall below the crown of a tree","only a narrow wall has room",new Rings(shared,style,kit).Wrong(new(trees.Site with {Tight=(x,z)=>(x,z)==far},trees.Ring,shared)).ToArray());
            // With no room for anything else, all of it is narrow, and so is its gate.
            var tight=flat.Site with {Tight=(_,_)=>true}; var bare=Ramparts.Lay(kit,shared,tight.Line,tight.Ground,tight.Gate,1,out string none,tight.Tight);
            if (bare==null || bare.Sections.Any(s=>!s.Narrow && s.Kind!="narrow-gate")) { Count++; Bad.Add($"{kit.Name}: a line without room gets no narrow wall: {none}"); }
            else
            {
                Refused("a narrow gate that is turned the wrong way","somebody gets in",(tight,bare),w=>{ foreach (var p in w.Ring.Sections[0].Parts.Where(Way)) w.Taken[p.At]=p with {Side=Dir.Turn(p.Side,1)}; });
                Refused("a narrow gate that is walled up","nobody gets in with the gates open",(tight,bare),w=>{ foreach (var c in w.Taken.Where(t=>Way(t.Value)).Select(t=>t.Key).ToArray()) Fill(w,c); });
            }
            // Three columns away from the line the ground goes up by twelve blocks. A wall helps against whoever climbs, but not against whoever leaps down from there.
            var field=new[] {(0,0),(48,0),(48,48),(0,48)}; var steep=new Land("steep",(x,z)=>z<=-3 && x is > 15 and < 33 ? 11 : -1); var under=new Rings.Site("steep",0,steep,field,(24,48)); var cliff=Ramparts.Lay(kit,shared,under.Line,under.Ground,under.Gate,1,out none);
            if (cliff==null || cliff.Cliffs.Length==0) { Count++; Bad.Add($"{kit.Name}: a wall does not say that there is a cliff above it: {none}"); }
            else if (new Rings(shared,style,kit).Wrong(new(under,cliff,shared)).FirstOrDefault() is { } not) { Count++; Bad.Add($"{kit.Name}: a wall below a cliff is wrong elsewhere too: {not}"); }
            else Said("a wall below a cliff that nobody was told about","somebody gets in",new Rings(shared,style,kit).Wrong(new(under,cliff with {Cliffs=Array.Empty<(int,int)>()},shared)).ToArray());

            // Whoever builds it
            var hanging=flat.Ring.Sections.ToArray(); int at=Array.IndexOf(hanging,long_); var over=long_.Placed.To(new(1,kit.Walk+9,0)); hanging[at]=long_ with {Parts=long_.Parts.Append(new(over,"stone")).ToArray()};
            var ring=flat.Ring with {Sections=hanging};
            Said("a stone that hangs in the air","nobody can build",new Rings(shared,style,kit).Build(new(flat.Site,ring,shared),out _) is { } stuck ? new[] {stuck} : Array.Empty<string>());

            // Lines that no wall can follow
            var square=new[] {(0,0),(48,0),(48,48),(0,48)};
            NoWall("a line across a lake of six blocks","does not get on",new("lake",(x,z)=>Math.Abs(z-24)<9 ? -8 : -1,null,(x,z)=>Math.Abs(z-24)<9 ? -2 : -999),square);
            NoWall("a line over a cliff","does not get on",new("cliff",(x,z)=>z<24 ? 20 : -1),square);
            NoWall("a line that goes askew","askew",Land.Plain,(0,0),(48,3),(48,48),(0,48));
            NoWall("a line that meets itself","meets itself",Land.Plain,(0,0),(48,0),(48,48),(24,48),(24,-12),(12,-12),(12,24),(0,24));

            // Kits that are not complete, or do not fit together
            Kit_("no small door","no piece for postern",(k,_)=>((JObject)k["pieces"]).Remove("postern"));
            Kit_("straight pieces of one length only","less than three lengths",(k,_)=>k["pieces"]["straight"]=new JArray(((JArray)k["pieces"]["straight"])[0]));
            Kit_("a straight piece that goes up","goes up by 1",(k,_)=>((JArray)k["pieces"]["straight"]).Add(k["pieces"]["up1"][0]));
            Module Any(string kind) => kit.Of(kind).First().M;
            Kit_("a gate without one of its doors","no gate two wide",(_,m)=>{ foreach (var g in kit.Of("gate")) m[g.M.Name]=Without(g.M,g.M.Parts.Where(Way).Skip(1).ToArray()); });
            Kit_("a water gate without a grate","no grate at its foot",(_,m)=>m[Any("brook").Name]=Without(Any("brook"),Any("brook").Parts.Where(p=>p.Role=="grate" && p.At.Y==0).ToArray()));
            Kit_("no wall for narrow places","one block wide",(k,_)=>((JObject)k).Remove("narrow"));
            Kit_("a fence for a narrow wall","leaves gaps",(k,_)=>((JObject)k["narrow"]["columns"]).Properties().First().Value["up"]=new JArray("*fence"));
            Kit_("a narrow wall that never gets higher","what makes it higher",(k,_)=>((JObject)k["narrow"]["columns"]).Properties().First().Value["up"]=new JArray("stone","stone","stone"));
            Kit_("no end for its walk","no piece for end",(k,_)=>((JObject)k["pieces"]).Remove("end"));
            Kit_("no wall for three free blocks","no stubs of three",(k,_)=>k["pieces"]["stub"]=new JArray(k["pieces"]["stub"].Where(s=>modules[(string)s].Wide!=3).ToArray()));
            Kit_("no gate for a narrow place","no piece for narrow-gate",(k,_)=>((JObject)k["pieces"]).Remove("narrow-gate"));
            Shut("steps that end below the ceiling","nobody gets down from",Any("stub"),m=>With(m,m.Ground.Where(g=>g.Z>=kit.Lane+2).Select(g=>new Cell(g.X,2,g.Z))));
            Kit_("a piece with a hole where it meets the next one","looks different at port 1",(_,m)=>m[Any("tower").Name]=Without(Any("tower"),Any("tower").Parts.Where(p=>p.At.X==0 && p.At.Y==1).Take(1).ToArray()));
        }

        // The kit with one change in its own file, or in one of its modules.
        void Kit_(string what,string why,Action<JObject,Dictionary<string,Module>> change)
        {
            var json=JObject.Parse(File.ReadAllText(Path.Combine(folder,"kits",kit.Name+".json"))); var all=modules.ToDictionary(m=>m.Key,m=>m.Value);
            string[] said=Array.Empty<string>();
            try { change(json,all); Kit.Read(kit.Name,json.ToString(),all,shared); }
            catch (FormatException e) { said=new[] {e.Message}; }
            Said($"a kit with {what}",why,said);
        }
        // The kit can be read, but somebody gets stuck on this piece.
        void Shut(string what,string why,Module m,Func<Module,Module> change)
        {
            var all=modules.ToDictionary(m=>m.Key,m=>m.Value); all[m.Name]=change(m);
            Said($"a kit with {what}",why,Ramparts.Stuck(Kit.Read(kit.Name,File.ReadAllText(Path.Combine(folder,"kits",kit.Name+".json")),all,shared),shared).ToArray());
        }
        // The module with solid blocks in more places.
        Module With(Module m,IEnumerable<Cell> more)
        {
            string file=Path.Combine(folder,"modules","walls",m.Name+".json"); var json=JObject.Parse(File.ReadAllText(file)); json["signs"]["!"]="stone";
            foreach (var c in more) { var map=(JArray)json["levels"][c.Y]; var row=((string)map[c.Z]).ToCharArray(); row[c.X]='!'; map[c.Z]=new string(row); }
            return Module.Read(m.Name,"walls",json.ToString(),shared);
        }
        Module Without(Module m,Put[] parts)
        {
            string file=Path.Combine(folder,"modules","walls",m.Name+".json"); var json=JObject.Parse(File.ReadAllText(file));
            foreach (var c in parts.SelectMany(p=>p.Takes(shared.Roles[p.Role]))) { var map=(JArray)json["levels"][c.Y]; var row=((string)map[c.Z]).ToCharArray(); row[c.X]='.'; map[c.Z]=new string(row); }
            return Module.Read(m.Name,"walls",json.ToString(),shared);
        }
    }
}
