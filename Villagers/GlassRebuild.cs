using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        static string GlassLocation(BlockPos p,string ticket) =>
            $"{ticket}/{p.dimension}/{p.X}/{p.Y}/{p.Z}";

        // Where this villager broke their last bloomery, or null. #673: In a community the building says where it stands, whoever worked there before.
        BlockPos LastBloomery()
        {
            if (OurVillage?.Furnace is { } works) return Block(works);
            var at=Read("glassSite").Split('/');
            return at.Length==5 && int.TryParse(at[1],out int d) && int.TryParse(at[2],out int x) && int.TryParse(at[3],out int y) &&
                int.TryParse(at[4],out int z) ? new BlockPos(x,y,z,d) : null;
        }

        internal IEnumerable<BlockPos> KnownBloomeries()
        {
            var yielded = new System.Collections.Generic.HashSet<Site>();
            if (OurVillage?.Furnace is { } works && yielded.Add(works))
                yield return Block(works);
            if (LastBloomery() is { } own && yielded.Add(Spot(own)))
                yield return own;
            if (OurVillage is not { } v) yield break;
            var others = v.Others(Read("identity"));
            foreach (var site in v.BloomerySites())
            {
                if (!others.ContainsKey(site) && yielded.Add(site))
                    yield return Block(site);
            }
        }

        internal bool SpentSite(BlockPos p,IPlayer owner) => CanRebuild(p,owner,out _);

        internal bool CanRebuild(BlockPos p,IPlayer owner,out bool basePlaced)
        {
            basePlaced=false;
            if (p==null) return false;
            bool communitySite = OurVillage?.Furnace is { } works && Spot(p) == works;
            bool ownLast = !communitySite && Read("glassOrder") != "" && Read("job") == "done" && Read("glassSite") == GlassLocation(p, Read("glassOrder"));
            bool villageSite = !communitySite && !ownLast && OurVillage is { } v && v.HasBloomerySite(Spot(p)) && !v.Others(Read("identity")).ContainsKey(Spot(p));
            if (!communitySite && !ownLast && !villageSite) return false;
            if (BuildableGlass(p,owner,false)) return true;
            if (BuildableGlass(p,owner,true)) { basePlaced=true; return true; }
            return false;
        }

        bool BuildableGlass(BlockPos p,IPlayer owner,bool hasBase)
        {
            var map=World.BlockAccessor;
            if(owner==null || p.dimension!=0 || !BlockFacing.HORIZONTALS.Any(f=>FootingCell(World,p.AddCopy(f))) ||
                !map.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return false;
            foreach(var cell in new[]{p,p.UpCopy()})
            {
                if(map.GetChunkAtBlockPos(cell)==null || !MayHandle(World,cell,owner) ||
                    World.Claims.TestAccess(owner,cell,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted ||
                    map.GetBlock(cell,BlockLayersAccess.Fluid).Id!=0) return false;
                if(hasBase && cell.Y==p.Y)
                {
                    if(map.GetBlock(cell) is not BlockBloomery ||
                        map.GetBlockEntity(cell) is not BlockEntityBloomery be || be.IsBurning ||
                        BloomeryInvField?.GetValue(be) is not IInventory inv || inv.Any(s=>!s.Empty)) return false;
                }
                else if(map.GetBlock(cell).Id!=0 || map.GetBlockEntity(cell)!=null) return false;
            }
            var volume=new Cuboidf(0,0,0,1,2,1);
            return !World.GetEntitiesAround(p.ToVec3d().Add(.5,1,.5),2,3,
                e=>e is EntityAgent && e.Alive && e.Pos.Dimension==p.dimension &&
                e.CollisionBox!=null && volume.Intersects(e.CollisionBox,e.Pos.X-p.X,e.Pos.Y-p.Y,e.Pos.Z-p.Z)).Any();
        }

        void MakeGlassPart(Execution a,GlassBatch b,IPlayer owner,bool chimney)
        {
            var bricks=b.Pack[5];
            var dest=b.Pack[chimney?1:0];
            string code=chimney?GlassParts.ChimneyCode:GlassParts.BaseCode;
            string pattern=chimney?"_B_BBB":"BBBBBBB_B";
            int cost=pattern.Count(c=>c=='B');
            int before=chimney ? GlassParts.ChimneyBricks : GlassParts.BaseBricks+(b.HaveChimney ? 0 : GlassParts.ChimneyBricks);
            RequireGlassStack(bricks,GlassParts.BrickPath,cost,"Missing carried firebricks");
            VerifyGlass(bricks.StackSize==before && dest.Empty,"Check carried brick count and part slot");
            ItemSlot[] grid=pattern.Select(c=>c=='_' ? new DummySlot() :
                new DummySlot(bricks.Itemstack.GetEmptyClone())).ToArray();
            for(int i=0;i<grid.Length;i++)
                if(pattern[i]=='B') grid[i].Itemstack.StackSize=1;
            var recipes=World.GridRecipes.Where(r=>r.Enabled && !r.Shapeless && r.Width==3 &&
                r.Height==grid.Length/3 && r.RequiresTrait==null && r.Output?.Code?.ToString()==code &&
                r.Output.Quantity==1 && r.Matches(owner,World,grid,3)).Take(2).ToArray();
            VerifyGlass(recipes.Length==1,"Missing or ambiguous recipe for "+code);
            var output=new DummySlot();
            recipes[0].GenerateOutputStack(grid,output);
            VerifyGlass(output.StackSize==1 && output.Itemstack.Block?.Code?.ToString()==code && dest.CanHold(output) &&
                recipes[0].ConsumeInput(owner,grid,3) && grid.All(s=>s.Empty),"Check firebrick recipe consumption");
            Write("unsettled",a.Intent.Token);
            VerifyGlass(bricks.TakeOut(cost)?.StackSize==cost && bricks.StackSize==before-cost,
                "Check firebrick debit");
            dest.Itemstack=output.Itemstack;
            bricks.MarkDirty();
            dest.MarkDirty();
        }

        // #674. They have made a part of the furnace and will not put it up any more. The next order takes loose bricks, as many as they used.
        void TakeApart(IInventory pack)
        {
            foreach (var part in pack.Where(s=>!s.Empty && Plain(s) is "bloomerybase-north" or "bloomerychimney").ToArray())
            {
                part.Itemstack=new ItemStack(World.GetItem(new AssetLocation(Glazing.Brick)),part.StackSize*(Plain(part)=="bloomerychimney" ? 4 : 8));
                part.MarkDirty();
                Carrier().storeInv();
            }
        }

        void PlaceGlassPart(Execution a,GlassBatch b,IPlayer owner,bool chimney)
        {
            var map=World.BlockAccessor;
            var at=chimney?b.BloomeryPos.UpCopy():b.BloomeryPos;
            var slot=b.Pack[chimney?1:0];
            RequireGlassStack(slot,chimney?"bloomerychimney":"bloomerybase-north",1,"Missing crafted part");
            var block=slot.Itemstack.Block;
            var hit=new BlockSelection { Position=at.Copy(),Face=BlockFacing.UP,DidOffset=true,
                HitPosition=new Vec3d(.5,1,.5),Block=map.GetBlock(at.DownCopy()) };
            string reason=null;
            VerifyGlass(slot.StackSize==1 && block!=null && map.GetBlock(at).IsReplacableBy(block) &&
                (chimney ? b.BuiltBase!=null && ReferenceEquals(map.GetBlockEntity(b.BloomeryPos),b.BuiltBase)
                         : block.CanPlaceBlock(World,owner,hit,ref reason)),"Cannot place part: "+reason);
            Write("unsettled",a.Intent.Token);
            // BlockBloomery.OnBlockInteractStart attaches the otherwise unplaceable
            // chimney with DoPlaceBlock. Debit the worker's pack, never the player.
            bool placed=chimney ? block.DoPlaceBlock(World,owner,hit,slot.Itemstack) :
                block.TryPlaceBlock(World,owner,slot.Itemstack,hit,ref reason);
            VerifyGlass(placed && (chimney ? map.GetBlock(at).Id==block.Id : map.GetBlock(at) is BlockBloomery),
                "Unconfirmed bloomery placement");
            VerifyGlass(slot.TakeOut(1)?.StackSize==1 && slot.Empty,"Check placed bloomery part");
            slot.MarkDirty();
            if(!chimney) b.BuiltBase=map.GetBlockEntity(at) as BlockEntityBloomery;
            VerifyGlass(chimney?ValidBloomery(World,b.BloomeryPos,owner):b.BuiltBase!=null,"Check new bloomery");
        }

        bool RebuildGlass(Execution a,GlassBatch b,IPlayer owner)
        {
            VerifyGlass(b.Replacement && BuildableGlass(b.BloomeryPos,owner,b.Stage=="place_chimney" || b.BasePlaced),
                "Bloomery footprint changed or occupied");
            bool chimney=b.Stage is "craft_chimney" or "place_chimney";
            Write("activity",b.Stage switch {
                "take_bricks"=>b.BrickCount>0 ? $"Fetching {b.BrickCount} firebricks" : "Fetching finished bloomery parts",
                "craft_base" or "craft_chimney"=>"Crafting bloomery "+(chimney?"chimney":"base"),
                _=>"Placing bloomery "+(chimney?"chimney":"base") });
            if(a.Time<1f) return false;
            if(b.Stage=="take_bricks")
            {
                VerifyGlass(ReferenceEquals(Storehouse(World,b.SupplyPos,owner),b.Supply) &&
                    b.Pack.All(s=>s.Empty),"Supply or pack changed");
                Write("unsettled",a.Intent.Token);
                if(b.BrickCount>0)
                {
                    RequireGlassStack(b.From(4),GlassParts.BrickPath,b.BrickCount,$"Need {b.BrickCount} firebricks to rebuild");
                    TransferGlass(World,b.From(4),b.Pack[5],b.BrickCount,GlassParts.BrickPath,"Check brick withdrawal");
                }
                if(b.HaveBase && !b.BasePlaced)
                {
                    VerifyGlass(b.BaseSlot>=0 && b.BaseSlot<b.Supply.Count,"Missing bloomery base slot");
                    RequireGlassStack(b.Supply[b.BaseSlot],GlassParts.BasePath,1,"Missing saved bloomery base");
                    TransferGlass(World,b.Supply[b.BaseSlot],b.Pack[0],1,GlassParts.BasePath,"Check bloomery base withdrawal");
                }
                if(b.HaveChimney)
                {
                    VerifyGlass(b.ChimneySlot>=0 && b.ChimneySlot<b.Supply.Count,"Missing bloomery chimney slot");
                    RequireGlassStack(b.Supply[b.ChimneySlot],GlassParts.ChimneyPath,1,"Missing saved bloomery chimney");
                    TransferGlass(World,b.Supply[b.ChimneySlot],b.Pack[1],1,GlassParts.ChimneyPath,"Check bloomery chimney withdrawal");
                }
                if(b.BasePlaced)
                {
                    b.BuiltBase=World.BlockAccessor.GetBlockEntity(b.BloomeryPos) as BlockEntityBloomery;
                    VerifyGlass(b.BuiltBase!=null,"Missing placed bloomery base");
                }
                World.BlockAccessor.GetBlockEntity(b.SupplyPos).MarkDirty(true);
            }
            else if(b.Stage=="craft_base")
            {
                if(b.BasePlaced) VerifyGlass(BuildableGlass(b.BloomeryPos,owner,true),"Missing placed bloomery base");
                else if(b.HaveBase) RequireGlassStack(b.Pack[0],GlassParts.BasePath,1,"Missing carried bloomery base");
                else MakeGlassPart(a,b,owner,false);
            }
            else if(b.Stage=="craft_chimney")
            {
                if(b.HaveChimney) RequireGlassStack(b.Pack[1],GlassParts.ChimneyPath,1,"Missing carried bloomery chimney");
                else MakeGlassPart(a,b,owner,true);
            }
            else if(b.Stage=="place_base")
            {
                if(b.BasePlaced)
                {
                    b.BuiltBase=World.BlockAccessor.GetBlockEntity(b.BloomeryPos) as BlockEntityBloomery;
                    VerifyGlass(b.BuiltBase!=null && BuildableGlass(b.BloomeryPos,owner,true),"Missing placed bloomery base");
                }
                else PlaceGlassPart(a,b,owner,false);
            }
            else PlaceGlassPart(a,b,owner,true);
            Carrier().storeInv();
            return true;
        }

        bool BreakAndTrack(GlassBatch b,BlockSelection selection,IPlayer owner)
        {
            foreach(var p in new[]{b.BloomeryPos,b.BloomeryPos.UpCopy()})
                VerifyGlass(MayHandle(World,p,owner) &&
                    World.Claims.TestAccess(owner,p,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted,
                    "Bloomery access changed");
            VerifyGlass(World.BlockAccessor.GetBlock(b.BloomeryPos.UpCopy()).Code.ToString()=="game:bloomerychimney" &&
                b.Drops.Count==0,"Check bloomery chimney and outstanding drops");
            void Capture(Entity e)
            {
                if(e is not EntityItem item || !item.Alive || item.Pos.Dimension!=b.BloomeryPos.dimension) return;
                string code=item.Slot?.Itemstack?.Collectible?.Code?.ToString();
                if(code is "game:glass-plain" or "game:burnedbrick-fire" &&
                    item.Pos.SquareDistanceTo(b.BloomeryPos.X+.5,b.BloomeryPos.Y+.5,b.BloomeryPos.Z+.5)<5)
                    b.Drops.Add((item,code,item.Slot.StackSize));
            }
            Api.Event.OnEntitySpawn+=Capture;
            try { return b.Pack[3].Itemstack.Collectible.OnBlockBrokenWith(World,this,b.Pack[3],selection,1f); }
            finally { Api.Event.OnEntitySpawn-=Capture; }
        }

        void CollectGlass(Execution a,GlassBatch b)
        {
            var pack=b.Pack;
            int bricks=b.Drops.Where(d=>d.Code=="game:burnedbrick-fire").Sum(d=>d.Count);
            VerifyGlass(pack[4].Empty && pack[5].Empty && bricks>0 &&
                b.Drops.Where(d=>d.Code=="game:glass-plain").Sum(d=>d.Count)==2*b.Fires &&
                b.Drops.Select(d=>d.Item.EntityId).Distinct().Count()==b.Drops.Count,"Unexpected bloomery drops");
            foreach(var (item,code,count) in b.Drops)
                VerifyGlass(count>0 && item.Alive && ReferenceEquals(World.GetEntityById(item.EntityId),item) &&
                    item.Pos.Dimension==Pos.Dimension && item.Pos.SquareDistanceTo(Pos.X,Pos.Y,Pos.Z)<=3.5*3.5 &&
                    item.Slot.StackSize==count && item.Slot.Itemstack?.Collectible?.Code?.ToString()==code,
                    "Missing or changed bloomery drop");
            Write("unsettled",a.Intent.Token);
            foreach(var (item,code,count) in b.Drops)
            {
                var dest=pack[code=="game:glass-plain"?4:5];
                VerifyGlass(item.Slot.TryPutInto(World,dest,count)==count && item.Slot.Empty,"Check drop transfer");
                item.Slot.MarkDirty();
                item.Die(EnumDespawnReason.PickedUp);
                dest.MarkDirty();
            }
            VerifyGlass(pack[4].StackSize==2*b.Fires && pack[5].StackSize==bricks,"Check glass and firebrick totals");
            b.Drops.Clear();
        }
    }
}
