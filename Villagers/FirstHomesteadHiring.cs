using System;
using System.Linq;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #848. A notice still comes from the founder. The builder only provides
    // the board, and only when they cannot finish the cottage without help.
    internal sealed partial class Membership
    {
        const string HiringBoard="kinandcraft:hiringboard-north";
        internal sealed record HiringPlan(int Wood,int Sticks,Handwork.Step Split);

        static bool NeedsRecruitment(IEnumerable<string> current,bool underway,bool outsider,bool permit,
            int room,string marker,bool board,bool post,bool stranger,bool conflict)
        {
            if (current==null || underway || outsider || !permit || room<=0 ||
                marker!="" || board || post || stranger || conflict) return false;
            var team=current.ToArray();
            return team.Length>=4 && team.Contains("builder") && team.Contains("arborist") &&
                team.Contains("cook") && team.Contains("guard") && (!team.Contains("potter") || !team.Contains("smith"));
        }

        // Select the slots, not an assumed fixed layout. Firewood is the cheaper
        // recipe here. Keep at least one log available to saw after the smith arrives.
        static HiringPlan BoardSupplies(Piece[] left,Stock[] box,bool axe,int stack)
        {
            if (box is not { Length:8 } || !DoorWaiting(left,box) ||
                box.Any(s=>s!=default && (string.IsNullOrEmpty(s.Code) || s.Count<=0 || s.Holds!=null ||
                    s.Code.StartsWith("kinandcraft:hiringboard-",StringComparison.Ordinal)))) return null;
            int One(string code)
            {
                int at=Array.FindIndex(box,s=>s.Code==code);
                return at<0 || Array.FindLastIndex(box,s=>s.Code==code)!=at ? -1 : at;
            }
            int fuel=One("game:firewood"),sticks=One("game:stick");
            if (sticks<0 || box[sticks].Count<2 || fuel<0 || stack<=0 || box[fuel].Count>stack) return null;
            if (box[fuel].Count>=6) return new(fuel,sticks,null);
            if (!axe) return null;
            var stock=box.Where(s=>s!=default).GroupBy(s=>Codes.Short(s.Code))
                .ToDictionary(g=>g.Key,g=>g.Sum(s=>s.Count));
            var split=Handwork.Of("firewood",have:stock);
            if (split is not { Makes:"firewood",Count:4,Tool:"axe",From:[var log] } ||
                log.Count!=1 || Handwork.Star(log.Code,"log-placed-*-ud") is not {Length:>0}) return null;
            int times=(6-box[fuel].Count+3)/4;
            // Preserve all other slots, including the one used by the cook.
            if (stock.GetValueOrDefault(log.Code)<=times || box[fuel].Room<4*times ||
                stack-box[fuel].Count<4*times) return null;
            var order=new Handwork.Step(split,times);
            return BasketCraft(box,order,stack) ? new(fuel,sticks,order) : null;
        }

        // Test the enabled server recipes against single-unit COPIES. Do not
        // spend anything on recipe discovery or craft a second output on retry.
        internal static ItemStack BoardRecipe(IWorldAccessor world,IPlayer founder,ItemStack wood,ItemStack sticks,bool preview)
        {
            if (world?.Side!=EnumAppSide.Server || founder?.Entity==null ||
                !ReferenceEquals(founder.Entity.World,world) || wood?.Collectible?.Code?.ToString()!="game:firewood" ||
                wood.StackSize<(preview?1:6) || sticks?.Collectible?.Code?.ToString()!="game:stick" || sticks.StackSize<2) return null;
            var grid=Enumerable.Range(0,9).Select(i=>(ItemSlot)new DummySlot(
                i==7 ? null : (i<6?wood:sticks).Clone())).ToArray();
            foreach(var slot in grid) if(!slot.Empty) slot.Itemstack.StackSize=1;
            var hits=world.GridRecipes.Where(r=>r.Enabled && r.Width==3 && r.Height==3 &&
                r.RequiresTrait==null && r.Output?.Code?.ToString()==HiringBoard && r.Output.Quantity==1 &&
                r.Matches(founder,world,grid,3)).Take(2).ToArray();
            if (hits.Length!=1) return null;
            var result=hits[0].Output.ResolvedItemStack?.Clone();
            if (result?.Block is not BlockHiringBoard || result.StackSize!=1 ||
                result.Collectible.Code.ToString()!=HiringBoard ||
                !preview && (!hits[0].ConsumeInput(founder,grid,3) || grid.Any(s=>!s.Empty))) return null;
            return result;
        }

        // Route checks use both halves of the board. The stander's path
        // cannot pass through either of them. Do not block a route preserved
        // by CotAccess for an existing bed, the front step or a basket.
        static Cell? BoardSite(Cell basket,System.Func<Cell,bool> allowed,System.Func<Cell,bool> stand,
            System.Func<Cell,Cell,Cell,bool> path)
        {
            if (allowed==null || stand==null || path==null) return null;
            var offsets=from dx in Enumerable.Range(-3,7)
                        from dz in Enumerable.Range(-3,7)
                        let d=dx*dx+dz*dz
                        where d>=2 && d<=10
                        from dy in new[]{0,1,-1}
                        orderby d+2*Math.Abs(dy),dz,dx
                        select new Cell(basket.X+dx,basket.Y+dy,basket.Z+dz);
            foreach (var here in offsets)
            {
                if (!allowed(here)) continue;
                var upper=new Cell(here.X,here.Y+1,here.Z);
                foreach(var f in BlockFacing.HORIZONTALS)
                {
                    var next=new Cell(here.X+f.Normali.X,here.Y,here.Z+f.Normali.Z);
                    if (stand(next) && path(here,upper,next)) return here;
                }
            }
            return null;
        }

        bool ProvideBoard(Register v,Resident who,IPlayer owner,Building house,Plan plan,Site first,
            Piece[] left,Stock[] stock,IInventory store,Resident[] others)
        {
            var world=api.World;
            var map=world.BlockAccessor;
            if (!DoorWaiting(left,stock) || house.Room || house.Razes || house.Done ||
                v.Buildings?.Count(b=>!b.Quit)!=1 || api.World.Side!=EnumAppSide.Server ||
                owner.Entity?.Alive!=true || owner.PlayerUID!=v.Owner || v.World!=world.SavegameIdentifier ||
                Listener(v) is not { } founder || founder.Entity?.Alive!=true ||
                founder.WorldData?.CurrentGameMode!=EnumGameMode.Survival ||
                founder.Entity.Pos.Dimension!=v.Centre.Dimension ||
                founder.Entity.Pos.SquareDistanceTo(v.Centre.X+.5,v.Centre.Y,v.Centre.Z+.5)>24*24 ||
                !ReferenceEquals(Rights(v),owner) || !Near(founder,who) ||
                owner.Entity.Pos.Dimension!=v.Centre.Dimension || v.Centre.Dimension!=0 ||
                !Around(owner,who) || who.InTalk || who.Asked!=0 || who.Told || who.Settling ||
                who.HasDelivery || who.Read("unsettled")!="" || !who.CanSupplyHome() ||
                v.Home(house.Person) is not {Duty:"builder"} builder || !builder.Places.ContainsValue(first) ||
                SampleStore(house.Id,who.Read("oreBasket"),first,v.Estate) is not { } bin ||
                v.Workplaces.Any(w=>w.Places.ContainsValue(bin) || w.Person!=house.Person && w.Places.ContainsValue(first)) ||
                ToolChest(v,"saw",owner)!=null || store.TakeLocked || store.PutLocked ||
                others.Any(r=>r.Carries().Any(s=>Resident.IsTool(s,"saw"))) ||
                !Settings.Now.Newcomers || Coming.Closed || Within(v)!=null || Mines.All.Any() || WallGround.Any() ||
                !OnlyCottage(Map,plan)) return false;
            var oreCell=Block(bin);
            if (map.GetChunkAtBlockPos(oreCell)==null || map.GetBlockEntity(oreCell) is not { } oreEntity ||
                ChestAt(bin,owner) is not {Count:8} ore) return false;
            bool StillThere()=>map.GetChunkAtBlockPos(oreCell)!=null &&
                map.GetBlock(oreCell).Code?.ToString()=="game:stationarybasket-east" &&
                ReferenceEquals(map.GetBlockEntity(oreCell),oreEntity) && ReferenceEquals(ChestAt(bin,owner),ore) &&
                !ReferenceEquals(store,ore) && !ore.TakeLocked && !ore.PutLocked &&
                !others.Any(r=>SampleBusy(bin,r.Uses(bin),r.OpenOrder?.Places?.Values)) &&
                ReferenceEquals(founder,Listener(v)) && founder.WorldData?.CurrentGameMode==EnumGameMode.Survival &&
                founder.Entity?.Alive==true && Near(founder,who);
            string permission=Permit(who,v.Owner,"builder");
            bool CanOrder()=>NeedsRecruitment(Members(v).Select(g=>g.Terms.Duty),
                admitting.Count!=0 || pending is { } offer && CotOfferBusy(Environment.TickCount64,offer.Offer.Deadline,
                    offer.Offer.Revision==v.Revision,!offer.Decision.IsCompleted,
                    offer.Decision.IsCompletedSuccessfully && offer.Decision.Result?.Answer=="endorse") || v.History.Any(g=>g.AwaitingReceipt && !g.Released),
                who.Guest || Alone || CreativeConstruction,
                !string.IsNullOrEmpty(permission) && who.HasPermit(permission) && permission==Permit(who,v.Owner,"builder"),
                Settings.Now.MostVillagers-Everybody,who.Read("firstBoard"),Boards.Any() || Hanging!=null,
                Postings.Length!=0,Coming.Waiting.Length!=0,others.Any(r=>r.Uses(first) || r.Picks ||
                   r.OpenOrder?.Places?.Values.Contains(first)==true));
            if (!CanOrder() || !StillThere()) return false;
            var job=BoardSupplies(left,stock,store.Any(s=>Resident.IsTool(s,"axe",1)),who.StackOf("firewood"));
            if (job==null) return false;
            if (world.GetBlock(new AssetLocation(HiringBoard)) is not BlockHiringBoard ||
                !world.GridRecipes.Any(r=>r.Enabled && r.RequiresTrait==null && r.Width==3 && r.Height==3 &&
                    r.Output?.Code?.ToString()==HiringBoard && r.Output.Quantity==1)) return false;
            if (who.Pos.SquareDistanceTo(first.X+.5,first.Y+.5,first.Z+.5)>6.25) return false;
            var wood=store[job.Wood];
            var sticks=store[job.Sticks];
            if (!wood.CanTake() || !sticks.CanTake() ||
                BoardRecipe(world,owner,wood.Itemstack,sticks.Itemstack,job.Split!=null) is not { } board) return false;
            var beds=SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is BlockEntityBed)
                .Select(s=>s.At.Copy()).ToArray();
            var indoors=beds.Where(p=>SealedCottageBed(v,owner,plan,p)).ToArray();
            var keep=who.CotAccess(owner,beds.Except(indoors).Append(Block(bin)).ToArray(),
                plan.Front.First(),Block(first),out var reaches);
            if (keep==null || reaches==null) return false;
            var occupied=plan.Space.Concat(plan.Front).Select(c=>(c.X,c.Z)).ToHashSet();
            occupied.Add((first.X,first.Z));
            occupied.Add((bin.X,bin.Z));
            BlockPos Point(Cell c)=>new(c.X,c.Y,c.Z,first.Dimension);
            bool Clear(BlockPos p)=>map.GetChunkAtBlockPos(p)!=null && !KeptOut(Place(p)) &&
                Resident.MayBreak(world,p,owner) && Resident.MayBreak(world,p,founder) && map.GetBlock(p).Id==0 &&
                map.GetBlock(p,BlockLayersAccess.Fluid).Id==0 && map.GetBlockEntity(p)==null;
            bool Walk(Cell c)=>SettlementLogic.InBounds(v.Estate,first.Dimension,c.X,c.Y,c.Z) &&
                !occupied.Contains((c.X,c.Z)) && Clear(Point(c)) && Clear(Point(c).UpCopy()) &&
                Resident.Footing(map,Point(c));
            bool Fits(Cell c)
            {
                if (Zoned.Kept(c.X,c.Z) || !keep(c) || !Walk(c) || who.Pos.SquareDistanceTo(c.X+.5,c.Y,c.Z+.5)>9) return false;
                var at=Point(c);
                var under=at.DownCopy();
                if (!Resident.Earth(map.GetBlock(under)) || !map.GetBlock(under).SideSolid[BlockFacing.UP.Index] ||
                    map.GetBlockEntity(under)!=null ||
                    world.GetEntitiesAround(at.ToVec3d().Add(.5,1,.5),1.5f,2.6f,e=>e.Alive)
                        .Any(e=>Math.Abs(e.Pos.X-c.X-.5)<.9 && Math.Abs(e.Pos.Z-c.Z-.5)<.9)) return false;
                BlockSelection obstruction=null;
                EntitySelection none=null;
                world.RayTraceForSelection(who.Pos.XYZ.Add(0,1.25,0),at.ToVec3d().Add(.5,.5,.5),
                    ref obstruction,ref none,(p,b)=>b.CollisionBoxes is {Length:>0},_=>false);
                return obstruction==null;
            }
            if (BoardSite(new(first.X,first.Y,first.Z),Fits,Walk,reaches) is not { } target) return false;
            var spot=Point(target);
            var hit=new BlockSelection {Position=spot.Copy(),Face=BlockFacing.UP,HitPosition=new Vec3d(.5,1,.5),
                DidOffset=true,Block=map.GetBlock(spot.DownCopy())};
            string reason=null;
            if (!board.Block.CanPlaceBlock(world,owner,hit,ref reason) || !hit.Position.Equals(spot) ||
                !Fits(target) || !CanOrder() || indoors.Any(p=>!SealedCottageBed(v,owner,plan,p)) ||
                map.GetBlockEntity(Block(first)) is not { } box ||
                !ReferenceEquals(ChestAt(first,owner),store) || !ReferenceEquals(store[job.Wood],wood) ||
                !ReferenceEquals(store[job.Sticks],sticks) || !Resident.Contents(store).SequenceEqual(stock) ||
                !wood.CanTake() || !sticks.CanTake() || store.TakeLocked || store.PutLocked) return false;
            if (!StillThere()) return false;
            // The preview may match six virtual grid cells using one sample.
            // A split is a separate ordinary job. Its preview never reaches placement.
            if (job.Split is { } split)
            {
                if (!who.Make("builder",owner,first,first,split)) return false;
                who.Write("errand",who.Read("builderOrder"));
                who.Write("lacking","");
                return true;
            }
            return SpendAndRaise();

            bool SpendAndRaise()
            {
                string latch=$"{house.Id} {target.X} {target.Y} {target.Z} {first.Dimension}";
                string inspect="Check the wood, sticks and both halves of the hiring board.";
                var originals=store.Select(s=>s.Itemstack).ToArray();
                int[] counts=store.Select(s=>s.StackSize).ToArray();
                byte[] Bytes(ItemStack item) => item?.ToBytes();
                var before=originals.Select(Bytes).ToArray();
                void Expect(int i,int count)
                {
                    counts[i]-=count;
                    if (counts[i]==0) {before[i]=null; return;}
                    var copy=originals[i].Clone();
                    copy.StackSize=counts[i];
                    before[i]=Bytes(copy);
                }
                bool Match()
                {
                    if (!StillThere() || store.Count!=8 || store.TakeLocked || store.PutLocked ||
                        !ReferenceEquals(map.GetBlockEntity(Block(first)),box) ||
                        !ReferenceEquals(ChestAt(first,owner),store) || who.Read("firstBoard")!="placing "+latch)
                        return false;
                    for(int i=0;i<8;i++) if (store[i].StackSize!=counts[i] ||
                        !ReferenceEquals(store[i].Itemstack,counts[i]==0?null:originals[i]) ||
                        counts[i]!=0 && !Bytes(store[i].Itemstack).SequenceEqual(before[i])) return false;
                    return true;
                }
                void Take(ItemSlot at,int index,int count,string code)
                {
                    if(!Match() || !at.CanTake() || !ReferenceEquals(store[index],at) ||
                        at.Itemstack?.Collectible.Code.ToString()!=code || counts[index]<count)
                        throw new InvalidOperationException(inspect);
                    Expect(index,count);
                    var taken=at.TakeOut(count);
                    at.MarkDirty();
                    if (taken?.StackSize!=count || taken.Collectible.Code.ToString()!=code ||
                        store.Any(s=>ReferenceEquals(s.Itemstack,taken)) || !Match()) throw new InvalidOperationException(inspect);
                }
                // Once the first slot could change, an interruption always
                // goes to inspection. No second charge or automatic refund.
                who.Write("firstBoard","placing "+latch);
                try
                {
                    Take(wood,job.Wood,6,"game:firewood");
                    Take(sticks,job.Sticks,2,"game:stick");
                    if (!Fits(target) || Hanging!=null || Postings.Length!=0 || !who.HasPermit(permission) ||
                        !ReferenceEquals(world.GetEntityById(who.EntityId),who) || !hit.Position.Equals(spot) ||
                        !Match()) throw new InvalidOperationException(inspect);
                    who.Pos.Yaw=(float)Math.Atan2(target.X+.5-who.Pos.X,target.Z+.5-who.Pos.Z);
                    if (!board.Block.TryPlaceBlock(world,owner,board,hit,ref reason) ||
                        map.GetBlock(spot) is not BlockHiringBoard ||
                        map.GetBlock(spot.UpCopy()) is not BlockMultiblock upper ||
                        !spot.UpCopy().AddCopy(upper.OffsetInv).Equals(spot) || Hanging!=Place(spot) ||
                        !Match()) throw new InvalidOperationException(inspect);
                }
                finally { box.MarkDirty(true); }
                if (!Match() || Hanging!=Place(spot)) throw new InvalidOperationException(inspect);
                who.Write("firstBoard",latch);
                who.Write("activity","Putting up the hiring board");
                who.Write("memory","We need help with the door. I put up a hiring board by the baskets.");
                return true;
            }
        }
    }
}
