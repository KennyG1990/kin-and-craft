using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample.Library
{
    // #540. One kind of wall: all the pieces that a ring around a village takes, in one look. See docs/howto/wall-kits.md.
    // Every piece is a module. It is drawn with the enemy in the north, and somebody who walks on it from port 1 to port 2 goes east,
    // so a ring goes around the village clockwise. The line is the row of its outer wall.
    internal sealed class Kit
    {
        internal static readonly string[] Kinds={"straight","up1","up2","corner-out","corner-in","tower","corner-tower","lookout","gate","postern","stairs","brook","river","end","stub","narrow-gate"};
        // Row: the row of the module where the line runs. Ahead: how far the line goes on until its other port, or until the corner. Back: from there to the
        // other port. Rise: how much higher the walk is at port 2.
        internal sealed record Piece(Module M,string Kind,int Row,int Ahead,int Back,int Rise,Cell On)
        {
            // An end closes a full wall on one side, and only there it has no port. A stub is closed on both sides. A narrow gate has no walk at all.
            internal bool Closes => Kind is "end" or "stub" or "narrow-gate";
            internal bool Turns => Kind is "corner-out" or "corner-in" or "corner-tower";
            internal bool Water => Kind is "brook" or "river";
            // The part of the drawing where the enemy is. The line itself does not belong to it.
            internal bool Outside(int x,int z) => Kind=="corner-in" ? x<Ahead && z<Row : z<Row || Turns && x>Ahead;
        }
        internal string Name,Title,Good,Needs,Style,Foot; // Foot: what carries the wall where the ground is too low.
        internal int Walk,Lane; // How high feet are on the walk over the foot of the wall, and how many rows the walk is behind the line.
        internal Piece[] Pieces;
        // #540. Where a full wall has no room it is one block wide, and follows the line column by column. Every letter is a column from the ground up, with a star at the block that comes as often as it
        // has to, and what stands on top without counting. Straight, Slant and Bend say which letters follow each other.
        internal sealed record Column(Put[] Up,int Star,Put[] Crown);
        internal IReadOnlyDictionary<char,Column> Columns; internal string Straight,Slant,Bend;
        internal IEnumerable<Piece> Of(params string[] kinds) => Pieces.Where(p=>kinds.Contains(p.Kind));
        // A door, a fence gate, or the bars of a draw gate.
        internal static bool Opens(string role) => role is "door" or "gate" or "bars";
        // #627. The same kit with a draw gate that people have enough rope for, or without any when they have none. Null when it has no such gatehouse.
        internal static int Ropes(Module m) => m.Parts.Where(p=>p.Role is "bars" or "winch").GroupBy(p=>p.Role).Sum(g=>Handwork.All.First(w=>w.Makes==(g.Key=="bars" ? DrawGate.Bar : DrawGate.Winch)) is var w ? (g.Count()+w.Count-1)/w.Count*w.From.First(f=>f.Code==Handwork.Rope).Count : 0);
        internal Kit Gated(int ropes)
        {
            var pieces=Pieces.Where(p=>p.Kind!="gate" || (ropes>0 ? Ropes(p.M) is >0 and var takes && takes<=ropes : Ropes(p.M)==0)).ToArray();
            if (pieces.All(p=>p.Kind!="gate")) return null;
            var kit=(Kit)MemberwiseClone(); kit.Pieces=pieces; return kit;
        }
        internal int Out,In; // How many rows of land it takes on both sides of the line, at the widest piece.

        internal static Kit Read(string name,string json,IReadOnlyDictionary<string,Module> modules,Shared shared)
        {
            var file=JsonDocument.Parse(json).RootElement;
            void Fair(bool ok,string what) { if (!ok) throw new FormatException($"The kit {name} {what}."); }
            string Text(string key) => file.GetProperty(key).GetString();
            var kit=new Kit {Name=Text("name"),Title=Text("title"),Good=Text("good"),Needs=Text("needs"),Style=Text("style"),Foot=Text("foot"),Walk=file.GetProperty("walk").GetInt32(),Lane=file.GetProperty("lane").GetInt32()};
            Fair(kit.Name==name,"has another name than its file");
            Fair(kit.Good!="" && kit.Needs!="","does not say what it is good for and what it takes");
            Fair(kit.Walk>=2,"has a walk that somebody can step onto from outside");
            Fair(shared.Roles.ContainsKey(kit.Foot),$"stands on the unknown part {kit.Foot}");
            var rows=file.TryGetProperty("rows",out var given) ? given.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetInt32()) : new();
            var pieces=new List<Piece>();
            foreach (var kind in file.GetProperty("pieces").EnumerateObject())
            {
                Fair(Kinds.Contains(kind.Name),$"has pieces of the unknown kind {kind.Name}");
                foreach (string of in kind.Value.EnumerateArray().Select(e=>e.GetString()))
                {
                    Fair(modules.TryGetValue(of,out var m),$"has no module {of}");
                    Fair(m.Styles.SequenceEqual(new[] {kit.Style}),$"has {of}, which is of another style, or fits houses too");
                    pieces.Add(kit.Measure(m,kind.Name,rows.GetValueOrDefault(of,-1),Fair));
                }
            }
            kit.Pieces=pieces.ToArray();
            Fair(file.TryGetProperty("narrow",out var narrow),"does not say how it looks where it is only one block wide");
            Put Block(string text) { string[] words=text.Split(' '), part=words[0].Split('.'); string side=words.Length>1 ? words[1] : ""; Fair(shared.Roles.ContainsKey(part[0]),$"has a narrow column with the unknown part {part[0]}"); return new(default,part[0],side,part.Length>1 ? part[1] : ""); }
            kit.Columns=narrow.GetProperty("columns").EnumerateObject().ToDictionary(c=>c.Name[0],c=>
            {
                var up=c.Value.GetProperty("up").EnumerateArray().Select(e=>e.GetString()).ToArray(); int star=Array.FindIndex(up,u=>u.StartsWith('*'));
                Fair(star>=0 && up.Count(u=>u.StartsWith('*'))==1 && up.Length<=4,$"has the narrow column {c.Name}, which does not say what makes it higher");
                return new Column(up.Select(u=>Block(u.TrimStart('*'))).ToArray(),star,c.Value.TryGetProperty("crown",out var crown) ? crown.EnumerateArray().Select(e=>Block(e.GetString())).ToArray() : Array.Empty<Put>());
            });
            (kit.Straight,kit.Slant,kit.Bend)=(narrow.GetProperty("straight").GetString(),narrow.GetProperty("slant").GetString(),narrow.GetProperty("bend").GetString());
            foreach (char c in kit.Straight+kit.Slant+kit.Bend) Fair(kit.Columns.ContainsKey(c),$"has no narrow column {c}");
            Fair(kit.Straight!="" && kit.Slant!="" && kit.Bend!="","does not say how it looks on straight, slanting and turning lines");
            // Nobody gets through between two columns that touch at their corners, and nobody can take a part of a fence for a wall.
            foreach (var (c,column) in kit.Columns) foreach (var part in column.Up) Fair(shared.Roles[part.Role].Fill=="solid",$"has the narrow column {c} with {part.Role}, which leaves gaps");
            kit.Complete(Fair);
            kit.Seams(Fair);
            kit.Out=pieces.Max(p=>p.Row); kit.In=pieces.Max(p=>(p.Kind=="corner-in" ? Math.Max(p.M.Wide-1-p.Ahead,p.M.Deep-1-p.Row) : p.Turns ? Math.Max(p.Ahead,p.Back) : p.M.Deep-1-p.Row));
            return kit;
        }

        Piece Measure(Module m,string kind,int line,Action<bool,string> fair)
        {
            void Fair(bool ok,string what) => fair(ok,$"has {m.Name}, which {what}");
            Fair(m.Yard,"is not drawn as a yard");
            if (kind is "stub" or "narrow-gate")
            {
                Fair(m.Ports.Length==0 && line>=0 && line<m.Deep,"has a port, or does not say in which row its line is");
                foreach (int x in Enumerable.Range(0,m.Wide)) Fair(m.Parts.Any(q=>q.At==new Cell(x,0,line)),$"does not close the line at {x}");
                Fair(kind=="stub" ? m.Wide is 3 or 4 : m.Wide==4,kind=="stub" ? "is not three or four blocks long" : "is not four blocks long");
                return new(m,kind,line,m.Wide-1,0,0,new(m.Wide/2,Walk,line+Lane));
            }
            if (kind=="end")
            {
                Fair(m.Ports.Length==1 && m.Ports[0] is {Kind: "walk",Mark: '1',Side: "west"} only && only.Cells[0].Y==Walk && m.Wide>1,"does not begin with port 1 of the walk in the west and end in the east");
                return new(m,kind,m['1'].Cells.Min(c=>c.Z)-Lane,m.Wide-1,0,0,m['1'].Cells[0]);
            }
            Fair(m.Ports.Length==2 && m.Ports.All(p=>p.Kind=="walk") && m.Ports.Any(p=>p.Mark=='1') && m.Ports.Any(p=>p.Mark=='2'),"does not have the two ports 1 and 2 of its walk");
            var (from,to)=(m['1'],m['2']);
            string other=kind switch {"corner-out" or "corner-tower"=>"south","corner-in"=>"north",_=>"east"};
            Fair(from.Side=="west" && to.Side==other,$"does not lead from the west to the {other}");
            Fair(from.Cells[0].Y==Walk,$"has its walk at {from.Cells[0].Y} and not at {Walk}");
            int row=from.Cells.Min(c=>c.Z)-Lane, rise=to.Cells[0].Y-from.Cells[0].Y;
            Fair(row>=0,"has no row for the line");
            Fair(rise==(kind=="up1" ? 1 : kind=="up2" ? 2 : 0),$"goes up by {rise}");
            int ahead=kind switch {"corner-out" or "corner-tower"=>to.Cells.Max(c=>c.X)+Lane,"corner-in"=>to.Cells.Min(c=>c.X)-Lane,_=>m.Wide-1};
            int back=kind switch {"corner-out" or "corner-tower"=>m.Deep-1-row,"corner-in"=>row,_=>0};
            if (back==0) Fair(to.Cells.Min(c=>c.Z)==from.Cells.Min(c=>c.Z),"does not go straight on");
            Fair(ahead>0,"has no length");
            return new(m,kind,row,ahead,back,rise,from.Cells[0]);
        }

        // Every kind is there, and there are enough lengths to fill any piece of a line.
        void Complete(Action<bool,string> fair)
        {
            foreach (string kind in Kinds) fair(Pieces.Any(p=>p.Kind==kind),$"has no piece for {kind}");
            var lengths=Of("straight").GroupBy(p=>p.Ahead).ToArray();
            fair(lengths.Length>=3,"has straight pieces of less than three lengths");
            fair(lengths.Any(l=>l.Count()>1),"has only one straight piece of each length");
            var fills=new HashSet<int> {0};
            for (int n=1;n<=40;n++) if (lengths.Any(l=>fills.Contains(n-l.Key))) fills.Add(n);
            for (int n=2;n<=40;n++) fair(fills.Contains(n),$"cannot fill {n} blocks of a line with its straight pieces");
            fair(Of("stub").Select(p=>p.Ahead).Distinct().Count()==2,"has no stubs of three and of four blocks");
            fair(Of("end").Any(p=>p.Ahead<=2),"has no short end");
            fair(Of("narrow-gate").Any(p=>p.M.Deep==1),"has no narrow gate that fits between two trees");
            foreach (var g in Of("gate","narrow-gate"))
            {
                var doors=g.M.Parts.Where(p=>Opens(p.Role)).ToArray();
                fair(doors.Any(d=>doors.Any(e=>e.At==d.At with {X=d.At.X+1} && e.Side==d.Side)),$"has {g.M.Name}, which has no gate two wide");
            }
            foreach (var g in Of("gate","postern","narrow-gate"))
            {
                fair(g.M.Parts.Any(p=>Opens(p.Role)),$"has {g.M.Name}, which has no door");
                fair(g.M.Parts.Where(p=>Opens(p.Role)).All(p=>p.Side is "north" or "south"),$"has {g.M.Name}, whose door does not close the way in");
                fair(g.M.Needs.Values.Contains('l'),$"has {g.M.Name}, which does not say where the ground has to be level");
            }
            fair(Of("gate").Any(p=>Ropes(p.M)==0),"has no gatehouse for people without rope");
            foreach (var g in Pieces.Where(p=>p.M.Parts.Any(q=>q.Role=="bars")))
            {
                var taken=g.M.Parts.SelectMany(q=>new[] {q.At}).ToHashSet(); var bars=g.M.Parts.Where(q=>q.Role=="bars").Select(q=>(q.At.X,q.At.Y,q.At.Z)).ToArray();
                fair(DrawGate.Of(bars,true) is { Y: 0 } gate && bars.All(b=>b.Z==g.Row && !taken.Contains(new(b.X,b.Y+gate.High,b.Z))),$"has {g.M.Name}, whose draw gate is no whole one in the line, or has no room to go up");
                fair(g.M.Parts.Where(q=>q.Role=="winch").ToArray() is [var reel] && reel.At.Y==0 && reel.At.Z>g.Row && bars.All(b=>Math.Max(Math.Abs(b.X-reel.At.X),Math.Max(Math.Abs(b.Y-reel.At.Y),Math.Abs(b.Z-reel.At.Z)))<=DrawGate.Reach),
                    $"has {g.M.Name}, whose draw gate has no winch at the ground inside");
            }
            foreach (var g in Pieces.Where(p=>p.Water))
            {
                fair(g.M.Parts.Any(p=>p.Role=="grate" && p.At.Y==0),$"has {g.M.Name}, which has no grate at its foot");
                fair(g.M.Below.Any(p=>p.Role=="ledge"),$"has {g.M.Name}, which has no ledge for whoever builds it");
            }
        }

        // All pieces look the same where they meet, so every one fits on every other one.
        void Seams(Action<bool,string> fair)
        {
            Dictionary<(int Row,int Y),(string,string,string)> Seam(Piece p,Port port)
            {
                var found=new Dictionary<(int,int),(string,string,string)>();
                foreach (var part in p.M.Parts)
                {
                    // Seen by somebody who comes to it with the enemy on the left.
                    var c=port.Cells[0]; string way=port.Mark=='1' ? "east" : p.Kind is "corner-out" or "corner-tower" ? "south" : p.Kind=="corner-in" ? "north" : "east";
                    if (way=="east" ? part.At.X!=c.X : part.At.Z!=c.Z) continue;
                    int row=way switch {"east"=>part.At.Z-p.Row,"south"=>p.Ahead-part.At.X,_=>part.At.X-p.Ahead}, up=part.At.Y-c.Y;
                    string side=part.Side=="" ? "" : Dir.Turn(part.Side,way switch {"south"=>3,"north"=>1,_=>0});
                    // What stands in the middle of nothing beside it, such as the edge of a roof over a neighbour, does not count.
                    if (row<-Lane-1 || up>1 || up<-Walk) continue;
                    found[(row,up)]=(part.Role,side,part.Look);
                }
                return found;
            }
            var first=Of("straight").First(); var seam=Seam(first,first.M['1']);
            foreach (var p in Pieces) foreach (var port in p.M.Ports)
            {
                var own=Seam(p,port);
                var odd=seam.Keys.Union(own.Keys).Where(k=>!seam.TryGetValue(k,out var a) || !own.TryGetValue(k,out var b) || !Same(a,b)).OrderBy(k=>k).ToArray();
                fair(odd.Length==0,odd.Length==0 ? "" : $"has {p.M.Name}, which looks different at port {port.Mark}: row {odd[0].Row}, {odd[0].Y} from the walk, has {(own.TryGetValue(odd[0],out var x) ? $"{x.Item1} {x.Item2}{x.Item3}" : "nothing")} and not {(seam.TryGetValue(odd[0],out var y) ? $"{y.Item1} {y.Item2}{y.Item3}" : "nothing")}");
            }
            // A log lies the same way whichever end comes first.
            static bool Same((string Role,string Side,string Look) a,(string Role,string Side,string Look) b) => a.Role==b.Role && a.Look==b.Look && (a.Side==b.Side || a.Role=="logs" && a.Side==Dir.Back(b.Side));
        }
    }
}
