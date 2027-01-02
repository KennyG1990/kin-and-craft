using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #661. The glassmaker of a community that nobody owns, and how the glass gets into the houses.
    internal sealed partial class Membership
    {
        internal const string Glassworks="glassworks";
        (double Until,Site[] Windows) shut; long glazing;
        readonly Dictionary<Site,long> visited=new(); // Where somebody went for a window. When nothing came of it, they leave it for a while.

        // Every window that waits for glass.
        internal Site[] Shut
        {
            get
            {
                if (Read() is not { } v) return Array.Empty<Site>();
                if (Hour<shut.Until && shut.Until-Hour<=.1) return shut.Windows;
                var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension);
                string Lies(Cell c) => map.GetChunkAtBlockPos(at.Set(c.X,c.Y,c.Z))!=null && map.GetBlock(at) is { Code: { Domain: "game" } code } ? code.Path : null;
                shut=(Hour+.1,(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.At.Dimension==v.Centre.Dimension).SelectMany(b=>Glazing.Shut(b,Standing(b),Lies)).Distinct().Select(c=>new Site(c.X,c.Y,c.Z,v.Centre.Dimension)).ToArray());
                return shut.Windows;
            }
        }
        // While somebody looks into a chest nobody knows what is in there, and then this is null.
        int? InChests(Register v,IPlayer self,string code)
        {
            var chests=Stocks(v).Where(p=>api.World.BlockAccessor.GetBlock(Block(p)).FirstCodePart()=="chest").Select(p=>ChestAt(p,self)).ToArray();
            return chests.Contains(null) ? null : chests.SelectMany(c=>c).Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
        }
        // Where the furnace of their glassworks stands, or stood until somebody broke it to get the glass out. Null when they have none.
        internal Site Furnace => Alone && Read()?.Buildings?.LastOrDefault(b=>b.Plan==Glassworks && b.Done && !b.Quit) is { } works ?
            Standing(works).Pieces.Where(p=>p.Role=="bloomery").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,works.At.Dimension)).FirstOrDefault() : null;
        // #675. The game gives back fewer bricks than a furnace takes. Without enough of them there is no next one.
        bool Builds(Register v,IPlayer self) => CreativeConstruction || Furnace is not { } at || api.World.BlockAccessor.GetBlockEntity(Block(at)) is Vintagestory.GameContent.BlockEntityBloomery || InChests(v,self,Glazing.Brick)>=Glazing.Bricks;
        // Whether the glassmaker makes more. Some lies ready for the next house.
        bool WantsGlass(Register v,IPlayer self) => Rounds(v,self)>0;
        int Rounds(Register v,IPlayer self) => Shut.Length is var windows and >0 && Builds(v,self) && InChests(v,self,Glazing.Glass) is { } ready ? Glazing.Rounds(windows,ready+OnTheWay(Glazing.Glass)) : 0;
        int OnTheWay(string code) => api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && Ours(r)).SelectMany(r=>r.Carries()).Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
        // How much they melt at once. What a player asks for, or what is only for the store, is one round.
        internal int Fires(Resident who) => who.Asked==0 && Read() is { } v && Rights(v) is { } self ? Alone ? Rounds(v,self) : Math.Max(1,Rounds(v,self)) : 1;

        // They bring together what the next fire takes. Quartz that nobody has yet they pick up themselves. True when they began with something.
        bool ForGlass(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (duty!="glass" || home?.Places.GetValueOrDefault("supply") is not { } supply || Looking(home) || !WantsGlass(v,owner)) return false;
            if (ChestAt(supply,owner) is not { } chest || who.FreePockets(duty)==0) return false;
            var others=Others(v,who,owner,supply);
            bool Get(System.Func<ItemSlot,bool> what,int count,string code,bool coal=false) => Supply(v,who,duty,owner,coal ? NoFire(v,duty,others) : others,supply,chest,what,count,code);
            bool Good(ItemSlot s,string code) => Resident.Plain(s)==code && s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)>1;
            // #671. Nothing else is of any use before there is quartz. No more charcoal than for that.
            int rounds=Math.Min(Rounds(v,owner),(InChests(v,owner,Glazing.Quartz) ?? 0)/Glazing.Melt);
            if (rounds<1) return false;
            bool stands=api.World.BlockAccessor.GetBlockEntity(Block(home.Places.GetValueOrDefault("bloomery") ?? supply)) is Vintagestory.GameContent.BlockEntityBloomery;
            return Get(s=>Resident.Plain(s)==Glazing.Quartz,rounds*Glazing.Melt,"") || Get(s=>Resident.Plain(s)==Coal.Good,rounds,"",true) ||
                !stands && Get(s=>Resident.Plain(s)==Glazing.Brick,Glazing.Bricks,"") ||
                Get(s=>Good(s,"pickaxe-copper"),1,"") || Get(s=>Good(s,"firestarter"),1,"firestarter");
        }

        // #673. Whoever lit it died or went away, and nobody else can use a furnace with something in it. So they take it down, and build a new one. True when they began.
        bool Clear(Register v,Resident who,string duty,Workshop home,IPlayer owner,Resident[] people)
        {
            if (Furnace is not { } at || who.FreePockets(duty)<5 || Resident.Remains(api.World,Block(at)) is not { } left || people.Any(r=>r.OpenOrder?.Places.ContainsValue(at)==true) || !Resident.MayBreak(api.World,Block(at),owner)) return false;
            var can=Reach(who,owner,v.Centre);
            if (!can(at) || Piles.Append(home?.Places.GetValueOrDefault("supply")).FirstOrDefault(p=>p!=null && can(p) && ChestAt(p,owner)?.Count(s=>s.Empty)>=5) is not { } store) return false;
            who.TakeDown(duty,owner,at,store,left);
            return true;
        }

        // Somebody takes the wall out of the windows and puts glass in, one after the other. Only by day. True when they began.
        bool Glaze(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            long now=api.World.ElapsedMilliseconds;
            if (now<glazing || people.Any(r=>r.OpenOrder?.Makes==Glazing.Work) || api.World.Calendar.HourOfDay is <7 or >18 || who.FreePockets(duty)<3 || Shut.Length==0) return false;
            glazing=now+Paves;
            int Of(IInventory chest) => chest.Where(s=>!s.Empty && Resident.Plain(s)==Glazing.Glass).Sum(s=>s.StackSize);
            var can=Reach(who,owner,v.Centre);
            var from=Stocks(v).Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null && Of(c.Chest)>0 && can(c.At)).OrderByDescending(c=>Of(c.Chest)).FirstOrDefault();
            if (from.Chest==null || NextWindow(who,owner,from.At,can) is not { } at) return false;
            // What was in the opening goes to what they find, and not among the glass.
            var store=Piles.FirstOrDefault(p=>can(p) && ChestAt(p,owner)?.Any(s=>s.Empty)==true) ?? from.At;
            who.Glaze(duty,owner,from.At,at,store,Math.Min(Glazing.Load,Math.Min(Of(from.Chest),Shut.Length)));
            return true;
        }

        // Where they go for the next window, or null. Nobody opens a wall beside somebody who sleeps.
        internal Site NextWindow(Resident who,IPlayer owner,Site from,System.Func<Site,bool> can=null)
        {
            if (Read() is not { } v) return null;
            can??=Reach(who,owner,v.Centre); int d=v.Centre.Dimension; long now=api.World.ElapsedMilliseconds;
            var asleep=api.World.LoadedEntities.Values.OfType<EntityAgent>().Where(e=>e.Alive && e.MountedOn is Vintagestory.GameContent.BlockEntityBed).Select(e=>e.Pos.AsBlockPos).ToArray();
            foreach (var at in Shut.OrderBy(w=>Math.Abs(w.X-from.X)+Math.Abs(w.Z-from.Z)+2*Math.Abs(w.Y-from.Y)))
                if (!asleep.Any(p=>Math.Abs(p.X-at.X)<=3 && Math.Abs(p.Z-at.Z)<=3 && Math.Abs(p.Y-at.Y)<=3) && !Shunned(at.X,at.Z) && Resident.MayBreak(api.World,Block(at),owner) &&
                    Glazing.Foot(new(at.X,at.Y,at.Z),c=>new Site(c.X,c.Y,c.Z,d) is var place && visited.GetValueOrDefault(place)<=now && can(place)) is { } foot)
                {
                    var to=new Site(foot.X,foot.Y,foot.Z,d);
                    visited[to]=now+Rested;
                    return to;
                }
            return null;
        }
        // The windows that somebody reaches from there. The count begins anew, because they are about to change it.
        internal Site[] WindowsAt(Site foot)
        {
            shut=default;
            return Shut.Where(w=>w.Dimension==foot.Dimension && Glazing.Reaches(new(foot.X,foot.Y,foot.Z),new(w.X,w.Y,w.Z))).ToArray();
        }
        internal void Glazed() => shut=default;
    }

    public partial class Resident
    {
        // What is in a furnace that is out, or a brick of one that lost its chimney. Null while it burns, and when it is ready for the next fire.
        internal static ItemStack Remains(IWorldAccessor world,BlockPos at) => world.BlockAccessor.GetBlockEntity(at) is Vintagestory.GameContent.BlockEntityBloomery { IsBurning: false } furnace && BloomeryInvField?.GetValue(furnace) is IInventory holds ?
            holds.FirstOrDefault(s=>!s.Empty)?.Itemstack ?? (world.BlockAccessor.GetBlock(at.UpCopy()).Code?.Path=="bloomerychimney" ? null : new ItemStack(world.GetItem(new AssetLocation(Glazing.Brick)))) : null;
        internal void TakeDown(string duty,IPlayer owner,Site furnace,Site to,ItemStack left) =>
            StartAside(Society.Actions.GatherJob(duty,NewTicket()),owner,new() {["patch"]=Block(furnace),["store"]=Block(to)},new[] {new Parcel(left.Collectible.Code.ToString(),1,Thing(left.GetName()))},VillageSample.Shelf.Furnace);
        // They get what a player gets who breaks it.
        bool TakeDown(Execution a,SideJob b,IPlayer owner)
        {
            var bag=Pockets(b.Pack,b.Job.Duty).ToArray(); var map=World.BlockAccessor; var at=a.Site.Copy(); var top=at.UpCopy();
            if (Remains(World,at)!=null && MayBreak(World,at,owner) && BloomeryInvField.GetValue(map.GetBlockEntity(at)) is IInventory holds)
            {
                Write("unsettled",a.Intent.Token);
                var gives=holds.Where(s=>!s.Empty).Select(s=>s.TakeOutWhole()).Concat(map.GetBlock(at).GetDrops(World,at,owner) ?? Array.Empty<ItemStack>()).ToList();
                if (map.GetBlock(top).Code?.Path=="bloomerychimney") { gives.AddRange(map.GetBlock(top).GetDrops(World,top,owner) ?? Array.Empty<ItemStack>()); map.SetBlock(0,top); }
                map.SetBlock(0,at);
                foreach (var one in gives.Where(s=>s is { StackSize: >0 }))
                {
                    var from=new DummySlot(one);
                    while (!from.Empty && (bag.FirstOrDefault(s=>!s.Empty && s.CanTakeFrom(from) && s.StackSize<s.Itemstack.Collectible.MaxStackSize) ?? bag.FirstOrDefault(s=>s.Empty)) is { } to && from.TryPutInto(World,to,from.StackSize)>0) { }
                    if (!from.Empty) World.SpawnItemEntity(from.Itemstack,at.ToVec3d().Add(.5,.5,.5));
                }
                foreach (var s in bag) s.MarkDirty();
                Carrier().storeInv();
                World.PlaySoundAt(new AssetLocation("game:sounds/block/ceramicbreak"),at.X+.5,at.Y+.5,at.Z+.5);
                World.Logger.Notification("Village: {0} takes down the old furnace at {1}.",GetName(),Membership.DisplayLocation(World,at));
            }
            b.Lost=bag.All(s=>s.Empty);
            if (!b.Lost) b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
            return true;
        }

        internal void Glaze(string duty,IPlayer owner,Site chest,Site first,Site store,int count) =>
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=Block(first),["store"]=Block(store)},
                new[] {new Parcel(Codes.Full(Glazing.Glass),count,Thing(NameOf(Glazing.Glass)))},null,Glazing.Work);

        // The windows at one place: the wall comes out and the glass goes in at the same moment, so no house stands open. True when nothing is left to do.
        bool Glaze(Execution a,SideJob b,IPlayer owner)
        {
            var map=World.BlockAccessor; var bag=Pockets(b.Pack,b.Job.Duty).ToArray();
            ItemSlot Glass() => bag.FirstOrDefault(s=>Plain(s)==Glazing.Glass);
            foreach (var window in OurVillage?.WindowsAt(Spot(a.Site)) ?? Array.Empty<Site>())
            {
                var at=Block(window); var lies=map.GetBlock(at);
                if (Glass() is not { } glass) break;
                if (!MayBreak(World,at,owner) || map.GetBlockEntity(at)!=null) continue;
                var wall=new ItemStack(lies);
                var room=bag.FirstOrDefault(s=>!s.Empty && Plain(s)==lies.Code.Path && s.StackSize<s.Itemstack.Collectible.MaxStackSize) ?? bag.FirstOrDefault(s=>s.Empty);
                if (room==null) return true; // They come back with an emptier pack.
                map.SetBlock(glass.Itemstack.Block.Id,at);
                map.TriggerNeighbourBlockUpdate(at);
                glass.TakeOut(1);
                if (room.Empty) room.Itemstack=wall; else room.Itemstack.StackSize++;
                foreach (var s in bag) s.MarkDirty();
                World.PlaySoundAt(new AssetLocation("game:sounds/block/glass"),at.X+.5,at.Y+.5,at.Z+.5);
                World.Logger.Notification("Village: {0} puts glass into the window at {1}, in the place of {2}.",GetName(),Membership.DisplayLocation(World,at),lies.Code.Path);
                b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
                Carrier().storeInv();
            }
            OurVillage?.Glazed();
            if (Glass()==null || OurVillage?.NextWindow(this,owner,Spot(a.Site)) is not { } next || Block(next).Equals(a.Site)) return true;
            MoveOn(a,Block(next));
            return false;
        }
    }
}
