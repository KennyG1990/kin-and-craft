using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #702. What one can see of a pond: some of its fish, the algae on its floor, and the water in the gate. #701. And what a storm does to its wall.
    public partial class FishGate
    {
        internal const string Mark="kinandcraft.pond";
        const int Sight=48, Weeds=60;
        readonly List<Entity> shown=new(); (int X,int Y,int Z)[] cells=Array.Empty<(int,int,int)>(), floor=Array.Empty<(int,int,int)>();
        double blown=double.NaN, stay; // Stay: so many of the fish do not find the way out through a hole.
        internal int Shown => shown.Count;

        // The list of places for fish and algae, whenever the pond has another shape.
        void Lay()
        {
            cells=basin.Water.ToArray();
            floor=basin.Water.Where(p=>!basin.Water.Contains((p.X,p.Y-1,p.Z))).OrderBy(p=>GameMath.MurmurHash3Mod(p.X,p.Y,p.Z,100000)).ToArray();
        }

        // Every two seconds, at the gate that keeps the pond.
        void Display()
        {
            bool near=Sound && Api.World.NearestPlayer(Pos.X+.5,Pos.Y+.5,Pos.Z+.5) is { Entity: { } e } && e.Pos.Dimension==Pos.dimension && e.Pos.DistanceTo(Pos.ToVec3d())<Sight;
            // Whoever is gone by now: caught, killed, or lost on the way.
            foreach (var fish in shown.ToArray())
            {
                if (fish.Alive && fish.State!=EnumEntityState.Despawned) { if (!near || !Inside(fish)) Hide(fish); continue; }
                shown.Remove(fish);
                if (fish.DespawnReason?.Reason is null or EnumDespawnReason.Death or EnumDespawnReason.PickedUp or EnumDespawnReason.Expire) { life.Killed(fish.Code.ToString()); MarkDirty(); }
            }
            if (!near) return;
            // As many as there are, and never more than the settings say.
            var large=life.Shoals.Where(s=>s.Mass>=s.Kind.Full*.3f).ToArray(); int most=(int)Math.Min(Math.Clamp(Settings.Now.Fishponds.Visible,0,40),large.Sum(s=>Math.Floor(s.Count)));
            foreach (var fish in shown.Where(f=>shown.Count>most || large.All(s=>s.Kind.Code!=f.Code.ToString())).Take(1).ToArray()) Hide(fish);
            if (shown.Count<most && !life.Iced) Reveal(large);
            if (Settings.Now.Fishponds.Tide && Tide.Gather(Api.World.Calendar.TotalHours)) Beckon();
            Grow();
        }

        bool Inside(Entity fish) { var p=fish.Pos.AsBlockPos; for (int y=-1;y<=1;y++) if (basin.Water.Contains((p.X,p.Y+y,p.Z))) return true; return false; }

        void Reveal(Shoal[] large)
        {
            var random=Api.World.Rand;
            // The kind that is shown the least for its number.
            var kind=large.GroupBy(s=>s.Kind).Select(g=>(g.Key,Left: g.Sum(s=>s.Count)/(1+shown.Count(f=>f.Code.ToString()==g.Key.Code)),Count: g.Sum(s=>Math.Floor(s.Count))-shown.Count(f=>f.Code.ToString()==g.Key.Code))).Where(g=>g.Count>=1).OrderByDescending(g=>g.Left).FirstOrDefault().Key;
            if (kind==null || Api.World.GetEntityType(new AssetLocation(kind.Code)) is not { } type) return;
            for (int i=0;i<12;i++)
            {
                var c=cells[random.Next(cells.Length)]; var at=new Vec3d(c.X+.5,c.Y+.3,c.Z+.5);
                if (Api.World.BlockAccessor.GetBlock(new BlockPos(c.X,c.Y,c.Z,Pos.dimension),BlockLayersAccess.Solid).CollisionBoxes is { Length: >0 } || Api.World.GetNearestEntity(at,6,6,e=>e is EntityPlayer)!=null) continue;
                var fish=Api.World.ClassRegistry.CreateEntity(type);
                fish.Pos.SetPos(at); fish.Pos.Dimension=Pos.dimension; fish.Pos.Yaw=(float)(random.NextDouble()*Math.PI*2);
                fish.WatchedAttributes.SetString(Mark,$"{Pos.X},{Pos.Y},{Pos.Z}"); fish.Attributes.SetString("origin","fishpond");
                Api.World.SpawnEntity(fish);
                // This gate takes them away again. Otherwise one that somebody catches with a rod would look like one that the game has put away.
                foreach (var b in fish.SidedProperties.Behaviors.OfType<EntityBehaviorDespawn>().ToArray()) fish.RemoveBehavior(b);
                shown.Add(fish);
                return;
            }
        }
        // While the tide runs strongly they come to the gate, where the fresh water is.
        void Beckon()
        {
            var goal=new Vec3d(Pos.X+.5+(basin?.DX ?? 0)*1.6,Pos.Y+.2,Pos.Z+.5+(basin?.DZ ?? 0)*1.6);
            foreach (var fish in shown) if (Api.World.Rand.Next(3)==0 && fish.Pos.DistanceTo(goal)>3.5) fish.GetBehavior<EntityBehaviorTaskAI>()?.PathTraverser?.WalkTowards(goal,.012f,1.5f,()=>{},()=>{});
        }
        void Hide(Entity fish) { shown.Remove(fish); fish.Die(EnumDespawnReason.Removed); }
        void HideAll() { foreach (var fish in shown.ToArray()) Hide(fish); }

        // The algae grow on the floor one after the other, always at the same places, and go in the same order.
        void Grow()
        {
            if (floor.Length==0 || Api.World.GetBlock(new AssetLocation("kinandcraft:pondalgae")) is not { } weed) return;
            int want=(int)Math.Min(Weeds,floor.Length*.4*Math.Clamp(life.Algae/(floor.Length*.3),0,1)), changed=0; var map=Api.World.BlockAccessor;
            for (int i=0;i<Math.Min(floor.Length,2*Weeds) && changed<2;i++)
            {
                var at=new BlockPos(floor[i].X,floor[i].Y,floor[i].Z,Pos.dimension); var there=map.GetBlock(at,BlockLayersAccess.Solid);
                if (i<want && there.Id==0 && map.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index] && Api.World.Rand.Next(4)==0) { map.SetBlock(weed.Id,at); changed++; }
                else if (i>=want+4 && there==weed) { map.SetBlock(0,at,BlockLayersAccess.Solid); changed++; }
            }
        }
        // Somebody has taken some.
        internal void Picked(BlockPos at) { if (Sound && basin?.Water.Contains((at.X,at.Y,at.Z))==true) { life.Algae=Math.Max(0,life.Algae-floor.Length*.3f/Math.Max(1,Math.Min(Weeds,floor.Length*.4f))); MarkDirty(); } }

        // Once an hour, while somebody is close enough to have the land loaded. A long absence is no storm.
        void Blow(double hours)
        {
            if (double.IsNaN(blown) || hours<blown) blown=hours;
            if (hours-blown<1) return;
            blown=hours;
            if (!Settings.Now.Fishponds.Damage) return;
            float strength=PondStorm.Strength(Api.World.BlockAccessor.GetWindSpeedAt(Pos)?.Length() ?? 0); if (strength<=0) return;
            life.Clog=Math.Min(1,life.Clog+.12f*strength);
            Storm(strength,Api.World.Rand.NextDouble(),Api.World.Rand.NextDouble());
        }
        internal string Storm(float strength,double luck,double pick)
        {
            var map=Api.World.BlockAccessor; BlockPos At((int X,int Y,int Z) p) => new(p.X,p.Y,p.Z,Pos.dimension);
            var ways=basin.Wall.Select(w=>
            {
                int long_=Math.Max(Math.Abs(w.Last.X-w.First.X),Math.Abs(w.Last.Z-w.First.Z)), dx=Math.Sign(w.Last.X-w.First.X), dz=Math.Sign(w.Last.Z-w.First.Z);
                var blocks=Enumerable.Range(0,long_+1).Select(i=>(X:w.First.X+dx*i,w.First.Y,Z:w.First.Z+dz*i)).ToArray(); float hold=0;
                var states=new string(blocks.Select(b=>{ if (map.GetBlock(At(b),BlockLayersAccess.Solid) is not BlockPondWall s) return 'o'; hold+=s.Hold; return s.Cracked ? 'c' : 'w'; }).ToArray());
                return new PondStorm.Way(blocks,states,hold);
            }).ToArray();
            if (PondStorm.Hit(ways,strength,luck,pick) is not { } hit) return null;
            var at=At(hit.At); var wall=map.GetBlock(at,BlockLayersAccess.Solid);
            if (!hit.Breaks) { map.ExchangeBlock(Api.World.GetBlock(wall.CodeWithVariant("state","cracked")).Id,at); Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/rockslide"),at.X+.5,at.Y+.5,at.Z+.5,null,true,32,.7f); LookSoon(); return "cracked"; }
            map.SetBlock(0,at);
            if (at.Y<Api.World.SeaLevel && Api.World.GetBlock(new AssetLocation("game:saltwater-still-7")) is { } sea) map.SetBlock(sea.Id,at,BlockLayersAccess.Fluid);
            Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/rockslide"),at.X+.5,at.Y+.5,at.Z+.5,null,true,48,1);
            life.Flush(.15); LookSoon(); MarkDirty();
            return "broken";
        }

        // Only on the screen. Where the wall has a hole the water streams out, and stale water has a skin.
        void Signs(EntityPlayer player)
        {
            var random=Api.World.Rand;
            if (problem=="open") foreach (var p in where.Take(4))
            {
                if (player.Pos.SquareDistanceTo(p.X+.5,p.Y+.5,p.Z+.5)>40*40) continue;
                var stream=new SimpleParticleProperties(2,5,ColorUtil.ToRgba(150,240,248,252),new Vec3d(p.X+.1,p.Y+.5,p.Z+.1),new Vec3d(p.X+.9,p.Y+.95,p.Z+.9),new Vec3f(-.6f,0,-.6f),new Vec3f(.6f,.35f,.6f),.8f,.1f,.15f,.5f,EnumParticleModel.Quad) {OpacityEvolve=new EvolvingNatFloat(EnumTransformFunction.LINEAR,-150)};
                Api.World.SpawnParticles(stream);
            }
            if (!troubles.Split(',').Contains("stale")) return;
            for (int i=0;i<3;i++)
            {
                double ahead=1+random.NextDouble()*6, aside=random.NextDouble()*8-4; var at=new Vec3d(Pos.X+.5+inside.X*ahead+inside.Z*aside,Pos.Y+.9,Pos.Z+.5+inside.Z*ahead+inside.X*aside);
                if (Api.World.BlockAccessor.GetBlock(at.AsBlockPos,BlockLayersAccess.Fluid).LiquidCode!="saltwater") continue;
                var skin=new SimpleParticleProperties(1,2,ColorUtil.ToRgba(120,96,116,52),at,at.AddCopy(.6,.01,.6),new Vec3f(-.02f,0,-.02f),new Vec3f(.02f,0,.02f),4,0,.5f,1.4f,EnumParticleModel.Quad) {OpacityEvolve=new EvolvingNatFloat(EnumTransformFunction.LINEAR,-28)};
                Api.World.SpawnParticles(skin);
            }
        }
    }

    // #702. It grows by itself on the floor of a pond.
    public class BlockPondAlgae : Block
    {
        public override void OnBlockBroken(IWorldAccessor world,BlockPos at,IPlayer who,float drops=1)
        {
            base.OnBlockBroken(world,at,who,drops);
            if (who!=null && world.Api is ICoreServerAPI server) foreach (var gate in Ponds.Of(server).Gates.Where(g=>g.Near(at)).ToArray()) if (gate.Keeper()==gate) gate.Picked(at);
        }
        // Without its floor it goes.
        public override void OnNeighbourBlockChange(IWorldAccessor world,BlockPos at,BlockPos from)
        {
            if (from.Y<at.Y && !world.BlockAccessor.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index]) world.BlockAccessor.SetBlock(0,at,BlockLayersAccess.Solid);
            else base.OnNeighbourBlockChange(world,at,from);
        }
    }
}
