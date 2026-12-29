using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // Who guards this village, and goes for something now. Everybody else has been told to run already.
        void WatchGuards(Register v,Resident[] people,Entity[] foes)
        {
            var guards=people.Where(p=>p.Guards).ToArray();
            if (guards.Length==0) return;
            var able=guards.Where(g=>g.Fit).ToArray();
            var scared=people.Where(p=>p.RunsFrom!=null).ToArray();
            bool storm=Danger.Storm(api);
            foreach (var guard in able)
            {
                var at=guard.Pos.XYZ;
                Entity best=null; double least=double.MaxValue;
                foreach (var foe in foes)
                {
                    double off=Danger.Off(foe,at);
                    bool hunted=!guard.InBed && !guard.Weary && Hunts(foe) && Goes(guard,able,foe,foes);
                    if (hunted && off==double.MaxValue) off=Math.Sqrt(Math.Pow(foe.Pos.X-at.X,2)+Math.Pow(foe.Pos.Z-at.Z,2)); // On a hill.
                    if (off==double.MaxValue || guard.GaveUp(foe) || !(Watch.Dares(Resident.Health(foe),Near(able,foe)+Wolves(foe)) || hunted)) continue;
                    double alarm=scared.Select(p=>Danger.Off(foe,p.Pos.XYZ)).DefaultIfEmpty(double.MaxValue).Min();
                    if (Math.Min(off,alarm)>Watch.Close && !Within(foe.Pos.AsBlockPos) && !hunted) continue;
                    // A guard who sleeps wakes up when somebody has to run. In a storm nobody goes out to look for more of it.
                    bool help=able.Any(g=>g!=guard && g.FightsWith(foe)) || Growls(foe); // They dared to because this one is close enough to come.
                    // #433. Whoever is hurt by a player calls for them, and that is heard in the whole village.
                    if (!(storm ? off<=Danger.Sight/2 : off<=(help ? Watch.Leaves : guard.Weary ? Watch.Sees*2/3 : Watch.Sees) && !guard.InBed || alarm<=Danger.Calm || foe is EntityPlayer || hunted)) continue;
                    if (alarm<=Danger.Sight) off-=Danger.Sight;
                    if (off<least) (best,least)=(foe,off);
                }
                if (best!=null) guard.Engage(best);
            }
            foreach (var guard in able) guard.Halts=guard.Foe is { } foe && Hunts(foe) && !scared.Any(p=>Danger.Off(foe,p.Pos.XYZ)<=Danger.Calm) && Early(guard,able,foe,foes);
        }
        // #505. Everything of its kind that is close to it counts, and as many guards go as that takes, those who are closest. When they are too few nobody goes.
        static int Takes(Entity foe,Entity[] foes) => Watch.Party(foes.Where(f=>f.Alive && f is not EntityPlayer && f.Pos.SquareDistanceTo(foe.Pos)<=16*16).Sum(Resident.Health));
        // They do not come from the same place. Where it cannot see them yet they wait until there are enough of them.
        static bool Early(Resident guard,Resident[] able,Entity foe,Entity[] foes)
        {
            double Flat(Resident g) => Math.Sqrt(Math.Pow(foe.Pos.X-g.Pos.X,2)+Math.Pow(foe.Pos.Z-g.Pos.Z,2));
            return Flat(guard) is >16 and <=Watch.Meets && Takes(foe,foes) is >1 and var takes && able.Count(g=>g.FightsWith(foe) && Flat(g)<=Watch.Meets+4)<takes;
        }
        static bool Goes(Resident guard,Resident[] able,Entity foe,Entity[] foes)
        {
            int takes=Takes(foe,foes);
            var free=able.Where(g=>!g.InBed && !g.Weary && !g.GaveUp(foe) && (!g.Fights || g.FightsWith(foe))).OrderBy(g=>g.Pos.SquareDistanceTo(foe.Pos)).ToArray();
            return free.Length>=takes && free.Take(takes).Contains(guard);
        }
        // How many of them are close enough to help each other.
        static int Near(IEnumerable<Resident> able,Entity foe) => able.Count(g=>foe is EntityPlayer || Danger.Off(foe,g.Pos.XYZ)<=Watch.Leaves);
        internal int Near(Entity foe) => Near(api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Guards && r.Fit && r.State==EnumEntityState.Active && Ours(r)),foe)+Wolves(foe);

        // With two or more somebody is always awake.
        long shared;
        void ShareTheNight(Resident[] people)
        {
            if (api.World.ElapsedMilliseconds-shared<20000) return;
            shared=api.World.ElapsedMilliseconds;
            var guards=people.Where(p=>p.Guards && Lodging(p)!=null).ToArray();
            foreach (var guard in guards) guard.Tire();
            // Whoever is badly hurt keeps no watch, and has the night like everybody else.
            var able=guards.Where(g=>g.Fit).ToArray();
            foreach (var hurt in guards.Except(able)) { hurt.Wait(false); hurt.Write("watch",""); }
            if (able.Length==1) { StayUp(able[0]); return; }
            var late=Watch.Nights(able.Select(g=>(g.Read("identity"),g.Nature.Rest(g.Read("identity")).Bedtime)));
            foreach (var guard in able) guard.Write("watch",late.Contains(guard.Read("identity")) ? "night" : "");
            // They can have the same bedtime. Whoever has been up longest goes first, and the last one waits. Nobody waits for somebody who has the night.
            var last=Watch.Stays(able.Where(g=>!g.InBed).Select(g=>(g.Read("identity"),g.Awake,g.Due)));
            foreach (var guard in able) guard.Wait(guard.Read("identity")==last);
        }

        internal void Killed(Resident person,string what,BlockPos at)
        {
            if (Read() is { } v) Tell(v,$"{v.Name}: {person.GetName()} killed {what} at {DisplayLocation(api.World,at)}.");
        }
    }

    public partial class Resident
    {
        internal const string Guard="Guard";
        const float Reach=3, Haft=2, Arm=1.1f, Swing=1.2f, Falls=.5f, Tarries=60; // How far a spear, an axe and a fist reach, the seconds of one thrust, and those that they wait for others.
        Entity foe;
        string prey;
        float swing, thrust, route;
        double given, taken; // What this fight has cost each of them.
        int missed;
        // #516. What they could not get to, until when they leave it alone, how often that was, and where it stood.
        readonly Dictionary<long,(long Until,int Times,Vec3d At)> lost=new();
        Vec3d aimed; // Where it was when they set out for it.
        double nearest; float futile; // How close they came to it, and for how long no closer.

        internal bool Guards => Read("trade")==Guard && Alive;
        internal static double Health(Entity of) => of.GetBehavior<EntityBehaviorHealth>()?.Health ?? double.MaxValue;
        internal bool Fit => GetBehavior<EntityBehaviorHealth>() is { } own && Watch.Fit(own.Health,own.MaxHealth,foe!=null);
        internal bool Undaunted => Fit || foe!=null && GetBehavior<EntityBehaviorHealth>() is { } own && Watch.Wins(own.Health,Health(foe),given,taken);
        internal Entity RunsFrom => Afraid && threat!=null ? chaser : null;
        internal bool Fights => foe!=null;
        internal Entity Foe => foe;
        internal bool Halts; // #505. Until the others are there, too.
        float held;
        internal bool FightsWith(Entity what) => ReferenceEquals(foe,what);
        // Until it comes to another place. When no way leads there either they know that after some seconds.
        internal bool GaveUp(Entity what) => lost.TryGetValue(what.EntityId,out var l) && World.ElapsedMilliseconds<l.Until && what.Pos.SquareDistanceTo(l.At)<=Watch.Close*Watch.Close;
        void LetBe(Entity what)
        {
            long now=World.ElapsedMilliseconds;
            int times=lost.TryGetValue(what.EntityId,out var l) && now-l.Until<600000 ? l.Times+1 : 1;
            lost[what.EntityId]=(now+(times==1 ? 60000 : Watch.Pause(times-1)),times,what.Pos.XYZ);
            Disengage();
        }

        // Whoever keeps watch brings a spear.
        void TakeSpear()
        {
            if (Api.Side!=EnumAppSide.Server || Carrier().Inventory[0] is not { Empty: true } hand || World.GetItem(new AssetLocation("game:spear-generic-copper")) is not { } spear) return;
            hand.Itemstack=new ItemStack(spear);
            hand.MarkDirty();
            Carrier().storeInv(); // Else the players around do not see it before the next save.
        }

        internal void Engage(Entity what)
        {
            if (ReferenceEquals(foe,what) || foe is { Alive: true } && Danger.Off(foe,Pos.XYZ)<=Danger.Off(what,Pos.XYZ)+Danger.Sight/2 || !what.Alive || HasDelivery) return;
            OurVillage?.Attacked(false);
            GetUp();
            StopAmbient();
            (foe,prey,missed,route,given,taken,held)=(what,Danger.Named(what),0,0,0,0,0);
            (nearest,futile)=(double.MaxValue,0);
        }
        void Disengage()
        {
            foe=null;
            thrust=0;
            StopAmbient();
            Write("activity","");
        }

        static double Half(Entity e) => (e.SelectionBox ?? e.CollisionBox)?.XSize/2 ?? .3;
        double Gap(Entity to) => Math.Sqrt(Math.Pow(to.Pos.X-Pos.X,2)+Math.Pow(to.Pos.Z-Pos.Z,2))-Half(to)-Half(this);
        bool Reaches(Entity to,float far) => Gap(to)<=far && Math.Abs(to.Pos.Y-Pos.Y)<1.6 && Clear(to);
        // Nobody thrusts through a wall.
        bool Clear(Entity to)
        {
            BlockSelection wall=null; EntitySelection somebody=null;
            World.RayTraceForSelection(Pos.XYZ.Add(0,1.2,0),to.Pos.XYZ.Add(0,.6,0),ref wall,ref somebody,(at,block)=>block.CollisionBoxes is { Length: >0 },_=>false);
            return wall==null;
        }

        ItemStack InHand => RightHandItemSlot?.Itemstack ?? GetBehavior<EntityBehaviorVillagerInv>()?.Inventory[0].Itemstack;
        internal double Force => Math.Max(1,InHand is { } held ? held.Collectible.GetAttackPower(held) : 0)*Sheet.Trade("fighting")*(Weary ? .8 : 1);
        float Far => Guards ? Reach : Haft;
        void Strike(Entity what)
        {
            var held=InHand;
            double power=Force;
            double before=Health(what); string name=Danger.Named(what); // Afterwards it is a dead one.
            what.ReceiveDamage(new DamageSource {Source=EnumDamageSource.Entity,SourceEntity=this,Type=held==null ? EnumDamageType.BluntAttack : EnumDamageType.PiercingAttack,
                DamageTier=held?.Collectible.ToolTier ?? 0,KnockbackStrength=.4f},(float)power);
            if (ReferenceEquals(what,foe)) given+=Math.Max(0,before-Health(what));
            if (what.Alive) return;
            if (what is EntityPlayer paid) OurVillage?.Paid(paid);
            Stat("kills",Stat("kills")+1);
            Rescued(what); // #549
            OurVillage?.Killed(this,name,what.Pos.AsBlockPos);
        }

        // Whatever is after somebody stays after them, whoever hits it. Struck by a guard it lets go, and goes for the guard.
        void Draw(Entity what)
        {
            if (!what.Alive || what.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager is not { } tasks) return;
            foreach (var task in tasks.ActiveTasksBySlot.ToArray())
                if (task is not (AiTaskFleeEntity or AiTaskFleeEntityR) && ((task as AiTaskBaseTargetable)?.TargetEntity ?? (task as AiTaskBaseTargetableR)?.TargetEntity) is { } whom && whom!=this) tasks.StopTask(task.GetType());
        }

        // True while nothing else matters.
        bool Fight(float dt,Membership authority)
        {
            if (foe==null || climb!=null) return false; // #342. Nobody lets go of the wall for a fight.
            double off=Danger.Off(foe,Pos.XYZ);
            bool there=foe.Alive && ReferenceEquals(World.GetEntityById(foe.EntityId),foe) && (foe is not EntityPlayer || authority?.Angry(foe)==true) && (off<=Watch.Close || (off<=Watch.Leaves || foe is EntityPlayer) && authority?.Within(foe.Pos.AsBlockPos,Band==null ? 0 : Membership.Outside)==true || Guards && authority?.Hunts(foe)==true);
            if (there && !Undaunted) { Fear(foe,10000); there=false; }
            if (!there || Afraid) { Disengage(); return false; }
            swing-=dt;
            bool door=ambientRoute?.Gate is { Crossing: true };
            if (!door && Reaches(foe,Far))
            {
                if (ambientMoving) StopAmbient();
                missed=0;
                (nearest,futile)=(double.MaxValue,0);
                lost.Remove(foe.EntityId);
                FacePoint(foe.Pos.XYZ,dt);
                Write("activity","Fighting "+prey);
                Write("ambient",Guards ? "balanced-spear-attack" : "balanced-melee-attack");
                if (swing<=0) (swing,thrust)=(Swing,Falls);
                else if (thrust>0 && (thrust-=dt)<=0) { Strike(foe); Draw(foe); }
                return true;
            }
            thrust=0;
            if (Halts && !door)
            {
                if (ambientMoving) StopAmbient();
                if ((held+=dt)>Tarries) { LetBe(foe); return false; }
                FacePoint(foe.Pos.XYZ,dt);
                Write("ambient","");
                Write("activity","Waiting for the other guards");
                return true;
            }
            // Behind a wall, on the other side of the water, or faster than they are.
            double apart=Math.Sqrt(Math.Pow(foe.Pos.X-Pos.X,2)+Math.Pow(foe.Pos.Z-Pos.Z,2));
            if (apart<nearest-1) (nearest,futile)=(apart,0);
            else if ((futile+=dt)>Watch.Vain && !door) { LetBe(foe); return false; }
            route-=dt;
            if (ambientMoving)
            {
                // It has moved on. On a hill or in a cave only the way over the map counts.
                double far=off<double.MaxValue ? off : apart;
                bool stale=route<=0 && !door && ambientRoute!=null && foe.Pos.SquareDistanceTo(aimed)>(far>16 ? far*far/16 : 4); // From far away the way there is not looked for again and again.
                if (!stale) AmbientWalk(dt,authority);
                if (ambientMoving && !stale) return true;
                if (!stale && !Reaches(foe,Far)) missed++;
                StopAmbient();
            }
            if (route>0) { FacePoint(foe.Pos.XYZ,dt); return true; }
            double farNow=off<double.MaxValue ? off : apart;
            route=Watch.RouteWait(farNow,missed);
            if (missed>=5 || BesideOf(foe) is not { } spot)
            {
                // Behind a wall, in a pit or on the other side of the water.
                if (missed++<5) return true;
                LetBe(foe);
                return false;
            }
            Write("ambient","");
            ambientRoute=new PassageRoute {Site=spot};
            aimed=foe.Pos.XYZ;
            ambientOwner=authority.ResolveOwner();
            ambientMoving=true;
            ambientTravelTime=0;
            ambientLabel="Going for "+prey;
            Write("activity",ambientLabel);
            return true;
        }

        // The closest place from where they reach it with what they have. A walk ends up to half a block before the middle of that place, and each blow
        // pushes it further away, so a place that is only just close enough comes last (#468). So does one where somebody else stands already.
        BlockPos BesideOf(Entity what)
        {
            var at=what.Pos.AsBlockPos; double far=Far+Half(what)+Half(this)-.1, sure=far-.6;
            double Off(BlockPos p) => Math.Sqrt(Math.Pow(p.X+.5-what.Pos.X,2)+Math.Pow(p.Z+.5-what.Pos.Z,2));
            var others=World.GetEntitiesAround(what.Pos.XYZ,4,3,e=>e is Resident && e.Alive && !ReferenceEquals(e,this)).Select(e=>e.Pos.AsBlockPos).ToHashSet();
            return (from x in Enumerable.Range(-2,5) from z in Enumerable.Range(-2,5) from y in new[] {0,1,-1}
                    let p=at.AddCopy(x,y,z) where (x!=0 || z!=0) && x*x+z*z<=5 && (Guards || Off(p)<=far)
                    orderby Off(p)>sure,others.Contains(p),Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5) select p).FirstOrDefault(p=>Footing(p));
        }

        // Whoever cannot get away hits back, with what they have in their hand or with their fists.
        bool Struggle()
        {
            if (this is Child || chaser is not { Alive: true } || !Reaches(chaser,Arm)) return false;
            Write("activity","Fighting back against "+what);
            Write("ambient","balanced-melee-attack");
            Strike(chaser);
            return true;
        }

        // The next place on their round about the houses. Not everybody goes the same way about.
        int corner=-1;
        BlockPos NextCorner(SettlementSnapshot snap)
        {
            if (snap==null) return null;
            int first=(Read("identity").GetHashCode()&0xffff);
            if (OurVillage?.Beat() is { Length: >0 } beat)
            {
                if (corner<0 || corner>=beat.Length) corner=Array.IndexOf(beat,beat.OrderBy(b=>Pos.SquareDistanceTo(b.X+.5,b.Y,b.Z+.5)).First());
                for (int tries=0;tries<beat.Length;tries++)
                {
                    corner=(corner+(first%2==0 ? 1 : beat.Length-1))%beat.Length;
                    if (Footing(beat[corner]) && !AmbientAtTarget(beat[corner])) return beat[corner];
                }
            }
            var round=Watch.Round((snap.CentreX,snap.CentreZ),snap.Features.Select(f=>(f.X,f.Z)).ToArray());
            if (corner<0 || corner>=round.Length) corner=first%round.Length;
            for (int tries=0;tries<round.Length;tries++)
            {
                corner=(corner+(first/round.Length%2==0 ? 1 : round.Length-1))%round.Length;
                // #630. A corner may lie in a house, or under its eaves. Then they walk about behind it, and not into it.
                for (int further=0;further<=Watch.Behind;further+=2)
                {
                    var (x,z)=Watch.Outward((snap.CentreX,snap.CentreZ),round[corner],further);
                    var ground=new BlockPos(x,World.BlockAccessor.GetTerrainMapheightAt(new BlockPos(x,0,z,Pos.Dimension))+1,z,Pos.Dimension);
                    for (int aside=0;aside<9;aside++)
                        foreach (int up in new[] {0,1,-1,2,-2,3})
                            if (ground.AddCopy(aside%3*(aside/3%2==0 ? 1 : -1),up,aside/3) is var spot && Footing(spot) && World.BlockAccessor.GetRainMapHeightAt(spot)<spot.Y && !AmbientAtTarget(spot)) return spot;
                }
            }
            return null;
        }
    }
}
