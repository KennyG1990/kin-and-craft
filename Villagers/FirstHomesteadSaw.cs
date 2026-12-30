using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #796. For one log and a solid door, the village needs just one saw.
        // Count like planks together. The game consumes a use and keeps the tool.
        internal static Forging SawForDoor(IEnumerable<Stock> stock,Stock[] bench)
        {
            var saw=Forging.Of("saw-copper");
            if (bench==null || !bench.Any(s=>s.Code=="game:hammer-copper" && s.Count==1 && s.Left>saw.Uses))
                return null;
            var goods=stock.Where(s=>s.Code!=null && s.Count>0 && s.Holds==null).ToArray();
            if (!goods.Any(s=>s.Code.StartsWith("game:log-placed-",StringComparison.Ordinal) &&
                    s.Code.EndsWith("-ud",StringComparison.Ordinal)) ||
                goods.Any(s=>s.Code.StartsWith("game:door-solid-",StringComparison.Ordinal) ||
                    s.Code.StartsWith("game:saw-",StringComparison.Ordinal) && s.Left>1) ||
                goods.Where(s=>s.Code.StartsWith("game:plank-",StringComparison.Ordinal))
                    .GroupBy(s=>s.Code).Any(g=>g.Sum(s=>s.Count)>=6)) return null;
            return saw;
        }

        // Called for automatic work only. Do not alter the smith's tools,
        // orders or inventory. Search, smithing and delivery still run normally.
        Forging FirstSaw(Register v,IPlayer owner)
        {
            if (CreativeConstruction || v.Owner!=owner.PlayerUID ||
                v.Buildings?.Count(b=>!b.Quit)!=1 || StockLevel.Wanted(v.Wanted,Usual,"smith")==0) return null;
            var house=v.Buildings.First(b=>!b.Quit);
            if (house.Done || house.Land || house.Room || house.Was!=null || house.Drawing==null ||
                string.IsNullOrEmpty(house.Person) ||
                v.Active(house.Person,Hour)?.Terms.Duty!="builder" ||
                Loaded(house.Person) is not {Alive:true} builder || !Ours(builder) ||
                builder.Read("firstBasket")?.Split(' ') is not [var id,var x,var y,var z,var dim] ||
                id!=house.Id || !int.TryParse(x,out int a) || !int.TryParse(y,out int b) ||
                !int.TryParse(z,out int c) || !int.TryParse(dim,out int d) ||
                !SettlementLogic.InBounds(v.Centre,d,a,b,c) || owner.Entity?.Pos.Dimension!=d ||
                house.At.Dimension!=d || builder.Pos.Dimension!=d) return null;
            var smiths=v.History.Where(g=>g.Current(Hour) && g.Terms.Duty=="smith").ToArray();
            if (smiths.Length!=1 || !smiths[0].Terms.Stays ||
                Loaded(smiths[0].Terms.Person) is not {Alive:true} smith || !Ours(smith) ||
                smith.Pos.Dimension!=d || smith.Asked!=0 || smith.Told || smith.OpenOrder!=null ||
                v.Home(smiths[0].Terms.Person) is not {Duty:"smith",Places: { } places} ||
                places.GetValueOrDefault("bench") is not { } bench ||
                places.GetValueOrDefault("store") is not { } store || bench==store ||
                bench.Dimension!=d || store.Dimension!=d) return null;
            var at=new Site(a,b,c,d);
            if (ChestAt(at,owner) is not {Count:8} basket ||
                api.World.BlockAccessor.GetBlock(Block(at)).Code.FirstCodePart()!="stationarybasket" ||
                ChestAt(bench,owner) is not { } tools || ChestAt(store,owner) is not { } products) return null;
            var inventory=basket.Concat(tools).Concat(products).Concat(builder.Carries()).Concat(smith.Carries());
            var wanted=SawForDoor(inventory.Select(Resident.Stocked),Resident.Contents(tools));
            if (wanted==null) return null;
            var plan=Standing(house);
            if (plan?.Name!="woodland cottage" ||
                plan.Pieces.Any(p=>api.World.BlockAccessor.GetChunkAtBlockPos(new Vintagestory.API.MathTools.BlockPos(p.At.X,p.At.Y,p.At.Z,d))==null) ||
                !Resident.Missing(api.World,house,plan).Any(p=>p.Role=="door")) return null;
            return ToolChest(v,"saw",owner)==null ? wanted : null;
        }
    }
}
