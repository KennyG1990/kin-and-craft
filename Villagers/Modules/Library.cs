using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace VillageSample.Library
{
    internal static class Dir
    {
        internal static readonly string[] All={"north","east","south","west"};
        internal static string Turn(string side,int quarters) => Array.IndexOf(All,side) is var n and >=0 ? All[(n+quarters)&3] : side;
        internal static string Back(string side) => Turn(side,2);
        internal static string Flip(string side) => side switch { "east"=>"west", "west"=>"east", _=>side };
        internal static Cell Step(Cell c,string side,int far=1) => side switch
        {
            "north" => c with {Z=c.Z-far}, "south" => c with {Z=c.Z+far}, "east" => c with {X=c.X+far}, "west" => c with {X=c.X-far},
            "up" => c with {Y=c.Y+far}, _ => c with {Y=c.Y-far}
        };
    }

    // What a part does: whether somebody can stand on it, which of its faces close a room, how it is used, and its blocks.
    // Fill: solid, open, thing (furniture), slope, valley, cap, stairs, low (a little lower than a block), door, gate.
    internal sealed record Role(string Name,string Fill,string Use,string Takes,bool Hangs,bool Light,string[] Blocks)
    {
        internal Fill In => Fill switch
        {
            "solid" or "stairs" => new(false,1), "open" => new(true,float.NaN), "low" => new(false,.9375f), _ => new(false,float.NaN)
        };
        internal bool Shuts(string side,string face) => Fill switch
        {
            "solid" or "door" => true,
            "low" => face!="up",
            "slope" or "stairs" => face=="down" || face==side,
            "valley" => face=="down" || face==side || face==Dir.Turn(side,1),
            "cap" => face=="down",
            _ => false
        };
        internal bool Structure => Fill is "solid" or "slope" or "valley" or "cap" or "stairs";
    }

    // One thing at its cell. Look says which of several blocks of the same role it is, such as wall.corner.
    internal sealed record Put(Cell At,string Role,string Side="",string Look="")
    {
        internal IEnumerable<Cell> Takes(Role role) => role.Takes switch
        {
            "up" => new[] {At,Dir.Step(At,"up")},
            "side" => new[] {At,Dir.Step(At,Side)},
            // A large gate: two wide to the right of who looks at it from outside, and three high.
            "gate" => from w in Enumerable.Range(0,2) from h in Enumerable.Range(0,3) select Dir.Step(Dir.Step(At,Dir.Turn(Side,3),w),"up",h),
            _ => new[] {At}
        };
    }

    // Where two modules join. Its cells are the ones that open. Closed is what stands there as long as it is not used.
    internal sealed record Port(char Mark,string Kind,string Side,string Climb,bool Must,bool Shut,string Closed,Cell[] Cells)
    {
        internal static readonly IReadOnlyDictionary<string,(int Wide,int High)> Kinds=new Dictionary<string,(int,int)>
        {
            ["door"]=(1,2), ["wide"]=(2,2), ["arch"]=(3,3), ["gate"]=(1,1), ["walk"]=(2,2), ["stairs"]=(4,0), ["palisade"]=(1,0), ["path"]=(1,0)
        };
        internal bool Upright => Kind!="stairs";
        internal IEnumerable<Cell> Opens => Cells.SelectMany(c=>Enumerable.Range(0,Kinds[Kind].High).Select(h=>c with {Y=c.Y+h}));
        internal bool Meets(Port other) => Kind==other.Kind && (Kind=="stairs" ? Side!=other.Side && Climb==Dir.Back(other.Climb) : Side==Dir.Back(other.Side));
    }

    internal sealed record Shape(string Kind,string Ridge,int Width,int X0,int Z0,int X1,int Z1,string Of="");

    internal sealed class Module
    {
        internal string Name,Title,Category,Storey,Room,Good,Edge;
        internal string[] Styles,Trades;
        internal bool Bare,Shelter,Yard,Carries; // Shelter has a roof but open sides, and a yard has no roof. Carries: a storey stands on it.
        internal int Free,Over;
        internal int Wide,Deep,High;
        internal Dictionary<string,int> Holds;
        internal Put[] Parts,Below; // Below is the layer under the feet.
        internal Port[] Ports;
        internal Shape[] Roofs;
        internal HashSet<(int X,int Z)> Ground,Rim; // The whole ground plan, and its outermost cells.
        internal HashSet<Cell> Empty; // Free cells, for a cellar.
        internal bool Closed => !Shelter && !Yard;
        readonly Module[] turned=new Module[8];

        internal static Module Read(string file,Shared shared) => Read(Path.GetFileNameWithoutExtension(file),Path.GetFileName(Path.GetDirectoryName(file)),File.ReadAllText(file),shared);
        internal static Module Read(string name,string category,string json,Shared shared)
        {
            var file=JsonDocument.Parse(json).RootElement;
            void Fair(bool ok,string what) { if (!ok) throw new FormatException($"The module {name} {what}."); }
            string Text(string key,string other=null) => file.TryGetProperty(key,out var v) ? v.GetString() : other;
            string[] Words(string key) => file.TryGetProperty(key,out var v) ? v.EnumerateArray().Select(e=>e.GetString()).ToArray() : Array.Empty<string>();
            string[][] Maps(string key) => file.TryGetProperty(key,out var v) ? v.EnumerateArray().Select(l=>l.EnumerateArray().Select(r=>r.GetString()).ToArray()).ToArray() : Array.Empty<string[]>();
            Fair(Text("name")==name,"has another name than its file");
            Fair(Text("category")==category,"lies in the folder of another category");
            foreach (string key in new[] {"title","good"}) Fair(!string.IsNullOrWhiteSpace(Text(key)),$"does not say its {key}");
            string open=Text("sides","closed");
            Fair(open is "closed" or "open" or "yard","has unknown sides");
            var m=new Module {Name=name,Title=Text("title"),Category=category,Good=Text("good"),Storey=Text("storey","ground"),Room=Text("room",""),
                Styles=Words("styles"),Trades=Words("trades"),Shelter=open=="open",Yard=open=="yard",Edge=Text("edge",open=="yard" ? "fence" : "wall"),
                Carries=file.TryGetProperty("carries",out var carries) && carries.GetBoolean(),Bare=file.TryGetProperty("empty",out var bare),Over=file.TryGetProperty("over",out var over) ? over.GetInt32() : 0,
                Holds=file.TryGetProperty("holds",out var holds) ? holds.EnumerateObject().ToDictionary(h=>h.Name,h=>h.Value.GetInt32()) : new()};
            if (m.Bare) m.Free=bare.GetInt32();
            Fair(m.Styles.Length>0,"does not say which styles it suits");
            Fair(m.Storey is "ground" or "upper" or "any" or "under","does not say on which storey it can be");

            var signs=new Dictionary<char,string>(shared.Signs);
            if (file.TryGetProperty("signs",out var own)) foreach (var s in own.EnumerateObject()) signs[s.Name.Single()]=s.Value.GetString();
            var levels=Maps("levels");
            Fair(levels.Length>0,"has no levels");
            m.High=levels.Length; m.Wide=levels[0][0].Length; m.Deep=levels[0].Length;
            var floor=file.TryGetProperty("floor",out var f) ? f.EnumerateArray().Select(r=>r.GetString()).ToArray() : null;
            var above=file.TryGetProperty("above",out var a) ? a.EnumerateArray().Select(r=>r.GetString()).ToArray() : null;
            var layers=levels.Select((l,y)=>(Y:y,Map:l)).ToList();
            if (floor!=null) layers.Insert(0,(-1,floor));
            if (above!=null) layers.Add((m.High,above));
            Fair(layers.All(l=>l.Map.Length==m.Deep && l.Map.All(r=>r.Length==m.Wide)),"has levels of different sizes");

            m.Ground=(from z in Enumerable.Range(0,m.Deep) from x in Enumerable.Range(0,m.Wide) where levels[0][z][x]!=' ' select (x,z)).ToHashSet();
            m.Rim=m.Ground.Where(c=>(from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select (c.X+dx,c.Z+dz)).Any(n=>!m.Ground.Contains(n))).ToHashSet();
            m.Empty=new();
            var parts=new List<Put>(); var below=new List<Put>(); var halves=new HashSet<Cell>(); var marks=new Dictionary<char,List<Cell>>();
            foreach (var (y,map) in layers)
                for (int z=0;z<m.Deep;z++)
                    for (int x=0;x<m.Wide;x++)
                    {
                        char sign=map[z][x];
                        var at=new Cell(x,y,z);
                        if (sign==' ') continue;
                        Fair(m.Ground.Contains((x,z)),$"has {sign} outside its ground plan at {x},{y},{z}");
                        if (sign=='.') { if (y>=0) m.Empty.Add(at); continue; }
                        if (sign=='"') { halves.Add(at); continue; }
                        if (char.IsDigit(sign)) { if (!marks.TryGetValue(sign,out var l)) marks[sign]=l=new(); l.Add(at); continue; }
                        Fair(signs.ContainsKey(sign),$"does not explain {sign}");
                        var words=signs[sign].Split(' ');
                        Fair(shared.Roles.ContainsKey(words[0]),$"uses the unknown part {words[0]}");
                        Fair(words.Length==1 || Dir.All.Contains(words[1]),$"has the unknown side {words[^1]}");
                        (y<0 ? below : parts).Add(new(at,words[0],words.ElementAtOrDefault(1) ?? ""));
                    }
            var taken=parts.Concat(below).SelectMany(p=>p.Takes(shared.Roles[p.Role]).Select(c=>(c,p))).ToArray();
            Fair(taken.Select(t=>t.c).Distinct().Count()==taken.Length,"has two things in one place");
            var second=taken.Where(t=>t.c!=t.p.At).Select(t=>t.c).ToHashSet();
            Fair(second.SetEquals(halves),"does not mark the other half of something with \"");
            m.Parts=parts.ToArray(); m.Below=below.ToArray();

            m.Ports=(file.TryGetProperty("ports",out var ports) ? ports.EnumerateObject().ToArray() : Array.Empty<JsonProperty>()).Select(p=>
            {
                char mark=p.Name.Single();
                Fair(marks.ContainsKey(mark),$"does not draw port {mark}");
                var words=p.Value.GetString().Split(' ').ToList();
                string kind=words[0];
                Fair(Port.Kinds.ContainsKey(kind),$"has a port of the unknown kind {kind}");
                string side=words[1];
                bool must=words.Remove("must"), shut=words.Remove("shut");
                string climb=kind=="stairs" ? words[2] : "";
                string closed=words.Skip(kind=="stairs" ? 3 : 2).FirstOrDefault() ?? kind switch {"gate"=>"fence","palisade"=>"palisade","path"=>"","stairs"=>"","walk"=>"stone",_=>m.Edge};
                Fair(closed=="" || shared.Roles.ContainsKey(closed),$"closes port {mark} with the unknown part {closed}");
                var cells=marks[mark].OrderBy(c=>c.X).ThenBy(c=>c.Z).ToArray();
                Fair(cells.Length==Port.Kinds[kind].Wide,$"has {cells.Length} cells for port {mark}, a {kind}");
                Fair(cells.All(c=>c.Y==cells[0].Y),$"has port {mark} on two levels");
                if (kind=="stairs") Fair(side is "up" or "down" && Dir.All.Contains(climb),$"does not say where the stairs of port {mark} go");
                else
                {
                    Fair(Dir.All.Contains(side),$"does not say on which side port {mark} is");
                    // Nothing of the module lies beyond a port.
                    Fair(cells.All(c=>Dir.Step(c,side) is var n && !m.Ground.Contains((n.X,n.Z))),$"has port {mark} away from its {side} edge");
                }
                return new Port(mark,kind,side,climb,must,shut,closed,cells);
            }).ToArray();
            // Whoever comes through a port needs the cell behind it.
            var full=taken.ToDictionary(t=>t.c,t=>t.p);
            foreach (var p in m.Ports.Where(p=>p.Upright && p.Kind is not ("palisade" or "path")))
                foreach (var c in p.Cells.Select(c=>Dir.Step(c,Dir.Back(p.Side))).SelectMany(c=>new[] {c,Dir.Step(c,"up")}).Where(c=>m.Ground.Contains((c.X,c.Z))))
                    Fair(!full.TryGetValue(c,out var there) || shared.Roles[there.Role].Fill=="open",$"has something in the way of port {p.Mark}");
            foreach (char mark in marks.Keys) Fair(m.Ports.Any(p=>p.Mark==mark),$"does not explain port {mark}");

            // The roof: its shape, the direction of its ridge (or the side that a lean-to rises to) and how wide it is.
            m.Roofs=(file.TryGetProperty("roof",out var roof) ? roof.ValueKind==JsonValueKind.Array ? roof.EnumerateArray().ToArray() : new[] {roof} : Array.Empty<JsonElement>()).Select(r=>
            {
                string shape=r.GetProperty("shape").GetString(), ridge=r.TryGetProperty("ridge",out var d) ? d.GetString() : "";
                int[] At(string key,int x,int z) => r.TryGetProperty(key,out var v) ? v.EnumerateArray().Select(e=>e.GetInt32()).ToArray() : new[] {x,z};
                var (from,to)=(At("from",0,0),At("to",m.Wide-1,m.Deep-1));
                Fair(shape is "gable" or "lean-to" or "flat" or "hip",$"has a roof of the unknown shape {shape}");
                if (shape=="gable") Fair(ridge is "north" or "east","does not say whether its ridge goes north or east");
                if (shape=="lean-to") Fair(Dir.All.Contains(ridge),"does not say to which side its lean-to rises");
                int wide=ridge is "north" or "south" ? shape=="lean-to" ? to[1]-from[1]+1 : to[0]-from[0]+1 : shape=="lean-to" ? to[0]-from[0]+1 : to[1]-from[1]+1;
                if (shape is "hip" or "flat") wide=Math.Min(to[0]-from[0],to[1]-from[1])+1;
                Fair(r.GetProperty("width").GetInt32()==wide,$"says that its roof is {r.GetProperty("width")} wide, and it is {wide}");
                return new Shape(shape,ridge,wide,from[0],from[1],to[0],to[1],r.TryGetProperty("of",out var of) ? of.GetString() : "");
            }).ToArray();
            Fair(m.Yard==(m.Roofs.Length==0 && m.Yard),"is a yard and has a roof");
            if (m.Roofs.Length==0 && !m.Yard && m.Storey!="under" && !m.Carries) Fair(m.Ports.Any(p=>p.Kind=="stairs" && p.Side=="up" && p.Must),"has no roof, and nothing says that a storey comes above it");
            foreach (var p in m.Ports.Where(p=>p.Kind=="stairs" && p.Side=="up")) Fair(p.Must && m.High is 3 or 7,"has stairs up that somebody could leave out");

            var found=m.Parts.Concat(m.Below).GroupBy(p=>p.Role).ToDictionary(g=>g.Key,g=>g.Count());
            foreach (var (what,count) in m.Holds) Fair(found.GetValueOrDefault(what)==count,$"says it holds {count} {what}, and has {found.GetValueOrDefault(what)}");
            foreach (string what in new[] {"bed","chest","anvil","forge","firepit","oven","bloomery","mold","quern","pit","tilth"})
                Fair(m.Holds.ContainsKey(what)==found.ContainsKey(what),$"does not say how many {what} it holds");
            if (m.Bare)
            {
                int free=m.Empty.Count(c=>c.Y==0 && !m.Rim.Contains((c.X,c.Z)));
                Fair(m.Free==free,$"says that {m.Free} cells of floor are free, and it has {free}");
                Fair(m.Holds.Count==0 && m.Parts.All(p=>shared.Roles[p.Role].Structure || p.Role is "fence"),"is called empty and is not");
                Fair(m.Trades.Length>0,"does not say for which trades it is big enough");
            }
            return m;
        }

        // The same module mirrored, and then turned clockwise by so many quarters.
        // How it was turned, and back again.
        internal string Way => Array.FindIndex(turned,t=>ReferenceEquals(t,this)) is var n and >=0 ? $"{n%4}{(n>3 ? "~" : "")}" : "0";
        internal Module In(string way) => way=="0" ? this : Turned(way[0]-'0',way.EndsWith('~'));
        internal Module Turned(int quarters,bool flip)
        {
            int n=quarters+(flip ? 4 : 0);
            if (turned[n]!=null) return turned[n];
            int w=Wide,d=Deep;
            Cell C(Cell c)
            {
                if (flip) c=c with {X=w-1-c.X};
                for (int q=0,deep=d,wide=w;q<quarters;q++,(deep,wide)=(wide,deep)) c=new(deep-1-c.Z,c.Y,c.X);
                return c;
            }
            string S(string s) => Dir.Turn(flip ? Dir.Flip(s) : s,quarters);
            Put P(Put p)
            {
                var to=p with {At=C(p.At),Side=S(p.Side)};
                // The hinge of a large gate changes sides in a mirror.
                return p.Role=="biggate" && flip ? to with {At=Dir.Step(to.At,Dir.Turn(to.Side,3),-1)} : to;
            }
            (int,int) G((int X,int Z) g) { var c=C(new(g.X,0,g.Z)); return (c.X,c.Z); }
            string R(string kind,string ridge) => kind=="gable" ? S(ridge) is "north" or "south" ? "north" : "east" : S(ridge);
            var m=(Module)MemberwiseClone();
            (m.Wide,m.Deep)=quarters%2==0 ? (w,d) : (d,w);
            m.Parts=Parts.Select(P).ToArray(); m.Below=Below.Select(P).ToArray();
            m.Ports=Ports.Select(p=>p with {Side=S(p.Side),Climb=S(p.Climb),Cells=p.Cells.Select(C).OrderBy(c=>c.X).ThenBy(c=>c.Z).ToArray()}).ToArray();
            m.Ground=Ground.Select(G).ToHashSet(); m.Rim=Rim.Select(G).ToHashSet(); m.Empty=Empty.Select(C).ToHashSet();
            m.Roofs=Roofs.Select(r=>
            {
                var (a,b)=(C(new(r.X0,0,r.Z0)),C(new(r.X1,0,r.Z1)));
                return r with {Ridge=R(r.Kind,r.Ridge),X0=Math.Min(a.X,b.X),X1=Math.Max(a.X,b.X),Z0=Math.Min(a.Z,b.Z),Z1=Math.Max(a.Z,b.Z)};
            }).ToArray();
            return turned[n]=m;
        }
        internal Port this[char mark] => Ports.FirstOrDefault(p=>p.Mark==mark) ?? throw new FormatException($"The module {Name} has no port {mark}.");
    }

    internal sealed class Shared
    {
        internal Dictionary<char,string> Signs;
        internal Dictionary<string,Role> Roles;
        internal static Shared Read(string json)
        {
            var file=JsonDocument.Parse(json).RootElement;
            return new()
            {
                Signs=file.GetProperty("signs").EnumerateObject().ToDictionary(s=>s.Name.Single(),s=>s.Value.GetString()),
                Roles=file.GetProperty("roles").EnumerateObject().ToDictionary(r=>r.Name,r=>
                {
                    string T(string key) => r.Value.TryGetProperty(key,out var v) ? v.GetString() : "";
                    bool B(string key) => r.Value.TryGetProperty(key,out var v) && v.GetBoolean();
                    return new Role(r.Name,T("fill"),T("use"),T("takes"),B("hangs"),B("light"),
                        r.Value.TryGetProperty("blocks",out var b) ? b.EnumerateArray().Select(e=>e.GetString()).ToArray() : Array.Empty<string>());
                })
            };
        }
    }

    // What a village has at hand and how that looks. Blocks gives the first and the second choice for a part, also for a
    // special place such as wall.corner. Roofs can replace one shape by another, such as gable by flat.
    internal sealed class Style
    {
        internal string Name,Title;
        internal Dictionary<string,string> Any;
        internal Dictionary<string,string[]> Blocks;
        internal Dictionary<string,string> Roofs;
        internal int Overhang;
        internal bool Land; // #302. For a village that has nothing but the land around it.
        internal static Style Read(string file,Shared shared) => Read(Path.GetFileNameWithoutExtension(file),File.ReadAllText(file),shared);
        internal static Style Read(string name,string text,Shared shared)
        {
            var json=JsonDocument.Parse(text).RootElement;
            Dictionary<string,string> D(string key) => json.TryGetProperty(key,out var v) ? v.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetString()) : new();
            var s=new Style {Name=json.GetProperty("name").GetString(),Title=json.GetProperty("title").GetString(),Any=D("any"),Roofs=D("roofs"),
                Overhang=json.TryGetProperty("overhang",out var o) ? o.GetInt32() : 1,Land=json.TryGetProperty("land",out var l) && l.GetBoolean(),
                Blocks=json.GetProperty("blocks").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.EnumerateArray().Select(e=>e.GetString()).ToArray())};
            if (s.Name!=name) throw new FormatException($"The style {s.Name} has another name than its file.");
            foreach (string key in s.Blocks.Keys) if (!shared.Roles.ContainsKey(key.Split('.')[0])) throw new FormatException($"The style {s.Name} has blocks for the unknown part {key}.");
            return s;
        }
        // #238. The same for the builder: how the blocks of this style lie in a chest. Any rock and any wood will do.
        Dictionary<string,string[]> lying;
        internal IReadOnlyDictionary<string,string[]> Lying => lying ??= Blocks.ToDictionary(b=>b.Key,b=>b.Value.Select(c=>Material.Lying(b.Key.Split('.')[0],
            c.Replace("{rock}","*").Replace("{wood}","*"))).Where(c=>c!=null).Distinct().ToArray()).Where(b=>b.Value.Length>0).ToDictionary(b=>b.Key,b=>b.Value);
        // All choices for this part, the best one first.
        internal string[] Choices(Role role,string side,string look)
        {
            var list=(look!="" ? Blocks.GetValueOrDefault(role.Name+"."+look) : null) ?? Blocks.GetValueOrDefault(role.Name) ?? role.Blocks;
            return list.Select(b=>Code(b,side)).ToArray();
        }
        string Code(string block,string side)
        {
            foreach (var (key,value) in Any) block=block.Replace("{"+key+"}",value);
            return block.Replace("{side}",side).Replace("{back}",Dir.Back(side)).Replace("{axis}",side is "north" or "south" ? "ns" : "we").Replace("{n}",side is "north" or "south" ? "n" : "w");
        }
    }
}
