using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #545. The hours that belong to them. The village looks what there is to do for whoever is free, the simulation knows which of it they would like, and
    // here they go and do it.
    internal sealed partial class Membership
    {
        const int Wander=40, Batch=8; // Blocks around the middle, and how many people are asked about at once.
        Task<Dictionary<string,string>> choosing;
        readonly HashSet<string> askedFun=new();
        readonly Dictionary<(string Who,string Code),(BlockPos At,Entity With)> chances=new();
        double nextFree, nextShore, nextTrees; BlockPos[] shore=Array.Empty<BlockPos>(), trees=Array.Empty<BlockPos>();

        internal void WatchFreeTime()
        {
            if (dayActive || Read() is not { } v) return;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && Ours(r) && r is not Child && !r.Guest).ToArray();
            // Work, a meal, a child, a danger or rain comes between.
            foreach (var p in people.Where(p=>p.Fun is not null && (!p.CanTend || p.Retired || !p.AtLeisure || p.Meal!=null || p.Tends!=null || p.Keeps!=null || Rains(p) && !p.IsUnderRoof()))) p.EndFun(false);
            if (choosing!=null)
            {
                if (!choosing.IsCompleted) return;
                if (choosing.IsCompletedSuccessfully)
                {
                    foreach (var (id,code) in choosing.Result) Begin(people,id,code);
                    // Nobody stands about: whoever wants nothing of all this sits down for a moment.
                    foreach (var p in people.Where(p=>askedFun.Contains(p.Read("identity")) && !choosing.Result.ContainsKey(p.Read("identity")) && Idle(p) && !Rains(p))) p.Fun=new(Fun.Rest,p.Pos.AsBlockPos,null,true);
                }
                else
                {
                    nextFree=Hour+1;
                    api.Logger.Warning("Nobody could say what they would like to do in their free time: {0}",choosing.Exception?.GetBaseException().Message);
                }
                choosing=null; chances.Clear(); askedFun.Clear();
                return;
            }
            if (!Society.Installed || Hour<nextFree && nextFree-Hour<=1) return;
            var free=people.Where(p=>Idle(p) && p.NextFun<=api.World.ElapsedMilliseconds).OrderBy(p=>p.NextFun).Take(Batch).ToArray();
            if (free.Length==0) return;
            if (!free.Any(Rains) && Kindle(v,free,people)) return;
            var asks=free.Select(p=>
            {
                string id=p.Read("identity"); var offers=new Dictionary<string,int>();
                askedFun.Add(id);
                foreach (var (code,at,with) in Chances(v,p,people))
                {
                    offers[code]=(int)Math.Sqrt(at.DistanceSqTo(p.Pos.X,p.Pos.Y,p.Pos.Z));
                    chances[(id,code)]=(at,with);
                }
                string did=p.HadFun; p.HadFun=null;
                p.NextFun=api.World.ElapsedMilliseconds+15000;
                return new FreePerson(id,Pastime.Likes(id,p.Nature.Traits.Select(t=>t.Code).ToArray(),p.Sheet?.Faith),offers,did);
            }).ToArray();
            string save=api.World.SavegameIdentifier; double hours=Hour*24/Day;
            choosing=Task.Run(()=>Society.PastimeClock.Choose(save,asks,hours));
        }

        static bool Idle(Resident p) => p.Fun==null && p.AtLeisure && p.CanTend && !p.Retired && p.Meal==null && p.Tends==null && p.Keeps==null;

        void Begin(Resident[] people,string id,string code)
        {
            if (people.FirstOrDefault(p=>p.Read("identity")==id) is not { } who || !Idle(who) || !chances.TryGetValue((id,code),out var chance)) return;
            if (Pastime.Pair(code))
            {
                // The other one has found something else in the meantime.
                if (chance.With is not Resident other || !Idle(other)) { who.NextFun=0; return; }
                who.Fun=new(code,chance.At,other,true);
                other.Fun=new(code,other.Pos.AsBlockPos,who,false);
                return;
            }
            // Two were asked at the same moment, and both were shown the same place.
            if (people.Any(o=>o!=who && o.Fun is { Leads: true } f && (chance.With!=null ? f.With==chance.With : f.At.Equals(chance.At))))
            {
                chance=Chances(Read(),who,people).Where(c=>c.Code==code).Select(c=>(c.At,c.With)).FirstOrDefault();
                if (chance.At==null) { who.NextFun=0; return; }
            }
            who.Fun=new(code,chance.At,chance.With,true);
        }

        // What somebody could do now, where that is, and with whom.
        IEnumerable<(string Code,BlockPos At,Entity With)> Chances(Register v,Resident who,Resident[] people)
        {
            var map=api.World.BlockAccessor; var middle=new BlockPos(v.Centre.X,v.Centre.Y,v.Centre.Z,v.Centre.Dimension);
            if (who.Pos.Dimension!=middle.dimension || Shunned(who.Pos.X,who.Pos.Z)) yield break;
            bool wet=Rains(who), dark=Watch.Dark(Hour%Day*24/Day);
            string id=who.Read("identity"), faith=who.Sheet?.Faith;
            // In the rain two people in one house still talk with each other.
            var pair=Families.With(id);
            if (people.Where(p=>p!=who && Idle(p) && p.Pos.SquareDistanceTo(who.Pos)<Wander*Wander && Math.Abs(p.Pos.Y-who.Pos.Y)<8 && (!wet || p.Pos.SquareDistanceTo(who.Pos)<64))
                .OrderByDescending(p=>pair?.Has(p.Read("identity"))==true).ThenByDescending(p=>faith is not (null or "none") && p.Sheet?.Faith==faith).ThenBy(p=>p.Pos.SquareDistanceTo(who.Pos)).FirstOrDefault() is { } friend)
            {
                if (who.NextTo(friend) is { } side) yield return ("talk",side,friend);
                if (!wet && !dark && Somewhere(middle,12,24) is { } there) yield return ("stroll",there,friend);
            }
            if (wet) yield break;
            if (Hearth(v) is { } fire)
            {
                if (Seat(fire,who,people,2,3) is { } seat) yield return ("fire",seat,null);
                if (people.Count(p=>p!=who && p.Fun is { Code: "fire" or "dance" })>0 && Seat(fire,who,people,3,4) is { } floor) yield return ("dance",floor,null);
            }
            if (!dark && Somewhere(middle,16,Wander) is { } far) yield return ("walk",far,null);
            if (Shores(v) is { Length: >0 } water && water.Where(p=>!Shunned(p.X,p.Z) && people.All(o=>o==who || o.Fun?.At.Equals(p)!=true)).OrderBy(p=>p.DistanceSqTo(who.Pos.X,who.Pos.Y,who.Pos.Z)).FirstOrDefault() is { } bank)
            {
                yield return ("view",bank,null);
                yield return ("stones",bank,null);
            }
            var around=api.World.GetEntitiesAround(middle.ToVec3d(),Wander,8,e=>e.Alive && (e is Child { Helpless: false, InBed: false } || e.Code.Domain=="kinandcraft" && e.Code.Path.StartsWith("tamewolf-",StringComparison.Ordinal)));
            if (around.OfType<Child>().Where(c=>Ours(c) && people.All(p=>p.Fun?.With!=c)).OrderBy(c=>c.Pos.SquareDistanceTo(who.Pos)).FirstOrDefault() is { } child) yield return ("child",child.Pos.AsBlockPos,child);
            if (around.Where(e=>e is not Resident && people.All(p=>p.Fun?.With!=e)).OrderBy(e=>e.Pos.SquareDistanceTo(who.Pos)).FirstOrDefault() is { } animal) yield return ("animal",animal.Pos.AsBlockPos,animal);
            if (!Pastime.Never("prayer",faith))
            {
                var spot=Pastime.Shrine(faith) switch
                {
                    "fire" => Hearth(v) is { } warm ? Seat(warm,who,people,2,3) : null,
                    "tree" => Trees(v).Where(p=>people.All(o=>o==who || o.Fun?.At.Equals(p)!=true)).OrderBy(p=>p.DistanceSqTo(who.Pos.X,who.Pos.Y,who.Pos.Z)).FirstOrDefault(),
                    _ => Somewhere(middle,10,18)
                };
                if (spot!=null) yield return ("prayer",spot,null);
            }
        }

        bool Rains(Resident who) => api.ModLoader.GetModSystem<WeatherSystemBase>()?.GetPrecipitation(who.Pos.XYZ)>.1f;

        // Dry ground some way off, but not too far from the village. Another one each time.
        internal BlockPos Somewhere(BlockPos from,int near,int wide)
        {
            if (Centre is not { } middle) return null;
            var map=api.World.BlockAccessor; var at=new BlockPos(middle.Dimension);
            for (int n=0;n<12;n++)
            {
                double turn=api.World.Rand.NextDouble()*Math.PI*2, off=near+api.World.Rand.NextDouble()*(wide-near);
                at.Set(from.X+(int)(Math.Cos(turn)*off),from.Y,from.Z+(int)(Math.Sin(turn)*off));
                if (Math.Pow(at.X-middle.X,2)+Math.Pow(at.Z-middle.Z,2)>Wander*Wander || map.GetChunkAtBlockPos(at)==null) continue;
                at.Y=map.GetTerrainMapheightAt(at)+1;
                if (Math.Abs(at.Y-middle.Y)<=6 && Resident.Footing(map,at) && !Shunned(at.X,at.Z) && !BuildingSite(at)) return at.Copy();
            }
            return null;
        }

        // The fire in their middle, while it burns.
        BlockPos Hearth(Register v)
        {
            var at=new BlockPos(v.Centre.Dimension);
            for (int y=-1;y<2;y++) for (int x=-1;x<2;x++) for (int z=-1;z<2;z++)
                if (api.World.BlockAccessor.GetBlockEntity(at.Set(v.Centre.X+x,v.Centre.Y+y,v.Centre.Z+z)) is BlockEntityFirepit { IsBurning: true }) return at.Copy();
            // A player puts the fire where they like, close to the middle and under the open sky.
            return Alone || !Runs ? null : Hearths(v).FirstOrDefault(p=>Campfire.Near(p,v.Centre) && api.World.BlockAccessor.GetRainMapHeightAt(p)<=p.Y && api.World.BlockAccessor.GetBlockEntity(p) is BlockEntityFirepit { IsBurning: true });
        }
        // A place in the ring around it that nobody has taken.
        BlockPos Seat(BlockPos fire,Resident who,Resident[] people,int near,int far)
        {
            var taken=people.Where(p=>p!=who).SelectMany(p=>new[] {p.Meal?.Seat is { } s ? Block(s) : null,p.Fun?.At}).Where(p=>p!=null).ToArray();
            return (from x in Enumerable.Range(-far,2*far+1) from z in Enumerable.Range(-far,2*far+1) let off=x*x+z*z where off>=near*near && off<=far*far+1
                    let at=Level(fire.AddCopy(x,0,z)) where at!=null && taken.All(t=>Math.Abs(t.X-at.X)+Math.Abs(t.Z-at.Z)>1)
                    orderby at.DistanceSqTo(who.Pos.X,who.Pos.Y,who.Pos.Z) select at).FirstOrDefault();
        }
        BlockPos Level(BlockPos at) => new[] {0,1,-1}.Select(y=>at.AddCopy(0,y,0)).FirstOrDefault(p=>Resident.Footing(api.World.BlockAccessor,p));

        // Where open water begins, close to the village.
        BlockPos[] Shores(Register v)
        {
            if (Hour<nextShore && nextShore-Hour<=Day) return shore;
            nextShore=Hour+Day/4;
            var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension); var found=new List<BlockPos>();
            for (int x=-Wander;x<=Wander;x+=3) for (int z=-Wander;z<=Wander;z+=3)
            {
                if (map.GetChunkAtBlockPos(at.Set(v.Centre.X+x,v.Centre.Y,v.Centre.Z+z))==null) continue;
                at.Y=map.GetRainMapHeightAt(at);
                if (Math.Abs(at.Y-v.Centre.Y)>8 || !Wet(at)) continue;
                foreach (var f in BlockFacing.HORIZONTALS)
                    for (int n=1;n<3;n++)
                    {
                        // Two more blocks of water on the other side, so that it is no puddle.
                        if (!Wet(at.AddCopy(f.Opposite)) || !Wet(at.AddCopy(f.Opposite,2)) || Level(at.AddCopy(f,n).Up()) is not { } dry) continue;
                        found.Add(dry); n=3;
                    }
            }
            bool Wet(BlockPos p) => map.GetBlock(p,BlockLayersAccess.Fluid) is { Id: >0 } b && b.IsLiquid() && b.LiquidCode is "water" or "saltwater";
            return shore=found.DistinctBy(p=>(p.X/4,p.Z/4)).Take(24).ToArray();
        }
        // Beside grown trees.
        BlockPos[] Trees(Register v)
        {
            if (Hour<nextTrees && nextTrees-Hour<=Day) return trees;
            nextTrees=Hour+Day/2;
            var found=new List<BlockPos>(); const int wide=28;
            api.World.BlockAccessor.WalkBlocks(new BlockPos(v.Centre.X-wide,v.Centre.Y-1,v.Centre.Z-wide,v.Centre.Dimension),new BlockPos(v.Centre.X+wide,v.Centre.Y+1,v.Centre.Z+wide,v.Centre.Dimension),(b,x,y,z)=>
            {
                if (found.Count<12 && b.Code?.Path.StartsWith("log-grown-",StringComparison.Ordinal)==true &&
                    BlockFacing.HORIZONTALS.Select(f=>Level(new BlockPos(x+f.Normali.X,y,z+f.Normali.Z,v.Centre.Dimension))).FirstOrDefault(p=>p!=null) is { } side) found.Add(side);
            });
            return trees=found.DistinctBy(p=>(p.X/4,p.Z/4)).ToArray();
        }
    }

    // What somebody is doing in their free time. Leads: the one of two who goes to the other.
    internal sealed record Fun(string Code,BlockPos At,Entity With,bool Leads)
    {
        internal const string Rest="rest"; // Not one of the pastimes. They sit down until they have another idea.
        internal double Lasts => Code==Rest ? .12 : Pastime.Lasts;
    }

    public partial class Resident
    {
        Fun fun; double funBegan; long funSince; int funTries;
        internal long NextFun { get; set; }
        internal string HadFun { get; set; } // What they did last, or "" when it came to nothing. The simulation has not heard of it yet.
        internal Fun Fun
        {
            get => fun;
            set
            {
                if (value!=null && ambientMoving && !Retired) StopAmbient(); // They were on a stroll.
                (fun,funBegan,funSince,funTries)=(value,-1,World.ElapsedMilliseconds,0);
            }
        }
        // In bed, or on the way there.
        internal bool Retired => InBed || ambientToBed;

        // The hours that are theirs. Whoever has no painted day has the two before bed, and a guard without one has a watch to keep.
        internal bool AtLeisure
        {
            get
            {
                double hour=World.Calendar.TotalHours, day=World.Calendar.HoursPerDay;
                return Day is { } set ? set.At(hour,day)==TimeFor.Leisure : !Guards && Rest.Night(hour,day,out _)<0 && Rest.Night(hour+Quiet,day,out _)>=0;
            }
        }

        internal void EndFun(bool happened)
        {
            if (fun is not { } f) return;
            // Half of it is enough to remember it.
            happened|=funBegan>=0 && (World.Calendar.TotalHours-funBegan)*24/World.Calendar.HoursPerDay>=f.Lasts/2;
            Fun=null;
            if (f.Code!=VillageSample.Fun.Rest) HadFun=happened ? f.Code : "";
            NextFun=World.ElapsedMilliseconds+1500;
            if (!Retired)
            {
                if (ambientMoving) StopAmbient();
                Write("ambient",""); Write("activity","");
            }
            if (f.With is Resident { fun: { } its } other && its.With==this) other.EndFun(happened);
        }

        // A place right beside somebody, to stand and talk.
        internal BlockPos NextTo(Resident who) => BlockFacing.HORIZONTALS.Select(f=>who.Pos.AsBlockPos.AddCopy(f)).Where(Footing).OrderBy(p=>p.DistanceSqTo(Pos.X,Pos.Y,Pos.Z)).FirstOrDefault();

        const int Way=90000; // ms that the way there takes at most.
        // True while they are on the way to it or at it.
        bool Enjoy(Membership authority,float dt)
        {
            if (fun is not { } f) return false;
            double hour=World.Calendar.TotalHours;
            var other=f.With as Resident;
            if (authority==null || f.With is { Alive: false } || Pastime.Pair(f.Code) && other?.fun?.With!=this || funBegan<0 && World.ElapsedMilliseconds-funSince>Way || authority.Shunned(Pos.X,Pos.Z)) { EndFun(false); return false; }
            if (funBegan>=0 && (hour-funBegan)*24/World.Calendar.HoursPerDay>=f.Lasts) { EndFun(true); return false; }
            if (ambientPause>0) { ambientPause=Math.Max(0,ambientPause-dt); return true; } // They have just arrived, or found no way.
            if (f.Code is "walk" or "stroll" && funBegan>=0) return Amble(f,other,authority,dt);
            // Whoever is visited waits for the other one.
            if (!f.Leads)
            {
                FacePoint(other.Pos.XYZ,dt);
                if (funBegan>=0) { Write("activity",Says(f)); Move(f); }
                else { Write("activity","Waiting for "+other.GetName()); Write("ambient",""); }
                return true;
            }
            bool there=f.Code==VillageSample.Fun.Rest || (f.With!=null ? Beside(f.With,f.Code is "talk" or "stroll" ? 1.9 : 2.2) : Near(new Site(f.At.X,f.At.Y,f.At.Z,f.At.dimension)));
            if (there)
            {
                if (ambientMoving) StopAmbient();
                if (funBegan<0) { funBegan=hour; if (other?.fun is not null && other.fun.With==this) other.funBegan=hour; }
                if (f.With is Child child) child.Await(this);
                if (f.Code=="stroll") fun=f with { At=Pos.AsBlockPos }; // Both of them set out from here.
                if (Faces(f,authority) is { } to) FacePoint(to,dt);
                Write("activity",Says(f));
                Move(f);
                return true;
            }
            if (++funTries>6 || ResolveWalkableTarget(f.With!=null ? f.With.Pos.AsBlockPos : f.At) is not { } spot || AmbientAtTarget(spot)) { EndFun(false); return false; }
            GoTo(spot,Going(f),authority);
            return true;
        }

        // A child that somebody comes to play with stays where it is.
        internal Child Playmate => fun?.With as Child;
        internal bool Playing => funBegan>=0 && fun?.With is Child;

        // From one place to the next, until the time is up. Two people have the same places and wait for each other there.
        bool Amble(Fun f,Resident other,Membership authority,float dt)
        {
            Write("activity",Says(f));
            var here=Pos.AsBlockPos;
            if (f.At!=null && funTries<3 && !Near(new Site(f.At.X,f.At.Y,f.At.Z,f.At.dimension)) && ResolveWalkableTarget(f.At) is { } goal && !AmbientAtTarget(goal))
            {
                funTries++;
                GoTo(goal,Says(f),authority);
                return true;
            }
            if (other!=null) FacePoint(other.Pos.XYZ,dt);
            if (!f.Leads || other?.ambientMoving==true) return true;
            if (authority.Somewhere(here,8,18) is not { } next) return true;
            (fun,funTries)=(f with { At=next },0);
            if (other?.fun is { } its) (other.fun,other.funTries)=(its with { At=BlockFacing.HORIZONTALS.Select(h=>next.AddCopy(h)).FirstOrDefault(Footing) ?? next },0);
            return true;
        }

        Vec3d Faces(Fun f,Membership authority) => f.With?.Pos.XYZ ?? (f.Code is "fire" or "dance" || f.Code=="prayer" && Pastime.Shrine(Sheet?.Faith)=="fire" ? authority.Centre is { } c ? new Vec3d(c.X+.5,c.Y,c.Z+.5) : null :
            f.Code is "view" or "stones" ? Water(f.At) : null);
        // The side where the water is.
        Vec3d Water(BlockPos at)
        {
            foreach (var face in BlockFacing.HORIZONTALS)
                for (int n=1;n<4;n++) for (int y=0;y>-3;y--)
                    if (World.BlockAccessor.GetBlock(at.AddCopy(face.Normali.X*n,y,face.Normali.Z*n),BlockLayersAccess.Fluid).IsLiquid()) return new Vec3d(at.X+.5+4*face.Normali.X,at.Y,at.Z+.5+4*face.Normali.Z);
            return null;
        }

        static string Going(Fun f) => f.Code switch
        {
            "fire" or "dance"=>"Going to the fire", "talk"=>"Going to see "+f.With.GetName(), "child"=>"Going to play with "+f.With.GetName(), "animal"=>"Going to the "+f.With.GetName().ToLowerInvariant(),
            "view" or "stones"=>"Going to the water", "stroll"=>"Going to see "+f.With.GetName(), _=>"Going for a walk"
        };
        string Says(Fun f) => f.Code switch
        {
            "fire"=>"Sitting by the fire", "talk"=>"Talking with "+f.With.GetName(), "walk"=>"Enjoying the walk", "stroll"=>"Going for a walk with "+f.With.GetName(), "rest"=>"Taking a rest", "dance"=>"Dancing by the fire", "stones"=>"Skipping stones on the water",
            "child"=>"Playing with "+f.With.GetName(), "animal"=>"Spending time with the "+f.With.GetName().ToLowerInvariant(), "view"=>"Looking out over the water",
            "prayer"=>"Having a quiet moment", _=>""
        };

        // A few movements in turn. They change every few seconds, for each person at another moment.
        void Move(Fun f)
        {
            var moves=f.Code switch
            {
                "fire"=>new[] {"balanced-sitfloor","balanced-sitfloor","balanced-clapsit"},
                "talk"=>new[] {"balanced-welcome","balanced-nod","balanced-idlescratchhead","balanced-laugh","balanced-idlelook","balanced-nod"},
                "dance"=>new[] {"balanced-dance","balanced-dance","balanced-clapup"},
                "stones"=>new[] {"balanced-stone-throw","balanced-watching"},
                "child"=>new[] {"balanced-clap","balanced-laugh","balanced-welcome"},
                "animal"=>new[] {"balanced-tinkering-floor","balanced-watching"},
                "stroll"=>new[] {"balanced-welcome","balanced-nod"},
                "walk"=>new[] {"balanced-watching","balanced-idlelook"},
                "view" or "prayer" or "rest"=>new[] {"balanced-sitfloor"},
                _=>new[] {""}
            };
            long now=(World.ElapsedMilliseconds+EntityId*1700)/(f.Code=="stones" ? 3500 : 7000);
            string move=moves[(int)(now%moves.Length)];
            if (Read("ambient")!=move) Write("ambient",move);
        }
    }
}
