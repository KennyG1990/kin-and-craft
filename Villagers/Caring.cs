using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        readonly HashSet<string> called=new(); // They end what they are at, and then they go to a child.
        readonly HashSet<string> kept=new(), keeping=new(); // Who stays at a place for a while.
        readonly Dictionary<(string Child,string Who),double> failed=new(); // Who did not get to a child, and until when somebody else goes.
        Dictionary<Site,int> bedHouses; double nextBedHouses;

        internal bool Called(Resident who) => who.Tends!=null || who.Meal!=null || called.Contains(who.Read("identity"));

        // Everybody whom nothing keeps any more is free again, whatever the reason was.
        void LetGo()
        {
            foreach (string id in kept.Where(i=>!keeping.Contains(i))) if (Loaded(id) is { } p) p.Keeps=null;
            kept.Clear(); kept.UnionWith(keeping); keeping.Clear();
        }
        void Hold(Resident p,Site at,string doing)
        {
            string id=p.Read("identity");
            called.Add(id); keeping.Add(id);
            p.Keeps=p.CanTend || p.Keeps!=null ? (at,doing) : null;
        }

        // Whether two beds are in one house. A player builds houses that nobody here has a plan of, so close by counts too.
        bool OneRoof(Register v,string one,string two)
        {
            if (v.Active(one,Hour)?.Terms.Bed is not { } a || v.Active(two,Hour)?.Terms.Bed is not { } b || a.Dimension!=b.Dimension) return false;
            if (Math.Abs(a.Y-b.Y)<4 && Math.Pow(a.X-b.X,2)+Math.Pow(a.Z-b.Z,2)<49) return true;
            if (bedHouses==null || Hour>=nextBedHouses || nextBedHouses-Hour>1) { bedHouses=HouseOfBed(v); nextBedHouses=Hour+.5; }
            return bedHouses.GetValueOrDefault(a) is >0 and var house && house==bedHouses.GetValueOrDefault(b);
        }

        // #460. Each second.
        void Tend(Register v)
        {
            called.Clear();
            var gone=api.World.LoadedEntities.Values.OfType<Resident>().Where(p=>p.Tends!=null).ToList();
            foreach (var kid in Families.Kids.Where(k=>k.Age<=Family.Small))
            {
                if (Loaded(kid.Id) is not Child { Alive: true } child) continue;
                var carers=Orphans.Carers(kid,Families);
                // Whoever did not get there, or was kept from it, lets somebody else go for an hour, and works meanwhile.
                foreach (var p in gone.Where(p=>p.Tends==child))
                {
                    bool lost=p.Seeking>Care.OnTheWay;
                    if (lost) failed[(kid.Id,p.Read("identity"))]=Hour+1;
                    if (lost || p.Assigned || p.InBed || !carers.Contains(p.Read("identity"))) p.Tends=null;
                }
                double late=Care.Late(kid.Age,Hour-(child.Cared is >=0 and var last ? last : kid.Born));
                if (late<0 && child.Helpless && child.Needs.Lacks.Length>0) late=0; // It cries.
                if (late<0) continue;
                // Whoever sleeps in the same house hears it.
                if (carers.Any(id=>Loaded(id)?.InBed==true && OneRoof(v,id,kid.Id))) { if (late>=0) child.Needs=child.Needs.Visited(); child.Cared=Hour; continue; }
                bool Can(string id) => !failed.TryGetValue((kid.Id,id),out double until) || Hour>=until || until-Hour>2;
                var turns=Care.Called(carers.Select(id=>(id,Can(id) && Loaded(id) is { Alive: true } p && p.Pos.Dimension==child.Pos.Dimension && (v.Active(id,Hour)!=null || kid.Mother==id || kid.Father==id))),late); // A parent whose agreement has ended is still a parent.
                var people=turns.Select(Loaded).Where(p=>p!=null).ToArray();
                if (people.Any(p=>p.Tends==child)) continue;
                if (people.FirstOrDefault(p=>p.Tends==null && p.CanTend) is { } goes) goes.Tends=child;
                else foreach (string id in turns) called.Add(id);
            }
        }

        readonly Dictionary<(string Child,string Who),(int Times,double Hour)> asked=new(); // How often a child set out for somebody, and when it did so last.
        // They do not get to everybody: somebody is on a roof, or behind a door that is locked. After three times it is the turn of the others for an hour.
        internal void Asks(Resident child,Resident who)
        {
            var key=(child.Read("identity"),who.Read("identity"));
            asked[key]=(asked.TryGetValue(key,out var was) && Hour-was.Hour is >=0 and <1 ? was.Times+1 : 1,Hour);
        }
        internal void Found(Resident child,Resident who) => asked.Remove((child.Read("identity"),who.Read("identity")));
        bool ForNothing(Resident child,Resident who) => asked.TryGetValue((child.Read("identity"),who.Read("identity")),out var was) && was.Times>2 && Hour-was.Hour is >=0 and <1;

        // #461. To whom a child goes that lacks something, and what for. To those who raise it first, when they are not far down in a mine.
        internal (Resident Who,string Why)? Wanted(Resident who)
        {
            if (who is not Child { Helpless: false } child) return null;
            // Now and then they go to another child without lacking anything, simply because it is there.
            if ((child.Needs.Wants ?? ((api.World.ElapsedMilliseconds/60000+child.EntityId)%3==0 ? "play" : null)) is not { } wants) return null;
            var kid=Families.Of(child.Read("identity")); var carers=kid==null ? Array.Empty<string>() : Orphans.Carers(kid,Families).ToArray();
            double Far(Resident p) => p.Pos.SquareDistanceTo(child.Pos);
            var to=api.World.LoadedEntities.Values.OfType<Resident>().Where(p=>p!=child && p.Alive && !p.InBed && !p.Helpless && p.Pos.Dimension==child.Pos.Dimension && LivesHere(p.Read("identity")) &&
                    (p is Child)==(wants=="play") && !ForNothing(child,p) && Math.Abs(p.Pos.Y-child.Pos.Y)<8 && Far(p)<48*48 && !Shunned(p.Pos.AsBlockPos.X,p.Pos.AsBlockPos.Z))
                .OrderBy(p=>carers.Contains(p.Read("identity")) ? 0 : 1).ThenBy(Far).FirstOrDefault();
            return to==null ? null : (to,wants switch { "food"=>$"Asking {to.GetName()} for something to eat", "company"=>"Looking for "+to.GetName(), _=>"Playing with "+to.GetName() });
        }

        readonly Dictionary<string,Site> cots=new(); // By the mother: where the child is going to lie.
        double nextCot;

        // Beside the bed of the child, or asleep in her own.
        bool Home(Couple c) => Loaded(c.Mother) is { } mother && (mother.InBed || cots.TryGetValue(c.Mother,out var cot) && mother.Stands(cot));

        // #459. Some hours before the birth the mother goes home and stays there. The father comes when it is time.
        void StayHome(Register v)
        {
            var soon=Families.Couples.Where(c=>Care.Stays(c.Due,Hour)).ToArray();
            foreach (string id in cots.Keys.Where(id=>soon.All(c=>c.Mother!=id)).ToArray()) cots.Remove(id);
            if (soon.Length==0) return;
            bool look=Hour>=nextCot || nextCot-Hour>1;
            if (look) nextCot=Hour+.25;
            foreach (var c in soon)
            {
                if (Loaded(c.Mother) is not { Alive: true } mother) continue;
                if (look && Founder.Beside(mother,v.Owner) is { } self && (!cots.TryGetValue(c.Mother,out var one) || !Available(v,self,one) || !Indoors(one)))
                {
                    if (Cot(v,self,c.Mother,c.Father) is { } cot && Indoors(cot)) cots[c.Mother]=cot; else cots.Remove(c.Mother); // Without a bed nobody waits. Somebody has to make one.
                }
                if (!cots.TryGetValue(c.Mother,out var at)) continue;
                Hold(mother,at,"Waiting for the child");
                if (Hour>=c.Due-.5 && Loaded(c.Father) is { Alive: true } father) Hold(father,at,"Staying with "+mother.GetName());
            }
        }
    }

    public partial class Resident
    {
        // #459. Where they stay for a while, and what they do there.
        internal (Site At,string Doing)? Keeps;
        // Right beside the bed is good enough. Not every place in a room counts as indoors, such as one at an open doorway, and then they would go for a walk again.
        internal bool Stands(Site p) => !ambientMoving && Near(p) && (IsUnderRoof() || ResolveWalkableTarget(new BlockPos(p.X,p.Y,p.Z,p.Dimension)) is { } spot && AmbientAtTarget(spot));
        internal double Hale => GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>()?.MaxHealth ?? 1;
        internal bool Near(Site p) => p.Dimension==Pos.Dimension && Math.Abs(p.Y-Pos.Y)<1.8 && Math.Pow(p.X+.5-Pos.X,2)+Math.Pow(p.Z+.5-Pos.Z,2)<6.3;
        bool Keep(float dt,Membership authority)
        {
            if (Keeps is not { } stay || authority==null || !CanTend) return false;
            if (Stands(stay.At))
            {
                if (World.GetNearestEntity(Pos.XYZ,4,2,e=>e is Resident { Alive: true, Keeps: not null } && e!=this) is { } with) FacePoint(with.Pos.XYZ,dt);
                Write("activity",stay.Doing);
                Write("ambient",(int)(World.ElapsedMilliseconds/9000+EntityId)%2==0 ? "balanced-idlelook" : "balanced-nod");
                return true;
            }
            if (ambientPause>0) return false; // They did not get there just now.
            if (ResolveWalkableTarget(new BlockPos(stay.At.X,stay.At.Y,stay.At.Z,stay.At.Dimension)) is not { } spot || AmbientAtTarget(spot)) return false;
            GoTo(spot,"Going home",authority);
            return true;
        }
        void GoTo(BlockPos spot,string label,Membership authority)
        {
            ambientOwner=authority.ResolveOwner();
            ambientVisitingPeer=false;
            ambientLabel=label;
            ambientRoute=new PassageRoute {Site=spot};
            ambientMoving=true;
            ambientTravelTime=0;
            Write("ambient","");
            Write("activity",label);
        }

        // The hour in which somebody was with this child last.
        internal double Cared { get => Attributes.GetDouble(Key+"cared",-1); set => Attributes.SetDouble(Key+"cared",value); }

        Child tends;
        long tendsSince; float beside;
        internal Child Tends { get => tends; set => (tends,tendsSince,beside)=(value,World.ElapsedMilliseconds,0); }
        // How many seconds they have been on the way. While they are there it does not count.
        internal double Seeking => tends==null || beside>0 ? 0 : (World.ElapsedMilliseconds-tendsSince)/1000.0;
        internal bool CanTend => Alive && !Assigned && !HasDelivery && action==null && OpenOrder==null && climb==null && wayOut==null && !flight && foe==null && MountedOn==null && !InTalk;

        bool Beside(Entity who,double far) => Math.Abs(who.Pos.Y-Pos.Y)<1.8 && Math.Pow(who.Pos.X-Pos.X,2)+Math.Pow(who.Pos.Z-Pos.Z,2)<far*far;
        // A child that can walk stands still for whoever comes to it. Otherwise it would be somewhere else each time.
        Resident comes; long comesUntil;
        internal void Await(Resident who) => (comes,comesUntil)=(who,World.ElapsedMilliseconds+1500);
        bool Awaits(float dt)
        {
            if (comes==null || World.ElapsedMilliseconds>comesUntil || ambientMoving && ambientRoute?.Gate is { Crossing: true }) return false;
            if (ambientMoving) StopAmbient();
            FacePoint(comes.Pos.XYZ,dt);
            if (comes.beside>0) { Write("activity","Sitting with "+comes.GetName()); Write("ambient","balanced-sitfloor"); }
            else if (comes.Playing)
            {
                Write("activity","Playing with "+comes.GetName());
                Write("ambient","balanced-laugh"); // A child makes one of its games of it.
            }
            return true;
        }

        // True while they are with a child, or on the way to it.
        bool Tend(float dt,Membership authority)
        {
            if (tends==null) return Keep(dt,authority);
            if (!tends.Alive || !ReferenceEquals(World.GetEntityById(tends.EntityId),tends) || authority==null) { Tends=null; return false; }
            var at=tends.Pos.XYZ;
            if (Beside(tends,2))
            {
                FacePoint(at,dt);
                Write("activity","Sitting with "+tends.GetName());
                Write("ambient","balanced-sitfloor"); // #319. Only children know how to squat.
                if ((beside+=dt)<Care.Stay) return true;
                tends.Cared=World.Calendar.TotalHours;
                tends.Needs=tends.Needs.Visited();
                Tends=null;
                Write("ambient","");
                Write("activity","");
                return false;
            }
            beside=0;
            if (ambientPause>0) return false; // No way there just now. After a while somebody else goes.
            if (ResolveWalkableTarget(tends.Pos.AsBlockPos) is not { } spot || AmbientAtTarget(spot)) { ambientPause=2; return false; }
            GoTo(spot,"Looking after "+tends.GetName(),authority);
            return true;
        }
    }
}
