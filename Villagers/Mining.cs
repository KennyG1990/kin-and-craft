using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #320. Where they dig for ore and stones.
    internal sealed partial class Membership
    {
        const int Stones=256, Ores=128; // As much as a camp wants to have.
        const int Most=6, Barely=4; // How many stairways a village begins. Those that end right behind the way in hardly count.
        string MinesKey => Kept("mines");
        Pits mines;
        double noMine=-1; // When they last looked for a place and found none, in hours.
        double cutOff=-1; // Since when nobody gets to the mine.

        internal Pits Mines
        {
            get
            {
                if (mines!=null) return mines;
                try { if (save.GetData(MinesKey) is { } raw) mines=JsonSerializer.Deserialize<Pits>(raw); }
                catch (Exception e) { api.Logger.Warning("The mines of the village cannot be read, so they begin a new one: {0}",e.Message); }
                return mines=new(mines?.Ore ?? Array.Empty<Site>(),mines?.All?.Where(p=>p?.Mouth!=null).ToArray() ?? Array.Empty<Pit>());
            }
            private set
            {
                save.StoreData(MinesKey,JsonSerializer.SerializeToUtf8Bytes(value));
                mines=value;
            }
        }
        Pit Digging => Mines.All.FirstOrDefault(p=>p.End==null);

        // Whoever picks up ore remembers the place, because there is more of it below.
        internal void Noted(string goods,Site at)
        {
            if (!(goods.StartsWith("nugget-",StringComparison.Ordinal) || goods.StartsWith("ore-",StringComparison.Ordinal)) || Mines.Ore.Any(o=>Pits.Near(o,at))) return;
            Mines=Mines with {Ore=Mines.Ore.Append(at).ToArray()};
            noMine=-1;
        }

        static readonly BlockPos[] around={new(1,0,0,0),new(-1,0,0,0),new(0,0,1,0),new(0,0,-1,0),new(0,1,0,0),new(0,-1,0,0)};
        static bool Falls(Block block) => block.HasBehavior<BlockBehaviorUnstableFalling>();
        static bool Torch(Block block) => block.Code is { Domain: "game" } code && code.Path.StartsWith("torch-",StringComparison.Ordinal);
        Block At(Cell c,int dimension,bool fluid=false) => fluid ? api.World.BlockAccessor.GetBlock(new BlockPos(c.X,c.Y,c.Z,dimension),BlockLayersAccess.Fluid) : api.World.BlockAccessor.GetBlock(new BlockPos(c.X,c.Y,c.Z,dimension));

        // What somebody with this pickaxe makes of a block.
        Vein There(Cell c,int dimension,int tier)
        {
            var block=At(c,dimension);
            if (block.Id==0 || Torch(block)) return At(c,dimension,true).Id==0 ? Vein.Open : Vein.Firm;
            if (block.Code.Domain!="game" || block.RequiredMiningTier>tier || Falls(block)) return Vein.Firm;
            if (Resident.Weed(block) || Gives(block).Find!=null) return Vein.Rock;
            return block.FirstCodePart() switch { "ore"=>Vein.Ore, "rock" or "crackedrock" or "soil" or "forestfloor" or "regolith"=>Vein.Rock, _=>Vein.Firm };
        }
        // Water would run in, sand would come down, and some ground is not theirs.
        bool May(Cell c,int dimension,IPlayer owner,HashSet<(int X,int Z)> spoken)
        {
            if (spoken.Contains((c.X,c.Z)) || !Resident.MayBreak(api.World,new BlockPos(c.X,c.Y,c.Z,dimension),owner) || Falls(At(c with {Y=c.Y+1},dimension))) return false;
            return around.All(d=>At(new(c.X+d.X,c.Y+d.Y,c.Z+d.Z),dimension,true).Id==0);
        }
        internal Shaft.Cut? NextCut(Pit pit,int tier,IPlayer owner,HashSet<(int X,int Z)> spoken,out string end)
        {
            int d=pit.Mouth.Dimension;
            return pit.Way.Next(c=>There(c,d,tier),c=>May(c,d,owner,spoken),c=>At(c,d).SideSolid[BlockFacing.UP.Index],out end);
        }
        // Land that is not loaded looks like air. Nobody ends a mine because of that.
        bool Seen(Pit pit)
        {
            const int far=Shaft.Arm+1;
            return pit.Way.Ground.SelectMany(g=>new[] {(X:g.X-far,Z:g.Z-far),(X:g.X+far,Z:g.Z-far),(X:g.X-far,Z:g.Z+far),(X:g.X+far,Z:g.Z+far)})
                .All(g=>api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(g.X,pit.Mouth.Y,g.Z,pit.Mouth.Dimension))!=null);
        }
        // Whoever digs asks again before every piece. Null when there is nothing more to dig, and then nobody comes back. Also null
        // when they cannot see it now.
        internal (Pit Pit,Shaft.Cut Cut)? Cutting(int tier,IPlayer owner,HashSet<(int X,int Z)> spoken)
        {
            if (Digging is not { } pit || !Seen(pit)) return null;
            if (NextCut(pit,tier,owner,spoken,out string end) is { } cut) return (pit,cut);
            Close(pit,end);
            return null;
        }
        void Close(Pit pit,string end)
        {
            int down=Enumerable.Range(1,pit.Way.Places).TakeWhile(n=>pit.Way.Room(n).All(c=>At(c,pit.Mouth.Dimension) is var b && (b.Id==0 || Torch(b)))).Count();
            Mines=Mines with {All=Mines.All.Select(p=>p==pit ? p with {End=end,Down=down} : p).ToArray()};
            api.Logger.Notification("Village: the mine at {0} ends: {1}.",DisplayLocation(api.World,new BlockPos(pit.Mouth.X,pit.Mouth.Y,pit.Mouth.Z,pit.Mouth.Dimension)),end);
        }

        // Where somebody stands on the ground, or null: trees, water, sand, or too far up or down.
        int? Level(int x,int z,Site centre)
        {
            var at=new BlockPos(x,centre.Y,z,centre.Dimension);
            if (api.World.BlockAccessor.GetChunkAtBlockPos(at)==null) return null;
            int y=api.World.BlockAccessor.GetTerrainMapheightAt(at)+1;
            if (Math.Abs(y-centre.Y)>12) return null;
            bool Free(int up) => At(new(x,y+up,z),centre.Dimension) is var b && (Resident.Empty(b) || Gives(b).Find is { Digs: false }) && At(new(x,y+up,z),centre.Dimension,true).Id==0;
            var ground=At(new(x,y-1,z),centre.Dimension);
            return Free(0) && Free(1) && ground.SideSolid[BlockFacing.UP.Index] && !Falls(ground) ? y : null;
        }

        // How high the ground is there, or null: water.
        int? Top(int x,int z,Site centre)
        {
            var at=new BlockPos(x,centre.Y,z,centre.Dimension);
            if (api.World.BlockAccessor.GetChunkAtBlockPos(at)==null) return null;
            int y=api.World.BlockAccessor.GetTerrainMapheightAt(at)+1;
            return At(new(x,y,z),centre.Dimension,true).Id==0 && At(new(x,y-1,z),centre.Dimension,true).Id==0 ? y : null;
        }

        // Below ore that somebody has seen, and otherwise where the rock is close to the surface. Good: they can begin there now.
        Pit NewPit(Register v,int tier,IPlayer owner,HashSet<(int X,int Z)> spoken,System.Func<Pit,bool> good)
        {
            bool Clear(Cell at) => There(at,v.Centre.Dimension,tier) is var what && (what==Vein.Open || what!=Vein.Firm && May(at,v.Centre.Dimension,owner,spoken));
            bool Floor(Cell at) => At(at,v.Centre.Dimension).SideSolid[BlockFacing.UP.Index];
            var c=v.Centre; const int far=Wide-6;
            System.Func<int,int,bool> Free(Site ore=null) => (x,z) => !spoken.Contains((x,z)) && Math.Abs(x-c.X)<=far && Math.Abs(z-c.Z)<=far && Mines.Free(x,z,ore);
            Pit Of(Shaft m,Site ore) => m==null ? null : new(new(m.Mouth.X,m.Mouth.Y,m.Mouth.Z,c.Dimension),m.Dx,m.Dz,m.Deep,m.Long,ore);
            foreach (var ore in Mines.Untried)
                if (Of(Shaft.Find((ore.X,ore.Z),4,9,8,(x,z)=>Level(x,z,c),(x,z)=>Top(x,z,c),Free(ore),Clear,Floor),ore) is { } under && good(under)) return under;
            // How deep the earth is above the rock there, or 0.
            int Rock(int x,int z) => Level(x,z,c) is { } y ? Enumerable.Range(1,8).FirstOrDefault(n=>At(new(x,y-n,z),c.Dimension).FirstCodePart()=="rock") : 0;
            return (from i in Enumerable.Range(-6,13) from j in Enumerable.Range(-6,13) let x=c.X+5*i let z=c.Z+5*j let near=Math.Sqrt(25*(i*i+j*j)) where near>=18 orderby near select (x,z))
                .Select(p=>(p,Deep: Rock(p.x,p.z))).Where(q=>q.Deep>0).OrderBy(q=>q.Deep>5).Take(40)
                .Select(q=>Of(Shaft.Find(q.p,0,Math.Max(6,q.Deep+2),16,(x,z)=>Level(x,z,c),(x,z)=>Top(x,z,c),Free(),Clear,Floor),null)).FirstOrDefault(p=>p!=null && good(p));
        }

        // #408. What hunts below ground likes the dark, and a torch burns for two days. So before somebody goes down where a light is
        // missing they make some, of dry grass and sticks that lie in one of their chests. True when somebody began with that.
        bool Torches(Register v,Resident who,string duty,IPlayer owner,Site tools,Pit pit,int front,Resident[] people)
        {
            int dark=Enumerable.Range(0,front+2).Count(n=>Shaft.Lit(n) && !Resident.Shines(At(pit.Way.Lamp(n),pit.Mouth.Dimension)));
            return dark>0 && ChestAt(tools,owner) is { } chest && !chest.Any(s=>!s.Empty && Resident.Lights(s)) && MakeTorches(v,who,duty,owner,tools,dark,people);
        }

        // Nobody else has anything for them to do. True when somebody went to dig.
        bool Dig(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            if (Pile is not { } pile || who.Careful || who.Spare(duty)<5 || people.Any(r=>r.OpenOrder is { Mines: true } or { Makes: Handwork.Torch })) return false; // Who makes torches is done in a moment, and nobody goes down in the dark.
            if (ToolChest(v,"pickaxe",owner) is not { } tools || ChestAt(pile,owner) is not { } chest || chest.Count(s=>s.Empty)<3) return false;
            int Lies(string kind) => Piles.Select(p=>ChestAt(p,owner)).Where(c=>c!=null).SelectMany(c=>Resident.Contents(c)).Where(s=>s.Code?.StartsWith(kind,StringComparison.Ordinal)==true).Sum(s=>s.Count);
            bool ore=Mines.Ore.Length>0 && Lies("game:nugget-")+Lies("game:ore-")<Ores*Plenty;
            if (!ore && Lies("game:stone-")>=Stones*Plenty || Beyond(who,"mine") || Digging is { } now && !Seen(now)) return false;
            var spoken=Spoken(v); int tier=who.Tier(ChestAt(tools,owner));
            Site Face(Pit pit,Shaft.Cut cut) => pit.Way.Front(cut.From) is var f ? new(f.X,f.Y,f.Z,v.Centre.Dimension) : null;
            bool Good(Pit pit) => Seen(pit) && NextCut(pit,tier,owner,spoken,out _) is { } first && Reach(who,owner,v.Centre)(Face(pit,first));
            for (int n=0;n<2;n++)
            {
                if (Digging==null)
                {
                    if (Mines.All.Count(p=>p.Down>=Barely)>=Most || Mines.All.Length>=3*Most || noMine>=0 && Hour-noMine is >=0 and <24) return false;
                    if (NewPit(v,tier,owner,spoken,Good) is not { } pit) { noMine=Hour; api.Logger.VerboseDebug("Village: no place for a mine. Ore lay at {0}.",Mines.Ore.Length==0 ? "no place" : string.Join("; ",Mines.Ore.Select(o=>DisplayLocation(api.World,new BlockPos(o.X,o.Y,o.Z,o.Dimension))))); return false; }
                    Mines=Mines with {All=Mines.All.Append(pit).ToArray()};
                    api.Logger.Notification("Village: they begin a mine at {0}{1}.",DisplayLocation(api.World,new BlockPos(pit.Mouth.X,pit.Mouth.Y,pit.Mouth.Z,pit.Mouth.Dimension)),pit.Ore!=null ? ", where ore lay on the ground" : "");
                }
                if (Cutting(tier,owner,spoken) is not { } next) continue;
                var at=Face(next.Pit,next.Cut);
                if (Reach(who,owner,v.Centre)(at)) { cutOff=-1; return Torches(v,who,duty,owner,tools,next.Pit,next.Cut.From,people) || who.Dig(duty,owner,tools,at,pile); }
                // It may be this one person who is cut off. When nobody gets there for a whole day, it is the mine.
                Beyond(who,"mine",InVain);
                if (cutOff<0 || Hour<cutOff) cutOff=Hour;
                if (Hour-cutOff<24) return false;
                cutOff=-1;
                Close(next.Pit,"nobody can walk there");
            }
            return false;
        }
    }

    public partial class Resident
    {
        const float Blow=4; // Seconds for one block with a copper pickaxe.
        const int Blocks=36; // What somebody digs before they walk home.
        static readonly string[] kit={"pickaxe","hammer"};
        static bool Kit(string code) => code.StartsWith("game:pickaxe-",StringComparison.Ordinal) || code.StartsWith("game:spear-",StringComparison.Ordinal) || code.StartsWith("game:hammer-",StringComparison.Ordinal) || code.StartsWith("game:knife-",StringComparison.Ordinal) || code.StartsWith("game:torch-",StringComparison.Ordinal) || Netting.Is(code);
        // A smith who has the tools of their trade with them has no hand free for this.
        internal int Spare(string duty) => Carrier()?.Inventory.Count(s=>s.Empty) is { } free && (duty!="smith" || free==6) ? free : 0;
        internal int Tier(IInventory chest) => Tool(chest,"pickaxe")?.Itemstack.Collectible.ToolTier ?? 0;

        internal bool TakeDownFurnace(string duty, IPlayer owner, Site tools, BlockPos furnace, Site store, string pickCode)
        {
            if (CannotStart(duty) != null || FreePockets(duty) < 3) return false;
            StartAside(Society.Actions.MineJob(duty, NewTicket()), owner,
                new() { ["tools"] = Block(tools), ["patch"] = furnace.Copy(), ["store"] = Block(store) },
                new[] { new Parcel(pickCode, 1, "pickaxe") }, VillageSample.Shelf.Furnace);
            return true;
        }

        internal bool Dig(string duty,IPlayer owner,Site tools,Site front,Site store)
        {
            var chest=Storehouse(World,Block(tools),owner);
            var takes=kit.Select(t=>Tool(chest,t)).Where(s=>s!=null).Select(s=>new Parcel(SmithCode(s),1,Thing(NameOf(s.Itemstack.Collectible.Code.Path)))).ToList();
            if (takes.Count==0 || !takes[0].Code.StartsWith("game:pickaxe-",StringComparison.Ordinal)) return false;
            if (chest.FirstOrDefault(s=>!s.Empty && Lights(s)) is { } torch) takes.Add(new(SmithCode(torch),Math.Min(2,torch.StackSize),"torches"));
            StartAside(Society.Actions.MineJob(duty,NewTicket()),owner,new() {["tools"]=Block(tools),["patch"]=Block(front),["store"]=Block(store)},takes.Prepend(new Parcel("game:stone",Blocks,"stones")).ToArray(),null);
            return true;
        }
        // What they made themselves is not lit yet. They do that down there.
        internal static bool Lights(ItemSlot slot) => slot.Itemstack.Collectible.Code is { Domain: "game" } code && (code.Path.StartsWith("torch-basic-lit",StringComparison.Ordinal) || code.Path==Handwork.Torch);
        internal static bool Shines(Block block) => block.Code is { Domain: "game" } code && code.Path.StartsWith("torch-",StringComparison.Ordinal) && code.Path.Contains("-lit-",StringComparison.Ordinal);

        // The tools out of their chest, the pickaxe first, so that they carry it in their hand.
        void Equip(Execution a,SideJob b,IPlayer owner,string duty)
        {
            var chest=Storehouse(World,a.Site,owner) ?? throw new InvalidOperationException($"I cannot open the chest at {Membership.DisplayLocation(World,a.Site)}");
            var pockets=Pockets(b.Pack,duty).ToArray();
            VerifyCook(pockets.All(s=>s.Empty),"Empty the pack first");
            var takes=b.Goods.Where(g=>Kit(g.Code)).Select(g=>(Good:g,From:chest.Where(s=>!s.Empty && SmithCode(s)==g.Code).OrderBy(s=>s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack)).FirstOrDefault())).ToArray();
            VerifyCook(takes.Length>0 && takes[0].From!=null,"There is no pickaxe left in the chest");
            Write("unsettled",a.Intent.Token);
            int at=0;
            foreach (var (good,from) in takes) if (from!=null) from.TryPutInto(World,pockets[at++],Math.Min(good.Count,from.StackSize));
            Settle(b,chest,a.Site);
        }
        // And back.
        void PutBack(Execution a,SideJob b,IPlayer owner)
        {
            var chest=Storehouse(World,a.Site,owner) ?? throw new InvalidOperationException($"I cannot open the chest at {Membership.DisplayLocation(World,a.Site)}");
            Write("unsettled",a.Intent.Token);
            var tools=b.Pack.Where(s=>!s.Empty && Kit(SmithCode(s))).ToArray();
            foreach (var from in tools)
                foreach (var to in chest.Where(s=>!s.Empty && s.CanTakeFrom(from)).Concat(chest.Where(s=>s.Empty)).ToArray()) if (!from.Empty) from.TryPutInto(World,to,from.StackSize);
            b.Goods=Found(b);
            Settle(b,chest,a.Site);
            VerifyCook(tools.All(s=>s.Empty),$"The chest at {Membership.DisplayLocation(World,a.Site)} is full");
        }
        void Settle(SideJob b,IInventory chest,BlockPos at)
        {
            foreach (var slot in b.Pack.Concat(chest)) slot.MarkDirty();
            Carrier().storeInv();
            World.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
        }
        Parcel[] Found(SideJob b) => b.Pack.Where(s => !s.Empty && !Kit(SmithCode(s))).GroupBy(SmithCode).Select(g =>
        {
            string code = g.Key;
            string name = b.Whose == VillageSample.Shelf.Furnace
                ? code switch
                {
                    "game:glass-plain" => "glass",
                    GlassParts.BrickCode => "bricks",
                    "game:ore-quartz" => "quartz",
                    "game:charcoal" => "charcoal",
                    _ => VillageSample.Find.Name(code[(code.IndexOf(':') + 1)..], g.First().Itemstack.GetName())
                }
                : VillageSample.Find.Name(code[(code.IndexOf(':') + 1)..], g.First().Itemstack.GetName());
            return new Parcel(code, g.Sum(s => s.StackSize), name);
        }).ToArray();

        bool BreakOldFurnace(Execution a, SideJob b, IPlayer owner)
        {
            var map = World.BlockAccessor;
            var pick = b.Pack.FirstOrDefault(s => IsTool(s, "pickaxe"));
            VerifyCook(pick != null, "There is no pickaxe left");
            VerifyCook(AbandonedFurnace(World, a.Site, owner), "Bloomery is unavailable or already empty");
            var breakBlock = map.GetBlock(a.Site);
            var sel = new BlockSelection
            {
                Position = a.Site.Copy(),
                Face = BlockFacing.UP,
                HitPosition = new Vec3d(.5, .5, .5),
                Block = breakBlock
            };
            var spawned = new List<EntityItem>();
            void Capture(Vintagestory.API.Common.Entities.Entity e)
            {
                if (e is EntityItem item && item.Alive &&
                    item.Pos.Dimension == a.Site.dimension &&
                    item.Pos.SquareDistanceTo(a.Site.X + .5, a.Site.Y + .5, a.Site.Z + .5) < 5)
                    spawned.Add(item);
            }
            bool hadChimney = map.GetBlock(a.Site.UpCopy()).Code?.Path == "bloomerychimney";
            Write("unsettled", a.Intent.Token);
            Api.Event.OnEntitySpawn += Capture;
            bool broken;
            try { broken = pick.Itemstack.Collectible.OnBlockBrokenWith(World, this, pick, sel, 1f); }
            finally { Api.Event.OnEntitySpawn -= Capture; }
            VerifyCook(broken && map.GetBlock(a.Site).Id == 0 && (!hadChimney || map.GetBlock(a.Site.UpCopy()).Id == 0), "Could not take down the old furnace");
            OurVillage?.RememberBloomery(Spot(a.Site));
            var pockets = Pockets(b.Pack, b.Job.Duty).ToArray();
            foreach (var item in spawned)
            {
                if (!item.Alive || item.Slot.Empty) continue;
                foreach (var to in pockets.Where(s => !s.Empty && s.CanTakeFrom(item.Slot)).Concat(pockets.Where(s => s.Empty)).ToArray())
                    if (!item.Slot.Empty) item.Slot.TryPutInto(World, to, item.Slot.StackSize);
                if (item.Slot.Empty) { item.Slot.MarkDirty(); item.Die(EnumDespawnReason.PickedUp); }
                else item.Slot.MarkDirty();
            }
            b.Goods = Found(b);
            foreach (var s in b.Pack) s.MarkDirty();
            Carrier().storeInv();
            return true;
        }

        // One block after the other. True when they have enough, or when there is nothing left to dig.
        bool Dig(Execution a,SideJob b,IPlayer owner)
        {
            if (b.Whose == VillageSample.Shelf.Furnace) return BreakOldFurnace(a, b, owner);
            var service=OurVillage; var map=World.BlockAccessor;
            var pick=b.Pack.FirstOrDefault(s=>IsTool(s,"pickaxe"));
            bool full=b.Pack.All(s=>!s.Empty) && b.Pack.Any(s=>!Kit(SmithCode(s)) && s.StackSize>=s.Itemstack.Collectible.MaxStackSize-4);
            bool enough=full || service?.Called(this)==true; // #519. When there is something to eat they come out with what they have.
            var next=pick!=null && !enough && b.Cuts<Blocks ? service?.Cutting(pick.Itemstack.Collectible.ToolTier,owner,b.Spoken??=service.Reserved()) : null;
            if (next is not { } go)
            {
                // The last piece may have come out of there on the way before. Then they go home with nothing but the tools.
                var found=Found(b);
                b.Goods=found.Concat(b.Goods.Where(g=>Kit(g.Code))).ToArray();
                return true;
            }
            var way=go.Pit.Way; var front=way.Front(go.Cut.From);
            var site=new BlockPos(front.X,front.Y,front.Z,a.Site.dimension);
            if (!site.Equals(a.Site))
            {
                VerifyCook(b.Hops++<4*Blocks,"I cannot get on in the mine");
                MoveOn(a,site);
                return false;
            }
            var what=new BlockPos(go.Cut.What.X,go.Cut.What.Y,go.Cut.What.Z,site.dimension);
            var block=map.GetBlock(what); bool earth=block.FirstCodePart() is "soil" or "forestfloor" or "regolith" || Weed(block);
            Pos.Yaw=(float)Math.Atan2(what.X+.5-Pos.X,what.Z+.5-Pos.Z);
            var drops=earth ? null : block.GetDrops(World,what,null,1);
            map.BreakBlock(what,null,earth ? 1 : 0);
            b.Cuts++;
            foreach (var drop in drops ?? Array.Empty<ItemStack>())
            {
                var slot=new DummySlot(Crush(drop,b));
                foreach (var to in b.Pack.Where(s=>s.Empty || s.CanTakeFrom(slot)).OrderBy(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,slot.StackSize);
                if (!slot.Empty) World.SpawnItemEntity(slot.Itemstack,Pos.XYZ);
            }
            if (!earth) pick.Itemstack.Collectible.DamageItem(World,this,pick,1);
            for (int n=0;n<=go.Cut.From;n++) if (Shaft.Lit(n)) Light(way,n,site.dimension,b);
            foreach (var s in b.Pack) s.MarkDirty();
            Carrier().storeInv();
            return false;
        }
        // With a hammer a piece of ore becomes nuggets, as many as a player would get.
        ItemStack Crush(ItemStack ore,SideJob b)
        {
            var part=ore.Collectible.Code.Path.Split('-');
            int each=(ore.Collectible.Attributes?["metalUnits"].AsInt() ?? 0)/5;
            if (part.Length<4 || part[0]!="ore" || each<1 || !b.Pack.Any(s=>IsTool(s,"hammer")) || World.GetItem(new AssetLocation("game","nugget-"+part[2])) is not { } nugget) return ore;
            return new(nugget,ore.StackSize*each);
        }
        // A torch at the side, high up.
        void Light(Shaft way,int n,int dimension,SideJob b)
        {
            var c=way.Lamp(n); var at=new BlockPos(c.X,c.Y,c.Z,dimension); var map=World.BlockAccessor;
            var there=map.GetBlock(at);
            if (there.Id!=0 && !(there.Code.Path.StartsWith("torch-",StringComparison.Ordinal) && !Shines(there)) || b.Pack.FirstOrDefault(s=>!s.Empty && Lights(s)) is not { } torch) return;
            foreach (var side in BlockFacing.HORIZONTALS.Where(f=>f.Normali.X*way.Dx+f.Normali.Z*way.Dz==0))
                if (map.GetBlock(at.AddCopy(side)).SideSolid[side.Opposite.Index] && World.GetBlock(new AssetLocation("game","torch-basic-lit-"+side.Code)) is { } hangs)
                {
                    map.SetBlock(hangs.Id,at);
                    torch.TakeOut(1);
                    return;
                }
        }
    }
}
