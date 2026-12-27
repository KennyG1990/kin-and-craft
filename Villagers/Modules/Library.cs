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
    // Turns: a part of a machine, which hangs on the parts beside it.
    // Fill: solid, open, thing (furniture), slope, valley, cap, stairs, low (a little lower than a block), door, gate, half, corbel, ledge.
    internal sealed record Role(string Name,string Fill,string Use,string Takes,bool Hangs,bool Light,string[] Blocks,bool Turns=false)
    {
        internal float Top {get;init;} // How high somebody stands on it, when that is not what its fill says.
        internal Fill In => Top>0 ? new(false,Top) : Fill switch
        {
            "solid" or "stairs" or "hatch" or "corbel" or "ledge" => new(false,1), "open" => new(true,float.NaN), "low" => new(false,.9375f), "half" => new(false,.5f), _ => new(false,float.NaN)
        };
        internal bool Shuts(string side,string face) => Fill switch
        {
            "solid" or "door" or "hatch" => true,
            "low" => face!="up",
            "slope" or "stairs" => face=="down" || face==side,
            "valley" => face=="down" || face==side || face==Dir.Turn(side,1),
            "cap" => face=="down",
            "slab" or "half" => face=="down", // The lower half of a block. People walk on a half.
            "corbel" => face=="up" || face==side, // Stairs upside down, under something that stands out.
            "ledge" => face=="up", // The upper half of a block, so that water runs through below it.
            _ => false
        };
        internal bool Structure => Fill is "solid" or "slope" or "valley" or "cap" or "stairs" or "slab" or "half" or "corbel" or "ledge";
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
        // A large gate also needs the row behind it, away from the side that it faces: two wide, three high and two deep in
        // all. Nothing else can be there, but people walk through.
        internal IEnumerable<Cell> Swings(Role role) => role.Takes=="gate" ? Takes(role).Select(c=>Dir.Step(c,Dir.Back(Side))) : System.Array.Empty<Cell>();
    }

    // Where two modules join. Its cells are the ones that open. Closed is what stands there as long as it is not used.
    internal sealed record Port(char Mark,string Kind,string Side,string Climb,bool Must,bool Shut,string Closed,Cell[] Cells)
    {
        internal static readonly IReadOnlyDictionary<string,(int Wide,int High)> Kinds=new Dictionary<string,(int,int)>
        {
            ["door"]=(1,2), ["wide"]=(2,2), ["arch"]=(3,3), ["portal"]=(2,3), ["gate"]=(1,1), ["walk"]=(2,2), ["stairs"]=(4,0), ["palisade"]=(1,0), ["path"]=(1,0),
            ["berth"]=(3,3) // #591. A gap in the railing of a platform, where a bridge to a ship begins.
        };
        internal bool Upright => Kind!="stairs";
        // Where feet are when they go through. A path is drawn in the layer under them.
        internal Cell[] Feet => Kind=="path" ? Cells.Select(c=>c with {Y=c.Y+1}).ToArray() : Cells;
        internal IEnumerable<Cell> Opens => Cells.SelectMany(c=>Enumerable.Range(0,Kinds[Kind].High).Select(h=>c with {Y=c.Y+h}));
        internal bool Meets(Port other) => Kind==other.Kind && (Kind=="stairs" ? Side!=other.Side && Climb==Dir.Back(other.Climb) : Side==Dir.Back(other.Side));
    }

    internal sealed record Shape(string Kind,string Ridge,int Width,int X0,int Z0,int X1,int Z1,string Of="");

    internal sealed class Module
    {
        internal string Name,Title,Category,Storey,Room,Good,Edge;
        internal string Floor; // What people walk on where the ground was: wood, stone or earth. Beside a fire it is always stone.
        internal string[] Styles,Trades;
        internal bool Spans; // #541. It leads over something: see Spans.
        internal string[] Keeps; // #542. The animals that live in it.
        internal bool Covered; // It draws its roof itself, in its own levels.
        internal bool Farm => Category is "pen" or "barn" or "field" or "glasshouse"; // For animals and the harvest.
        // #569. Towers, tunnels, mazes and the like. Nobody thinks up a home from these or from a farm.
        internal bool Apart => Farm || Category is "spiral" or "tower" or "hearth" or "basement" or "tunnel" or "maze" or "secret" or "outpost" or "antechamber";
        internal bool Bare,Shelter,Yard,Carries; // Shelter has a roof but open sides, and a yard has no roof. Carries: a storey stands on it.
        internal int Free,Over;
        internal int Wide,Deep,High;
        internal string Connects; // What a space is that only leads from one room to others: hallway, lobby, landing and so on. Empty for a room.
        internal int Level; // Which of its levels is level with the ground outside. A sunken room starts below it.
        internal Dictionary<(int X,int Z),char> Needs=new(); // Which ground it needs around it and in its place: see Land.Suits.
        internal Dictionary<string,int> Holds;
        internal Put[] Parts,Below; // Below is the layer under the feet.
        internal Port[] Ports;
        internal Cell[] Shafts=System.Array.Empty<Cell>(); // Where a shaft goes up to the light, in the layer above the walls.
        internal Shape[] Roofs;
        internal HashSet<(int X,int Z)> Ground,Rim; // The whole ground plan, and its outermost cells.
        internal HashSet<Cell> Empty; // Free cells, for a cellar.
        internal bool Closed => !Shelter && !Yard;
        internal bool Loft => Roofs.Length>0 && High<3 || Parts.Any(p=>p.At.Y>=High && p.Role!="chimney" || p.Role is "floor" or "deck" or "boards" && p.At.Y+4>High); // People live right under the slopes of its roof.
        internal static readonly string[] Ways={"hallway","lobby","landing","stairs","porch","entrance","gateway","walk"};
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
            var m=new Module {Name=name,Title=Text("title"),Category=category,Good=Text("good"),Storey=Text("storey","ground"),Room=Text("room",""),Connects=Text("connects",""),
                Styles=Words("styles"),Trades=Words("trades"),Shelter=open=="open",Yard=open=="yard",Spans=file.TryGetProperty("spans",out var spans) && spans.GetBoolean(),Keeps=Words("keeps"),Covered=file.TryGetProperty("covered",out var lid) && lid.GetBoolean(),Edge=Text("edge",open=="yard" ? "fence" : "wall"),
                Carries=file.TryGetProperty("carries",out var carries) && carries.GetBoolean(),Bare=file.TryGetProperty("empty",out var bare),Over=file.TryGetProperty("over",out var over) ? over.GetInt32() : 0,
                Holds=file.TryGetProperty("holds",out var holds) ? holds.EnumerateObject().ToDictionary(h=>h.Name,h=>h.Value.GetInt32()) : new()};
            if (m.Bare) m.Free=bare.GetInt32();
            m.Floor=Text("underfoot",!m.Closed || m.Storey=="rock" ? "earth" : m.Storey=="under" ? "stone" : "wood");
            Fair(m.Floor is "wood" or "stone" or "earth",$"has a floor of the unknown kind {m.Floor}");
            Fair(!m.Yard || m.Floor=="earth","is a yard, and has a floor like a house");
            Fair(!m.Spans || !m.Closed && m.Storey=="ground","leads over something, and is a room");
            m.Level=file.TryGetProperty("level",out var level) ? level.GetInt32() : 0;
            Fair(m.Styles.Length>0,"does not say which styles it suits");
            Fair(m.Storey is "ground" or "upper" or "any" or "under" or "rock","does not say on which storey it can be");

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

            // One cell more on every side than the module itself.
            if (file.TryGetProperty("ground",out var needs))
            {
                var rows=needs.EnumerateArray().Select(r=>r.GetString()).ToArray();
                Fair(rows.Length==m.Deep+2 && rows.All(r=>r.Length==m.Wide+2),"draws the ground in another size than itself and one cell around it");
                for (int z=0;z<m.Deep+2;z++) for (int x=0;x<m.Wide+2;x++)
                {
                    Fair(rows[z][x]=='.' || Land.Needs.ContainsKey(rows[z][x]),$"needs the unknown ground {rows[z][x]}");
                    if (rows[z][x]!='.') m.Needs[(x-1,z-1)]=rows[z][x];
                }
            }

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
                        // The sails of a mill turn before its wall.
                        Fair(m.Ground.Contains((x,z)) || y>1 && signs.TryGetValue(sign,out var turning) && shared.Roles.TryGetValue(turning.Split(' ')[0],out var part) && part.Turns,$"has {sign} outside its ground plan at {x},{y},{z}");
                        if (sign=='.') { if (y>=0) m.Empty.Add(at); continue; }
                        if (sign=='"') { halves.Add(at); continue; }
                        if (char.IsDigit(sign)) { if (!marks.TryGetValue(sign,out var l)) marks[sign]=l=new(); l.Add(at); continue; }
                        Fair(signs.ContainsKey(sign),$"does not explain {sign}");
                        var words=signs[sign].Split(' ');
                        var kind=words[0].Split('.'); // Such as wall.base, when a piece says itself which blocks of the wall it wants there.
                        Fair(shared.Roles.ContainsKey(kind[0]),$"uses the unknown part {words[0]}");
                        Fair(words.Length==1 || Dir.All.Contains(words[1]),$"has the unknown side {words[^1]}");
                        (y<0 ? below : parts).Add(new(at,kind[0],words.ElementAtOrDefault(1) ?? "",kind.ElementAtOrDefault(1) ?? ""));
                    }
            var taken=parts.Concat(below).SelectMany(p=>p.Takes(shared.Roles[p.Role]).Select(c=>(c,p))).ToArray();
            Fair(taken.Select(t=>t.c).Distinct().Count()==taken.Length,"has two things in one place");
            var second=taken.Where(t=>t.c!=t.p.At).Select(t=>t.c).ToHashSet();
            Fair(second.SetEquals(halves),"does not mark the other half of something with \"");
            foreach (var p in parts) foreach (var c in p.Swings(shared.Roles[p.Role])) if (taken.FirstOrDefault(t=>t.c==c).p is { } inside) Fair(false,$"has a {inside.Role} right behind its large gate");
            m.Shafts=parts.Where(p=>p.Role=="shaft").Select(p=>p.At).ToArray();
            Fair(m.Shafts.All(s=>s.Y==m.High),"has a shaft below its ceiling");
            m.Parts=parts.Where(p=>p.Role!="shaft").ToArray(); m.Below=below.ToArray();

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
                string closed=words.Skip(kind=="stairs" ? 3 : 2).FirstOrDefault() ?? kind switch {"gate" or "berth"=>"fence","door" or "wide" or "arch" or "portal" when m.Storey=="rock"=>"rock","palisade"=>"palisade","path"=>"","stairs"=>"","walk"=>"stone",_=>m.Edge};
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
            // What only connects has no other use, so that nobody works or sleeps where everybody walks.
            Fair(m.Connects=="" || Ways.Contains(m.Connects),$"connects as an unknown {m.Connects}");
            Fair(m.Connects!="" || category!="hall","lies in the folder hall and does not say what it connects as");
            if (m.Connects!="")
            {
                Fair(m.Ports.Length>1 || !m.Closed,"only connects, and has one doorway");
                Fair(!m.Closed || parts.Any(p=>p.Role is "window" or "glass" or "shaft" or "lamp" or "sconce" or "chandelier" or "lantern"),"only connects, and is dark");
                foreach (string what in new[] {"bed","anvil","forge","firepit","oven","bloomery","quern","pit"}) Fair(parts.Concat(below).All(p=>p.Role!=what),$"only connects, and has a {what}");
            }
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
            if (m.Roofs.Length==0 && !m.Yard && m.Storey is not ("under" or "rock") && !m.Carries && !m.Covered) Fair(m.Ports.Any(p=>p.Kind=="stairs" && p.Side=="up" && p.Must),"has no roof, and nothing says that a storey comes above it");
            foreach (var p in m.Ports.Where(p=>p.Kind=="stairs" && p.Side=="up")) Fair(p.Must && p.Cells[0].Y==m.High,"has stairs up that somebody could leave out");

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
        // Where a cell of this module is after that.
        internal Cell To(Cell c,int quarters,bool flip)
        {
            if (flip) c=c with {X=Wide-1-c.X};
            for (int q=0,deep=Deep,wide=Wide;q<quarters;q++,(deep,wide)=(wide,deep)) c=new(deep-1-c.Z,c.Y,c.X);
            return c;
        }
        internal Module Turned(int quarters,bool flip)
        {
            int n=quarters+(flip ? 4 : 0);
            if (turned[n]!=null) return turned[n];
            int w=Wide,d=Deep;
            Cell C(Cell c) => To(c,quarters,flip);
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
            m.Shafts=Shafts.Select(C).ToArray();
            m.Ports=Ports.Select(p=>p with {Side=S(p.Side),Climb=S(p.Climb),Cells=p.Cells.Select(C).OrderBy(c=>c.X).ThenBy(c=>c.Z).ToArray()}).ToArray();
            m.Ground=Ground.Select(G).ToHashSet(); m.Rim=Rim.Select(G).ToHashSet(); m.Empty=Empty.Select(C).ToHashSet(); m.Needs=Needs.ToDictionary(n=>G(n.Key),n=>n.Value);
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
        internal readonly Dictionary<string,Edging> Edgings=new(); // What goes around a house, read with the modules.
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
                        r.Value.TryGetProperty("blocks",out var b) ? b.EnumerateArray().Select(e=>e.GetString()).ToArray() : Array.Empty<string>(),B("turns")) {Top=r.Value.TryGetProperty("top",out var top) ? top.GetSingle() : 0};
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
        internal bool Land; // #302. For a village that has nothing but the land around it.
        internal bool Walls; // #540. Only for the walls around a village. Nobody builds a house with it.
        internal int Overhang,Frame; // Frame: a post in the wall every so many blocks. 0 for none.
        // #226. What can differ from house to house: words for its blocks, such as the kind of wood, whole fronts, and the ends of its
        // roofs. Village has the words that all houses of a village share. Needs says what a village has to have a lot of.
        internal string Needs="";
        internal Dictionary<string,string[]> Vary=new();
        internal string[] Village=Array.Empty<string>(), Ends={"gable"}, Tops={"low"};
        internal (string Name,int[] Frame,Dictionary<string,string[]> Blocks)[] Fronts=Array.Empty<(string,int[],Dictionary<string,string[]>)>();
        internal bool Flat => Roofs.GetValueOrDefault("gable")=="flat";
        // Nobody can sleep under a flat roof where the loft is under the slopes.
        internal bool Suits(Module m) => (m.Styles.Contains("all") || m.Styles.Contains(Name)) && !(Flat && m.Loft);
        // #689. Whether it is made of this, as its own choice and not only when something else runs out.
        internal bool Takes(string block) => Blocks.Values.Any(b=>b.Length>0 && b[0].StartsWith(block,StringComparison.Ordinal));
        internal bool Stacks => Blocks.GetValueOrDefault("wall") is [var logs,..] && logs.StartsWith("log-placed-",StringComparison.Ordinal);
        // Out of those that the land has everything for, and always the same one for the same number. When there is a new style nobody else changes to another old one.
        internal static Style Chosen(IEnumerable<Style> styles,int number,Func<Style,bool> given=null)
        {
            var all=styles.OrderBy(s=>s.Name,StringComparer.Ordinal).ToArray(); var some=given==null ? all : all.Where(given).ToArray();
            return given==null || some.Length==0 ? all[number%all.Length] : some.MinBy(s=>Mixed(s.Name,number));
            static uint Mixed(string name,int number) { uint h=2166136261; foreach (char c in name+"/"+number) h=unchecked((h^c)*16777619); h^=h>>15; h=unchecked(h*2246822519); return h^h>>13; }
        }
        // The same style with some words and blocks changed.
        internal Style With(IEnumerable<KeyValuePair<string,string>> any,IEnumerable<KeyValuePair<string,string[]>> blocks,int frame)
        {
            var s=(Style)MemberwiseClone(); s.Any=new(Any); s.Blocks=new(Blocks); s.Frame=frame; s.lying=null; // It depends on the blocks.
            foreach (var (k,v) in any) s.Any[k]=v;
            foreach (var (k,v) in blocks) s.Blocks[k]=v;
            return s;
        }
        internal static Style Read(string file,Shared shared) => Read(Path.GetFileNameWithoutExtension(file),File.ReadAllText(file),shared);
        internal static Style Read(string name,string text,Shared shared)
        {
            var json=JsonDocument.Parse(text).RootElement;
            Dictionary<string,string[]> L(JsonElement from) => from.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.EnumerateArray().Select(e=>e.GetString()).ToArray());
            string[] W(string key,string[] other) => json.TryGetProperty(key,out var v) ? v.EnumerateArray().Select(e=>e.GetString()).ToArray() : other;
            Dictionary<string,string> D(string key) => json.TryGetProperty(key,out var v) ? v.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetString()) : new();
            var s=new Style {Name=json.GetProperty("name").GetString(),Title=json.GetProperty("title").GetString(),Any=D("any"),Roofs=D("roofs"),
                Overhang=json.TryGetProperty("overhang",out var o) ? o.GetInt32() : 1,Land=json.TryGetProperty("land",out var l) && l.GetBoolean(),Walls=json.TryGetProperty("walls",out var walls) && walls.GetBoolean(),
                Frame=json.TryGetProperty("frame",out var every) ? every.GetInt32() : 0,Needs=json.TryGetProperty("needs",out var needs) ? needs.GetString() : "",
                Vary=json.TryGetProperty("vary",out var vary) ? L(vary) : new(),Village=W("village",Array.Empty<string>()),Ends=W("ends",new[] {"gable"}),Tops=W("tops",new[] {"low"}),
                Fronts=!json.TryGetProperty("fronts",out var fronts) ? Array.Empty<(string,int[],Dictionary<string,string[]>)>() : fronts.EnumerateArray().Select(f=>
                    (f.GetProperty("name").GetString(),f.TryGetProperty("frame",out var n) ? n.EnumerateArray().Select(e=>e.GetInt32()).ToArray() : new[] {0},L(f.GetProperty("blocks")))).ToArray(),
                Blocks=L(json.GetProperty("blocks"))};
            foreach (string end in s.Ends) if (end is not ("gable" or "half-hip" or "hip")) throw new FormatException($"The style {s.Name} has the unknown roof end {end}.");
            if (s.Name!=name) throw new FormatException($"The style {s.Name} has another name than its file.");
            foreach (string key in s.Blocks.Keys.Concat(s.Fronts.SelectMany(f=>f.Blocks.Keys))) if (!shared.Roles.ContainsKey(key.Split('.')[0])) throw new FormatException($"The style {s.Name} has blocks for the unknown part {key}.");
            return s;
        }
        // #238. The same for the builder: how the blocks of this style lie in a chest. Any rock and any wood will do.
        Dictionary<string,string[]> lying;
        internal IReadOnlyDictionary<string,string[]> Lying => lying ??= Blocks.ToDictionary(b=>b.Key,b=>b.Value.Select(c=>Material.Lying(b.Key.Split('.')[0],
            System.Text.RegularExpressions.Regex.Replace(c,@"\{(?!side|back|axis|across|n\})\w+\}","*"))).Where(c=>c!=null).Distinct().ToArray()).Where(b=>b.Value.Length>0).ToDictionary(b=>b.Key,b=>b.Value);
        // All choices for this part, the best one first.
        internal string[] Choices(Role role,string side,string look)
        {
            var list=(look!="" ? Blocks.GetValueOrDefault(role.Name+"."+look) : null) ?? Blocks.GetValueOrDefault(role.Name) ?? role.Blocks;
            return list.Select(b=>Code(b,side)).ToArray();
        }
        string Code(string block,string side)
        {
            for (int twice=0;twice<2;twice++) foreach (var (key,value) in Any) block=block.Replace("{"+key+"}",value); // A roof can be of the wood of the house.
            return block.Replace("{side}",side).Replace("{back}",Dir.Back(side)).Replace("{first}",side=="" ? "" : side[..1]).Replace("{axis}",side is "north" or "south" ? "ns" : "we").Replace("{n}",side is "north" or "south" ? "n" : "w").Replace("{across}",side is "north" or "south" ? "we" : "ns");
        }
    }
}
