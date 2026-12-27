using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #503. Food that spoils becomes rot. In a chest it takes the room of something else for ever, and whoever has some in their pockets
    // cannot carry anything. So somebody of the camp takes it out of there and throws it away, off the paths and away from the houses.
    // #640. The same goes for an axe of flint that is worn out.
    internal sealed partial class Membership
    {
        const double Sniffs=.25; // Hours of the world from one look into the chests to the next.
        double nextRot;
        void WatchRot(Register v,IPlayer self,Resident[] people)
        {
            if (Hour<nextRot && nextRot-Hour<=1 || people.Any(p=>p.Meal is { Rotten: true })) return;
            nextRot=Hour+Sniffs;
            bool Free(Resident p) => p.Meal==null && p.CanTend && !p.InBed && p.Tends==null && p.Keeps==null;
            // What somebody carries first. Then what lies in the chests that everybody here uses.
            var who=people.FirstOrDefault(p=>Free(p) && p.CarriesRot);
            Site chest=null;
            if (who==null)
            {
                var free=people.Where(p=>Free(p) && !p.Guards && p.FreePockets(Duties.Training(p.Read("trade")))>0).ToArray();
                (chest,who)=Piles.Append(Trunk).Concat((v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values)).Where(p=>p!=null).Distinct()
                    .Where(p=>ChestAt(p,self)?.Any(Resident.IsRot)==true)
                    .Select(p=>(p,free.Where(f=>Serves(f,p)).MinBy(f=>Math.Pow(f.Pos.X-p.X,2)+Math.Pow(f.Pos.Z-p.Z,2)))).FirstOrDefault(c=>c.Item2!=null);
            }
            if (who!=null && Dump(v,who,self,chest) is { } there) who.Meal=new(chest,Meal.Rot,0,there);
        }

        // Where nobody walks, builds or lives.
        Site Dump(Register v,Resident who,IPlayer self,Site chest)
        {
            var map=api.World.BlockAccessor; var c=v.Centre; var can=Reach(who,self,c);
            var (x0,z0)=chest==null ? (who.Pos.X,who.Pos.Z) : (chest.X+.5,chest.Z+.5);
            return (from n in Enumerable.Range(0,24) from far in new[] {14,18,22}
                    let x=c.X+(int)Math.Round(Math.Cos(n*Math.PI/12)*far) let z=c.Z+(int)Math.Round(Math.Sin(n*Math.PI/12)*far)
                    orderby Math.Pow(x-x0,2)+Math.Pow(z-z0,2)
                    let p=new BlockPos(x,map.GetTerrainMapheightAt(new BlockPos(x,0,z,c.Dimension))+1,z,c.Dimension)
                    let s=new Site(x,p.Y,z,c.Dimension)
                    where Math.Abs(p.Y-c.Y)<=8 && !Shunned(x,z) && !IsPath(map.GetBlock(p.DownCopy())) && who.Sits(p) && !AtBuilding(p) && who.MayHandle(p,self) && can(s)
                    select s).FirstOrDefault();
        }
    }

    public partial class Resident
    {
        internal static bool IsRot(ItemSlot s) => !s.Empty && (s.Itemstack.Collectible.Code.ToString()==Meal.Rot || Done(s));
        static bool Done(ItemSlot s) => Plain(s)==FlintAxe && s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)<=Trade.Worn;
        internal bool CarriesAxe => Carrier()?.Inventory?.Any(s=>Fells(s,Trade.Worn))==true;
        internal bool CarriesRot => Carrier()?.Inventory?.Any(IsRot)==true;

        // True while they are at it.
        bool ThrowAway(Meal m,Membership authority)
        {
            bool Ends() { Write("activity",""); Meal=null; return false; }
            if (World.ElapsedMilliseconds-mealSince>Overdue) { authority.Unserved(this,m.Chest); return Ends(); }
            if (!CarriesRot)
            {
                if (m.Chest==null) return Ends();
                if (Reaches(m.Chest))
                {
                    if (authority.ResolveOwner() is { } self && authority.ChestAt(m.Chest,self) is { } chest && Carrier()?.Inventory is { } pack)
                        foreach (var rot in chest.Where(IsRot))
                        {
                            if (Pockets(pack,Duties.Training(Read("trade"))).FirstOrDefault(s=>s.Empty) is not { } to) break;
                            to.Itemstack=rot.TakeOutWhole();
                            rot.MarkDirty(); to.MarkDirty(); Carrier().storeInv();
                        }
                    if (CarriesRot) return true;
                    authority.Unserved(this,m.Chest);
                    return Ends();
                }
                if (ambientPause>0) return false;
                if (ResolveWalkableTarget(new BlockPos(m.Chest.X,m.Chest.Y,m.Chest.Z,m.Chest.Dimension)) is not { } side || AmbientAtTarget(side)) { authority.Unserved(this,m.Chest); return Ends(); }
                GoTo(side,authority.ResolveOwner() is { } keeper && authority.ChestAt(m.Chest,keeper)?.FirstOrDefault(IsRot) is { } first && Done(first) ? "Fetching a worn-out axe" : "Clearing out what has rotted",authority);
                return true;
            }
            if (!seated && !Near(m.Seat))
            {
                seated=true;
                ambientPause=0;
                GoTo(new BlockPos(m.Seat.X,m.Seat.Y,m.Seat.Z,m.Seat.Dimension),Carrier().Inventory.Where(IsRot).All(Done) ? "Throwing away a worn-out axe" : "Throwing away what has rotted",authority);
                return true;
            }
            // There, or as close as they got. In the middle of the camp they keep it, and try again later.
            if (Near(m.Seat))
                foreach (var rot in Carrier().Inventory.Where(IsRot))
                {
                    World.SpawnItemEntity(rot.TakeOutWhole(),Pos.XYZ.Add(0,1,0),new Vec3d(Math.Sin(Pos.Yaw)*.12,.1,Math.Cos(Pos.Yaw)*.12));
                    rot.MarkDirty(); Carrier().storeInv();
                }
            return Ends();
        }
    }
}
