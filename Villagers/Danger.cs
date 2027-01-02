using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #289. Villagers run from what is dangerous. The village looks once for everybody.
    internal static class Danger
    {
        internal const int Sight=12, Calm=20; // From where they run, and from where they feel safe again.
        // #356. A bear goes after people from 16 blocks, and runs twice as fast as they do. Beside a closed room there is time enough
        // at 12 blocks. The farther away the next one is, the earlier they run, so that it does not get to see them.
        internal const int Farthest=28;
        const int Ahead=4, Doorstep=4;
        // #374. One that sleeps soundly does not wake up for them.
        internal static double Sees(Entity foe,double fromRoom) => Hunt.Sleeps(foe) ? Sight : Math.Clamp(Sight+2*(fromRoom-Doorstep),Sight,Math.Clamp(Hunt.Range(foe)+Ahead,Sight,Farthest));
        // #380. A house can be close by, with its door on the other side and something in front of it. Whether that is about to be on the
        // rest of the way before them. Whoever is nearly there themself goes on.
        internal static bool Cuts(IReadOnlyList<Cell> way,Vec3d me,Vec3d foe) => Ways.Cuts(way,(me.X,me.Y,me.Z),(foe.X,foe.Y,foe.Z),Doorstep);
        // #387. How many blocks of the way are left.
        internal static double Left(IReadOnlyList<Cell> way,Vec3d me) => Ways.Left(way,(me.X,me.Y,me.Z));
        internal const int Dash=8;
        internal const int Beneath=5; // Whatever is deeper than this under the ground is in a cave, and nobody up here notices.
        internal static bool Cave(IBlockAccessor map,BlockPos p) => p.Y<map.GetTerrainMapheightAt(p)-Beneath;
        // #705. The same for a hole that is open above. There the height of the land is that of its floor, so they look at the land around it.
        static readonly (int X,int Z)[] around={(8,0),(6,6),(0,8),(-6,6),(-8,0),(-6,-6),(0,-8),(6,-6)};
        internal static bool Hole(IBlockAccessor map,BlockPos p) => Cave(map,p) || p.Y<Land(map,p)-Beneath;
        // How high the land around it is.
        internal static int Land(IBlockAccessor map,BlockPos p) => around.Select(o=>map.GetTerrainMapheightAt(p.AddCopy(o.X,0,o.Z))).OrderBy(h=>h).ElementAt(around.Length/2-1);
        static (ICoreAPI Api,TagSetFast Machine,TagSetFast Beast,TagSetFast Grown) known; // The numbers of the marks differ in each world.

        // The game marks its creatures: those of the rust world, mechanical ones, and wild animals that attack. The young of
        // these do not. A mod that marks its own creatures in the same way needs nothing else. From the second generation on
        // the game counts an animal as used to people.
        internal static bool Of(Entity e) => e is EntityAgent && e is not (EntityPlayer or Resident) && e.Alive && Kind(e.Api,e.Properties) && e.WatchedAttributes.GetInt("generation")<2 && (!Raised(e) || Hunt.AfterPeople(e));
        // #914. A wolf that a player raises or has raised by hand. SledWerks notes that on it, and it stays one of generation 0.
        internal static bool Raised(Entity e) => e.WatchedAttributes.GetInt("sledwerksMeals")>0 || e.WatchedAttributes.GetBool("sledwerksTrusts");
        internal static bool Kind(ICoreAPI api,EntityProperties kind)
        {
            if (kind.Code.Path.Contains("hacked",StringComparison.Ordinal)) return false;
            if (known.Api!=api) known=(api,Tags(api,"rust-creature","mechanical"),Tags(api,"ferocious"),Tags(api,"adult"));
            return kind.Tags.Overlaps(known.Machine) || kind.Tags.Overlaps(known.Beast) && kind.Tags.Overlaps(known.Grown);
        }
        static TagSetFast Tags(ICoreAPI api,params string[] names) { api.EntityTagRegistry.TryCreateTagSetAndLogIssues(out var set,names.AsSpan()); return set; }

        // #291. From about an hour before a temporal storm until it is over. The game knows days ahead when it comes.
        internal static bool Storm(ICoreAPI api) => api.ModLoader.GetModSystem<SystemTemporalStability>()?.StormData is { } data && Enabled(api) &&
            (data.nowStormActive || data.nextStormTotalDays-api.World.Calendar.TotalDays is > -.01 and < Before);
        const double Before=.045; // Days.
        internal static bool Storms(ICoreAPI api) => api.ModLoader.GetModSystem<SystemTemporalStability>()?.StormData is { nowStormActive: true } && Enabled(api);
        // Whether people will have to go inside for one within so many hours.
        internal static bool Due(ICoreAPI api,double hours) => Storm(api) || api.ModLoader.GetModSystem<SystemTemporalStability>()?.StormData is { } data && Enabled(api) &&
            data.nextStormTotalDays-api.World.Calendar.TotalDays is > 0 and var days && days<Before+hours/api.World.Calendar.HoursPerDay;
        static bool Enabled(ICoreAPI api) => api.World.Config.GetBool("temporalStability",true) && api.World.Config.GetString("temporalStorms") is not "off";

        // #356. A bear sleeps for up to a quarter of an hour in one place, and goes after people as soon as one comes near. So it counts
        // only as penned in when it cannot get farther than a few steps. Nothing of this kind opens a door. A shut door leaves room to
        // stand beside its leaf, and nobody can tell then on which side of it something stands.
        const int Roomy=120, Falls=6;
        internal static bool? Shut(Entity foe)
        {
            if (foe.Properties.CanClimbAnywhere || foe.Properties.Habitat!=EnumHabitat.Land) return false;
            var from=foe.Pos.AsBlockPos;
            return Resident.FillOf(foe.World.BlockAccessor,from.dimension)(new(from.X,from.Y,from.Z)).Free || Resident.FillOf(foe.World.BlockAccessor,from.dimension)(new(from.X,from.Y+1,from.Z)).Free ? Room(foe.World,from,foe.CollisionBox.Y2,Roomy)!=null : null;
        }

        // Everywhere that something of this height gets to from there, or null when that is more than so many blocks.
        // Fenced: a gate counts as shut.
        internal static HashSet<Cell> Room(IWorldAccessor world,BlockPos from,float tall,int most,bool fenced=false)
        {
            var fill=Resident.FillOf(world.BlockAccessor,from.dimension);
            bool Room(Cell c) => !(fenced && Resident.Leaf.IsGate(world.BlockAccessor.GetBlock(new BlockPos(c.X,c.Y,c.Z,from.dimension)))) && (fill(c).Free || BlockBehaviorDoor.getDoorAt(world,new BlockPos(c.X,c.Y,c.Z,from.dimension))?.Opened==true);
            bool Fits(Cell c) => Room(c) && (tall<=1 || Room(c with {Y=c.Y+1}));
            var start=new Cell(from.X,from.Y,from.Z);
            if (!Room(start)) start=start with {Y=start.Y+1}; // On a slab.
            if (!Room(start)) return null;
            var seen=new HashSet<Cell> {start};
            var next=new Queue<Cell>(seen);
            while (next.TryDequeue(out var c))
                foreach (var (dx,dz) in new[] {(1,0),(-1,0),(0,1),(0,-1)})
                {
                    var to=new Cell(c.X+dx,c.Y,c.Z+dz);
                    if (!Fits(to))
                    {
                        if (float.IsNaN(fill(to).Top) || !Room(c with {Y=c.Y+(tall<=1 ? 1 : 2)}) || !Fits(to with {Y=to.Y+1})) continue;
                        to=to with {Y=to.Y+1};
                    }
                    for (int n=0;n<Falls && Room(to with {Y=to.Y-1});n++) to=to with {Y=to.Y-1};
                    if (seen.Add(to)) next.Enqueue(to);
                    if (seen.Count>most) return null;
                }
            return seen;
        }

        // #358. The animal runs that way, when the game knows how it does. In the game it runs from somebody. When they are farther away
        // than it notices anybody, the game mixes up north and south, and it runs to them (#359). So it runs from something close by that
        // nobody sees.
        internal static bool Startle(Entity beast,double x,double z)
        {
            var mind=beast.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
            var (old,now)=(mind?.GetTask<AiTaskFleeEntity>(),mind?.GetTask<AiTaskFleeEntityR>());
            if (old==null && now==null) return false;
            double far=Math.Max(.01,Math.Sqrt(x*x+z*z));
            var fright=frights.GetValue(beast,_=>new Fright());
            fright.Pos.SetFrom(beast.Pos);
            fright.Pos.X-=x/far*2;
            fright.Pos.Z-=z/far*2;
            // While it runs it only turns, because it keeps an eye on that place. Asked once more it would run again at the end, from a
            // place that is far behind it by then.
            if (mind.IsTaskActive<AiTaskFleeEntity>() || mind.IsTaskActive<AiTaskFleeEntityR>()) return true;
            old?.InstaFleeFrom(fright);
            now?.InstaFleeFrom(fright);
            return true;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Entity,Fright> frights=new();
        sealed class Fright : Entity
        {
            internal Fright() : base(0) => (CollisionBox,SelectionBox)=(new(-.1f,0,-.1f,.1f,.2f,.1f),new(-.1f,0,-.1f,.1f,.2f,.1f));
        }
        // Wild animals can be driven away. Nothing of the rust world minds a noise.
        internal static bool Shy(Entity e) => known.Api==e.Api && e.Properties.Tags.Overlaps(known.Beast);

        internal static string Named(Entity what) => what.GetName() is { Length: >0 } name ? what is EntityPlayer ? name : "a "+name.Split(" (")[0].ToLowerInvariant() : "something dangerous";
        // On a hill or in a valley it sees them too (#359). Then neither of them is under the ground.
        const int Level=8, Slope=20;
        internal static double Off(Entity what,Vec3d at)
        {
            double up=Math.Abs(what.Pos.Y-at.Y), flat=Math.Pow(what.Pos.X-at.X,2)+Math.Pow(what.Pos.Z-at.Z,2);
            if (up>Slope) return double.MaxValue;
            var map=what.World.BlockAccessor; double ground=map.GetTerrainMapheightAt(what.Pos.AsBlockPos)-Beneath;
            if (what.Pos.Y<Math.Min(at.Y-Beneath,ground)) return double.MaxValue;
            if (up<=Level) return Math.Sqrt(flat);
            return what.Pos.Y<ground || at.Y<map.GetTerrainMapheightAt(at.AsBlockPos)-Beneath ? double.MaxValue : Math.Sqrt(flat+up*up);
        }
    }

    // #290. Whoever goes after players goes after villagers too. The game keeps for each kind of creature whom it attacks, seeks and
    // throws at. This adds villagers to it before the first creature is there, for the kinds that villagers run from. Traders, sheep
    // and all others stay as they are.
    internal static class Hunt
    {
        static readonly string[] hunts={"meleeattack","seekentity","throwatentity","shootatentity","turretmode","stayinrange"};
        internal static int Begin(ICoreAPI api)
        {
            int kinds=0;
            chases.Clear(); shots.Clear();
            if (api.World.Config.GetString("creatureHostility") is "passive" or "off") return 0; // Then nobody is hunted in this world.
            foreach (var kind in api.World.EntityTypes.Where(k=>k.Code!=null && Danger.Kind(api,k)))
            {
                bool any=false;
                foreach (var part in kind.Server?.BehaviorsAsJsonObj ?? Array.Empty<JsonObject>())
                {
                    if (part?["code"].AsString()!="taskai" || part["aitasks"].Token is not JArray tasks) continue;
                    foreach (var task in tasks.OfType<JObject>())
                    {
                        if (!hunts.Contains((string)task["code"])) continue;
                        if (task["entityCodes"] is null) task["entityCodes"]=new JArray("player"); // What the game takes when nothing is said.
                        if (task["entityCodes"] is not JArray whom || whom.All(w=>(string)w!="player") || whom.Any(w=>(string)w==Villagers)) continue;
                        whom.Add(Villagers);
                        any=true;
                        if ((string)task["code"] is "turretmode" or "shootatentity" or "throwatentity") shots[kind.Code]=Math.Max(shots.GetValueOrDefault(kind.Code),(float?)task["firingRangeMax"] ?? (float?)task["maxDist"] ?? 15);
                        if ((string)task["code"]!="seekentity" || task["whenInEmotionState"]!=null) continue;
                        if (!chases.TryGetValue(kind.Code,out var c)) c=new(0,0,-999,0,0);
                        float range=(float?)task["seekingRange"] ?? 25;
                        chases[kind.Code]=new(Math.Max(c.Range,range),Math.Max(c.Cold,Math.Max(range,(float?)task["belowTempSeekingRange"] ?? 0)),
                            Math.Max(c.Below,(float?)task["belowTempThreshold"] ?? -999),Math.Max(c.Speed,(float?)task["movespeed"] ?? .02f),Math.Max(c.Eager,(float?)task["priority"] ?? 0));
                    }
                }
                if (any) kinds++;
            }
            return kinds;
        }
        const string Villagers="resident-*";

        // From how far each kind goes after somebody, also when it is cold, and how fast. People run away from whatever is slower.
        // They run about four blocks a second. A creature with this speed does too.
        const float Running=.034f;
        readonly record struct Chase(float Range,float Cold,float Below,float Speed,float Eager);
        static readonly Dictionary<AssetLocation,Chase> chases=new();
        // #933. From how far it shoots or throws. A bowtorn hits somebody at 29 blocks.
        static readonly Dictionary<AssetLocation,float> shots=new();
        internal static double Shoots(Entity foe) => shots.GetValueOrDefault(foe.Code);
        // The weather is asked for every few seconds only, because people look at hundreds of places for something to gather.
        static readonly Dictionary<long,(double Range,long Until)> ranges=new();
        internal static double Range(Entity foe)
        {
            long now=foe.World.ElapsedMilliseconds;
            if (ranges.TryGetValue(foe.EntityId,out var one) && now<one.Until && one.Until-now<=Lasts) return one.Range;
            if (ranges.Count>200) ranges.Clear();
            double range=Now(foe);
            ranges[foe.EntityId]=(range,now+Lasts);
            return range;
        }
        const int Lasts=5000;
        // #374. A wolf sleeps for up to 13 minutes. Whoever walks by does not wake it, only a player, a blow or their shouts. A bear gets
        // up for anybody.
        internal static bool Sleeps(Entity foe) => foe.AnimManager?.IsAnimationActive("sleep")==true && chases.TryGetValue(foe.Code,out var c) &&
            foe.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager?.ActiveTasksBySlot?[0] is { } rests && rests.PriorityForCancel>=c.Eager;
        internal static bool Faster(Entity foe) => chases.TryGetValue(foe.Code,out var c) && c.Speed>Running;
        // Whether it goes for them right now, and not for somebody else or for nobody.
        internal static bool After(Entity foe,Entity whom) => Prey(foe).Any(e=>ReferenceEquals(e,whom));
        internal static bool AfterPeople(Entity foe) => Prey(foe).Any(e=>e is Resident);
        // #933. It sees somebody and is about to shoot. While it only follows them it keeps them in mind also behind a wall, and for ever.
        internal static bool Aims(Entity foe) => (foe.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager?.ActiveTasksBySlot ?? Array.Empty<IAiTask>())
            .Any(t=>t is AiTaskTurretMode or AiTaskThrowAtEntity && ((AiTaskBaseTargetable)t).TargetEntity is Resident || t is AiTaskTurretModeR or AiTaskShootAtEntityR && ((AiTaskBaseTargetableR)t).TargetEntity is Resident);
        static IEnumerable<Entity> Prey(Entity foe) => (foe.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager?.ActiveTasksBySlot ?? Array.Empty<IAiTask>())
            .Where(t=>t is not (AiTaskFleeEntity or AiTaskFleeEntityR)).Select(t=>(t as AiTaskBaseTargetable)?.TargetEntity ?? (t as AiTaskBaseTargetableR)?.TargetEntity).Where(e=>e!=null);
        static double Now(Entity foe) => !chases.TryGetValue(foe.Code,out var c) || c.Speed<=Running ? 0 :
            c.Below>-99 && foe.World.BlockAccessor.GetClimateAt(foe.Pos.AsBlockPos,EnumGetClimateMode.NowValues)?.Temperature<=c.Below ? c.Cold : c.Range;
    }

    internal sealed partial class Membership
    {
        const int Every=2000, Quiet=120000; // ms that count as one look for how long they are afraid, and without anything before the next alarm is news.
        const int Looks=1000, Soon=500; // ms between two looks, and while something dangerous is about. A wolf runs ten blocks in two seconds.
        long lookedOut, alarmed=long.MinValue/2; bool about;
        // Where each of them is, and since when. Something that has stayed in one place for a minute and cannot walk away is penned in,
        // in a pit or behind a wall. People go on with their work then, and only keep away from it a little.
        const int Moves=6, Resting=60000, Beside=4, Rests=5000;
        readonly Dictionary<long,(Vec3d At,long Since,long Seen,bool Shut)> stays=new();
        bool Penned(Entity foe,long now)
        {
            if (!stays.TryGetValue(foe.EntityId,out var one) || one.At.DistanceTo(foe.Pos.XYZ)>Moves) one=(foe.Pos.XYZ,now,long.MinValue/2,false);
            if (now-one.Since>Resting && now-one.Seen>Rests) one=(one.At,one.Since,now,Danger.Shut(foe) ?? one.Shut);
            stays[foe.EntityId]=one;
            return one.Shut;
        }

        // #324. What somebody ran from. For some minutes nobody goes near it for stones or wood, wherever it walks. Once it is dead or
        // far away the place is as good as before.
        const int Shuns=300000;
        readonly Dictionary<long,(Entity Who,long Until)> scares=new();
        internal void Scare(Entity by)
        {
            long now=api.World.ElapsedMilliseconds;
            foreach (long old in scares.Where(s=>s.Value.Until<now || !s.Value.Who.Alive).Select(s=>s.Key).ToArray()) scares.Remove(old);
            scares[by.EntityId]=(by,now+Shuns);

            foreach (long old in drove.Where(d=>!d.Value.Who.Alive || Hour-d.Value.Hours[^1]>=Day).Select(d=>d.Key).ToArray()) drove.Remove(old);
            if (by is EntityPlayer) return;
            // The others of a pack count like the one that they ran from. They take turns.
            foreach (var one in api.World.GetEntitiesAround(by.Pos.XYZ,Watch.Meets,Watch.Meets/2,e=>Danger.Of(e) && e.Code.FirstCodePart()==by.Code.FirstCodePart()).Append(by).DistinctBy(e=>e.EntityId))
            {
                var hours=drove.TryGetValue(one.EntityId,out var before) ? before.Hours : new List<double>();
                hours.RemoveAll(h=>Hour-h>=Day);
                // Two who run from it at the same moment are one time.
                if (hours.Count==0 || Hour-hours[^1]>Day/96) hours.Add(Hour);
                drove[one.EntityId]=(one,hours);
            }
        }
        // #933. What has hit one of them from afar reaches the others too. They stay away from as far as it shoots, for some minutes after the last hit and for as long as it takes aim at somebody.
        readonly Dictionary<long,long> shooters=new(); // Until when.
        internal void Shot(Entity by) { if (Hunt.Shoots(by)>0) shooters[by.EntityId]=api.World.ElapsedMilliseconds+Shuns; }
        internal double Reach(Entity foe) => shooters.TryGetValue(foe.EntityId,out long until) && api.World.ElapsedMilliseconds<until ? Hunt.Shoots(foe)+1 : 0;
        internal bool UnderFire(Vec3d from,BlockPos to) => roams.Any(f=>f.Alive && Reach(f) is >0 and var reach && Course.Nears((from.X,from.Z),(to.X+.5,to.Z+.5),(f.Pos.X,f.Pos.Z),reach) && Danger.Off(f,from)<double.MaxValue);
        // #505. An animal that lives where they have to go drives them from their work again and again.
        readonly Dictionary<long,(Entity Who,List<double> Hours)> drove=new();
        bool Nuisance(Entity by) => drove.TryGetValue(by.EntityId,out var d) && d.Hours.Count(h=>Hour-h<Day)>=Watch.Often;
        // Whether guards go out to it now.
        internal bool Hunts(Entity foe) => foe.Alive && Nuisance(foe) && !Watch.Dark(Hour%Day*24/Day) && !Danger.Storm(api) && Within(foe.Pos.AsBlockPos,Watch.Out);
        internal bool Haunted(double x,double z) => drove.Values.Any(d=>d.Who.Alive && Nuisance(d.Who) && (api.World.GetEntityById(d.Who.EntityId) ?? d.Who).Pos is var p &&
            Math.Pow(p.X-x,2)+Math.Pow(p.Z-z,2)<Watch.Lair*Watch.Lair);
        internal bool Haunts => drove.Values.Any(d=>d.Who.Alive && Nuisance(d.Who));
        // #356. The same for what the village sees now, before anybody had to run. Nobody goes where they would turn round at once.
        internal bool Shunned(double x,double z)
        {
            const int calm=Danger.Calm-Danger.Sight;
            double room=-1; Vec3d there=null;
            // What costs more is only looked at when something is close enough for it to matter.
            bool Near(Entity f,bool high)
            {
                double off=Math.Sqrt(Math.Pow(f.Pos.X-x,2)+Math.Pow(f.Pos.Z-z,2));
                double reach=Reach(f);
                if (!f.Alive || off>=Math.Max(Danger.Farthest,reach)+calm) return false;
                if (off>=Danger.Calm && off>=reach+calm)
                {
                    if (room<0) room=FromRoom(x,z);
                    if (off>=Danger.Sees(f,room)+calm) return false;
                }
                if (!high) return true;
                there??=new Vec3d(x,api.World.BlockAccessor.GetTerrainMapheightAt(new BlockPos((int)x,0,(int)z,0)),z);
                return Danger.Off(f,there)<double.MaxValue;
            }
            foreach (var f in roams) if (Near(f,true)) return true;
            foreach (var s in scares.Values) if (s.Until>api.World.ElapsedMilliseconds && Near(s.Who,false) && api.World.GetEntityById(s.Who.EntityId)!=null) return true;
            return false;
        }
        Entity[] roams=Array.Empty<Entity>(); // What is about, and not penned in.
        (int X,int Z)[] rooms=Array.Empty<(int,int)>(); long roomsSeen=long.MinValue/2; // Every place in a closed room.
        internal Site Middle => Read()?.Centre;
        internal bool Roofed => rooms.Length>0;
        internal double FromRoom(double x,double z) => rooms.Length==0 ? double.MaxValue/4 : Math.Sqrt(rooms.Min(r=>Math.Pow(r.X+.5-x,2)+Math.Pow(r.Z+.5-z,2)));

        internal void WatchDanger()
        {
            long now=api.World.ElapsedMilliseconds;
            if (now-lookedOut<(about ? Soon : Looks)) return;
            lookedOut=now;
            about=false;
            roams=Array.Empty<Entity>();
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r.State==EnumEntityState.Active && Ours(r)).ToArray();
            if (people.Length==0 || Read() is not { } v) return;
            if (Danger.Storm(api)) foreach (var person in people) if (!person.InBed && !(person.Pours && !Danger.Storms(api))) person.Shelter(3*Every);
            ShareTheNight(people);
            LeadPack(people);
            var middle=new Vec3d(v.Centre.X+.5,v.Centre.Y,v.Centre.Z+.5);
            var foes=api.World.GetEntitiesAround(middle,v.Estate.Reach+(Haunts ? Watch.Out : Danger.Calm+Danger.Farthest),48,Danger.Of);
            foreach (long gone in stays.Keys.Except(foes.Select(f=>f.EntityId)).ToArray()) stays.Remove(gone);
            foreach (long past in shooters.Where(s=>s.Value<now).Select(s=>s.Key).ToArray()) shooters.Remove(past);
            foreach (var foe in foes.Where(f=>Reach(f)>0 && Hunt.Aims(f))) Shot(foe);
            var enemies=Enemies(); // #370
            if (foes.Length==0 && band!=null) Lead(band,people,now); // Nothing is left of it.
            if (foes.Length+enemies.Length==0) return;
            about=true;
            if (foes.Length==0) { WatchGuards(v,people,enemies); return; }
            var penned=foes.Where(f=>Penned(f,now) && Reach(f)==0).ToHashSet(); // It shoots over a fence.
            roams=foes.Where(f=>!penned.Contains(f)).ToArray();
            var scared=new HashSet<Entity>();
            if (now-roomsSeen>Rests) (rooms,roomsSeen)=(people[0].Inside(this).Select(p=>(p.X,p.Z)).Distinct().ToArray(),now);
            foreach (var person in people)
            {
                var at=person.Pos.XYZ;
                double room=FromRoom(at.X,at.Z);
                // How much farther away it is than they can bear.
                double Off(Entity f) => penned.Contains(f) ? Danger.Off(f,at)-Beside :
                    Math.Min(Danger.Off(f,at)-Math.Max(Danger.Sees(f,room),Reach(f))-(person.Afraid && !person.Reassured ? Danger.Calm-Danger.Sight : 0),person.Behind(f,this));
                var near=foes.OrderBy(Off).First();
                if (Off(near)>0 || !person.Afraid && person.InBed) continue;
                if (!person.Guards && !person.Afraid && person.Against(near) && person.Undaunted) continue; // #450
                if (person.Guards && !person.Afraid && person.Undaunted && (person.Fights || Watch.Dares(Resident.Health(near),people.Count(p=>p.Guards && p.Fit && Danger.Off(near,p.Pos.XYZ)<=Watch.Leaves)+Wolves(near)))) continue;
                if (!person.Afraid && person.StaysIn(near.Pos.XYZ)) { person.Outside(near,3*Every/2); continue; }
                bool news=!person.Afraid && now-alarmed>Quiet;
                person.Fear(near,3*Every);
                scared.Add(near);
                if (!person.Fleeing) continue; // What they do now has no way back yet.
                alarmed=now;
                Attacked(false);
                if (news) Tell(v,$"{v.Name}: {person.GetName()} runs from {Danger.Named(near)} at {DisplayLocation(api.World,near.Pos.AsBlockPos)}.");
            }
            WatchGuards(v,people,foes.Concat(enemies).ToArray());
            Shout(people,scared,now);
            Sally(v,people,now);
        }

        // #359. A wolf can lie between the chests of a camp for ten minutes, and nobody gets to work. When it has been there for a while,
        // those who look out for it shout at it together until it runs. In a house they wait longer for it to leave by itself.
        // Often only one of them needs to go where it lies. Then the closest others come and help. It runs where it gets away from all of them.
        // Nobody waits when it goes for somebody or has bitten them. It is faster than they are, and three bites kill. The same when it has
        // run from them and comes back: that takes it a few seconds.
        const int Bears=20000, Hides=100000, Noise=4000, Cry=1000, Back=60000, Returns=26, Nearest=11, Heard=Danger.Farthest+Danger.Calm-Danger.Sight+4; // Farther away nobody looks out for it.
        readonly Dictionary<long,(long Since,long Loud,long Ran)> lurks=new();
        // In a pack each of them looks out for the one that is closest. They drive away all of it together.
        static bool Minds(Resident p,Entity foe) => p is not Child && p.RunsFrom is { } from && (ReferenceEquals(from,foe) || Danger.Shy(from) && Danger.Off(foe,p.Pos.XYZ)<=Heard);
        void Shout(Resident[] people,HashSet<Entity> scared,long now)
        {
            foreach (long gone in lurks.Keys.Except(roams.Select(f=>f.EntityId)).ToArray()) lurks.Remove(gone);
            foreach (var foe in roams)
            {
                var from=people.Where(p=>Minds(p,foe)).ToArray();
                if (!lurks.TryGetValue(foe.EntityId,out var one)) one=(now,0,-Back);
                // A guard has it. Driven away it would only come back.
                if (people.Any(p=>p.FightsWith(foe) && Danger.Off(foe,p.Pos.XYZ)<=Watch.Close)) { one.Loud=0; lurks[foe.EntityId]=one; continue; }
                bool goes=people.Any(p=>ReferenceEquals(p.RunsFrom,foe) && (p.BittenBy(foe) || !p.Hides && Danger.Off(foe,p.Pos.XYZ)<Watch.Close)); // For a child too.
                if (!goes && !from.Any(p=>ReferenceEquals(p.RunsFrom,foe) || Danger.Off(foe,p.Pos.XYZ)<=Danger.Calm) || !Danger.Shy(foe))
                {
                    if (now-one.Ran<Back) lurks[foe.EntityId]=(now,0,one.Ran); else lurks.Remove(foe.EntityId);
                    continue;
                }
                if (goes || scared.Contains(foe) && now-one.Since>Bears) from=Gather(people,foe,goes);
                bool bites=goes || now-one.Ran<Back && from.Any(p=>Danger.Off(foe,p.Pos.XYZ)<Returns);
                var loud=from.Where(p=>bites && Danger.Off(foe,p.Pos.XYZ)<=Heard || p.Watches && Danger.Off(foe,p.Pos.XYZ) is >=Nearest and <=Heard || p.Hides && Danger.Off(foe,p.Pos.XYZ)<=Heard).ToArray();
                bool may=(bites || now-one.Since>(loud.All(p=>p.Hides) ? Hides : Bears)) && Watch.Scares(Resident.Health(foe),loud.Length);
                if (!may) one.Loud=0;
                else if (one.Loud==0) one.Loud=now;
                if (may) foreach (var person in loud) person.Shouts();
                if (may && now-one.Loud>=(bites ? Cry : Noise))
                {
                    var all=people.Select(p=>(p.Pos.X-foe.Pos.X,p.Pos.Z-foe.Pos.Z));
                    if (Read()?.Centre is { } c && c.Dimension==foe.Pos.Dimension) all=all.Append((c.X+.5-foe.Pos.X,c.Z+.5-foe.Pos.Z));
                    all=all.Concat(api.World.AllOnlinePlayers.Where(p=>p.Entity is { Alive: true } && Danger.Off(foe,p.Entity.Pos.XYZ)<=Heard).Select(p=>(p.Entity.Pos.X-foe.Pos.X,p.Entity.Pos.Z-foe.Pos.Z)));
                    var (x,z)=Watch.Away(all.ToArray());
                    if (Danger.Startle(foe,x,z)) (one.Loud,one.Ran)=(now,now);
                }
                lurks[foe.EntityId]=one;
            }
        }
        // As many as it takes, those first who look out for it already, and those last who are in a closed room. Nobody comes when they are
        // still too few. Whoever sleeps in the open wakes up when it goes for somebody.
        Resident[] Gather(Resident[] people,Entity foe,bool goes)
        {
            var close=people.Where(p=>p is not Child && (!p.Guards || ReferenceEquals(p.RunsFrom,foe)) && !p.Pours && !(p.InBed && (!goes || p.StaysIn(foe.Pos.XYZ))) && (p.RunsFrom==null || Minds(p,foe)) && Danger.Off(foe,p.Pos.XYZ)<=Heard)
                .OrderByDescending(p=>p.RunsFrom!=null).ThenBy(p=>p.StaysIn(foe.Pos.XYZ)).ThenBy(p=>Danger.Off(foe,p.Pos.XYZ)).ToArray();
            int more=Watch.Takes(Resident.Health(foe));
            if (close.Length>=more) foreach (var person in close)
            {
                if (person.RunsFrom==null || ReferenceEquals(person.RunsFrom,foe)) person.Fear(foe,3*Every);
                if (person.Fleeing && --more==0) break;
            }
            return people.Where(p=>Minds(p,foe)).ToArray();
        }
        internal void Call(Resident person,string text)
        {
            if (Read() is { } v) Tell(v,$"{v.Name}: {person.GetName()} at {DisplayLocation(api.World,person.Pos.AsBlockPos)} {text}");
        }
        internal void Mourn(Resident person,Entity by)
        {
            if (Read() is { } v) Tell(v,$"{v.Name}: {person.GetName()} died at {DisplayLocation(api.World,person.Pos.AsBlockPos)}{(by!=null ? ", killed by "+Danger.Named(by) : "")}.");
        }
        internal bool Within(BlockPos at,int more=0) => Read() is { } v && v.Centre.Dimension==at.dimension && v.Estate.Has(at.X,at.Z,more);

    }

    public partial class Resident
    {
        long afraid; // Until when.
        Vec3d threat; // Without one it is a storm.
        Entity chaser;
        string what;
        bool flight; // They run or hide. Their work waits.
        internal bool Hides => flight && !ambientMoving && threat!=null && Safe(Here,threat);
        // It lies there far enough away and does not come closer. Nobody who is alone with it waits until it has slept (#359). Two have
        // shouted at it by then.
        const int Settles=40000;
        long stands;
        internal bool Reassured => flight && stands>0 && World.ElapsedMilliseconds-stands>Settles;
        internal bool Watches => flight && !ambientMoving && threat!=null && !Safe(Here,threat);
        (Entity By,long At) bite;
        internal bool BittenBy(Entity what) => ReferenceEquals(bite.By,what) && World.ElapsedMilliseconds-bite.At<6000;
        long shouts; // Until when. They drive something away together.
        bool Loud => World.ElapsedMilliseconds<shouts;
        internal void Shouts() => shouts=World.ElapsedMilliseconds+1500;
        float breath;
        long crowded; // Until when somebody else uses the door.
        bool ran; // They broke off their work. That is no failure.
        readonly Dictionary<BlockPos,long> vain=new(); // Where they did not get to, or not past what they run from, and until when they do not try again.
        bool Vain(BlockPos p) => vain.TryGetValue(p,out long until) && World.ElapsedMilliseconds<until;
        readonly List<(Room Room,long Until)> shut=new(); // Rooms that they did not get into.
        // Copper cools within a minute. Nobody leaves it for a storm that is still an hour away.
        internal bool Pours => action!=null && smithBatch is { Stage: "smelt", Part: >=2 } or { Stage: "cast", Part: 0 } or { Stage: "heat", Part: >=1 } or { Stage: "shape" };

        internal bool Afraid => World.ElapsedMilliseconds<afraid;
        // Nobody goes back at once to where it still is. After a while they look for themselves.
        const int Waits=90000;
        (Vec3d At,long Since) fled;
        internal double Behind(Entity foe,Membership village) => flight && threat!=null && fled.At!=null && World.ElapsedMilliseconds-fled.Since<Waits ?
            Danger.Off(foe,fled.At)-Math.Max(Danger.Sees(foe,village.FromRoom(fled.At.X,fled.At.Z)),village.Reach(foe)) : double.MaxValue;
        (Entity Who,long Until) outside; // Something dangerous is out there, and they are in a closed room.
        internal void Outside(Entity who,int ms) => outside=(who,World.ElapsedMilliseconds+ms);
        Room Here => Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(Pos.AsBlockPos);
        // They go on with what they do in there, but not out of the door.
        internal bool StaysIn(Vec3d from) => Here is { } room && Safe(room,from) &&
            ((ambientMoving ? ambientRoute?.Site : action?.Site) is not { } goal || room.Location.ContainsOrTouches(goal));
        // The game counts how many ways lead out of a room. Without any it is closed. An open door does not count, so somebody can
        // have walked in.
        static bool Safe(Room room,Vec3d from) => room is { ExitCount: 0, AnyChunkUnloaded: 0 } && (from==null || !room.Contains(from.AsBlockPos));

        internal void Fear(Entity of,int ms)
        {
            (threat,chaser,what)=(of.Pos.XYZ,of,Danger.Named(of));
            afraid=Math.Max(afraid,World.ElapsedMilliseconds+ms);
        }

        // Whoever is near no closed room goes on with what they do. A storm does not hurt anybody, what comes with it does.
        long looked;
        internal void Shelter(int ms)
        {
            long now=World.ElapsedMilliseconds;
            if (Afraid && threat!=null || !flight && action!=null && StaysIn(null)) return;
            if (!flight && !Safe(Here,null))
            {
                if (now<looked) return;
                if (OurVillage is not { } village || Refuge(village,null)==null) { looked=now+30000; return; }
            }
            (threat,chaser,what)=(null,null,"the storm");
            afraid=Math.Max(afraid,now+ms);
        }

        // #293. Whoever dies lies there for a day. What they carried is on the ground beside them.
        const double Lies=24;
        bool buried;
        public override bool ShouldDespawn => !Alive && (DespawnReason is { Reason: not EnumDespawnReason.Death } ||
            World.Calendar.TotalHours-WatchedAttributes.GetDouble("deathTotalHours")>=Lies);
        public override void Die(EnumDespawnReason reason=EnumDespawnReason.Death,DamageSource source=null)
        {
            bool falls=Alive && reason==EnumDespawnReason.Death && Api is ICoreServerAPI;
            if (falls && InVillageWorld() && HasBeast)
                try { LetOut(null,false); } // #365. In a crate that nobody picks up it would be gone.
                catch (InvalidOperationException e) { World.Logger.Notification("Village: {0} died with an animal in the crate. {1}",GetName(),e.Message); }
            // #494. The game goes through what belongs to them while they are hurt. Whoever never carried anything must not get a pack just then.
            if (falls && InVillageWorld() && GetBehavior<Vintagestory.GameContent.EntityBehaviorVillagerInv>() is { } pack) OurVillage?.BringBack(pack.Inventory);
            base.Die(reason,source);
            NoteFallen();
            if (falls && InVillageWorld()) OurVillage?.Mourn(this,source?.GetCauseEntity() ?? source?.SourceEntity);
        }

        const int Afar=5; // What hits them from farther away than this shoots or throws.
        // Whoever is hurt by somebody gets away from there, also out of bed. A guard turns on them.
        public override bool ReceiveDamage(DamageSource source,float damage)
        {
            if (Guards && source.Type is EnumDamageType.SlashingAttack or EnumDamageType.PiercingAttack or EnumDamageType.BluntAttack) damage=Watch.Through(damage);
            bool lives=Alive;
            bool hurt=base.ReceiveDamage(source,damage);
            if (hurt && lives && damage>0 && source.Type!=EnumDamageType.Heal && Api is ICoreServerAPI && InVillageWorld() && (source.GetCauseEntity() ?? source.SourceEntity) is EntityPlayer rough) OurVillage?.Wronged(this,rough,damage);
            if (hurt && lives && damage>0 && source.Type!=EnumDamageType.Heal && Api is ICoreServerAPI && InVillageWorld() && (source.GetCauseEntity() ?? source.SourceEntity) is { } from && (Danger.Of(from) || OurVillage?.Angry(from)==true)) OurVillage?.Attacked(true); // #501
            if (hurt && damage>0 && Alive && source.Type!=EnumDamageType.Heal && Api is ICoreServerAPI && InVillageWorld() && (source.GetCauseEntity() ?? source.SourceEntity) is { } by && by!=this)
            {
                if (ReferenceEquals(by,foe)) taken+=damage;
                bite=(by,World.ElapsedMilliseconds);
                if (by.Pos.DistanceTo(Pos)>Afar) OurVillage?.Shot(by);
                if (Guards && Undaunted && (Danger.Of(by) || OurVillage?.Angry(by)==true) && (Fights || Watch.Dares(Health(by),OurVillage?.Near(by) ?? 1))) Engage(by);
                else if (Guards || !Against(by) || !Undaunted) Fear(by,10000); // #450. They began it together, and one blow does not end it.
            }
            return hurt;
        }

        // Nobody turns round in a doorway, so that no door stays open. A delivery to the mill has no way back yet.
        internal bool Fleeing
        {
            get
            {
                if (!Alive || !Afraid || climb!=null || HasDelivery || Assigned && OpenOrder==null || dayToken!=null || Read("dayAction") is not ("" or "rest")) return false;
                return flight || action?.Gate is not { Crossing: true } && ambientRoute?.Gate is not { Crossing: true };
            }
        }

        string ambientEnd; // Why a passage through a door ended.
        readonly Dictionary<(int X,int Y,int Z),int> slips=new(); // How often they missed the way into each closed room.
        long hunted=long.MinValue/2; // When what they run from was after them last. Between a bite and the next it lets go for a moment.
        bool Hunted => Chased(3000);
        // #398. A wolf looks away for some seconds and then comes on.
        bool Chased(long since=15000) => chaser!=null && Hunt.Faster(chaser) && World.ElapsedMilliseconds-hunted<since;
        // For whoever reads the log: why somebody did not go on to where they ran.
        void Turns(BlockPos goal,string why) => World.Logger.VerboseDebug("Village: {0} at {1} turns round on the way to {2}. {3}. What they run from is at {4}.",GetName(),Pos.AsBlockPos,goal,why,threat?.AsBlockPos);

        // True while nothing else matters.
        bool Flee(float dt,Membership authority)
        {
            if (flight && !Afraid && Danger.Storm(Api)) Shelter(3000); // What they hid from is gone, and the storm is not.
            if (!Afraid && World.ElapsedMilliseconds<outside.Until && !StaysIn(outside.Who.Pos.XYZ)) Fear(outside.Who,6000);
            if (!Fleeing || authority==null)
            {
                if (!flight) return false;
                flight=false;
                shouts=0;
                vain.Clear();
                StopAmbient();
                Write("activity","");
                return false;
            }
            (foe,thrust)=(null,0); // Whoever runs has no fight any more, and nobody waits for them.
            if (!flight)
            {
                fled=(Pos.XYZ,World.ElapsedMilliseconds);
                if (threat!=null && chaser!=null) authority.Scare(chaser);
                if (action!=null) { stopReason??=threat==null ? "I went inside because of the storm" : "I ran from "+what; ran=true; SuspendAction(); return true; }
                GetUp();
                StopAmbient();
                flight=true;
                slips.Clear();
                hunted=long.MinValue/2;
                stands=0;
                breath=0;
            }
            if (threat!=null && chaser is { Alive: true })
            {
                threat=chaser.Pos.XYZ; // They keep an eye on it.
                if (Hunt.After(chaser,this)) hunted=World.ElapsedMilliseconds;
            }
            if (ambientMoving)
            {
                var goal=ambientRoute?.Site;
                // It walks too. When it gets there before them, they run somewhere else.
                if (goal!=null && threat!=null && (breath-=dt)<=0 && ambientRoute.Gate is not { Crossing: true })
                {
                    breath=.5f;
                    // #387. Out in the open nobody gets away from something faster that is after them. Whoever has only a few steps left to a
                    // closed room takes them, also past it, unless it is in there or stands in the doorway, or somebody else does.
                    bool dash=Hunted && (ambientRoute.Along is { } way ? Danger.Left(way,Pos.XYZ) : goal.DistanceTo(Pos.AsBlockPos))<=Danger.Dash &&
                        Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(goal) is { } close && Safe(close,threat) &&
                        (ambientRoute.Gate is not { } entrance || entrance.Wait<.5f && !InDoorway(entrance,threat.AsBlockPos));
                    // Whoever is about to be there themself goes on, also with something right behind them.
                    if (!dash && (goal.DistanceTo(threat.AsBlockPos) is var left && left<=4 && left<goal.DistanceTo(Pos.AsBlockPos) || Past(Pos.XYZ,goal.ToVec3d().Add(.5,0,.5))))
                    {
                        Turns(goal,"It is closer to it");
                        bool known=ambientRoute.Along!=null;
                        StopAmbient();
                        // The way there is longer than it looked.
                        if (known && chaser!=null && Hunt.Faster(chaser) && Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(goal) is { } house && Safe(house,null)) shut.Add((house,World.ElapsedMilliseconds+8000));
                        goal=null;
                    }
                    else if (!dash && Danger.Cuts(ambientRoute.Along,Pos.XYZ,threat))
                    {
                        Turns(goal,"It is beside the way");
                        StopAmbient();
                        // It may be gone from there in a moment.
                        if (Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(goal) is { } house && Safe(house,null)) shut.Add((house,World.ElapsedMilliseconds+8000));
                        else vain[goal]=World.ElapsedMilliseconds+8000;
                        goal=null;
                    }
                    else if (ambientRoute.Along!=null) stands=0; // They get away. A start that ends at once does not count.
                }
                var gone=ambientRoute;
                ambientEnd=null;
                if (ambientMoving) AmbientWalk(dt,authority);
                // One after the other goes through a door. Nobody stands and waits for that while something is after them.
                if (ambientMoving && threat!=null && ambientRoute?.Gate is { Queued: true, Reserved: false }) { Turns(goal,"Somebody else is in the door"); crowded=World.ElapsedMilliseconds+4000; StopAmbient(); goal=null; }
                if (ambientMoving) return true;
                if (goal!=null && !AmbientAtTarget(goal))
                {
                    var room=Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(goal) is { } shelter && Safe(shelter,null) ? shelter : null;
                    // #387. Pushed aside at a closed room: they try again at once, twice for each. Otherwise no way leads there, or it is a door
                    // that they cannot open.
                    bool again=false;
                    if (room!=null && gone is { Lost: false } && (ambientEnd is null || ambientEnd==PastTheDoor))
                    {
                        var which=(room.Location.X1,room.Location.Y1,room.Location.Z1);
                        again=(slips[which]=slips.GetValueOrDefault(which)+1)<=2;
                    }
                    Turns(goal,again ? "They missed the way" : ambientEnd ?? "No way leads there");
                    if (!again)
                    {
                        // Whoever stands in a doorway goes on in a moment.
                        vain[goal]=ambientEnd==InTheDoor ? World.ElapsedMilliseconds+8000 : long.MaxValue;
                        // Every other place in there is no better.
                        if (room!=null) shut.Add((room,World.ElapsedMilliseconds+(ambientEnd==InTheDoor ? 8000 : 180000)));
                    }
                }
                Write("ambient","");
                breath=0;
            }
            if (Safe(Here,threat))
            {
                Write("activity",threat==null ? "Waiting inside until the storm is over" : Loud ? "Shouting to drive away "+what : "Hiding from "+what);
                Write("ambient",threat==null ? "" : Loud ? "balanced-greet" : "balanced-watching");
                return true;
            }
            if (threat!=null) FacePoint(threat,dt);
            if ((breath-=dt)>0) return true;
            breath=1;
            double off=threat==null ? double.MaxValue : Pos.DistanceTo(threat);
            double sees=chaser==null ? Danger.Sight : Math.Max(authority.Reach(chaser),Danger.Sees(chaser,authority.FromRoom(Pos.X,Pos.Z)));
            var site=(threat!=null && World.ElapsedMilliseconds<crowded ? null : Refuge(authority,threat)) ?? (threat!=null && off>=Danger.Sight ? Homeward(authority,sees) : null) ??
                (off<sees ? Rally(authority) ?? Away(authority) : null);
            if (site==null && threat==null) { afraid=0; looked=World.ElapsedMilliseconds+30000; return true; }
            if (off<sees) stands=0;
            else if (site==null && stands==0) stands=World.ElapsedMilliseconds;
            if (site==null)
            {
                if (Struggle()) return true;
                Write("ambient",Loud ? "balanced-greet" : "");
                Write("activity",Loud ? "Shouting to drive away "+what : (off<sees ? "Nowhere to run from " : "Looking out for ")+what);
                return true;
            }
            ambientRoute=new PassageRoute {Site=site};
            ambientOwner=authority.ResolveOwner();
            ambientMoving=true;
            ambientTravelTime=0;
            breath=.1f; // As soon as they know the way they look where it goes along.
            ambientLabel=threat==null ? "Going inside because of the storm" : "Running from "+what;
            Write("ambient","");
            Write("activity",ambientLabel);
            return true;
        }

        // Every place to stand in a room that the village knows as closed, and that nobody keeps for themself. Until it has looked at a
        // new house, some places in that.
        internal IEnumerable<BlockPos> Inside(Membership authority)
        {
            int dimension=Pos.Dimension;
            var known=authority.Map.Buildings.SelectMany(b=>b.Rooms).Where(r=>r.Shape?.Cover==Cover.Closed && !r.Keep).SelectMany(r=>r.Floor).Select(c=>new BlockPos(c.X,c.Y,c.Z,dimension));
            var seen=authority.ResolveOwner() is { } owner ? authority.GetSettlementSnapshot(owner)?.Features : null;
            return known.Concat(seen?.Where(f=>f.Kind==VillageFeatureKind.Shelter).Select(f=>new BlockPos(f.X,f.Y,f.Z,f.Dimension)) ?? Array.Empty<BlockPos>());
        }

        // The closest closed room, unless the way there leads past what they run from. From a storm they rather go to their own bed.
        // Everybody has a place of their own there.
        BlockPos Refuge(Membership authority,Vec3d threat)
        {
            var me=Pos.XYZ;
            if (threat==null && authority.Lodging(this)?.Terms.Bed is { } bed) me=new(bed.X+.5,bed.Y,bed.Z+.5);
            var others=((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=this && r.Alive).SelectMany(r=>new[] {r.Pos.AsBlockPos,r.flight ? r.ambientRoute?.Site : null}).Where(p=>p!=null).ToHashSet();
            var rooms=Api.ModLoader.GetModSystem<RoomRegistry>();
            shut.RemoveAll(s=>s.Until<World.ElapsedMilliseconds);
            var open=shut.Select(s=>s.Room).ToList(); // Nobody looks twice into the same shed.
            int looks=40;
            bool faster=threat!=null && Hunted;
            foreach (var p in Inside(authority).OrderBy(p=>p.DistanceSqTo(me.X,me.Y,me.Z)))
            {
                if (Vain(p) || others.Contains(p) || !Footing(p) || open.Any(o=>o.Contains(p))) continue;
                if (threat!=null && !(faster && p.DistanceTo(Pos.AsBlockPos)<=Danger.Dash) && (p.DistanceTo(threat.AsBlockPos)<=4 || Past(Pos.XYZ,p.ToVec3d().Add(.5,0,.5)) ||
                    Chased() && Ways.Meets((Pos.X,Pos.Z),(p.X+.5,p.Z+.5),(threat.X,threat.Z)) || p.DistanceTo(Pos.AsBlockPos)>Dodge && authority.UnderFire(Pos.XYZ,p))) continue;
                if (rooms?.GetRoomForPosition(p) is not { } room) continue;
                if (Safe(room,threat)) return p;
                open.Add(room);
                if (--looks==0) break;
            }
            return null;
        }
        const int Dodge=16; // Four seconds. It takes longer to aim.
        bool Past(Vec3d from,Vec3d to)
        {
            double wx=to.X-from.X, wz=to.Z-from.Z, tx=threat.X-from.X, tz=threat.Z-from.Z, way=Math.Sqrt(wx*wx+wz*wz), off=Math.Sqrt(tx*tx+tz*tz);
            return way>1 && off>.5 && way>off-3 && (wx*tx+wz*tz)/(way*off)>.7;
        }

        // To the others, as long as no house stands. Not past what they run from, and not when that is about there.
        BlockPos Homeward(Membership authority,double sees)
        {
            if (authority.Roofed || authority.Middle is not { } c || c.Dimension!=Pos.Dimension) return null;
            var middle=new BlockPos(c.X,c.Y,c.Z,c.Dimension);
            if (middle.DistanceTo(Pos.AsBlockPos)<=Danger.Sight || middle.DistanceTo(threat.AsBlockPos)<=sees) return null;
            return new[] {(3,0),(-3,0),(0,3),(0,-3),(4,4),(-4,4),(4,-4),(-4,-4)}.Select(d=>middle.AddCopy(d.Item1,0,d.Item2)).Where(p=>!Vain(p) && !Past(Pos.XYZ,p.ToVec3d().Add(.5,0,.5)) && !authority.UnderFire(Pos.XYZ,p))
                .Select(p=>Enumerable.Range(0,4).SelectMany(n=>new[] {p.UpCopy(n),p.DownCopy(n)}).FirstOrDefault(Footing)).Where(p=>p!=null && !Vain(p)).OrderBy(p=>p.DistanceTo(Pos.AsBlockPos)).FirstOrDefault();
        }

        // #359. Out in the open nobody gets away from what is faster than they are. So they run to where enough others hear them to drive it
        // away together, or to a guard who takes it on. Null when these are close enough already, or nowhere.
        const int Hears=30, Runs=80;
        BlockPos Rally(Membership authority)
        {
            if (chaser is not { Alive: true } || !Hunt.Faster(chaser)) return null;
            double health=Health(chaser);
            var others=((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=this && r.Alive && r is not Child && r.Pos.Dimension==Pos.Dimension &&
                r.Pos.DistanceTo(Pos)<=Runs && ReferenceEquals(r.OurVillage,authority)).ToArray();
            bool Helps(Vec3d at) => Danger.Shy(chaser) && others.Count(r=>!r.Guards && !r.Pours && r.Pos.DistanceTo(at)<=Hears && !(r.InBed && r.StaysIn(threat)))+(this is Child ? 0 : 1)>=Watch.Takes(health) ||
                others.Count(r=>r.Guards && r.Fit && r.Pos.DistanceTo(at)<=Hears) is >0 and var guards && Watch.Dares(health,guards);
            if (Helps(Pos.XYZ)) return null;
            foreach (var other in others.OrderBy(r=>r.Pos.DistanceTo(Pos)))
            {
                var at=other.Pos.AsBlockPos;
                if (vain.Any(v=>World.ElapsedMilliseconds<v.Value && v.Key.DistanceTo(at)<=4)) continue; // No way leads there.
                if (!Helps(other.Pos.XYZ) || Past(Pos.XYZ,other.Pos.XYZ) || at.DistanceTo(threat.AsBlockPos)<Pos.DistanceTo(threat)) continue;
                if (new[] {(2,0),(-2,0),(0,2),(0,-2)}.SelectMany(d=>new[] {0,1,-1}.Select(up=>at.AddCopy(d.Item1,up,d.Item2))).FirstOrDefault(p=>Footing(p) && !Vain(p)) is { } spot) return spot;
            }
            return null;
        }

        // Somewhere on open ground that is farther from it. They stay in the village, unless something faster is after them (#398): whoever
        // turns round at its edge runs back into it. A wolf follows for a minute. Too far out they would stand still until a player comes near.
        const int Beyond=40;
        BlockPos Away(Membership authority)
        {
            var me=Pos.AsBlockPos;
            var map=World.BlockAccessor;
            var origin=fled.At ?? Pos.XYZ;
            bool startedAbove=origin.Y>=map.GetTerrainMapheightAt(origin.AsBlockPos)-Danger.Beneath;
            int startY=(int)Math.Floor(origin.Y);
            int? villageY=authority.Middle?.Y;
            int[] rim=new int[8];
            int SolidGroundY(int x,int z,int baseY,int dim)
            {
                int top=Math.Min(map.GetRainMapHeightAt(x,z),baseY+12);
                if (top<baseY) return baseY-1;
                var p=new BlockPos(dim);
                for (int y=top;y>=baseY;y--)
                {
                    p.Set(x,y,z);
                    if (map.GetBlock(p).BlockMaterial is EnumBlockMaterial.Soil or EnumBlockMaterial.Stone or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand or EnumBlockMaterial.Ceramic)
                        return y;
                }
                return baseY-1;
            }
            bool UndergroundOrPit(BlockPos spot)
            {
                if (spot.Y<map.GetTerrainMapheightAt(spot)-Danger.Beneath) return true;
                int rain=map.GetRainMapHeightAt(spot.X,spot.Z);
                if (rain>spot.Y+Danger.Beneath)
                {
                    var probe=spot.Copy();
                    for (int y=spot.Y+2;y<=Math.Min(spot.Y+16,rain);y++)
                    {
                        probe.Y=y;
                        if (map.GetBlock(probe).SideSolid[BlockFacing.DOWN.Index]) return true;
                    }
                }
                int k=0;
                var rimPos=new BlockPos(spot.dimension);
                for (int dx=-2;dx<=2;dx+=2) for (int dz=-2;dz<=2;dz+=2)
                {
                    if (dx==0 && dz==0) continue;
                    rimPos.Set(spot.X+dx,spot.Y,spot.Z+dz);
                    rim[k++]=Math.Max(map.GetTerrainMapheightAt(rimPos),SolidGroundY(rimPos.X,rimPos.Z,spot.Y-1,spot.dimension))+1;
                }
                return Course.IsOpenPit(spot.Y,rim);
            }
            bool fire=chaser!=null && authority.Reach(chaser)>0; // #933. It comes after them past the edge as well, and hits whoever stands still.
            bool within=!Chased() && !fire && authority.Within(me), around=authority.Within(me,Beyond); // Newcomers begin their way outside.
            BlockPos bestSafe=null, bestLow=null, aside=null;
            double least=Pos.DistanceTo(threat)+3, mostSafe=double.MinValue, mostLow=double.MinValue, mostAside=double.MinValue;
            // #705. Among the places that are far enough from it they like those that are close to the houses and to the others. Whoever runs themself is no help.
            var others=((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=this && r.Alive && !r.flight && r.Pos.Dimension==Pos.Dimension && ReferenceEquals(r.OurVillage,authority)).Select(r=>(r.Pos.X,r.Pos.Z)).ToList();
            if (authority.Middle is { } middle && middle.Dimension==Pos.Dimension) others.Add((middle.X+.5,middle.Z+.5));
            double Home(BlockPos p) => others.Select(o=>Math.Sqrt(Math.Pow(o.Item1-p.X-.5,2)+Math.Pow(o.Item2-p.Z-.5,2))).Append(authority.FromRoom(p.X+.5,p.Z+.5)).Min();
            // #342, #705. Where they can walk to, and not down into a cave or open pit. When caught anywhere, every place is as good.
            var near=authority.ResolveOwner() is { } owner ? Look(owner,me,new[] {me},2500,!within).Ways.Everywhere() : null;
            if (near?.Count<60) near=null;
            // #705. Somebody ran from a drifter down into a cave, where more of them were. So nobody goes into a cave or a hole who is not there already,
            // and far down only when there is nothing better. Far down is from where they began to run, or from the middle of the village when that lies lower.
            bool under=Danger.Hole(map,me);
            for (int turn=0;turn<16;turn++)
                foreach (int far in new[] {18,12,7})
                {
                    double way=turn*Math.PI/8;
                    var at=me.AddCopy((int)Math.Round(Math.Cos(way)*far),0,(int)Math.Round(Math.Sin(way)*far));
                    double off=Math.Sqrt(at.DistanceSqTo(threat.X,threat.Y,threat.Z));
                    double worth=Course.Worth(off,Home(at));
                    bool closer=off<=least;
                    if (closer && !(fire && off>Danger.Calm && worth>mostAside) || !closer && worth<=Math.Min(mostSafe,mostLow) || Past(Pos.XYZ,at.ToVec3d().Add(.5,0,.5)) || around && !authority.Within(at,within ? 0 : Beyond)) continue;
                    var spot=Enumerable.Range(0,5).SelectMany(n=>new[] {at.UpCopy(n),at.DownCopy(n)}).FirstOrDefault(p=>Footing(p) && near?.ContainsKey(At(p))!=false);
                    if (spot!=null && !Vain(spot) && !(startedAbove && UndergroundOrPit(spot)) && !(Danger.Hole(map,spot) && !under))
                    {
                        if (closer) { (aside,mostAside)=(spot,worth); continue; }
                        bool poor=Course.IsLowRefuge(spot.Y,startY,villageY) || near!=null && !Course.LeadsOn(near,At(spot),(threat.X,threat.Z));
                        int pick=Course.BetterRefuge(worth,poor,mostSafe,mostLow);
                        if (pick==1) (bestSafe,mostSafe)=(spot,worth);
                        else if (pick==2) (bestLow,mostLow)=(spot,worth);
                    }
                }
            return bestSafe ?? bestLow ?? aside;
        }
    }
}
