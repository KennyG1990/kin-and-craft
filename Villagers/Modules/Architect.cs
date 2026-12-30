using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // What one room of a house is for, and what has to be in it.
    internal sealed record Use(string Name,params (string Kind,int Count)[] Needs)
    {
        internal string Purpose { get; init; } // #875. They look for it in the pattern book: the name of one of Purposes.
        internal int Of(string kind) => Needs.Where(n=>n.Kind==kind).Sum(n=>n.Count);
        // The things to put into an empty room. Whoever sleeps there wants the chest near the bed.
        internal Furniture[] Things => Needs.SelectMany(n=>Enumerable.Range(1,n.Count).Select(i=>new Furniture(n.Kind+i,n.Kind,n.Kind))).ToArray();
        internal int Cells => Needs.Sum(n=>n.Kind=="bed" ? 2*n.Count : n.Count);
        // #236. It only leads from one room to the others.
        internal bool Leads => Needs.Length==0;
        // #227. Above the ground floor. The stairs go up to it.
        internal bool High { get; init; }
        // #570, #600. Only for food and goods, or a trade workshop. Nobody walks through these to reach another room.
        internal bool Stores => Name is "pantry" or "cellar";
        internal bool IsWorkshop => Name.EndsWith(" workshop", StringComparison.Ordinal);
        internal string WorkshopTrade => IsWorkshop ? Name[..^" workshop".Length] : null;
        internal bool HotFire => WorkshopTrade is "smith" or "potter" or "glass";
        // People come in here, and other rooms open off it.
        internal bool Meets => Of("bed")==0 && !Stores && !IsWorkshop;
    }

    // #197. What a household needs. There are several ways to live, from one room for everything to a room for each pair.
    internal sealed record Wish(int People,Use[][] Ways)
    {
        // How somebody likes to live: everything on the ground, with a hallway between the rooms, or with rooms upstairs.
        internal static string Kind(Use[] way) => way.Any(u=>u.High) ? "upstairs" : way.Any(u=>u.Leads) ? "hallway" : "ground";

        // Plain: without chests, because these take nails. (#302)
        internal static Wish Home(int people,bool plain=false)
        {
            Use Of(string name,params (string Kind,int Count)[] needs) => new(name,needs.Where(n=>!plain || n.Kind!="chest").ToArray());
            Use Sleep(int beds) => Bedroom(beds,plain);
            // #570. Every house has a place for food: the second chest beside the fire. A pantry can come later.
            var live=Of("living room",("firepit",1),("chest",2));
            var ways=new List<Use[]>();
            if (people<=(plain ? 4 : 2)) ways.Add(new[] {Of("room",("bed",people),("firepit",1),("chest",2))});
            // Two people share a bedroom, and children sleep by twos and threes.
            foreach (int most in new[] {2,3})
            {
                var rooms=new List<Use> {live};
                for (int left=people;left>0;) { int beds=left==people ? Math.Min(left,2) : Math.Min(left,most); rooms.Add(Sleep(beds)); left-=beds; }
                if (ways.Any(w=>w.Select(u=>u.Of("bed")).SequenceEqual(rooms.Select(u=>u.Of("bed"))))) continue;
                ways.Add(rooms.ToArray());
                if (rooms.Count>2) ways.Add(rooms.Take(1).Append(new("hallway")).Concat(rooms.Skip(1)).ToArray());
                // #227. They sleep upstairs. The rooms there open off the stairs, or off a landing at the top of them.
                var up=rooms.Skip(1).Select(u=>u with {High=true}).ToArray();
                ways.Add(new[] {live,new Use("stairs")}.Concat(up).ToArray());
                ways.Add(new[] {live,new Use("stairs"),new Use("landing") {High=true}}.Concat(up).ToArray());
                // Somebody who is old or lame stays below.
                if (up.Length>1) ways.Add(new[] {live,rooms[1],new Use("stairs")}.Concat(up.Skip(1)).ToArray());
            }
            return new(people,ways.ToArray());
        }
        internal static readonly Use Pantry=new("pantry",("chest",2));
        internal static Use Workshop(string trade) => trade switch
        {
            "baker" => new("baker workshop",("oven",1),("chest",2)),
            "smith" => new("smith workshop",("anvil",1),("forge",1),("firepit",1),("mold",1),("chest",2)),
            "glass" => new("glass workshop",("bloomery",1),("chest",2)),
            "cook" => new("cook workshop",("firepit",1),("chest",2)),
            "potter" => new("potter workshop",("pit",1),("chest",2)),
            "builder" => new("builder workshop",("chest",2)),
            "arborist" => new("arborist workshop",("chest",2)),
            _ => throw new ArgumentException($"Unsupported workshop trade: {trade}",nameof(trade))
        };
        internal static Use Bedroom(int beds,bool plain=false) => plain ? new("bedroom",("bed",beds)) : new("bedroom",("bed",beds),("chest",1));
    }

    // A house that somebody thought of: which modules, what each room is for, and where everything stands.
    internal sealed record Idea(Building House,Use[] Uses,Put[] Things,int Entrance,double Cost)
    {
        internal IEnumerable<Put> Parts => House.Parts.Values.Concat(Things);
        IEnumerable<Cell> Ground => House.Modules.Where(m=>m.Y==0).SelectMany(m=>m.M.Ground.Select(g=>new Cell(g.X+m.X,0,g.Z+m.Z))).Distinct();
        internal Dictionary<string,int> Needs => Parts.GroupBy(p=>p.Role).ToDictionary(g=>g.Key,g=>g.Count());
        // An open shelter has no door. People come in where its path ends.
        internal Join Door => House.Joins.FirstOrDefault(j=>j.B<0) ?? new(Entrance,House.Modules[Entrance].Port(House.Modules[Entrance].M.Ports.First(p=>p.Kind=="path")),-1,null);
        internal string Pattern {get;init;} // #875. The name of its design in the pattern book.
        internal (Cell At,string Side)? Way {get;init;} // #875. Where they come in when no door stands there: at a gate, or on the open side of a roof.
        // #326. Where somebody digs a pit for a kiln.
        Cell[] Pits => Under("pit");
        Cell[] Under(string what) => House.Modules.SelectMany(m=>m.M.Below.Where(p=>p.Role==what).Select(p=>m.To(p.At))).ToArray();
        // The same house for the builder.
        string drawing;
        internal string Drawing => drawing ??= VillageSample.Plan.Draw(House.Name,Pieces,Ground,Way?.At ?? Door.From.Cells[0],House.Style.Lying,yard,Written,Pits,Way?.Side ?? (Door.From.Kind=="path" ? Door.From.Side : null),Under("tilth").Concat(Under("soil")).ToArray());
        Piece[] Pieces => Parts.Where(p=>!Material.Spare(p.Role) && !PatternBook.Grown(p.Role)).Select(p=>new Piece(p.At,Under(p),p.Side,p.Look)).ToArray();
        // A hallway may have a floor of its own. For the builder it is one of boards or one of stone.
        internal static string Under(Put p) => p.At.Y>=0 || p.Role is "woodfloor" or "stonefloor" ? p.Role : p.Role is "floor" or "boards" or "deck" ? "woodfloor" : "stonefloor";
        // #311. The ground that this house can still grow over, which nobody else builds on. And the rooms, so that somebody
        // can go on with this house later.
        Cell[] yard=Array.Empty<Cell>();
        internal Cell[] Yard { get => yard; init { yard=value; drawing=null; } }
        // Every column that the house covers, with its walls and the edge of its roof.
        internal HashSet<(int X,int Z)> Covers => Pieces.SelectMany(p=>p.Takes()).Concat(Ground).Select(c=>(c.X,c.Z)).ToHashSet();
        // The two numbers of its look are enough to see it like that again.
        string[] Written => new[] {$"{House.Style.Name} {House.People}"+(House.Look is { } look ? $" {look.Village} {look.House}" : "")}
            .Concat(House.Modules.Select((m,i)=>$"{m.M.Name} {m.M.Way} {m.X} {m.Y} {m.Z} {Uses[i].Name.Replace(' ','_')} {(Uses[i].Leads ? "-" : string.Join(',',Uses[i].Needs.Select(n=>n.Kind+n.Count)))}"))
            .Concat(House.Joins.Select(j=>$"{j.A}{j.From.Mark}{(j.B<0 ? "" : " "+j.B+j.To.Mark)}")).ToArray();
        internal VillageSample.Plan Plan => VillageSample.Plan.Read(Drawing);
        // For the player: "one room", or "a living room and 2 bedrooms".
        internal string Told => Uses.Length==1 ? "one room" : Named(Uses.Where(u=>!u.High))+(Uses.Any(u=>u.High) ? $" with {Named(Uses.Where(u=>u.High))} upstairs" : "");
        static string Named(IEnumerable<Use> uses) => Listed(uses.Where(u=>u.Name is not ("stairs" or "landing")).GroupBy(u=>u.Name).Select(g=>g.Count()==1 ? "a "+g.Key : $"{g.Count()} {g.Key}s").ToArray());
        static string Listed(string[] all) => all.Length<2 ? string.Concat(all) : string.Join(", ",all[..^1])+" and "+all[^1];
    }

    // Thinks of houses. It joins modules at their doorways, one room after the other, and works out where the furniture
    // goes in the empty ones. Taste is a number of the villager, so not everybody builds the same house.
    internal sealed class Architect
    {
        const int Wide=48, Alike=8, Rounds=6, High=7; // How many half-finished ideas they keep in mind.
        readonly Shared shared; readonly Module[] modules, workshopModules, all; readonly Assembler assembler; readonly Style style, plain; readonly Look look; readonly Predicate<string> can; readonly int taste;
        readonly Predicate<VillageSample.Plan> built; // They build it once in their head. Without a ladder nobody gets to every roof.
        readonly Func<VillageSample.Plan,VillageSample.Plan,bool> grown; // #199. The same for a new room of the second house, which stands already.

        internal Architect(Shared shared,IReadOnlyDictionary<string,Module> all,Style style,Predicate<string> can,int taste,Predicate<VillageSample.Plan> built,System.Collections.Concurrent.ConcurrentDictionary<string,bool> pairs=null,Func<VillageSample.Plan,VillageSample.Plan,bool> grown=null,Look look=null)
        {
            this.grown=grown ?? ((_,_)=>false);
            this.pairs=pairs ?? new();
            this.all=all.Values.OrderBy(m=>m.Name,StringComparer.Ordinal).ToArray();
            this.built=built; this.shared=shared; this.style=look?.Style ?? style; plain=style; this.look=look; // #226. How this house differs from others with the same rooms.
            this.can=can; this.taste=taste;
            assembler=new(shared,all);
            modules=all.Values.Where(m=>style.Suits(m) && m.Closed && !m.Apart && m.Storey is "ground" or "any" or "upper" && m.Parts.Concat(m.Below).All(p=>can(p.Role))).OrderBy(m=>m.Name,StringComparer.Ordinal).ToArray();
            workshopModules=all.Values.Where(m=>style.Suits(m) && (m.Closed || m.Shelter) && m.Storey is "ground" or "any" &&
                m.Parts.All(p=>can(p.Role)) && m.Below.All(p=>can(p.Role) || p.Role=="pit")).OrderBy(m=>m.Name,StringComparer.Ordinal).ToArray();
        }

        internal static bool IsStrawStyle(Shared shared,Style style)
        {
            if (shared==null || style==null) return false;
            string roofRole=style.Flat ? "flatroof" : "roof";
            if (shared.Roles.TryGetValue(roofRole,out var role) &&
                style.Choices(role,"north","").Any(VillageSample.RoomExpansion.IsStrawRoofCode))
                return true;
            if (!style.Flat && shared.Roles.TryGetValue("ridge",out var ridge) &&
                style.Choices(ridge,"north","").Any(VillageSample.RoomExpansion.IsStrawRoofCode))
                return true;
            return false;
        }
        internal bool HasStrawRoof => IsStrawStyle(shared,style);

        // In an empty room they need space to walk. In a furnished one everything is there, and little that nobody asked for.
        static bool Serves(Module m,Use use) => Lies(m,use) && Holds(m,use);
        internal IEnumerable<string> Serve(Use use) => (use.IsWorkshop ? workshopModules : modules).Where(m=>Serves(m,use)).Select(m=>m.Name);
        // Nothing on the ground needs a hole or a layer of its own below it: a plan begins with its floor.
        // Stairs begin on the ground, and lead to doors or to a room above them. Everything else has a roof, and no stairs that go on.
        static bool FloorBelowOnly(Module m,Use use) => m.Level==0 && m.Below.All(p=>p.Role is "stone" or "cobble" or "woodfloor" or "stonefloor" or "floor" or "boards" or "deck" || (use.WorkshopTrade=="potter" && p.Role=="pit"));
        static bool Lies(Module m,Use use) => use.Name=="stairs" ? m.Connects=="stairs" && m.Storey=="ground" && m.Below.Length==0 && !m.Ports.Any(p=>p.Must && !Up(p)) && m.Ports.Any(p=>Up(p) || p.Kind=="door" && p.Cells[0].Y>0) :
            use.High ? m.Storey is "upper" or "any" && !m.Ports.Any(Up) : m.Storey is "ground" or "any" && (use.IsWorkshop ? FloorBelowOnly(m,use) : m.Below.Length==0) && m.Roofs.Length>0 && !m.Ports.Any(p=>p.Must);
        static bool Up(Port p) => p.Kind=="stairs" && p.Side=="up";
        // A furnished room for a trade is a place to work, and nobody lives in it. (#568)
        static bool Holds(Module m,Use use)
        {
            if (use.Name is "stairs" or "landing") return m.Connects==use.Name;
            if (use.Leads) return m.Connects is "hallway" or "lobby" or "entrance";
            if (m.Connects!="") return false;
            if (use.Stores && m.Category is not ("storage" or "empty")) return false;
            if (use.IsWorkshop)
            {
                if (m.Bare)
                {
                    if (!m.Closed) return false;
                    if (!m.Trades.Contains(use.WorkshopTrade)) return false;
                    if (use.Needs.Any(n=>n.Kind is not ("chest" or "firepit"))) return false;
                    return m.Free>=use.Cells+3 && m.Free<=use.Cells*6+36;
                }
                if (m.Holds.GetValueOrDefault("bed")!=0) return false;
                if (m.Trades.Length>0 && !m.Trades.Contains(use.WorkshopTrade)) return false;
                if (!use.Needs.All(n=>m.Holds.GetValueOrDefault(n.Kind)>=n.Count)) return false;
                if (use.WorkshopTrade!="smith" && (m.Holds.ContainsKey("anvil") || m.Holds.ContainsKey("forge"))) return false;
                if (use.WorkshopTrade!="glass" && m.Holds.ContainsKey("bloomery")) return false;
                if (use.WorkshopTrade!="baker" && m.Holds.ContainsKey("oven")) return false;
                if (use.WorkshopTrade!="potter" && m.Holds.ContainsKey("pit")) return false;
                if (m.Holds.ContainsKey("quern")) return false;
                if (use.WorkshopTrade is not ("smith" or "cook") && m.Holds.ContainsKey("firepit")) return false;
                return use.WorkshopTrade switch
                {
                    "smith" or "baker" or "glass" or "potter" => m.Category=="workshop",
                    "cook" => m.Category=="kitchen",
                    "builder" => m.Trades.Contains("builder") || m.Name=="tool-shed",
                    "arborist" => m.Trades.Contains("arborist") || m.Name is "woodcutters-shed" or "tool-shed",
                    _ => false
                };
            }
            if (m.Trades.Length>0 && !m.Bare) return false;
            if (m.Bare) return m.Free>=use.Cells+3 && m.Free<=use.Cells*6+12;
            return use.Needs.All(n=>m.Holds.GetValueOrDefault(n.Kind)>=n.Count) && m.Holds.GetValueOrDefault("bed")==use.Of("bed") &&
                // A bedroom is not another whole house with a kitchen of its own.
                (m.Category=="bedroom" || (use.Of("firepit")>0 || !m.Holds.ContainsKey("firepit")) && (use.Of("oven")>0 || !m.Holds.ContainsKey("oven")));
        }

        sealed record Half(Building B,double Cost);

        // A liking for this or that, the same every time that this villager thinks about it. From 0 to 1.
        double Like(string what)
        {
            uint h=2166136261;
            foreach (char c in taste+what) h=(h^c)*16777619;
            return (h%1000)/1000.0;
        }

        // Blocks of wall and roof, more or less. A long outline costs heat and material.
        double Estimate(Building b)
        {
            var ground=b.Modules.SelectMany(m=>m.M.Ground.Select(g=>(g.X+m.X,g.Z+m.Z))).Distinct().Count();
            var rim=b.Modules.SelectMany(m=>m.M.Rim.Select(g=>(g.X+m.X,m.Y,g.Z+m.Z))).Distinct().Count(); // A storey has walls of its own, but the roof is there already.
            return rim*3+ground*1.2;
        }
        // Everybody would like more than what they need, and some want much more. The first free cells count most.
        double Comfort(Building b,Use[] uses) => b.Modules.Select((m,i)=>
        {
            if (uses[i].Leads) return 0; // Some want one anyway.
            double free=m.M.Bare ? m.M.Free-uses[i].Cells : 10, people=Math.Max(2,uses[i].Of("bed"));
            return (6+16*Like("space"))*people*Math.Sqrt(Math.Min(free,30)/people);
        }).Sum();
        // What they think of a set of rooms and of the way that these are joined.
        // #440. Where a wide house has no room, the smaller one comes first.
        internal bool Tight;
        internal int Under=int.MaxValue; // Only houses on less ground than this, and no long search for one.
        const int Search=48;
        static int Covered(Building b) => (b.Modules.Max(m=>m.X+m.M.Wide)-b.Modules.Min(m=>m.X))*(b.Modules.Max(m=>m.Z+m.M.Deep)-b.Modules.Min(m=>m.Z));
        double Cost(Building b,Use[] uses) => (Tight ? 5*Covered(b) : 0)+Estimate(b)-Comfort(b,uses)+b.Modules.Select((m,i)=>40*Like(uses[i].Name+m.M.Name)).Sum()+
            15*Like(string.Join(' ',b.Modules.Select(m=>$"{m.M.Name}{m.X},{m.Z}")));

        static Building Copy(Building b) => new() {Name=b.Name,Style=b.Style,Look=b.Look,Reach=b.Reach,People=b.People,Modules=new(b.Modules),Joins=new(b.Joins)};
        static IEnumerable<Port> Free(Building b,int at) => b.Modules[at].M.Ports.Where(p=>p.Kind is "door" or "wide" or "stairs" && !b.Joins.Any(j=>j.A==at && j.From.Mark==p.Mark || j.B==at && j.To?.Mark==p.Mark));

        static bool HasOpenExteriorAccess(Building b,Placed added)
        {
            foreach (var (gx,gz) in added.M.Rim)
            {
                var at=added.To(new Cell(gx,0,gz));
                if (b.Taken.ContainsKey(at) || b.Taken.ContainsKey(new Cell(at.X,1,at.Z))) continue;
                foreach (var (dx,dz) in new[] {(1,0),(-1,0),(0,1),(0,-1)})
                {
                    int sx=at.X+dx, sz=at.Z+dz;
                    if (!b.Modules.Any(m=>m.Over(sx,sz)) && !b.Taken.ContainsKey(new Cell(sx,0,sz)) && !b.Taken.ContainsKey(new Cell(sx,1,sz)))
                        return true;
                }
            }
            return false;
        }

        // #311, #600. The same house with one more room. Nothing in it moves, and people come in by the same door (workshops add their own exterior door or open shed front). The best ones first.
        internal IEnumerable<Idea> Grow(Idea now,Use use)
        {
            if (use.HotFire && HasStrawRoof) yield break;
            HashSet<(int X,int Z)> bedGround=null;
            if (use.HotFire)
            {
                bedGround=new();
                for (int i=0;i<now.House.Modules.Count;i++)
                {
                    var mod=now.House.Modules[i];
                    bool hasBed=(i<now.Uses.Length && now.Uses[i].Of("bed")>0) || mod.M.Holds.ContainsKey("bed") ||
                        now.Things.Any(t=>t.Role=="bed" && mod.Over(t.At.X,t.At.Z) && !mod.Rim(t.At.X,t.At.Z));
                    if (hasBed) foreach (var g in mod.M.Ground) bedGround.Add((g.X+mod.X,g.Z+mod.Z));
                }
            }
            var uses=now.Uses.Append(use).ToArray();
            var more=new Dictionary<string,Half>();
            foreach (var (key,b) in Joined(now.House,use,i=>(now.Uses[i].Meets || now.Uses[i].Of("firepit")>0) && !(use.HotFire && (now.Uses[i].Of("bed")>0 || now.House.Modules[i].M.Holds.ContainsKey("bed")))))
            {
                if (use.HotFire && bedGround is {Count: >0})
                {
                    var added=b.Modules[^1];
                    if (VillageSample.RoomExpansion.TouchesBed(added.M.Ground.Select(g=>(g.X+added.X,g.Z+added.Z)),bedGround)) continue;
                }
                more.TryAdd(key,new(b,Cost(b,uses)));
            }
            var old=now.House.Parts.Values.Where(p=>!Material.Frame(p.Role)).ToArray();
            static bool Wall(string role) => role is "wall" or "window" or "stone" or "cobble" or "glass";
            foreach (var h in more.Values.OrderBy(h=>h.Cost))
            {
                int last=h.B.Modules.Count-1;
                var added=h.B.Modules[last];
                var exteriorPorts=use.IsWorkshop && added.M.Closed
                    ? Free(h.B,last).Where(p=>p.Kind is "door" or "wide" && added.Y+p.Cells[0].Y==0)
                        .Where(p=>p.Cells.All(c=>Dir.Step(added.To(c),p.Side) is var step && !h.B.Modules.Any(m=>m.Over(step.X,step.Z))))
                        .OrderBy(p=>Like("out"+p.Side)).ToArray()
                    : new Port[] {null};
                foreach (var extPort in exteriorPorts)
                {
                    var b=Copy(h.B);
                    if (extPort!=null) assembler.Outside(b,last,extPort.Mark);
                    try { assembler.Finish(b); } catch (Misfit) { continue; }
                    if (use.IsWorkshop && !added.M.Closed && !HasOpenExteriorAccess(b,added)) continue;
                    b.Style=style;
                    Assembler.Hearths(b,now.Things);
                    // A window between two rooms stays, and so does each other wall that stands, whichever way its logs lie, and each floor.
                    foreach (var p in now.House.Parts.Values.Where(p=>b.Parts.TryGetValue(p.At,out var to) && to!=p && (p.At.Y<0 && to.At.Y<0 || Wall(p.Role) && Wall(to.Role)))) b.Parts[p.At]=b.Taken[p.At]=p;
                    bool Was(Put p,out Put was) => now.House.Parts.TryGetValue(p.At,out was) && was.Role==p.Role;
                    if (!b.Parts.Values.All(p=>Was(p,out var was) ? was.Side==p.Side : can(p.Role)) || !old.All(p=>b.Parts.TryGetValue(p.At,out var same) && same==p)) continue;
                    int at=b.Joins.First(j=>j.B==last).A;
                    bool In(Put p) => p.At.Y==b.Modules[at].Y && b.Modules[at].Over(p.At.X,p.At.Z) && !b.Modules[at].Rim(p.At.X,p.At.Z);
                    if (b.Modules[at].M.Bare && !Furnishing.Still(Room(b,at),now.Things.Where(In).Select(p=>new Piece(p.At,p.Role,p.Side)))) continue;
                    var things=now.Things;
                    if (b.Modules[last].M.Bare)
                    {
                        if (Furnishing.Plan(Room(b,last),use.Things).Layout is not { } layout) continue;
                        things=things.Concat(Furnishing.Pieces(layout,b.Modules[last].Y).Select(p=>new Put(p.At,p.Role,Faces(p.Role) ? p.Side : ""))).ToArray();
                    }
                    Assembler.Hearths(b,things.Skip(now.Things.Length));
                    var idea=new Idea(b,uses,things,now.Entrance,h.Cost);
                    if (use.IsWorkshop && built!=null && !built(idea.Plan)) continue;
                    yield return idea;
                    if (use.IsWorkshop) break;
                }
            }
        }
        // Doorways that nothing leads through yet, besides one for the front door. A small house wants to grow twice, and one
        // for six is large enough.
        double Cramped(Building b,Use[] uses)
        {
            int free=Enumerable.Range(0,b.Modules.Count).Where(i=>uses[i].Meets || uses[i].Of("firepit")>0).Sum(i=>Free(b,i).Count(p=>p.Kind=="door" && b.Modules[i].Y+p.Cells[0].Y==0))-1;
            return 60*Math.Max(0,(b.People<=2 ? 2 : b.People<=4 ? 1 : 0)-free);
        }
        // Rather a house that can grow, even when they would like to live in another way. When none of these can, one of them has to do.
        internal IEnumerable<Idea> Lasting(Wish wish,bool plain)
        {
            // One for two people should grow twice. In a single room, what stands before a doorway is often in the way of the second time.
            // Stairs take a doorway of the living room, so with rooms upstairs once has to do.
            var held=new List<Idea>();
            foreach (var ways in Kinds(wish))
            {
                var once=new List<Idea>(); int less=0;
                foreach (var idea in Think(wish,ways))
                {
                    var (now,times)=wish.People>4 ? (WithYard(idea,plain),2) : Yard(idea,plain);
                    if (times>=(wish.People<3 && !idea.Uses.Any(u=>u.High) ? 2 : 1)) { yield return now; continue; }
                    (times>0 ? once : held).Add(now);
                    if (++less==Alike) break;
                }
                foreach (var idea in once) yield return idea;
            }
            foreach (var idea in held) yield return idea;
        }
        // How much ground it needs to grow by one room, and by two when that works. It is as it was when it cannot grow.
        internal Idea WithYard(Idea now,bool plain) => Yard(now,plain).Idea;
        (Idea Idea,int Times) Yard(Idea now,bool plain)
        {
            var use=Library.Wish.Bedroom(2,plain); int times=1;
            if (Grow(now,use).Take(Alike).FirstOrDefault(i=>grown(i.Plan,now.Plan)) is not { } one) return (now,0);
            var all=one.Covers;
            if (Grow(one,use).Take(Alike).FirstOrDefault(i=>grown(i.Plan,one.Plan)) is { } two) (all,times)=(two.Covers,2);
            all.ExceptWith(now.Covers);
            return (now with {Yard=all.OrderBy(c=>c.X).ThenBy(c=>c.Z).Select(c=>new Cell(c.X,0,c.Z)).ToArray()},times);
        }
        // #326, #366, #581. An open shelter, a yard for a trade, or a greenhouse, which is a single module. The best one first.
        internal IEnumerable<Idea> Shelters(Use use)
        {
            if (Glasshouse.Is(use.Name))
            {
                foreach (var m in all.Where(m=>m.Room==Glasshouse.Plan && style.Suits(m) && m.Storey=="ground" && m.Ports.Any(p=>p.Kind=="door") &&
                    m.Parts.All(p=>can(p.Role) || use.Of(p.Role)>0 || p.Role is "soil" or "crop" or "herb" or "water")).OrderBy(m=>40*Like(use.Name+m.Name)))
                {
                    var b=new Building {Name=m.Title.ToLowerInvariant(),Style=style,Modules={new Placed(m,0,0,0)}};
                    assembler.Outside(b,0,m.Ports.First(p=>p.Kind=="door").Mark);
                    try { assembler.Finish(b); } catch (Misfit) { continue; }
                    var idea=new Idea(b,new[] {use},Array.Empty<Put>(),0,0);
                    if (b.Parts.Values.All(p=>can(p.Role) || use.Of(p.Role)>0 || p.Role is "soil" or "crop" or "herb" or "water") && built(idea.Plan)) yield return idea;
                }
                yield break;
            }
            foreach (var m in all.Where(m=>(m.Shelter || m.Yard) && style.Suits(m) && m.Storey=="ground" && m.Ports.Any(p=>p.Kind=="path") && m.Below.All(p=>p.Role is "pit" or "tilth") &&
                use.Needs.All(n=>m.Holds.GetValueOrDefault(n.Kind)>=n.Count) && (use.Of("tilth")==0 || m.Holds.GetValueOrDefault("tilth")<2*use.Of("tilth")) /* A garden is no field. */ && m.Parts.All(p=>can(p.Role) || use.Of(p.Role)>0)).OrderBy(m=>40*Like(use.Name+m.Name)))
            {
                var b=new Building {Name=m.Title.ToLowerInvariant(),Style=style,Modules={new Placed(m,0,0,0)}};
                try { assembler.Finish(b); } catch (Misfit) { continue; }
                var idea=new Idea(b,new[] {use},Array.Empty<Put>(),0,0);
                if (b.Parts.Values.All(p=>can(p.Role) || use.Of(p.Role)>0) && built(idea.Plan)) yield return idea;
            }
        }
        // #875. Finished designs of the book for a purpose, in their style. What they like best comes first, and what stands there already last. They put one together
        // when somebody asks for the next one, so whoever is content with the first pays for no others. Has: whether they have this one already. Left: why others stay in the book. Against: what else speaks against one, or null.
        internal IEnumerable<Idea> Patterns(PatternBook book,Purpose purpose,Predicate<Pattern> has=null,IDictionary<string,string> left=null,Func<VillageSample.Plan,string> against=null)
        {
            foreach (var p in book.For(purpose).OrderBy(p=>has?.Invoke(p)==true).ThenBy(p=>Like(purpose.Name+p.Name)))
            {
                string why=book.Lacks(p,plain,can); Idea idea=null;
                if (why==null && (idea=book.Draw(p,plain,look))==null) why="nobody can draw it";
                // A pot on a flat roof and the like come with the look of this one house.
                if (why==null && PatternBook.Unmade(idea.House.Parts.Values.Select(q=>q.Role),can) is { Length: >0 } more) why=$"nobody makes {string.Join(", ",more)}";
                why??=against?.Invoke(idea.Plan);
                if (why==null && !built(idea.Plan)) why="nobody can finish it";
                if (why==null) yield return idea; else if (left!=null) left[p.Name]=why;
            }
        }
        // The house as it was thought of once, from its drawing. Null when its modules are not there any more.
        internal static Idea Remember(VillageSample.Plan drawn,Shared shared,IReadOnlyDictionary<string,Module> all,Style[] styles)
        {
            var lines=drawn.Rooms;
            if (lines.Length<3) return null;
            try
            {
                var head=lines[0].Split(' '); var style=styles.First(s=>s.Name==head[0]); var look=head.Length>3 ? Look.Of(style,int.Parse(head[2]),int.Parse(head[3])) : null;
                var b=new Building {Name="house",Style=look?.Style ?? style,Look=look,Reach=High,People=int.Parse(head[1])};
                var uses=new List<Use>();
                foreach (var w in lines.Skip(1).Select(l=>l.Split(' ')))
                    if (w.Length==7)
                    {
                        b.Modules.Add(new(all[w[0]].In(w[1]),int.Parse(w[2]),int.Parse(w[3]),int.Parse(w[4])));
                        uses.Add(new(w[5].Replace('_',' '),w[6]=="-" ? Array.Empty<(string,int)>() : w[6].Split(',').Select(n=>n.TrimEnd("0123456789".ToCharArray()) is var kind ? (kind,int.Parse(n[kind.Length..])) : default).ToArray()) {High=int.Parse(w[3])>0});
                    }
                    else
                    {
                        (int At,Port P) End(string s) => int.Parse(s[..^1]) is var at ? (at,b.Modules[at].Port(b.Modules[at].M[s[^1]])) : default;
                        var from=End(w[0]);
                        if (w.Length==1) b.Joins.Add(new(from.At,from.P,-1,null)); else { var to=End(w[1]); b.Joins.Add(new(from.At,from.P,to.At,to.P)); }
                    }
                new Assembler(shared,all).Finish(b);
                // What stands there counts, such as a window that once looked outside.
                var things=new List<Put>();
                foreach (var p in drawn.Pieces)
                {
                    var put=new Put(new(p.At.X+drawn.Begins.X,p.At.Y,p.At.Z+drawn.Begins.Z),p.Role,p.Side,p.Look);
                    if (!b.Parts.TryGetValue(put.At,out var known)) { if (p.Floor) b.Parts[put.At]=b.Taken[put.At]=put; else things.Add(put); } else if (Idea.Under(known)!=put.Role || put.Role=="wall" && known!=put) b.Parts[put.At]=b.Taken[put.At]=put;
                }
                if (things.Any(t=>Material.Frame(t.Role))) return null;
                return new(b,uses.ToArray(),things.ToArray(),b.Joins.First(j=>j.B<0).A,0);
            }
            catch (Exception e) when (e is Misfit or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException or ArgumentException) { return null; }
        }

        // One more room at each doorway that leads to it, in every way that has a place.
        IEnumerable<(string Key,Building B)> Joined(Building b,Use use,Func<int,bool> from)
        {
            // #227. Stairs that lead nowhere yet get their room before anything else.
            var stairs=Open(b);
            if (stairs!=null && !use.High) yield break;
            foreach (int at in Enumerable.Range(0,b.Modules.Count).Where(from))
                foreach (var port in Free(b,at).Where(p=>stairs is { } s ? s.At==at && s.P==p : p.Kind!="stairs" && b.Modules[at].Y+p.Cells[0].Y>0==use.High))
                    foreach (var m in (use.IsWorkshop ? workshopModules : modules).Where(m=>Serves(m,use)))
                        foreach (var own in m.Ports.Where(p=>p.Kind==port.Kind && !m.Ports.Any(o=>o!=p && o.Must && !Up(o))))
                            foreach (var (place,_) in assembler.Places(b,at,port.Mark,m,own.Mark))
                            {
                                if (Assembler.Clash(b,place)!=null) continue;
                                var more=Copy(b);
                                assembler.Add(more,place,at,port.Mark,own.Mark);
                                if (Hopeless(more)) continue;
                                // Two ways to join that end in the same house are one.
                                yield return (string.Join(' ',b.Modules.Append(place).Select(p=>$"{p.M.Name}{p.X},{p.Y},{p.Z},{p.M.Wide}"))+at+port.Mark+place.Port(own).Cells[0],more);
                            }
        }

        // The best houses first, and before these the way of living that they like best. When nothing comes of all their
        // ideas, they think again with what they learned from them.
        internal IEnumerable<Idea> Think(Wish wish) => Kinds(wish).SelectMany(ways=>Think(wish,ways));
        IEnumerable<IEnumerable<Use[]>> Kinds(Wish wish) => wish.Ways.GroupBy(Library.Wish.Kind).OrderByDescending(g=>g.Key=="ground" ? .5 : Like(g.Key));
        IEnumerable<Idea> Think(Wish wish,IEnumerable<Use[]> ways)
        {
            for (int n=0,learned=-1;n<Rounds && pairs.Count(p=>!p.Value) is var bad && bad>learned;n++)
            {
                learned=bad; bool any=false;
                foreach (var idea in Round(wish,ways)) { any=true; yield return idea; }
                if (any) yield break;
            }
        }

        // Stairs that lead to nothing yet. The next room has to lie at the top of them.
        static (int At,Port P)? Open(Building b) => Enumerable.Range(0,b.Modules.Count).SelectMany(i=>Free(b,i).Where(p=>p.Must && Up(p)).Select(p=>((int,Port)?)(i,p))).FirstOrDefault();

        IEnumerable<Idea> Round(Wish wish,IEnumerable<Use[]> ways)
        {
            var halves=new List<(Half H,Use[] Uses)>();
            foreach (var uses in ways)
            {
                var now=modules.Where(m=>Serves(m,uses[0])).Select(m=>new Building {Name="house",Style=style,Look=look,Reach=High,People=wish.People,Modules={new Placed(m,0,0,0)}}).ToList();
                foreach (var use in uses.Skip(1))
                {
                    var next=new Dictionary<string,Half>();
                    foreach (var b in now)
                    {
                        var stairs=Open(b);
                        if (stairs!=null && !use.High) continue;
                        // #236. Nobody walks through a bedroom to get anywhere, so every room opens off one without a bed.
                        foreach (var (key,more) in Joined(b,use,i=>uses[i].Meets)) if (!next.ContainsKey(key)) next[key]=new(more,Cost(more,uses));
                    }
                    // Some of every kind, or all that is left are the same rooms in other corners. What cannot stand is no idea.
                    var kinds=new Dictionary<string,int>();
                    now.Clear();
                    foreach (var h in next.Values.OrderBy(h=>h.Cost))
                    {
                        string kind=string.Join(' ',h.B.Modules.Select(p=>p.M.Name));
                        if (kinds.GetValueOrDefault(kind)>=Alike || use.Name!="stairs" && !Stands(h.B,uses)) continue; // Stairs alone lead nowhere yet.
                        kinds[kind]=kinds.GetValueOrDefault(kind)+1;
                        now.Add(h.B);
                        if (now.Count==Wide) break;
                    }
                }
                halves.AddRange(now.Select(b=>(new Half(b,Cost(b,uses)+Cramped(b,uses)-(uses.Count(u=>!u.Leads)-1)*70*Like("rooms")),uses)));
            }
            // #261. What failed once mostly fails again. A room with a big one along its side and others at both ends has a roof
            // that nobody gets to, wherever the others are. So the next idea is one with the least of what they got stuck with.
            var failed=new Dictionary<string,int>();
            IEnumerable<(Half H,Use[] Uses)> Varied()
            {
                var left=halves.OrderBy(h=>h.H.Cost).Select(h=>(One:h,Signs:Signs(h.H.B).ToArray())).ToList();
                while (left.Count>0)
                {
                    var next=left.MinBy(h=>h.Signs.Sum(s=>failed.GetValueOrDefault(s)));
                    left.Remove(next);
                    yield return next.One;
                }
            }
            int tried=0;
            foreach (var (h,uses) in Varied())
            {
                if (Covered(h.B)>=Under || Hopeless(h.B)) continue;
                if (Tight && tried++==Search) yield break;
                if (Outs(h.B,uses).OrderBy(o=>Like("out"+o.P.Side)).Select(o=>Finish(h,uses,o.At,o.P.Mark)).FirstOrDefault(i=>i!=null) is not { } idea) continue;
                if (built(idea.Plan)) { yield return idea; continue; }
                foreach (string sign in Signs(h.B)) failed[sign]=failed.GetValueOrDefault(sign)+1;
                // Which two rooms are to blame? They remember that, and do not try them side by side again.
                foreach (var (key,two) in Pairs(h.B)) if (!pairs.ContainsKey(key)) pairs[key]=Possible(two);
            }
        }

        // Which rooms it has, and which ones are beside each room that joins two and more.
        static IEnumerable<string> Signs(Building b) => Enumerable.Range(0,b.Modules.Count)
            .Select(i=>(M:b.Modules[i].M.Name,At:b.Joins.Where(j=>j.B>=0 && (j.A==i || j.B==i)).Select(j=>j.A==i ? j.B : j.A).ToArray()))
            .Where(r=>r.At.Length>1).SelectMany(r=>r.At.Select(a=>$"{r.M}/{b.Modules[a].M.Name}"))
            .Append(string.Join(' ',b.Modules.Select(p=>p.M.Name).OrderBy(n=>n,StringComparer.Ordinal)));

        // Every two rooms that are joined, by themselves, and as plain as they can be. So what they learn is good for every house of this style.
        readonly System.Collections.Concurrent.ConcurrentDictionary<string,bool> pairs;
        bool Hopeless(Building b) => Pairs(b).Any(p=>pairs.TryGetValue(p.Key,out bool good) && !good);
        IEnumerable<(string Key,Building Two)> Pairs(Building b)
        {
            foreach (var j in b.Joins.Where(j=>j.B>=0))
            {
                var (p,q)=(b.Modules[j.A],b.Modules[j.B]);
                if (p.Y>0 || q.Y>0 || p.M.Connects=="stairs" || q.M.Connects=="stairs") continue; // They do not stand by themselves.
                Port At(Port port) => port with {Cells=port.Cells.Select(c=>new Cell(c.X-p.X,c.Y-p.Y,c.Z-p.Z)).ToArray()};
                yield return ($"{Turn(p.M)} {Turn(q.M)} {q.X-p.X},{q.Z-p.Z} {j.From.Cells[0].X-p.X},{j.From.Cells[0].Z-p.Z}",new Building {Name="pair",Style=plain,Modules={p with {X=0,Y=0,Z=0},q with {X=q.X-p.X,Y=q.Y-p.Y,Z=q.Z-p.Z}},Joins={new(0,At(j.From),1,At(j.To))}});
            }
            static string Turn(Module m) => m.Name+m.Wide+"x"+m.Deep+string.Concat(m.Ports.Select(p=>p.Side[0]));
        }
        // Whether somebody could build these two, with a door anywhere.
        bool Possible(Building two)
        {
            foreach (var (at,port) in Enumerable.Range(0,2).SelectMany(i=>Free(two,i).Where(p=>p.Kind=="door").Select(p=>(i,p))))
                if (Whole(two,at,port.Mark) is { } b) return built(new Idea(b,two.Modules.Select(_=>new Use("room")).ToArray(),Array.Empty<Put>(),at,0).Plan);
            return false;
        }

        // People come in where they live, and not through a bedroom or a pantry.
        static IEnumerable<(int At,Port P)> Outs(Building b,Use[] uses) => Enumerable.Range(0,b.Modules.Count).Where(i=>b.Modules[i].Y==0 && (uses[i].Meets || uses.Length==1))
            .SelectMany(i=>Free(b,i).Where(p=>p.Kind=="door" && p.Cells[0].Y==0).Select(p=>(i,p)));

        Building Whole(Building half,int at,char mark)
        {
            var b=Copy(half);
            try { assembler.Outside(b,at,mark); assembler.Finish(b); } catch (Misfit) { return null; }
            return b.Parts.Values.All(p=>can(p.Role)) ? b : null;
        }
        bool Stands(Building half,Use[] uses) => Outs(half,uses).Any(o=>Whole(half,o.At,o.P.Mark)!=null);

        // With walls, roof, doors and furniture. Null when something is in the way.
        Idea Finish(Half h,Use[] uses,int at,char mark)
        {
            if (Whole(h.B,at,mark) is not { } b) return null;
            // A hallway that joins two rooms is one door too many, so it leads to three places at least.
            if (uses.Where((u,i)=>u.Leads && u.Name!="stairs" && b.Joins.Count(j=>j.A==i || j.B==i)<3).Any()) return null;
            var things=new List<Put>();
            for (int i=0;i<b.Modules.Count;i++)
            {
                if (!b.Modules[i].M.Bare) continue;
                if (Furnishing.Plan(Room(b,i),uses[i].Things).Layout is not { } layout) return null;
                things.AddRange(Furnishing.Pieces(layout,b.Modules[i].Y).Select(p=>new Put(p.At,p.Role,Faces(p.Role) ? p.Side : "")));
            }
            // Where two and more live there is a double bed. A room that has no place for one is too small for a couple.
            var beds=b.Parts.Values.Concat(things).Where(p=>p.Role=="bed").ToArray();
            if (beds.Length>1 && !beds.Any(p=>beds.Any(o=>o.Side==p.Side && Ways.Sides(p.At).Contains(o.At)))) return null;
            Assembler.Hearths(b,things);
            return new(b,uses,things.ToArray(),at,h.Cost);
        }
        static bool Faces(string role) => role is "bed" or "chest" or "oven" or "bloomery";

        // Where somebody can stand in this room, and where its doorways are.
        internal static Chamber Room(Building b,int i)
        {
            var m=b.Modules[i];
            bool Free(int x,int z) => !b.Taken.ContainsKey(new(x,m.Y,z)) && !b.Taken.ContainsKey(new(x,m.Y+1,z));
            var doors=b.Joins.Where(j=>j.From.Upright && (j.A==i || j.B==i)).SelectMany(j=>j.From.Cells).Select(c=>(c.X,c.Z)).ToHashSet();
            return new(m.M.Ground.Where(g=>!m.M.Rim.Contains(g)).Select(g=>(X:g.X+m.X,Z:g.Z+m.Z)).Where(g=>Free(g.X,g.Z)).ToHashSet(),doors);
        }
    }
}
