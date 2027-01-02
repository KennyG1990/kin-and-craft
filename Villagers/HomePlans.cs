using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VillageSample.Library;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #197. A house that a villager thinks of. They choose the rooms, join them at their doorways, work out where the
    // furniture goes, and look for a place. Then it is built like a house from a plan. All thinking happens beside the game.
    internal sealed partial class Membership
    {
        sealed record Books(Shared Shared,Dictionary<string,Module> Modules,Style[] Styles,(Kit Kit,Style Style)[] Walls,Lazy<PatternBook> Patterns);
        // A house that fits, with the places where somebody can build it.
        sealed record Thought(string Drawing,string Told,(Plots.Plot Plot,int[] Order,int[] Ground,string[] Why)[] Plots,string Pattern=null);
        sealed record Thinking(string Person,int People,Task<Thought[]> Work,bool Land=false)
        {
            internal bool Asked {get;init;} // #892. A player wants it.
            internal Building Old {get;init;} // #199. The house that gets one more room.
            internal bool AddNeedsBed {get;init;}=true; // #600. Pantries and workshops do not add new beds.
            internal Use AddUse {get;init;} // #600. Requested extension use for eligibility rechecks.
            internal bool Larger {get;init;} // #453. A family needs it, and moves there.
            internal int Zoned {get;init;} // How often the zones had changed when they began to think.
            internal Use Craft {get;init;} // #326. It is a shelter for this trade, and nobody lives there.
        }

        const int Ideas=4, HomeReach=40, Stems=48; // #689. A house of laid logs takes about ten trees more than one of boards.
        internal const int MostPeople=6;
        static readonly ConcurrentDictionary<string,ConcurrentDictionary<string,bool>> homePairs=new(); // What they learned about rooms side by side.
        Task<Books> moduleBooks;
        Thinking homeThinking;
        int noPlace; // For how many people somebody just found no place.

        // The files are read here, and understood beside the game.
        Task<Books> ModuleBooks()
        {
            if (moduleBooks!=null) return moduleBooks;
            const string root="config/villagermodules/";
            string shared=api.Assets.Get("kinandcraft:"+root+"shared.json").ToText(), patterns=api.Assets.Get("kinandcraft:"+root+"patterns.json").ToText();
            (string Name,string Category,string Text)[] Files(string folder) => api.Assets.GetMany(root+folder,"kinandcraft")
                .Select(a=>(Path.GetFileNameWithoutExtension(a.Name),Path.GetFileName(Path.GetDirectoryName(a.Location.Path)),a.ToText())).OrderBy(f=>f.Item1,StringComparer.Ordinal).ToArray();
            var modules=Files("modules/"); var styles=Files("styles/"); var kits=Files("kits/");
            return moduleBooks=Task.Run(()=>
            {
                var s=Shared.Read(shared);
                var all=modules.Select(m=>Module.Read(m.Name,m.Category,m.Text,s)).ToDictionary(m=>m.Name); var looks=styles.Select(f=>Style.Read(f.Name,f.Text,s)).ToArray();
                return new Books(s,all,looks.Where(t=>!t.Walls).ToArray(),kits.Select(k=>Kit.Read(k.Name,k.Text,all,s)).Select(k=>(k,looks.First(t=>t.Name==k.Style))).ToArray(),new(()=>new(patterns,s,all)));
            });
        }

        // home <people>: a builder thinks of a house for so many. home room: of one more room for the closest house. home greenhouse: of a greenhouse.
        string HomeCommand(IPlayer who,Register v,string[] words)
        {
            int people=0;
            if (words.Length==2 && words[1]=="greenhouse")
            {
                bool allowed=CanBuildGlasshouse(v,Members(v),who,out bool already);
                Require(!already,"This village already has a greenhouse.");
                Require(allowed,"A greenhouse needs a glassmaker and real glass first.");
                var ghBuilder=BuilderFor(v,who) ?? throw new InvalidOperationException("No builder lives here who has time for a greenhouse.");
                ThinkOfHome(v,ghBuilder,0,false,new(Glasshouse.Plan,("chest",1)),asked:true);
                return $"{ghBuilder.GetName()} is thinking about a greenhouse.";
            }
            if (words.Length==2 && words[1]=="room")
            {
                var house=v.Buildings?.Where(Extends).OrderBy(b=>who.Entity.Pos.SquareDistanceTo(b.At.X,b.At.Y,b.At.Z)).FirstOrDefault() ?? throw new InvalidOperationException("There is no house that can have one more room.");
                var able=BuilderFor(v,who) ?? throw new InvalidOperationException("No builder lives here who has time for it.");
                ThinkOfRoom(v,able,house,asked:true);
                return $"{able.GetName()} is thinking about one more room for {Called(v,house)}.";
            }
            if (words.Length==2 && words[1]=="pantry")
            {
                var house=v.Buildings?.Where(b=>Extends(b,Library.Wish.Pantry)).OrderBy(b=>who.Entity.Pos.SquareDistanceTo(b.At.X,b.At.Y,b.At.Z)).FirstOrDefault() ?? throw new InvalidOperationException("There is no house that can have a pantry.");
                var able=BuilderFor(v,who) ?? throw new InvalidOperationException("No builder lives here who has time for it.");
                ThinkOfRoom(v,able,house,Library.Wish.Pantry,true);
                return $"{able.GetName()} is thinking about adding a pantry to {Called(v,house)}.";
            }
            if (words.Length==3 && words[1]=="workshop")
            {
                Require(RoomExpansion.IsWorkshopTrade(words[2]),$"No workshop extension is known for {words[2]}.");
                var wish=Library.Wish.Workshop(words[2]);
                var house=v.Buildings?.Where(b=>Extends(b,wish)).OrderBy(b=>who.Entity.Pos.SquareDistanceTo(b.At.X,b.At.Y,b.At.Z)).FirstOrDefault() ?? throw new InvalidOperationException($"There is no eligible house that can have a {words[2]} workshop.");
                var able=BuilderFor(v,who) ?? throw new InvalidOperationException("No builder lives here who has time for it.");
                ThinkOfRoom(v,able,house,wish,true);
                return $"{able.GetName()} is thinking about adding a {words[2]} workshop to {Called(v,house)}.";
            }
            Require(words.Length==2 && int.TryParse(words[1],out people) && people is >=1 and <=MostPeople,"Say for how many people, from 1 to 6, or for one more room at the closest house");
            var builder=BuilderFor(v,who) ?? throw new InvalidOperationException("No builder lives here who has time for a house.");
            AskForHome(v,builder,people);
            return $"{builder.GetName()} is thinking about a house for {Count(people)}.";
        }

        static string Count(int people) => people==1 ? "one person" : people+" people";

        // The closest one who lives here and has no other house to build. What they only build because the village wants it waits for a player.
        Resident BuilderFor(Register v,IPlayer who) => api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r.Read("identity") is var id &&
            v.Active(id,Hour)?.Terms.Duty=="builder" && v.Buildings?.Any(b=>b.Person==id && !b.Done && !b.Room && !(Founder.Here(who) && Later(b)))!=true)
            .OrderBy(r=>v.Buildings?.Any(b=>b.Person==r.Read("identity") && !b.Done && !b.Room)==true).ThenBy(r=>r.Pos.SquareDistanceTo(who.Entity.Pos)).FirstOrDefault();

        // Whether this waits when a player asks for something. A roof that is open does not.
        bool Later(Building b) => !Alone && !b.Asked && !Opened(b);
        // Their own thoughts are gone when a player asks. They think of the same again later.
        void Listen()
        {
            if (homeThinking is not { Asked: false } own || Alone) return;
            if (own.Craft!=null) sheltered.Remove(own.Craft.Name);
            if (own.Larger) nextLarger=0;
            homeThinking=null; nextHouse=Hour+.25;
        }

        void ThinkOfHome(Register v,Resident builder,int people,bool land=false,Use craft=null,bool larger=false,bool asked=false)
        {
            if (asked) Listen();
            if (Glasshouse.Is(craft?.Name)) land=false;
            Require(homeThinking==null,"Somebody is thinking about a house already.");
            string person=builder.Read("identity"); var owner=Rights(v);
            int taste=(int)(Convert.ToUInt32(person[..8],16)%1000), dimension=v.Centre.Dimension;
            var centre=(v.Centre.X,v.Centre.Z);
            var taken=Map.Standing.SelectMany(s=>s.Room.Shape.Floor).Select(c=>(c.X,c.Z))
                .Concat((v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room).SelectMany(b=>Standing(b).Space).Select(c=>(c.X,c.Z))).Concat(Mines.All.SelectMany(p=>p.Way.Ground)).Concat(WallGround).Distinct().ToArray();
            var within=Within(v); // #524. Everything new comes behind the wall, as long as there is room.
            var yards=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Quit).SelectMany(b=>Standing(b).Yard).Select(c=>(c.X,c.Z)).Distinct().ToArray();
            var pens=GoatPens(v);
            var gates=(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Ringwork.WallGate && b.Done && !b.Quit).SelectMany(b=>Standing(b).Pieces.Where(p=>Library.Kit.Opens(p.Role)))
                .SelectMany(p=>Enumerable.Range(0,3).Select(n=>p.At with {Y=p.At.Y+n})).ToHashSet();
            var hubs=(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Barn && !b.Quit).Select(b=>(b.At.X,b.At.Z)).DefaultIfEmpty(Trunk is { } trunk ? (trunk.X,trunk.Z) : (v.Centre.X,v.Centre.Z)).ToArray();
            var map=api.World.GetLockFreeBlockAccessor();
            var wish=Zoned; string kind=Zones.For(craft?.Name); // The player says where it may stand.
            var estate=v.Estate; int wide=Math.Max(HomeReach,estate.Reach-4); // Close to the middle first, and then all over their land.
            KeepLandOpen(v.Centre,wide+Settling.Far);
            var library=ModuleBooks();
            int height=v.Centre.Y, village=(int)(unchecked((uint)(v.Centre.X*73856093)^(uint)(v.Centre.Z*19349663))%9973), standing=v.Buildings?.Length ?? 0;
            string what=craft==null ? "a house for "+Count(people) : Sheltering(craft);
            builder.Lacking("Thinking about "+what);
            var likes=new Settling(taste,builder.Nature.Traits.Select(t=>t.Code));
            var given=land ? Given(v) : null; int further=land ? Groves(v)?.Many ?? 0 : 0; // The wood cutter goes there too.
            // #875. A chimney is of stone, so they count what lies around before they think of one.
            var purpose=craft?.Purpose==null ? null : Purposes.Of(craft.Purpose); var lies=purpose==null ? null : Untold(v); var have=purpose==null ? null : v.Buildings.Select(b=>b.Pattern).ToHashSet();
            homeThinking=new(person,people,Task.Run(async ()=>
            {
                var books=await library;
                // Most people build like their village, and some as they like. No two houses look the same.
                var ground=new Plain(map,dimension); var (water,trunks)=ground.Look(centre,HomeReach);
                var style=Library.Style.Chosen(books.Styles.Where(s=>s.Land==land),taste%10<3 ? taste/10 : village,given==null ? null : s=>given(s) && (!s.Stacks || trunks.Count+further>=Stems));
                var look=Library.Look.Of(style,village,taste*16+standing);
                bool own=wish.Any(kind);
                int? Level(int x,int z) => estate.Has(x,z) && wish.Fits(kind,x,z,own) && within?.Contains((x,z))!=false && ground.At(x,z) is { } y && Math.Abs(y-height)<=8 && (craft?.Name!=Coal.Name || ground.Holds(x,z,y)) ? y : null;
                // Nobody thinks on when the world closes.
                bool Works(Plan plan) => api.Server.IsShuttingDown ? throw new OperationCanceledException() : Buildable(plan);
                var mind=new Architect(books.Shared,books.Modules,style,land ? r=>Handwork.Can(r) || purpose!=null && Masonry.Must(r) : Material.Known,taste,Works,homePairs.GetOrAdd(style.Name,_=>new()),(plan,old)=>Growth.Can(plan,old,(p,f,more,from)=>Resident.SiteWays(p,f,more,from)),look);
                var thoughts=new List<Thought>(); int houses=0, places=0; var left=new Dictionary<string,string>(); var why=new Dictionary<string,int>(); // Why nobody can build at a place.
                var paths=(from x in Enumerable.Range(centre.X-wide,2*wide+1) from z in Enumerable.Range(centre.Z-wide,2*wide+1) where ground.Paved(x,z) select (x,z)).ToArray();
                var ways=Resident.Around(map,new(v.Centre.X,v.Centre.Y,v.Centre.Z),dimension,wide+16,gates).Ways;
                // #250. What this person knows of the land, and what they like about it.
                var (toWater,toPath,toOthers,woods)=(Settling.Near(water),Settling.Near(paths),Settling.Near(taken),Settling.Woods(trunks));
                // #466. Where nobody can walk to there is no place. The ground at the door may still get levelled, so a step beside it is enough.
                // When the middle of the village is shut in by itself nobody knows.
                bool Gets(Cell door) => ways.Count<400 || Enumerable.Range(0,125).Any(n=>ways.ContainsKey(new(door.X+n%5-2,door.Y+n/5%5-2,door.Z+n/25-2)));
                int least=int.MaxValue; // The ground that the smallest of those takes that found no place.
                // #440. On narrow land a small house has a place where none of the usual ones has.
                IEnumerable<Library.Idea> Narrow()
                {
                    if (thoughts.Count>0 || craft!=null) yield break;
                    int most=mind.Under=least; mind.Tight=true;
                    foreach (var idea in mind.Think(Library.Wish.Home(people,land)).Where(i=>i.Plan.Wide*i.Plan.Deep<most).Take(2*Ideas)) yield return idea;
                }
                var all=within;
                foreach (var (inOwn,behind,far) in Zones.Rounds(own,within!=null,HomeReach,wide))
                {
                (own,within)=(inOwn,behind ? all : null);
                foreach (var idea in (craft==null ? mind.Lasting(Library.Wish.Home(people,land),land) : purpose!=null ? mind.Patterns(books.Patterns.Value,purpose,p=>have.Contains(p.Name),left,plan=>ClosedShop.Against(craft.Purpose,plan,land ? lies : null)) : mind.Shelters(craft)).Take(Ideas).Concat(Narrow()))
                {
                    least=Math.Min(least,idea.Plan.Wide*idea.Plan.Deep);
                    // Somebody has to be able to build it on that ground too, not only on a flat one.
                    var fill=Resident.FillOf(map,dimension);
                    var free=Resident.Clear(api.World,map,v.Centre,owner,v.Estate.Reach);
                    houses++;
                    double[] Facts(Plots.Plot p)
                    {
                        var plan=idea.Plan.Turned(p.Turn); int x=p.Corner.X+plan.Wide/2, z=p.Corner.Z+plan.Deep/2;
                        double off=Math.Sqrt((x-centre.X)*(double)(x-centre.X)+(z-centre.Z)*(double)(z-centre.Z));
                        return new[] {toWater(x,z),toOthers(x,z),Settling.Middle(off,HomeReach),toPath(x,z),(Math.Clamp(p.Corner.Y-height,-8,8)+8)/16.0,woods(x,z)};
                    }
                    var liking=likes.Order(Plots.All(idea.Plan,centre,far,Level,taken,paths,ground.Soft,ways.ContainsKey,yards,ground.Tills,pens),Facts);
                    // All stores stand together, and the first one close to where they work now. Among those places they take what they like.
                    if (craft?.Name==Barn) liking=liking.OrderBy(l=>
                    {
                        var plan=idea.Plan.Turned(l.Plot.Turn); int x=l.Plot.Corner.X+plan.Wide/2, z=l.Plot.Corner.Z+plan.Deep/2;
                        return hubs.Min(h=>Math.Abs(h.X-x)+Math.Abs(h.Z-z))/8;
                    }).ToArray();
                    var liked=Plots.Apart(liking,p=>p.Plot,12);
                    var plots=liked.Select(l=>
                    {
                        var p=l.Plot; places++;
                        var there=idea.Plan.Turned(p.Turn).Moved(p.Corner);
                        var level=Plots.Ground(there,Level);
                        there=there.Levelled(level);
                        void No(string what) => why[what]=why.GetValueOrDefault(what)+1;
                        if (!Gets(there.Front[1])) { No("nobody gets to the door"); return (Plot:p,Order:null,Ground:level,l.Why); }
                        var order=new Rehearsal(fill,(p,f,more,from)=>Resident.SiteWays(p,f,more,from),free);
                        if (order.Build(there,there.Front[1],out var at) is { } no) { No(no+(at>=0 && at<there.Pieces.Length ? $" ({there.Pieces[at].Role}, {there.Pieces[at].At.Y-p.Corner.Y} up)" : "")); return (Plot:p,Order:null,Ground:level,l.Why); }
                        return (Plot:p,Order:order.Order,Ground:level,l.Why);
                    }).Where(p=>p.Order!=null).Take(4).ToArray();
                    if (plots.Length>0) thoughts.Add(new(idea.Drawing,idea.Told,plots,idea.Pattern));
                    if (thoughts.Any(t=>mind.Tight || t.Plots[0].Plot.Roomy)) break;
                }
                if (thoughts.Count>0) break;
                (mind.Under,mind.Tight,least)=(int.MaxValue,false,int.MaxValue);
                }
                thoughts=thoughts.OrderByDescending(t=>t.Plots[0].Plot.Roomy).ToList();
                if (thoughts.Count==0)
                {
                    int open=Enumerable.Range(-wide,2*wide+1).Sum(x=>Enumerable.Range(-wide,2*wide+1).Count(z=>Level(centre.X+x,centre.Z+z)!=null));
                    api.Logger.Notification("No place for a house for {0}. {1} houses came to mind with {2} modules in the style {3}, on {4} open blocks of land there were {5} places, and none could be built on: {6}.",Count(people),houses,books.Modules.Count,style.Name,open,places,
                        why.Count==0 ? "none of them was free" : string.Join("; ",why.OrderByDescending(w=>w.Value).Take(6).Select(w=>$"{w.Value} x {w.Key}")));
                }
                if (left.Count>0) api.Logger.VerboseDebug("Out of the pattern book for {0}, not for them: {1}",purpose.Called,string.Join("; ",left.Select(l=>$"{l.Key}, {l.Value}")));
                return thoughts.ToArray();
            }),land) {Craft=craft,Larger=larger,Zoned=zoned,Asked=asked};
        }

        static bool Buildable(Plan plan) => new Rehearsal(c=>c.Y<0 ? new(false,1) : new(true,float.NaN),(f,more,from)=>Resident.SiteWays(plan,f,more,from)).Build(plan,plan.Front[1],out _)==null;

        // Where somebody would stand under the open sky. Grass, flowers and snow are not in the way.
        sealed class Plain
        {
            readonly IBlockAccessor map; readonly BlockPos here;
            // Not what the player paved.
            static readonly HashSet<string> natural=new() {"soil","forestfloor","gravel","dirtygravel","muddygravel","sludgygravel","sand","sandwavy","peat","rawclay","rock","crackedrock","regolith","creativegrass"};
            internal static bool Natural(Block block) => natural.Contains(block.Code.FirstCodePart());
            internal Plain(IBlockAccessor map,int dimension) { this.map=map; here=new(dimension); }
            // Where water is, and where trees stand.
            internal (List<(int X,int Z)> Water,List<(int X,int Z)> Trunks) Look((int X,int Z) middle,int reach)
            {
                var water=new List<(int,int)>(); var trunks=new List<(int,int)>();
                int far=reach+Settling.Far;
                for (int x=middle.X-far;x<=middle.X+far;x++)
                    for (int z=middle.Z-far;z<=middle.Z+far;z++)
                    {
                        here.Set(x,0,z);
                        if (map.GetChunkAtBlockPos(here)==null) continue;
                        int y=map.GetRainMapHeightAt(x,z);
                        if (Resident.Watery(map.GetBlock(here.Set(x,y,z),BlockLayersAccess.Fluid))) { water.Add((x,z)); continue; }
                        // Under the leaves, down to the ground.
                        for (int n=0;n<24;n++,y--)
                        {
                            var block=map.GetBlock(here.Set(x,y,z));
                            if (block.Id!=0 && block.BlockMaterial==EnumBlockMaterial.Wood && block.Code.Path.StartsWith("log-grown")) { trunks.Add((x,z)); break; }
                            if (block.Id!=0 && block.BlockMaterial!=EnumBlockMaterial.Leaves && block.Replaceable<6000 && block.SideSolid[BlockFacing.UP.Index]) break;
                        }
                    }
                return (water,trunks);
            }
            // Whether a path lies there.
            internal bool Paved(int x,int z)
            {
                here.Set(x,0,z);
                if (map.GetChunkAtBlockPos(here)==null) return false;
                for (int y=map.GetRainMapHeightAt(x,z),n=0;n<3;n++,y--)
                {
                    var block=map.GetBlock(here.Set(x,y,z));
                    if (block.Id!=0 && (block.Replaceable<6000 || block.WalkSpeedMultiplier>1)) return block.WalkSpeedMultiplier>1 && block.Code.Path.Contains("path");
                }
                return false;
            }
            // #486, #574. Whether a hoe turns the ground there, once it is level, with no built overhang above the bed.
            internal bool Tills(int x,int z,int y)
            {
                if (map.GetChunkAtBlockPos(here.Set(x,y-1,z))==null || !Resident.Tillable(map.GetBlock(here))) return false;
                int rain=map.GetRainMapHeightAt(x,z); bool ground=true;
                for (int u=y;u<=rain;u++)
                {
                    var block=map.GetBlock(here.Set(x,u,z));
                    if (!Resident.Built(map,here)) { ground=false; continue; }
                    if (ground && u<y+Plots.Deepest && Resident.Earth(block)) continue;
                    return false;
                }
                return true;
            }
            // How many blocks somebody can dig out there from the top.
            internal Plots.Digging Soft(int x,int z)
            {
                if (At(x,z) is not { } y) return 0;
                int deep=0; bool fills=Resident.Soil(map.GetBlock(here.Set(x,y-1,z)));
                while (deep<=Plots.Deepest && Resident.Earth(map.GetBlock(here.Set(x,y-1-deep,z)))) deep++;
                return new(deep,fills);
            }
            // #638. Whether a fire in a pit stays in there: solid ground that does not burn.
            internal bool Holds(int x,int z,int y) => Enumerable.Range(1,3).All(n=>map.GetBlock(here.Set(x,y-n,z)) is var b && b.SideSolid.All && !(b.CombustibleProps?.BurnDuration>0));
            // How many blocks of soil lie there, from the top. Sand, gravel and clay do not hold a bank.
            internal int Loam(int x,int z)
            {
                if (At(x,z) is not { } y) return 0;
                int deep=0;
                while (deep<Ringwork.Deepest && Resident.Soil(map.GetBlock(here.Set(x,y-1-deep,z)))) deep++;
                return deep;
            }
            // The same, but only what they press into a bank. Good soil is too good for that. (#599)
            internal int Poor(int x,int z)
            {
                if (At(x,z) is not { } y) return 0;
                int deep=0;
                while (deep<Ringwork.Deepest && map.GetBlock(here.Set(x,y-1-deep,z)) is var b && Resident.Soil(b) && Handwork.Poor(b.Variant?["fertility"])) deep++;
                return deep;
            }
            // Below the eaves of a house, where somebody stands at most one block lower than inside.
            internal int? Under(int x,int z,int y)
            {
                here.Set(x,y,z);
                if (map.GetChunkAtBlockPos(here)==null) return null;
                for (int down=0;down<=Plots.Deepest;down++)
                {
                    var block=map.GetBlock(here.Set(x,y-1-down,z));
                    if (block.Id==0 || block.Replaceable>=6000 || Resident.Weed(block)) continue;
                    return map.GetBlock(here,BlockLayersAccess.Fluid).Id==0 && block.SideSolid[BlockFacing.UP.Index] && block.Code.Domain=="game" && (natural.Contains(block.Code.FirstCodePart()) || block.Code.Path=="packeddirt") ? y-down : null;
                }
                return null;
            }
            // #524. Where somebody stands under the crown of a tree, with room above for a palisade. Not where its trunk is.
            internal int? Beneath(int x,int z)
            {
                here.Set(x,0,z);
                if (map.GetChunkAtBlockPos(here)==null) return null;
                bool leaves=false; int free=0;
                for (int y=map.GetRainMapHeightAt(x,z),n=0;n<40;n++,y--)
                {
                    var block=map.GetBlock(here.Set(x,y,z));
                    if (map.GetBlock(here,BlockLayersAccess.Fluid).Id!=0) return null;
                    if (block.Id==0 || block.Replaceable>=6000 && block.BlockMaterial!=EnumBlockMaterial.Leaves || Resident.Weed(block)) { free++; continue; }
                    if (block.BlockMaterial==EnumBlockMaterial.Leaves) { leaves=true; free=0; continue; }
                    return leaves && free>=Ringwork.Tallest && block.SideSolid[BlockFacing.UP.Index] && block.Code.Domain=="game" && natural.Contains(block.Code.FirstCodePart()) ? y+1 : null;
                }
                return null;
            }
            // Water or the trunk of a tree. Nobody gets over a wall from there.
            internal bool Wild(int x,int z)
            {
                here.Set(x,0,z);
                if (map.GetChunkAtBlockPos(here)==null) return false;
                for (int y=map.GetRainMapHeightAt(x,z),n=0;n<40;n++,y--)
                {
                    var block=map.GetBlock(here.Set(x,y,z));
                    if (Resident.Watery(map.GetBlock(here,BlockLayersAccess.Fluid))) return true;
                    if (block.Id==0 || block.Replaceable>=6000 || block.BlockMaterial==EnumBlockMaterial.Leaves || Resident.Weed(block)) continue;
                    return block.BlockMaterial==EnumBlockMaterial.Wood && block.Code.Path.StartsWith("log-grown");
                }
                return false;
            }
            internal int? At(int x,int z)
            {
                here.Set(x,0,z);
                if (map.GetChunkAtBlockPos(here)==null) return null;
                int y=map.GetRainMapHeightAt(x,z); // With a BlockPos it would be the ground of the untouched world.
                for (int n=0;n<3;n++,y--)
                {
                    here.Set(x,y,z);
                    var block=map.GetBlock(here);
                    if (map.GetBlock(here,BlockLayersAccess.Fluid).Id!=0) return null;
                    if (block.Id==0 || block.Replaceable>=6000 || Resident.Weed(block)) continue;
                    // Saplings, torches and signs do not count as ground for the rain, and are in the way.
                    for (int up=1;up<3;up++) if (Resident.Built(map,here.Set(x,y+up,z))) return null;
                    return block.SideSolid[BlockFacing.UP.Index] && block.Code.Domain=="game" && (natural.Contains(block.Code.FirstCodePart()) || block.Code.Path=="packeddirt") ? y+1 : null;
                }
                return null;
            }
        }

        // Beside the game a packed chunk reads as air, and the game packs what nobody used for a while.
        void KeepLandOpen(Site centre,int reach=HomeReach+Settling.Far)
        {
            // They look a little further than they build, for water and trees.
            var steps=Enumerable.Range(-2,5).Select(n=>n*reach/2).ToArray();
            InSight(centre.Dimension,steps.SelectMany(x=>steps.Select(z=>new Cell(centre.X+x,centre.Y,centre.Z+z))));
        }

        // Each second. A place is only taken when it is still free.
        internal void WatchHomes()
        {
            if (homeThinking is not { } done) return;
            if (!done.Work.IsCompleted) { if (Read() is { } village) KeepLandOpen(village.Centre,Math.Max(HomeReach,village.Estate.Reach-4)+Settling.Far); return; }
            // They tell it when both are there.
            if (Read() is not { } v || Rights(v) is not IServerPlayer owner) return;
            bool lives=v.Active(done.Person,Hour)?.Terms.Duty=="builder";
            if (lives && Loaded(done.Person)==null) return;
            homeThinking=null;
            if (!lives) { Say(owner,"The builder who thought about a house does not work here any more. Ask somebody else for it."); return; }
            var builder=Loaded(done.Person);
            try
            {
                var thoughts=done.Work.GetAwaiter().GetResult();
                if (v.Buildings?.Any(b=>b.Person==done.Person && !b.Done && !b.Room && !(done.Asked && Later(b)))==true)
                {
                    if (done.Craft is { } late) sheltered.Remove(late.Name); // #694. They think of it again when that one stands.
                    if (done.Larger) nextLarger=0;
                    nextHouse=0;
                    Say(owner,$"{builder.GetName()}: I have another house to build now. Ask me again when it stands.");
                    return;
                }
                var old=done.Old==null ? null : v.Buildings?.FirstOrDefault(b=>b.Id==done.Old.Id && Extends(b,done.AddUse));
                if (done.Old!=null && old==null) return; // Somebody gave it up meanwhile.
                var stood=old==null ? null : Drawn(old).Space.Select(c=>(c.X,c.Z)).ToHashSet();
                foreach (var t in thoughts)
                    foreach (var (p,known,level,why) in t.Plots)
                    {
                        var order=known;
                        var house=new Building(Guid.NewGuid().ToString("N"),done.Craft?.Name ?? "home",done.Person,new(p.Corner.X,p.Corner.Y,p.Corner.Z,v.Centre.Dimension),p.Turn,new()) {Drawing=t.Drawing,Order=known,Ground=level,Land=done.Land,Asked=done.Asked && !Alone,Why=why?.Length>0 ? why : null,Pattern=t.Pattern,Unfurnished=t.Pattern!=null};
                        if (old!=null) house=house with {Id=old.Id,Plan=old.Plan,Used=old.Used,Was=old with {Order=null},Why=old.Why};
                        // The land may be meant for something else since they began to think, or somebody builds there now.
                        if (done.Zoned!=zoned && !Standing(house).Space.All(c=>stood?.Contains((c.X,c.Z))==true || Zoned.Fits(Zones.For(done.Craft?.Name),c.X,c.Z,false))) continue;
                        if (Hindrance(v,owner,Standing(house),ref order,old) is { } problem) { api.Logger.VerboseDebug("A house cannot stand at {0}: {1}",Location(Block(house.At)),problem); continue; }
                        if (old==null && house.Land) house=house with {Used=Footing(v,house).Concat(Masonry.Earthen(Standing(house))).GroupBy(u=>u.Key).ToDictionary(u=>u.Key,u=>u.First().Value)};
                        Store(v,v.Build(house));
                        if (old!=null) { Say(owner,$"{builder.GetName()}: I will add {t.Told} to {Called(v,old)}. Everybody can go on living there."); return; }
                        string like=house.Why!=null ? $" I like it there: {Settling.Told(house.Why)}." : "";
                        if (done.Craft is { } craft)
                        {
                            if (!Standing(house).Pieces.Any(piece=>piece.Role=="bed")) nextHouse=0; // #693. Shelters/barns/pens have no beds to wait on.
                            if (t.Pattern==null) Bring(craft); // #875. Otherwise see Furnish.
                            Say(owner,$"{builder.GetName()}: I will build {Sheltering(craft)} at {Location(Front(house,Standing(house)))}.{like}");
                            return;
                        }
                        Say(owner,$"{builder.GetName()}: I will build a house for {Count(done.People)} with {t.Told}, at {Location(Front(house,Standing(house)))}.{like}{(p.Roomy ? " There is free ground beside it for more rooms later." : "")}");
                        return;
                    }
                if (done.Zoned!=zoned) // What they have thought of has no place any more, or there is more land now. So they look again.
                {
                    if (done.Craft!=null) sheltered.Remove(done.Craft.Name);
                    if (done.Larger) nextLarger=0;
                    nextHouse=thoughts.Length==0 ? Hour+.25 : 0; // They found nothing before either. A player who builds all day must not keep them searching all day.
                    builder.Lacking("");
                    return;
                }
                // #690. Nobody looks for the same again soon, so nothing else has to wait for it.
                if (old!=null || done.Craft!=null || done.Larger) nextHouse=Hour;
                if (old!=null)
                {
                    if (done.AddNeedsBed) narrow[old.Id]=Hour;
                    if (CampTools.ClearsCooldownOnNoPlace(true,false,false)) nextHouse=0; // #690.
                    builder.Lacking("There is no room to add to "+Called(v,old));
                    Say(owner,$"{builder.GetName()}: I found no way to add a room to {Called(v,old)}. It takes free ground beside the house, without trees or water, and nothing in front of the wall where the doorway comes.");
                    return;
                }
                if (done.Craft!=null)
                {
                    sheltered[done.Craft.Name]=Math.Max(sheltered.GetValueOrDefault(done.Craft.Name),Hour+Day*2);
                    if (CampTools.ClearsCooldownOnNoPlace(false,true,false)) nextHouse=0; // #690.
                    builder.Lacking("There is no good place for "+Sheltering(done.Craft)+Full(Zones.For(done.Craft.Name)));
                    return;
                }
                if (done.Larger)
                {
                    NoGround=Hour;
                    nextLarger=Math.Max(nextLarger,Hour+Day*2);
                    if (CampTools.ClearsCooldownOnNoPlace(false,false,true)) nextHouse=0; // #690.
                }
                else noPlace=done.People;
                builder.Lacking("There is no good place for a house for "+Count(done.People)+Full(Zones.Homes));
                Say(owner,$"{builder.GetName()}: I found no good place for a house for {Count(done.People)}. I need room for it that is not too steep, without trees or water.");
            }
            catch (Exception e)
            {
                moduleBooks=null;
                api.Logger.Warning("Nobody could think of a house: {0}",e);
                Say(owner,$"{builder.GetName()}: I cannot think of a house now. Ask me again.");
            }
        }
    }
}
