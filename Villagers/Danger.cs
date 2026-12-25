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
        const int Beneath=5; // Whatever is deeper than this under the ground is in a cave, and nobody up here notices.
        static (ICoreAPI Api,TagSetFast Machine,TagSetFast Beast,TagSetFast Grown) known; // The numbers of the marks differ in each world.

        // The game marks its creatures: those of the rust world, mechanical ones, and wild animals that attack. The young of
        // these do not. A mod that marks its own creatures in the same way needs nothing else. From the second generation on
        // the game counts an animal as used to people.
        internal static bool Of(Entity e) => e is EntityAgent && e is not (EntityPlayer or Resident) && e.Alive && Kind(e.Api,e.Properties) && e.WatchedAttributes.GetInt("generation")<2;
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

        internal static string Named(Entity what) => what.GetName() is { Length: >0 } name ? what is EntityPlayer ? name : "a "+name.Split(" (")[0].ToLowerInvariant() : "something dangerous";
        internal static double Off(Entity what,Vec3d at) => Math.Abs(what.Pos.Y-at.Y)>8 || what.Pos.Y<Math.Min(at.Y,what.World.BlockAccessor.GetTerrainMapheightAt(what.Pos.AsBlockPos))-Beneath
            ? double.MaxValue : Math.Sqrt(Math.Pow(what.Pos.X-at.X,2)+Math.Pow(what.Pos.Z-at.Z,2));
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
                        if (task["entityCodes"] is not JArray whom || whom.All(w=>(string)w!="player") || whom.Any(w=>(string)w==Prey)) continue;
                        whom.Add(Prey);
                        any=true;
                    }
                }
                if (any) kinds++;
            }
            return kinds;
        }
        const string Prey="resident-*";
    }

    internal sealed partial class Membership
    {
        const int Every=2000, Quiet=120000; // ms that count as one look for how long they are afraid, and without anything before the next alarm is news.
        const int Looks=1000, Soon=500; // ms between two looks, and while something dangerous is about. A wolf runs ten blocks in two seconds.
        long lookedOut, alarmed=long.MinValue/2; bool about;
        // Where each of them is, and since when. Something that stays in one place for a minute is penned in, in a pit or behind a
        // wall. People go on with their work then, and only keep away from it a little.
        const int Moves=6, Resting=60000, Beside=4;
        readonly Dictionary<long,(Vec3d At,long Since)> stays=new();
        bool Penned(Entity foe,long now)
        {
            if (!stays.TryGetValue(foe.EntityId,out var one) || one.At.DistanceTo(foe.Pos.XYZ)>Moves) stays[foe.EntityId]=one=(foe.Pos.XYZ,now);
            return now-one.Since>Resting;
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
        }
        internal bool Shunned(double x,double z) => scares.Count>0 && scares.Values.Any(s=>s.Until>api.World.ElapsedMilliseconds && s.Who.Alive &&
            Math.Pow(s.Who.Pos.X-x,2)+Math.Pow(s.Who.Pos.Z-z,2)<Danger.Calm*Danger.Calm && api.World.GetEntityById(s.Who.EntityId)!=null);

        internal void WatchDanger()
        {
            long now=api.World.ElapsedMilliseconds;
            if (now-lookedOut<(about ? Soon : Looks)) return;
            lookedOut=now;
            about=false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r.State==EnumEntityState.Active && Ours(r)).ToArray();
            if (people.Length==0 || Read() is not { } v) return;
            if (Danger.Storm(api)) foreach (var person in people) if (!person.InBed && !(person.Pours && !Danger.Storms(api))) person.Shelter(3*Every);
            ShareTheNight(people);
            var middle=new Vec3d(v.Centre.X+.5,v.Centre.Y,v.Centre.Z+.5);
            var foes=api.World.GetEntitiesAround(middle,SettlementLogic.HorizontalRadius+Danger.Calm,48,Danger.Of);
            foreach (long gone in stays.Keys.Except(foes.Select(f=>f.EntityId)).ToArray()) stays.Remove(gone);
            if (foes.Length==0) return;
            about=true;
            var penned=foes.Where(f=>Penned(f,now)).ToHashSet();
            foreach (var person in people)
            {
                var at=person.Pos.XYZ;
                double Off(Entity f) => Math.Min(Danger.Off(f,at),person.Behind(f))+(penned.Contains(f) ? (person.Afraid ? Danger.Calm : Danger.Sight)-Beside : 0);
                var near=foes.OrderBy(Off).First();
                if (Off(near)>(person.Afraid ? Danger.Calm : Danger.Sight) || !person.Afraid && person.InBed) continue;
                if (person.Guards && !person.Afraid && person.Undaunted && (person.Fights || Watch.Dares(Resident.Health(near),people.Count(p=>p.Guards && p.Fit && Danger.Off(near,p.Pos.XYZ)<=Watch.Leaves)))) continue;
                if (!person.Afraid && person.StaysIn(near.Pos.XYZ)) { person.Outside(near,3*Every/2); continue; }
                bool news=!person.Afraid && now-alarmed>Quiet;
                person.Fear(near,3*Every);
                if (!person.Fleeing) continue; // What they do now has no way back yet.
                alarmed=now;
                if (news) Tell(v,$"{v.Name}: {person.GetName()} runs from {Danger.Named(near)} at {DisplayLocation(api.World,near.Pos.AsBlockPos)}.");
            }
            WatchGuards(v,people,foes);
        }
        internal void Call(Resident person,string text)
        {
            if (Read() is { } v) Tell(v,$"{v.Name}: {person.GetName()} at {DisplayLocation(api.World,person.Pos.AsBlockPos)} {text}");
        }
        internal void Mourn(Resident person,Entity by)
        {
            if (Read() is { } v) Tell(v,$"{v.Name}: {person.GetName()} died at {DisplayLocation(api.World,person.Pos.AsBlockPos)}{(by!=null ? ", killed by "+Danger.Named(by) : "")}.");
        }
        internal bool Within(BlockPos at) => Read()?.Centre is { } c && c.Dimension==at.dimension &&
            Math.Abs(at.X-c.X)<SettlementLogic.HorizontalRadius && Math.Abs(at.Z-c.Z)<SettlementLogic.HorizontalRadius;

    }

    public partial class Resident
    {
        long afraid; // Until when.
        Vec3d threat; // Without one it is a storm.
        Entity chaser;
        string what;
        bool flight; // They run or hide. Their work waits.
        float breath;
        long crowded; // Until when somebody else uses the door.
        bool ran; // They broke off their work. That is no failure.
        readonly HashSet<BlockPos> vain=new(); // Where they did not get to.
        readonly List<(Room Room,long Until)> shut=new(); // Rooms that they did not get into.
        // Copper cools within a minute. Nobody leaves it for a storm that is still an hour away.
        internal bool Pours => action!=null && smithBatch is { Stage: "smelt", Part: >=2 } or { Stage: "cast", Part: 0 } or { Stage: "heat", Part: >=1 } or { Stage: "shape" };

        internal bool Afraid => World.ElapsedMilliseconds<afraid;
        // Nobody goes back at once to where it still is. After a while they look for themselves.
        const int Waits=90000;
        (Vec3d At,long Since) fled;
        internal double Behind(Entity foe) => flight && threat!=null && fled.At!=null && World.ElapsedMilliseconds-fled.Since<Waits ? Danger.Off(foe,fled.At)+Danger.Calm-Danger.Sight : double.MaxValue;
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
            if (falls && InVillageWorld()) OurVillage?.BringBack(Carrier().Inventory);
            base.Die(reason,source);
            if (falls && InVillageWorld()) OurVillage?.Mourn(this,source?.GetCauseEntity() ?? source?.SourceEntity);
        }

        // Whoever is hurt by somebody gets away from there, also out of bed. A guard turns on them.
        public override bool ReceiveDamage(DamageSource source,float damage)
        {
            if (Guards && source.Type is EnumDamageType.SlashingAttack or EnumDamageType.PiercingAttack or EnumDamageType.BluntAttack) damage=Watch.Through(damage);
            bool hurt=base.ReceiveDamage(source,damage);
            if (hurt && damage>0 && Alive && source.Type!=EnumDamageType.Heal && Api is ICoreServerAPI && InVillageWorld() && (source.GetCauseEntity() ?? source.SourceEntity) is { } by && by!=this)
            {
                if (ReferenceEquals(by,foe)) taken+=damage;
                if (Guards && Undaunted && Danger.Of(by) && (Fights || Watch.Dares(Health(by),OurVillage?.Near(by) ?? 1))) Engage(by);
                else Fear(by,10000);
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

        // True while nothing else matters.
        bool Flee(float dt,Membership authority)
        {
            if (flight && !Afraid && Danger.Storm(Api)) Shelter(3000); // What they hid from is gone, and the storm is not.
            if (!Afraid && World.ElapsedMilliseconds<outside.Until && !StaysIn(outside.Who.Pos.XYZ)) Fear(outside.Who,6000);
            if (!Fleeing || authority==null)
            {
                if (!flight) return false;
                flight=false;
                vain.Clear();
                StopAmbient();
                Write("activity","");
                return false;
            }
            if (!flight)
            {
                fled=(Pos.XYZ,World.ElapsedMilliseconds);
                if (threat!=null && chaser!=null) authority.Scare(chaser);
                if (action!=null) { stopReason??=threat==null ? "I went inside because of the storm" : "I ran from "+what; ran=true; SuspendAction(); return true; }
                GetUp();
                StopAmbient();
                flight=true;
                breath=0;
            }
            if (ambientMoving)
            {
                var goal=ambientRoute?.Site;
                AmbientWalk(dt,authority);
                // One after the other goes through a door. Nobody stands and waits for that while something is after them.
                if (ambientMoving && threat!=null && ambientRoute?.Gate is { Queued: true, Reserved: false }) { crowded=World.ElapsedMilliseconds+4000; StopAmbient(); goal=null; }
                if (ambientMoving) return true;
                if (goal!=null && !AmbientAtTarget(goal))
                {
                    vain.Add(goal);
                    // A door that they cannot open. Every other place in there is no better.
                    if (Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(goal) is { } room && Safe(room,null)) shut.Add((room,World.ElapsedMilliseconds+180000));
                }
                Write("ambient","");
                breath=0;
            }
            if (Safe(Here,threat))
            {
                Write("activity",threat==null ? "Waiting inside until the storm is over" : "Hiding from "+what);
                Write("ambient",threat==null ? "" : "balanced-watching");
                return true;
            }
            if (threat!=null) FacePoint(threat,dt);
            if ((breath-=dt)>0) return true;
            breath=1;
            double off=threat==null ? double.MaxValue : Pos.DistanceTo(threat);
            var site=(threat!=null && World.ElapsedMilliseconds<crowded ? null : Refuge(authority,threat)) ?? (off<Danger.Sight ? Away(authority) : null);
            if (site==null && threat==null) { afraid=0; looked=World.ElapsedMilliseconds+30000; return true; }
            if (site==null)
            {
                if (Struggle()) return true;
                Write("ambient","");
                Write("activity",(off<Danger.Sight ? "Nowhere to run from " : "Looking out for ")+what);
                return true;
            }
            ambientRoute=new PassageRoute {Site=site};
            ambientOwner=authority.ResolveOwner();
            ambientMoving=true;
            ambientTravelTime=0;
            ambientLabel=threat==null ? "Going inside because of the storm" : "Running from "+what;
            Write("ambient","");
            Write("activity",ambientLabel);
            return true;
        }

        // Every place to stand in a room that the village knows as closed, and that nobody keeps for themself. Until it has looked at a
        // new house, some places in that.
        IEnumerable<BlockPos> Inside(Membership authority)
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
            foreach (var p in Inside(authority).OrderBy(p=>p.DistanceSqTo(me.X,me.Y,me.Z)))
            {
                if (vain.Contains(p) || others.Contains(p) || !Footing(p) || open.Any(o=>o.Contains(p))) continue;
                if (threat!=null && (p.DistanceTo(threat.AsBlockPos)<=4 || Past(Pos.XYZ,p.ToVec3d().Add(.5,0,.5)))) continue;
                if (rooms?.GetRoomForPosition(p) is not { } room) continue;
                if (Safe(room,threat)) return p;
                open.Add(room);
                if (--looks==0) break;
            }
            return null;
        }
        bool Past(Vec3d from,Vec3d to)
        {
            double wx=to.X-from.X, wz=to.Z-from.Z, tx=threat.X-from.X, tz=threat.Z-from.Z, way=Math.Sqrt(wx*wx+wz*wz), off=Math.Sqrt(tx*tx+tz*tz);
            return way>1 && off>.5 && way>off-3 && (wx*tx+wz*tz)/(way*off)>.7;
        }

        // Somewhere on open ground that is farther from it, and not out of the village.
        BlockPos Away(Membership authority)
        {
            var me=Pos.AsBlockPos;
            bool within=authority.Within(me); // Newcomers begin their way outside.
            BlockPos best=null;
            double most=Pos.DistanceTo(threat)+3;
            // #342. Where they can walk to, and not down into a hole. When they are caught anywhere, every place is as good.
            var near=authority.ResolveOwner() is { } owner ? Look(owner,me,new[] {me},2500).Ways.Everywhere() : null;
            if (near?.Count<60) near=null;
            for (int turn=0;turn<16;turn++)
                foreach (int far in new[] {18,12,7})
                {
                    double way=turn*Math.PI/8;
                    var at=me.AddCopy((int)Math.Round(Math.Cos(way)*far),0,(int)Math.Round(Math.Sin(way)*far));
                    if (Math.Sqrt(at.DistanceSqTo(threat.X,threat.Y,threat.Z)) is var off && off<=most || Past(Pos.XYZ,at.ToVec3d().Add(.5,0,.5)) || within && !authority.Within(at)) continue;
                    var spot=Enumerable.Range(0,5).SelectMany(n=>new[] {at.UpCopy(n),at.DownCopy(n)}).FirstOrDefault(p=>Footing(p) && near?.ContainsKey(At(p))!=false);
                    if (spot!=null && !vain.Contains(spot)) (best,most)=(spot,off);
                }
            return best;
        }
    }
}
