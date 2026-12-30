using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // What the page with the map of the land asks for, and what it gets. Ground and Rest say what the window knows already.
    internal sealed record LandAsk(string Of=null,string What=null,string Kind=null,int[] Box=null,int Id=0,string Text=null,int Ground=0,int Rest=0);
    // Something that stands, is being built or is planned. Rows are its blocks as x, z and how long each row is.
    internal sealed record LandPlace(string Plan,string State,int[] Rows);
    internal sealed record LandPerson(string Name,string Trade,int X,int Z);
    // Without Plots nothing but the ground and the people is new.
    internal sealed record LandReply(string Id,string Name,int X,int Y,int Z,int[] Around,byte[] Ground,int GroundAt,bool More,LandPerson[] People,int Rest,int[] Plots=null,int Due=0,LandPlace[] Places=null,Zone[] Zones=null,bool Draws=false,string Problem=null);

    // What the ground looks like from above.
    internal enum GroundLook : byte { Unknown, Grass, Soil, Sand, Gravel, Rock, Snow, Forest, Water, Deep, Field, Path, Timber, Masonry, Roof, Ice, Other }

    internal sealed partial class Membership
    {
        const int PlotBytes=256*2, AtOnce=48, Anew=10000; // Bytes of one plot, plots in one answer, and how old a look may be.
        string ZonesKey => Kept("zones");
        Zones zones; int zoned;
        internal Zones Zoned => zones??=Zones.Read(save.GetData(ZonesKey));
        void Zone(Zones now) { zones=now; zoned++; save.StoreData(ZonesKey,now.Save()); }

        readonly Dictionary<(int X,int Z),(byte[] Look,int At,long When)> ground=new(); int groundAt;
        (int[] Of,(int X,int Z)[] Shown) shows;
        (Register Of,Wall Ring,LandPlace[] It,int Turn) places;

        internal LandReply Survey(IPlayer who,LandAsk ask)
        {
            if (Read() is not { } v) return new(null,null,0,0,0,null,null,0,false,null,0,Problem:"village");
            bool inside=May(v,who,Right.See), draws=May(v,who,Right.Build); string problem=null;
            if (ask.What!=null)
            {
                if (!draws) problem="owner";
                else
                {
                    var (now,no)=ask.What switch
                    {
                        "zone" when ask.Box is { Length: 4 } b => Zoned.Draw(ask.Kind ?? "",(b[0],b[1]),(b[2],b[3]),(x,z)=>v.Estate.Has(x,z)),
                        "turn" => Zoned.Turn(ask.Id,ask.Kind), "call" => Zoned.Call(ask.Id,ask.Text), "drop" => Zoned.Drop(ask.Id), _ => (null,"kind")
                    };
                    if (now==null) problem=no; else { Zone(now); nextHouse=Math.Min(nextHouse,Hour+.25); sheltered.Clear(); } // What had no place can have one now.
                }
            }
            var (around,look,more)=Ground(v,ask.Of==v.Id ? ask.Ground : 0);
            // The people move all the time, and everything else hardly ever.
            var people=!inside ? null : api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r.Pos.Dimension==v.Centre.Dimension && Ours(r)).Select(r=>new LandPerson(r.GetName(),r.Read("trade"),(int)Math.Floor(r.Pos.X),(int)Math.Floor(r.Pos.Z))).ToArray();
            Lay(v);
            int rest=HashCode.Combine(places.Turn,zoned,inside,draws,v.Name)|1; string id=v.Id;
            if (problem==null && ask.Of==id && ask.Rest==rest) return new(id,v.Name,v.Centre.X,v.Centre.Y,v.Centre.Z,around,look,groundAt,more,people,rest);
            return new(id,v.Name,v.Centre.X,v.Centre.Y,v.Centre.Z,around,look,groundAt,more,people,rest,v.Plots ?? v.Estate.Kept,Estate.Due(Living(v)),places.It,inside ? Zoned.All.ToArray() : Array.Empty<Zone>(),draws,problem);
        }

        // Why there is no place, when the player's own zones are the reason.
        string Full(string kind) => Zoned.All.Count==0 ? "" : Zoned.Any(kind) ? ". The zone for it is full" : ". All land that is left is meant for something else";

        // Everything that they have planned or built, by the blocks that it takes. What stands in there is on the map of the buildings.
        void Lay(Register v)
        {
            var ring=TheirWall;
            if (ReferenceEquals(places.Of,v) && ReferenceEquals(places.Ring,ring)) return;
            static int[] Rows(IEnumerable<(int X,int Z)> of)
            {
                var rows=new List<int>();
                foreach (var (x,z) in of.Distinct().OrderBy(c=>c.Z).ThenBy(c=>c.X)) if (rows.Count>0 && rows[^2]==z && rows[^3]+rows[^1]==x) rows[^1]++; else rows.AddRange(new[] {x,z,1});
                return rows.ToArray();
            }
            var all=new List<LandPlace>();
            foreach (var b in (v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Quit))
                try { var plan=Standing(b); all.Add(new(b.Plan,b.Razes ? "razes" : b.Done ? "stands" : "builds",Rows(Ringwork.OfWall(b.Plan) || b.Plan==PondPlan.Name ? plan.Pieces.Where(p=>!p.Digs).Select(p=>(p.At.X,p.At.Z)) : plan.Space.Select(c=>(c.X,c.Z))))); }
                catch (InvalidOperationException) { } // Its plan is not here any more.
            foreach (var part in ring?.Parts ?? Array.Empty<WallPart>())
                if (Of(v,part)==null && Building.Drawn(part.Drawing) is { } drawn) all.Add(new(part.Name,"planned",Rows(drawn.Moved(new(part.At.X,part.At.Y,part.At.Z)).Pieces.Where(p=>!p.Digs).Select(p=>(p.At.X,p.At.Z)))));
            places=(v,ring,all.ToArray(),places.Turn+1);
        }

        // The plots that changed since the window looked last. Each answer looks at a few of them anew, so that nobody ever waits for it.
        (int[] Around,byte[] Look,bool More) Ground(Register v,int since)
        {
            if (!ReferenceEquals(shows.Of,v.Plots) || shows.Shown==null)
                shows=(v.Plots,v.Estate.Plots.SelectMany(p=>from x in Enumerable.Range(-1,3) from z in Enumerable.Range(-1,3) select (X:p.X+x,Z:p.Z+z)).Distinct().OrderBy(p=>Estate.Off(v.Centre,p)).ToArray());
            var watch=Stopwatch.StartNew(); long now=api.World.ElapsedMilliseconds; int dimension=v.Centre.Dimension;
            foreach (var p in shows.Shown.Where(p=>!ground.TryGetValue(p,out var known) || now-known.When>Anew).OrderBy(p=>ground.TryGetValue(p,out var known) ? known.When : long.MinValue).ToArray())
            {
                if (watch.Elapsed.TotalMilliseconds>3) break;
                bool had=ground.TryGetValue(p,out var before);
                if (From(p,v.Centre) is not { } look) { ground[p]=had ? before with {When=now} : (null,0,now); continue; } // Nobody is there. It stays as it was.
                ground[p]=had && before.Look!=null && before.Look.AsSpan().SequenceEqual(look) ? before with {When=now} : (look,++groundAt,now);
            }
            var news=shows.Shown.Where(p=>ground.TryGetValue(p,out var known) && known.Look!=null && known.At>since).ToArray();
            bool more=news.Length>AtOnce || shows.Shown.Any(p=>!ground.ContainsKey(p));
            if (news.Length==0) return (Array.Empty<int>(),Array.Empty<byte>(),more);
            // The oldest first, and then the window knows all up to the last one of them.
            news=news.OrderBy(p=>ground[p].At).Take(AtOnce).ToArray();
            using var packed=new MemoryStream();
            using (var pack=new DeflateStream(packed,CompressionLevel.Fastest,true)) foreach (var p in news) pack.Write(ground[p].Look,0,PlotBytes);
            return (news.SelectMany(p=>new[] {p.X,p.Z,ground[p].At}).ToArray(),packed.ToArray(),more);
        }

        // One plot from above: for each block what lies on top, and how high, counted from 128 at the middle of the community. Null when nobody is there.
        byte[] From((int X,int Z) p,Site middle)
        {
            var map=api.World.BlockAccessor; var at=new BlockPos(middle.Dimension); int x=p.X*Estate.Size, z=p.Z*Estate.Size;
            if (map.GetMapChunkAtBlockPos(at.Set(x,middle.Y,z))==null) return null;
            var look=new byte[PlotBytes];
            for (int b=0;b<Estate.Size;b++) for (int a=0;a<Estate.Size;a++)
            {
                int y=map.GetRainMapHeightAt(x+a,z+b);
                if (map.GetChunkAtBlockPos(at.Set(x+a,y,z+b))==null) return null;
                var block=map.GetBlock(at); int n=(b*Estate.Size+a)*2;
                if (block.Id==0 || block.Replaceable>=6000 && block.BlockMaterial is not EnumBlockMaterial.Leaves) block=map.GetBlock(at.Set(x+a,y-1,z+b)) is { Id: >0 } below ? below : block; // Grass and flowers.
                var wet=map.GetBlock(at.Set(x+a,y,z+b),BlockLayersAccess.Fluid);
                look[n]=(byte)(wet.IsLiquid() ? y-map.GetTerrainMapheightAt(at)>3 ? GroundLook.Deep : GroundLook.Water : Surface(block));
                look[n+1]=(byte)Math.Clamp(y-middle.Y+128,1,255);
            }
            return look;
        }
        static GroundLook Surface(Block block)
        {
            string path=block.Code?.Path ?? "", first=block.FirstCodePart() ?? "";
            if (first is "soil" or "forestfloor") return path.EndsWith("-none") || path.Contains("-none-") ? GroundLook.Soil : GroundLook.Grass;
            if (first=="farmland" || first=="crop") return GroundLook.Field;
            if (path.Contains("path") || first=="packeddirt") return GroundLook.Path;
            if (path.StartsWith("slantedroofing") || first.Contains("thatch")) return GroundLook.Roof;
            if (path.StartsWith("log-grown") || block.BlockMaterial==EnumBlockMaterial.Leaves) return GroundLook.Forest;
            return block.BlockMaterial switch
            {
                EnumBlockMaterial.Soil => GroundLook.Soil, EnumBlockMaterial.Sand => GroundLook.Sand, EnumBlockMaterial.Gravel => GroundLook.Gravel, EnumBlockMaterial.Snow => GroundLook.Snow, EnumBlockMaterial.Ice => GroundLook.Ice,
                EnumBlockMaterial.Plant => GroundLook.Grass, EnumBlockMaterial.Wood => GroundLook.Timber, EnumBlockMaterial.Stone or EnumBlockMaterial.Ore => Plain.Natural(block) ? GroundLook.Rock : GroundLook.Masonry,
                EnumBlockMaterial.Brick or EnumBlockMaterial.Ceramic or EnumBlockMaterial.Mantle => GroundLook.Masonry, _ => GroundLook.Other
            };
        }
    }
}
