using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #276. People walk up to a village and look for a home. They stroll about until somebody hires them, or go on after some days.
    internal sealed partial class Membership
    {
        string ArrivalsKey => Kept("arrivals");
        const int InSightOf=128; // A player has to be this close to the middle.
        Arrivals arrivals;
        bool noWay; // The last one found no way to the middle.
        double nextCount; // The hour in which a camp counts its empty beds again.

        Arrivals Coming
        {
            get
            {
                if (arrivals!=null) return arrivals;
                try { if (save.GetData(ArrivalsKey) is { } raw) arrivals=JsonSerializer.Deserialize<Arrivals>(raw); }
                catch (Exception e) { api.Logger.Warning("Who came to the village cannot be read, so it begins anew: {0}",e.Message); }
                if (arrivals?.Waiting==null || arrivals.Waiting.Any(g=>string.IsNullOrEmpty(g?.Person)) || !double.IsFinite(arrivals.Next)) arrivals=Arrivals.Begin(Hour);
                return arrivals;
            }
            set
            {
                if (ReferenceEquals(value,arrivals)) return;
                save.StoreData(ArrivalsKey,JsonSerializer.SerializeToUtf8Bytes(value));
                arrivals=value;
            }
        }

        double Day => Math.Max(1.0,api.World.Calendar.HoursPerDay);
        Grant[] Members(Register v) => v.History.Where(g=>!g.Released && (g.AwaitingReceipt || Hour<g.Terms.Ends)).DistinctBy(g=>g.Terms.Person).ToArray();

        // Who lives here and who waits, and the same for the whole world.
        internal int Folk => Read() is { } v ? Members(v).Length+Coming.Waiting.Length : 0;
        int Everybody => Villages.Of(api)?.People ?? Folk;
        internal bool Awaits(string id) => id!="" && Known()!=null && Coming.Waiting.Any(g=>g.Person==id);

        // Each second.
        internal void WatchArrivals()
        {
            if (Read() is not { } v || dayActive) return;
            var members=Members(v);
            var now=Coming;
            foreach (var guest in now.Waiting)
                if (members.Any(g=>g.Terms.Person==guest.Person)) now=now.Without(guest.Person,Hour,Day,members.Length);
            var here=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r.Read("came")!="" && Ours(r)).ToArray();
            // Whoever came by themselves and was sent away again waits as before, but not for long.
            foreach (var who in here)
                if (who.Read("identity") is var id && members.All(g=>g.Terms.Person!=id) && now.Waiting.All(g=>g.Person!=id))
                    // An agreement that only ran out, or that never began, sends nobody away. They wait like somebody who has just come.
                    now=now.Come(new(id,who.GetName(),Duties.Training(who.Read("trade")) ?? "",Hour,v.History.LastOrDefault(g=>g.Terms.Person==id) is { Released:true, AwaitingReceipt:false } last && Hour<last.Terms.Ends));
            Coming=now;
            foreach (var guest in now.Waiting.Where(g=>Arrivals.Leaves(g,Hour,Day)))
            {
                var who=here.FirstOrDefault(r=>r.Read("identity")==guest.Person);
                // Where their land is not loaded nobody can see them go. A day later they are gone all the same: that world was open without this mod.
                if (who==null) { if (Arrivals.Leaves(guest,Hour-Day,Day) && (!Alone || Somebody(v))) Coming=Coming.Without(guest.Person,Hour,Day,members.Length); }
                else if (!Alone && MayGo(who)) GoOn(v,who); // A camp takes everybody in.
            }
            // A camp that has lost its only builder or its only wood cutter does not wait for days (#330).
            bool lost=Alone && members.Length>0 && new[] {"builder","arborist"}.Any(d=>members.All(g=>g.Terms.Duty!=d) &&
                now.Waiting.All(g=>g.Duty!=d) && here.All(r=>Duties.Training(r.Read("trade"))!=d));
            if (lost && Coming.Next>Hour+Day/2) Coming=Coming with {Next=Hour+Day/2};
            if (Alone && !lost && members.Length>0 && Hour>=nextCount && Coming.Next>Arrivals.Within(Arrivals.Few,Day)+Hour && Rights(v) is { } host)
            {
                nextCount=Hour+.25;
                double soon=Hour+Arrivals.Within(FreeBeds(v,host)-Expected-members.Count(g=>!Indoors(g.Terms.Bed)),Day);
                if (Coming.Next>soon) Coming=Coming with {Next=soon};
            }
            if (Settings.Now.Newcomers && Coming.Due(Hour,Day,Everybody,Settings.Now.MostVillagers) && Somebody(v) && (!Alone || Rights(v) is { } self && FreeBed(v,self,false) is { } bed && (Indoors(bed) || lost) && Arrivals.Spare(FreeBeds(v,self),Expected,members.Count(g=>!Indoors(g.Terms.Bed)),lost)))
            {
                Coming=Coming with {Next=Hour+1}; // Whatever goes wrong is not tried again each second.
                // Whom a notice asks for comes because of it.
                Arrive(v,Arrivals.Lacks(members.Select(g=>g.Terms.Duty).Concat(Postings.Select(p=>p.Duty)),Alone));
            }
            WatchBoard(v);
        }

        // Somebody plays close enough to keep the land there.
        bool Somebody(Register v) => api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(v.Centre.X,v.Centre.Y,v.Centre.Z,v.Centre.Dimension))!=null &&
            api.World.AllOnlinePlayers.Any(p=>Founder.Here(p) && p.Entity is { Alive: true } e && e.Pos.Dimension==v.Centre.Dimension &&
                Math.Abs(e.Pos.X-v.Centre.X)<=InSightOf && Math.Abs(e.Pos.Z-v.Centre.Z)<=InSightOf);

        // Not out of a talk, an offer or a bed, and not before somebody's eyes.
        bool MayGo(Resident who) => !who.InTalk && who.MountedOn==null && !who.Assigned && !who.Settling && !who.HasDelivery &&
            !(pending is { } offer && ReferenceEquals(offer.Person,who) && Environment.TickCount64<offer.Offer.Deadline) &&
            api.World.AllOnlinePlayers.All(p=>p.Entity==null || p.Entity.Pos.Dimension!=who.Pos.Dimension || p.Entity.Pos.SquareDistanceTo(who.Pos)>24*24);

        void GoOn(Register v,Resident who)
        {
            string name=who.GetName();
            who.StopAmbient();
            who.Unname();
            api.World.DespawnEntity(who,new EntityDespawnData {Reason=EnumDespawnReason.Removed}); // Died() takes them off the list.
            api.Logger.Notification("Village: {0} found no home and went on.",name);
            Tell(v,$"{name} found no home in {v.Name} and went on.");
        }

        // Everybody with a rank who plays now.
        void Tell(Register v,string text)
        {
            foreach (var player in api.World.AllOnlinePlayers) if (HasRank(v,player)) Say(player,text);
        }

        Resident Arrive(Register v,string duty,string sex="",string id=null,Posting read=null)
        {
            var map=api.World.BlockAccessor;
            var middle=new Cell(v.Centre.X,v.Centre.Y,v.Centre.Z);
            int dimension=v.Centre.Dimension;
            var (meet,ways)=Resident.Around(map,middle,dimension);
            // Whoever comes because of a notice goes to the board.
            if (read!=null && Hanging is { } board)
                meet=ways.Keys.Where(c=>Math.Abs(c.X-board.X)<=4 && Math.Abs(c.Z-board.Z)<=4 && Math.Abs(c.Y-board.Y)<=2).OrderBy(c=>Math.Abs(c.X-board.X)+Math.Abs(c.Z-board.Z)+Math.Abs(c.Y-board.Y)).Append(meet).First();
            var at=new BlockPos(dimension); var rights=Rights(v); noWay=false;
            bool Fits(Cell c) => map.GetRainMapHeightAt(c.X,c.Z)<=c.Y && Free(at.Set(c.X,c.Y,c.Z),rights); // Snow lies where the feet are.
            var players=api.World.AllOnlinePlayers.Where(p=>p.Entity?.Pos.Dimension==dimension).Select(p=>((int)p.Entity.Pos.X,(int)p.Entity.Pos.Z)).ToArray();
            if (Arrivals.Edge(ways,Fits,players,(int)(Hour*60)) is not { } edge)
            {
                api.Logger.Notification("Nobody can come to {0}: there is no way to its middle at {1}.",v.Name,Location(new BlockPos(middle.X,middle.Y,middle.Z,dimension)));
                Coming=Coming with {Next=Hour+Day/4}; noWay=true;
                return null;
            }
            var who=Bring(Arrivals.Kind(duty,sex!="" ? sex : Posting.Sexes[api.World.Rand.Next(2)]),edge,meet,dimension,id); who.Practise(duty);
            who.Write("coming","1");
            Coming=Coming.Come(new(who.Read("identity"),who.GetName(),duty,Hour,Noticed:read!=null));
            string from=Arrivals.From(edge.X-meet.X,edge.Z-meet.Z);
            api.Logger.Notification("Village: {0} ({1}) comes to {2} from the {3}, {4} steps away.",who.GetName(),duty,v.Name,from,ways[edge]);
            if (read!=null) who.Write("notice",string.Join(",",read.Must.Prepend(read.Duty)) is { Length: >0 } text ? text : ",");
            string like=read is { Must.Length: >0 } ? " "+string.Join(", ",read.Must.Select(t=>Lang.Get("kinandcraft:trait-"+t)))+"." : "";
            Tell(v,read==null ? $"{who.GetName()}, {Duties.A(duty)}, comes to {v.Name} from the {from} and looks for a home. Talk to them to hire them. They need a bed." :
                $"{who.GetName()}, {Duties.A(duty)}, has read the notice of {v.Name} and comes from the {from}.{like} Talk to them to hire them. They need a bed.");
            return who;
        }

        // Somebody of this kind stands there, and the place where they meet others is over there.
        Resident Bring(string kind,Cell at,Cell meet,int dimension,string id=null)
        {
            var type=api.World.GetEntityType(new AssetLocation("kinandcraft","resident-"+kind));
            if (type==null || api.World.ClassRegistry.CreateEntity(type) is not Resident who) throw new InvalidOperationException("There is nobody of this kind.");
            who.Born=id;
            who.Pos.SetPos(at.X+.5,at.Y,at.Z+.5);
            who.Pos.Dimension=dimension;
            who.Pos.Yaw=(float)Math.Atan2(meet.X-at.X,meet.Z-at.Z);
            api.World.SpawnEntity(who);
            if (who.Read("identity")=="") throw new InvalidOperationException("The game did not take them.");
            who.Write("came",$"{meet.X},{meet.Y},{meet.Z}");
            return who;
        }

        static string Later(double hours) => hours<=1.5 ? "in about an hour" : $"in about {Math.Ceiling(hours-.5)} hours";

        // newcomer: who waits. newcomer on, newcomer off: whether anybody comes. newcomer call [trade]: an admin does not want to wait.
        string NewcomerCommand(IPlayer who,Register v,string[] words)
        {
            int people=Everybody;
            var waiting=Coming.Waiting.Where(g=>!LivesHere(g.Person)).ToArray(); // Whoever was hired a moment ago is still on the list.
            int wanted=Settings.Now.Newcomers && people<Settings.Now.MostVillagers ? Postings.Sum(p=>p.Count-(waiting.Any(g=>g.Person==p.Applicant) ? 1 : 0)) : 0;
            if (words.Length==1)
                return (waiting.Length>0 ? "Looking for a home in "+v.Name+": "+string.Join(", ",waiting.Select(g=>$"{g.Name} ({Duties.Role(g.Duty) ?? "no trade"})"))+"." :
                    !Settings.Now.Newcomers ? "Nobody comes by themselves on this server." :
                    Coming.Closed ? $"Nobody comes, because {v.Name} does not take anybody." :
                    people>=Settings.Now.MostVillagers ? $"Nobody comes, because this server allows no more than {(Settings.Now.MostVillagers==1 ? "one villager" : Settings.Now.MostVillagers+" villagers")}." :
                    "Nobody waits now. "+(noWay ? "Nobody found a way on foot to the middle of "+v.Name+". " : "")+"Somebody will come "+(Hour<Coming.Next ? Later(Coming.Next-Hour) :
                    !Arrivals.Light(Hour,Day) ? "in the morning" : !Somebody(v) ? $"when a player is within {InSightOf} blocks of the middle" : "soon")+".")+
                    (wanted<1 ? "" : Hanging==null ? " No hiring board stands here, so nobody reads the notices." : $" The hiring board looks for {(wanted==1 ? "one more" : wanted+" more")}.");
            if (words.Length==2 && words[1] is "on" or "off")
            {
                bool closed=words[1]=="off";
                Coming=Coming with {Closed=closed};
                return closed ? "Nobody new comes to "+v.Name+"." : "People can come to "+v.Name+" again.";
            }
            Require(words.Length is 2 or 3 && words[1]=="call","Use newcomer, newcomer on or newcomer off.");
            Require(who.HasPrivilege(Privilege.controlserver),"Only an admin of this server can call somebody.");
            Require(people<Settings.Now.MostVillagers,$"This server allows no more than {(Settings.Now.MostVillagers==1 ? "one villager" : Settings.Now.MostVillagers+" villagers")}.");
            string duty=words.Length==3 ? words[2] : Arrivals.Lacks(Members(v).Select(g=>g.Terms.Duty).Concat(Coming.Waiting.Select(g=>g.Duty)));
            Require(Arrivals.Works(duty),"Choose builder, arborist, cook, guard, breeder, farmer, potter, smith, baker, butcher or glass.");
            // Whoever does not say a trade means the next one that the board looks for.
            var guest=words.Length==2 && Hanging!=null && Postings.FirstOrDefault(p=>p.Applicant==null) is { } notice ? Answers(v,notice) : Arrive(v,duty);
            Require(guest!=null,"There is no way to the middle of "+v.Name+".");
            return $"{guest.GetName()} is on the way.";
        }
    }

    public partial class Resident
    {
        // The middle of the village where somebody can stand, and how far every place around it is on foot. Doors are not on the way.
        internal static (Cell Middle,Dictionary<Cell,int> Ways) Around(IBlockAccessor map,Cell middle,int dimension,int reach=44,IReadOnlySet<Cell> gates=null)
        {
            const int aside=8, room=150;
            // Their own gate is on the way, also while it is shut. Otherwise everything outside of a finished wall is out of reach. (#873)
            var fill=FillOf(map,dimension);
            var ground=gates is { Count: >0 } ? new Ground(c=>gates.Contains(c) ? new(true,float.NaN) : fill(c)) : GroundOf(map,dimension);
            int most=Math.Max(20000,(2*reach+1)*(2*reach+1)*3/2);
            var links=new List<Ways.Link>(4);
            IEnumerable<Ways.Link> Links(Cell c)
            {
                links.Clear();
                float level=ground.Feet(c);
                foreach (var side in BlockFacing.HORIZONTALS)
                    if (Math.Abs(c.X+side.Normali.X-middle.X)<=reach && Math.Abs(c.Z+side.Normali.Z-middle.Z)<=reach &&
                        ground.Step(c,level,side.Normali.X,side.Normali.Z) is { } next && Math.Abs(next.Y-middle.Y)<=20) links.Add(new(next));
                return links;
            }
            // Somebody may have built there since. The roof of a house and a closed yard are not where people meet.
            var best=(Middle:middle,Ways:new Dictionary<Cell,int>());
            var seen=new HashSet<Cell>();
            foreach (var c in from x in Enumerable.Range(-aside,2*aside+1) from z in Enumerable.Range(-aside,2*aside+1) from y in Enumerable.Range(-6,13)
                              orderby x*x+z*z+4*y*y,y,x,z select new Cell(middle.X+x,middle.Y+y,middle.Z+z))
            {
                if (seen.Contains(c) || !ground.Clear(c)) continue;
                var ways=new Ways(c,Links,most).Everywhere();
                seen.UnionWith(ways.Keys);
                if (ways.Count>best.Ways.Count) best=(c,ways);
                if (ways.Count>=room) break;
            }
            return (best.Middle,best.Ways.Where(w=>ground.Clear(w.Key)).ToDictionary(w=>w.Key,w=>w.Value));
        }

        // Whether they came by themselves and do not live here yet.
        internal bool Guest => Read("came")!="" && Read("job") is "" or "done" && OurVillage?.Lodging(this)==null;
        BlockPos Meeting => Read("came").Split(',') is { Length: 3 } at && int.TryParse(at[0],out int x) && int.TryParse(at[1],out int y) && int.TryParse(at[2],out int z) ? new BlockPos(x,y,z,Pos.Dimension) : null;

        // Where somebody goes who has just come, or who finds nothing to look at.
        BlockPos Toward(bool coming,bool stay)
        {
            if (Meeting is not { } meet) return null;
            if (coming && Pos.SquareDistanceTo(meet.X+.5,meet.Y,meet.Z+.5)>16) return Beside(meet,3);
            Write("coming","");
            return stay || World.Rand.Next(3)>0 ? null : Beside(meet,8);
        }

        // Somewhere within so many blocks.
        BlockPos Beside(BlockPos place,int most)
        {
            for (int n=0;n<8;n++)
            {
                var spot=place.AddCopy(World.Rand.Next(-most,most+1),0,World.Rand.Next(-most,most+1));
                for (int up=0;up<=4;up++)
                    foreach (int y in up==0 ? new[] {0} : new[] {up,-up})
                        if (Footing(spot.AddCopy(0,y,0))) return spot.AddCopy(0,y,0);
            }
            return null;
        }
    }
}
