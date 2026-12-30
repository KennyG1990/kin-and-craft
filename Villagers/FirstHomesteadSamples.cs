using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        const string SurfaceMetal="nugget-nativecopper";

        // #819. Two twenty-nugget casts come before deeper mining. A gathering
        // job can bring other loose goods back with the ore. Leave room for
        // every pack slot, even if the known sample is only one nugget.
        static Site SampleStore(string order,string tag,Site basket,Site centre)
        {
            if (string.IsNullOrWhiteSpace(order) || basket==null || centre is not { Dimension:0 } ||
                tag?.Split(' ') is not [var id,var a,var b,var c,var d] || id!=order ||
                !int.TryParse(a,out int x) || !int.TryParse(b,out int y) || !int.TryParse(c,out int z) ||
                !int.TryParse(d,out int dim) || Math.Abs((long)x-centre.X)>SettlementLogic.HorizontalRadius ||
                Math.Abs((long)z-centre.Z)>SettlementLogic.HorizontalRadius ||
                Math.Abs((long)y-centre.Y)>SettlementLogic.VerticalRadius || !SettlementLogic.InBounds(centre,dim,x,y,z) ||
                dim!=basket.Dimension || tag!=$"{order} {x} {y} {z} {dim}") return null;
            var at=new Site(x,y,z,dim);
            return at==basket ? null : at;
        }

        static bool RoomForSamples(Stock[] bin,int pockets,bool busy)
        {
            if (busy || pockets!=6 || bin is not {Length:8} ||
                bin.Count(s=>s.Code==null && s.Count==0 && s.Holds==null)<6) return false;
            long saved=0;
            foreach (var stack in bin.Where(s=>s.Code!=null))
            {
                if (stack.Holds!=null || stack.Count<=0 || !stack.Code.StartsWith("game:",StringComparison.Ordinal)) return false;
                string good=Codes.Short(stack.Code);
                if (stack.Code!=Codes.Full(good) || Find.For(good) is not {Digs:false,Lays:>0}) return false;
                if (good==SurfaceMetal) saved+=stack.Count;
            }
            return saved<40;
        }

        static bool SampleVisible(string code,string drop,int height,int ground,bool clear) =>
            clear && ground>0 && (long)height-ground is 0 or 1 &&
            code?.StartsWith("game:looseores-nativecopper-",StringComparison.Ordinal)==true &&
            code.EndsWith("-free",StringComparison.Ordinal) && drop==SurfaceMetal;

        static bool SampleBusy(Site bin,bool uses,IEnumerable<Site> planned) =>
            uses || planned?.Contains(bin)==true;

        static bool SameSample(Site requested,Site current,string code,string drop,int ground,
            bool dry,bool allowed,bool visible,bool reserved) =>
            requested!=null && requested==current && allowed && !reserved &&
            SampleVisible(code,drop,current.Y,ground,dry && visible);

        // One ledger for this live village. Only the original worker may
        // return the observed drop to this exact inventory. A lost record on
        // reload must be reconciled, never reconstructed from a similar stack.
        sealed class SampleOrders
        {
            sealed record Receipt(Site From,Site To,object Worker,object Pack,object Inventory,int Quantity);
            readonly Dictionary<Guid,Receipt> issued=new();

            internal bool Pickup(string job,Site at,Site bin,object worker,object pack,object store,
                string item,int rolled,int debited,bool gone,Stock[] before,Stock[] after)
            {
                if (!Guid.TryParseExact(job,"N",out var id) || id==Guid.Empty || at==null || bin==null ||
                    at==bin || at.Dimension!=bin.Dimension || worker==null || pack==null || store==null ||
                    ReferenceEquals(pack,store) || !gone || item!="game:nugget-nativecopper" ||
                    rolled is <1 or >3 || debited!=rolled || before is not {Length:6} ||
                    before.Any(p=>p.Code!=null || p.Count!=0 || p.Holds!=null) || !Exact(after,rolled)) return false;
                return issued.TryAdd(id,new(at,bin,worker,pack,store,rolled));
            }

            internal static bool Exact(Stock[] pack,int count) =>
                pack is { Length:6 } && pack.All(s=>s.Holds==null && (s.Code==null ? s.Count==0 :
                    s.Code=="game:nugget-nativecopper" && s.Count==count)) && pack.Count(s=>s.Code!=null)==1;

            internal bool BeginDeposit(string job,Site at,Site bin,object worker,object pack,object store,
                Stock[] actual,bool busy,Stock[] pockets)
            {
                if (!Guid.TryParseExact(job,"N",out var id) || !issued.TryGetValue(id,out var receipt) ||
                    receipt==null || receipt.From!=at || receipt.To!=bin || !ReferenceEquals(receipt.Worker,worker) ||
                    !ReferenceEquals(receipt.Pack,pack) || !ReferenceEquals(receipt.Inventory,store) ||
                    !RoomForSamples(actual,6,busy) || !Exact(pockets,receipt.Quantity)) return false;
                // Keep the spent ticket, release all live references before callbacks.
                issued[id]=null;
                return true;
            }
        }

        // The optional pickup and deposit hooks belong to SideJobs. Without
        // both, a normal loose-goods trip may move on to unrelated materials.
        partial void SpecificSampleSupport(ref bool supported);
        partial void DispatchSample(Resident worker,IPlayer owner,Site store,Site lead,ref bool started);

        // No shaft is opened here. The saved location is a lead on the surface,
        // never evidence of a deposit or of a prospecting pick reading.
        bool FirstCopper(Register v,Resident worker,IPlayer owner,Building house,Site first,Piece[] left,
            Stock[] stock,Resident[] others,Lying land)
        {
            bool supported=false;
            SpecificSampleSupport(ref supported);
            if (!supported || worker.Read("oreBasket")=="" || !DoorWaiting(left,stock) || house.Room || house.Razes || house.Done ||
                v.Buildings?.Count(b=>!b.Quit)!=1 ||
                owner.WorldData?.CurrentGameMode!=EnumGameMode.Survival || owner.Entity?.Alive!=true ||
                owner.Entity.Pos.Dimension!=v.Centre.Dimension || worker.InTalk || worker.Asked!=0 || worker.Told ||
                worker.Settling || worker.HasDelivery || worker.Read("unsettled")!="" || !worker.CanSupplyHome() ||
                v.Home(house.Person) is not {Duty:"builder"} builder || !builder.Places.ContainsValue(first) ||
                SampleStore(house.Id,worker.Read("oreBasket"),first,v.Centre) is not { } bin ||
                v.Workplaces.Any(w=>w.Places.ContainsValue(bin) || w.Person!=house.Person && w.Places.ContainsValue(first)) ||
                ToolChest(v,"saw",owner)!=null || others.Any(r=>r.Carries().Any(s=>Resident.IsTool(s,"saw"))) ||
                Beyond(worker,SurfaceMetal)) return false;
            var world=api.World;
            var map=world.BlockAccessor;
            bool Depot() => ChestAt(bin,owner) is {Count:8} store &&
                map.GetBlock(Block(bin)).Code.ToString()=="game:stationarybasket-east" &&
                RoomForSamples(Resident.Contents(store),worker.FreePockets("builder"),others.Any(r=>
                    SampleBusy(bin,r.Uses(bin),r.OpenOrder?.Places?.Values)));
            if (!Depot() || !Reach(worker,owner,v.Centre)(bin)) return false;
            var access=Spoken(v);
            var pos=Block(v.Centre);
            (int Ground,int Rain)? Heights(int x,int z)
            {
                pos.Set(x,v.Centre.Y,z);
                if (map.GetChunkAtBlockPos(pos)==null) return null;
                return (map.GetTerrainMapheightAt(pos),map.GetRainMapHeightAt(x,z));
            }
            bool Visible(int x,int y,int z)
            {
                var p=new BlockPos(x,y,z,v.Centre.Dimension);
                if (!SettlementLogic.InBounds(v.Centre,p.dimension,x,y,z) || access.Contains((x,z)) ||
                    map.GetChunkAtBlockPos(p)==null || map.GetChunkAtBlockPos(p.UpCopy())==null) return false;
                var block=map.GetBlock(p);
                return SampleVisible(block.Code?.ToString(),Gives(block).Goods,y,map.GetTerrainMapheightAt(p),
                    map.GetBlock(p.UpCopy()).Id==0 && map.GetBlock(p,BlockLayersAccess.Fluid).Id==0 &&
                    map.GetBlock(p.UpCopy(),BlockLayersAccess.Fluid).Id==0 && !KeptOut(Place(p))) &&
                    worker.MayTake(p,Find.For(SurfaceMetal),owner,null);
            }
            var known=land.High.GetValueOrDefault(SurfaceMetal) ?? new int[2*Wide+1,2*Wide+1];
            var samples=UnderTrees(known,v.Centre,Heights,Visible);
            for (int i=0;i<samples.GetLength(0);i++)
            for (int j=0;j<samples.GetLength(1);j++)
                if (samples[i,j]>0 && !Visible(v.Centre.X-Wide+i,samples[i,j],v.Centre.Z-Wide+j)) samples[i,j]=0;
            var surface=new Lying(new() { [SurfaceMetal]=samples });
            if (Patch(surface,v,worker,owner,SurfaceMetal,bin,others,within:4*Wide) is not { } pick ||
                !Visible(pick.At.X,pick.At.Y,pick.At.Z) || !Depot()) return false;
            bool started=false;
            DispatchSample(worker,owner,bin,pick.At,ref started);
            return started;
        }
    }
}
