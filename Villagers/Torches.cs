using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #526. Light at night. A guard who is out in the dark has a burning torch in the hand beside the spear. In a camp they also hang one beside
    // each front door, and somebody makes new ones of dry grass and sticks. A torch on a wall burns for two days, and rain puts it out.
    internal sealed partial class Membership
    {
        const int Lit=6; // So many front doors have a light, those closest to the middle.
        (long At,(BlockPos At,BlockFacing Wall)[] All) lamps=(-1,Array.Empty<(BlockPos,BlockFacing)>());

        // Where they hang: beside the front door, as high as somebody's head, with a wall behind them.
        internal (BlockPos At,BlockFacing Wall)[] Lamps
        {
            get
            {
                long now=api.World.ElapsedMilliseconds;
                if (lamps.At>=0 && now-lamps.At<30000 || !Alone || Read() is not { } v) return Alone ? lamps.All : Array.Empty<(BlockPos,BlockFacing)>();
                var map=api.World.BlockAccessor; int dimension=v.Centre.Dimension;
                BlockPos At(int x,int y,int z) => new(x,y,z,dimension);
                var found=new List<(BlockPos,BlockFacing)>();
                foreach (var way in Map.Buildings.Where(b=>b.Shape!=null).Select(b=>WaysInto(b,v.Centre).FirstOrDefault(w=>w.Room.Shape.Cover!=Cover.Yard && w.At!=w.Out)).Where(w=>w!=null)
                    .OrderBy(w=>Math.Pow(w.Out.X-v.Centre.X,2)+Math.Pow(w.Out.Z-v.Centre.Z,2)).Take(Lit))
                {
                    var wall=BlockFacing.HORIZONTALS.FirstOrDefault(f=>f.Normali.X==Math.Sign(way.At.X-way.Out.X) && f.Normali.Z==Math.Sign(way.At.Z-way.Out.Z));
                    if (wall==null) continue;
                    var spots=new[] {1,-1}.Select(n=>At(way.Out.X+n*wall.Normali.Z,way.Out.Y+1,way.Out.Z+n*wall.Normali.X)).ToArray();
                    // One that hangs there already stays the one, also when it has burnt out.
                    var spot=spots.FirstOrDefault(p=>Resident.Torch(map.GetBlock(p))) ?? spots.FirstOrDefault(p=>map.GetBlock(p).Id==0 && map.GetBlock(p.AddCopy(wall)).SideSolid[wall.Opposite.Index] && !BuildingSite(p));
                    if (spot!=null) found.Add((spot,wall));
                }
                lamps=(now,found.ToArray());
                return lamps.All;
            }
        }
        // #572. Whether it gives light now, and still does so when the sun comes up again. Otherwise somebody hangs a new one there in the evening.
        // All of them burn out about when they were hung two days ago, and then the guard is in bed already.
        const double Night=11; // Hours from dusk to dawn.
        static readonly System.Reflection.FieldInfo hoursLeft=typeof(Vintagestory.GameContent.BlockEntityTransient).GetField("transitionHoursLeft",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        internal bool Shines(BlockPos at) => Resident.Shines(api.World.BlockAccessor.GetBlock(at)) &&
            !(api.World.BlockAccessor.GetBlockEntity(at) is Vintagestory.GameContent.BlockEntityTransient fire && hoursLeft?.GetValue(fire) is double left && left>=0 && left<Night);
        // Those that give no light now, the closest one first. In the rain nobody tries it where the rain falls.
        internal IEnumerable<(BlockPos At,BlockFacing Wall)> Dark(Resident who)
        {
            bool rain=api.ModLoader.GetModSystem<Vintagestory.GameContent.WeatherSystemBase>()?.GetPrecipitation(who.Pos.XYZ)>.04f;
            return Lamps.Where(l=>api.World.BlockAccessor.GetChunkAtBlockPos(l.At)!=null && !Shines(l.At) && !(rain && api.World.BlockAccessor.GetRainMapHeightAt(l.At.X,l.At.Z)<=l.At.Y))
                .OrderBy(l=>who.Pos.SquareDistanceTo(l.At.X,l.At.Y,l.At.Z));
        }

        // The chests where torches lie. The last burning one stays where it is as long as nobody there has anything else to light a fire with.
        IEnumerable<Site> TorchChests(Register v,IPlayer owner) => Piles.Concat(Timbers(v,owner).Select(t=>t.At)).Append(Trunk).Append(ToolChest(v,"pickaxe",owner))
            .Concat((v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="guard").SelectMany(w=>w.Places.Values)).Where(p=>p!=null).Distinct();
        internal static ItemSlot ToTake(IInventory chest,bool sparks)
        {
            var all=chest.Where(s=>!s.Empty && Resident.Lights(s)).ToArray();
            return all.FirstOrDefault(s=>!Resident.Lit(s)) ?? (all.Sum(s=>s.StackSize)>1 || sparks ? all.FirstOrDefault() : null);
        }
        // With a fire starter in one of their chests no torch has to stay behind in any of them.
        internal bool Sparks(IPlayer owner) => Read() is { } v && TorchChests(v,owner).Any(p=>ChestAt(p,owner)?.Any(s=>s.Itemstack?.Collectible.Code.Path=="firestarter")==true);
        internal IEnumerable<BlockPos> TorchChest(Resident who,IPlayer owner,bool back,bool sparks) => Read() is not { } v ? Array.Empty<BlockPos>() : TorchChests(v,owner)
            .Where(p=>ChestAt(p,owner) is { } chest && (back ? chest.Any(s=>s.Empty || Resident.Lit(s) && s.StackSize<s.MaxSlotStackSize) : ToTake(chest,sparks)!=null))
            .Select(p=>new BlockPos(p.X,p.Y,p.Z,p.Dimension)).OrderBy(p=>who.Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5));
        internal IInventory TorchesIn(BlockPos at,IPlayer owner) => ChestAt(Place(at),owner);

        // True when somebody began to make some.
        bool Kindle(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            if (!Alone || who.Careful || people.Any(r=>r.OpenOrder is { Makes: Handwork.Torch })) return false;
            int wants=people.Append(who).Count(r=>r.Guards && r.OtherHand?.Empty==true)+Lamps.Count(l=>!Shines(l.At));
            // A roof takes all the dry grass first.
            if (wants==0 || Rising(v)!=null && !Members(v).All(g=>Indoors(g.Terms.Bed))) return false;
            // #645. A fence takes the sticks first. Dry grass there is again tomorrow.
            if (Handwork.Of(Handwork.Torch).From.Any(f=>f.Code!=Handwork.Grass && Meant(f.Code))) return false;
            // Those that burn count too, without the one that stays there to light the others.
            bool sparks=Sparks(owner);
            int lie=TorchChests(v,owner).Select(p=>ChestAt(p,owner)).Where(c=>c!=null).Sum(c=>c.Where(s=>!s.Empty && Resident.Lights(s)).Sum(s=>s.StackSize)-
                (!sparks && c.Any(s=>!s.Empty && Resident.Lit(s)) ? 1 : 0));
            return lie<wants && MakeTorches(v,who,duty,owner,Trunk ?? Pile,wants-lie,people);
        }
        // Of dry grass and sticks that lie in their chests. When the roofs have taken it all, somebody goes for more.
        bool MakeTorches(Register v,Resident who,string duty,IPlayer owner,Site to,int count,Resident[] people)
        {
            if (to==null || ChestAt(to,owner)?.Any(s=>s.Empty)!=true) return false;
            var chests=Piles.Concat(Timbers(v,owner).Select(t=>t.At)).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            if (Prepare(who,duty,owner,chests,Handwork.Torch,v,Math.Clamp(count,2,4),to)) return true;
            if (Pile is not { } pile || ChestAt(pile,owner) is not { } box || who.FreePockets(duty)==0) return false;
            Lying land=null;
            foreach (var (part,each) in Handwork.Of(Handwork.Torch).From)
            {
                string code="game:"+part;
                int lack=each*count-chests.Sum(c=>Resident.Contents(c.Chest).Where(s=>s.Code==code).Sum(s=>s.Count)+Bringing(people,c.At,x=>x==code));
                if (lack>0 && Find.For(part) is { } find && Fits(box,part) && Patch(land??=Look(v),v,who,owner,part,pile,people) is { } patch)
                    return who.Gather(duty,owner,pile,patch.At,part,Math.Min(Math.Max(lack,Find.Load),find.Trip));
            }
            return false;
        }
    }

    public partial class Resident
    {
        const double Dusk=-.02, Dawn=.06; // How high the sun is. Below 0 it has set. The game's own brightness counts the moon too, and nobody would carry a torch under a full one.
        const int Bundle=4;
        internal ItemSlot OtherHand => Guards && Carrier()?.Inventory is { Count: >1 } pack ? pack[1] : null; // Everybody else carries goods in it.
        ItemSlot PeekOtherHand => Guards && GetBehavior<EntityBehaviorVillagerInv>()?.Inventory is { Count: >1 } pack ? pack[1] : null; // Read-only check for client/uninitialized LightHsv ticks.
        // What hangs on a wall. It gives way when they build there.
        internal static bool Hung(Block block) => Torch(block) && !block.Code.Path.EndsWith("-up",StringComparison.Ordinal);
        // Players see what somebody holds only when the pack is written down.
        void Shown(ItemSlot hand) { hand.MarkDirty(); Carrier().storeInv(); }
        // Where nobody gets to after some tries. For five minutes they go somewhere else.
        readonly Dictionary<BlockPos,long> vainly=new(); (BlockPos To,int Times) heads;
        internal static bool Torch(Block block) => block.Code is { Domain: "game" } code && code.Path.StartsWith("torch-basic-",StringComparison.Ordinal);

        // What burns in their hand gives light, as with a player. Not while they lie in bed.
        public override byte[] LightHsv
        {
            get
            {
                if (InBed) return null; // #687. Never emit light in bed (any hand/trade) and never turn null into ThreeBytes.
                if (PeekOtherHand?.Itemstack?.Block is { } torch && Shines(torch)) return torch.LightHsv;
                return base.LightHsv;
            }
            set => base.LightHsv=value;
        }

        // The arm up, whatever the rest of them does.
        const string Up="balanced-torch-hold";
        void HoldTorch()
        {
            bool holds=Alive && !InBed && PeekOtherHand?.Itemstack?.Block is { } torch && Shines(torch), up=AnimManager.IsAnimationActive(Up);
            if (holds==up) return;
            if (up) { AnimManager.StopAnimation(Up); return; }
            var arm=new[] {"UpperArmLHelper","LowerArmLHelper","LowerArmL","HandL"};
            AnimManager.StartAnimation(new AnimationMetaData {Code=Up,Animation=Up,Weight=0,BlendMode=EnumAnimationBlendMode.Average,
                ElementWeight=arm.ToDictionary(e=>e,_=>40f),ElementBlendMode=arm.ToDictionary(e=>e,_=>EnumAnimationBlendMode.Average)}.Init());
        }

        // A guard fetches a torch when it gets dark, hangs up what is missing beside the doors, and brings the rest back in the morning. Asked when
        // they have nothing else to do. Where they go now, or null.
        (BlockPos To,string Says)? Lamplight(Membership village,IPlayer owner)
        {
            if (owner==null || OtherHand is not { } hand || !hand.Empty && !Lit(hand)) return null;
            double day=World.Calendar.GetSunPosition(Pos.XYZ,World.Calendar.TotalDays).Y;
            bool dark=hand.Empty ? day<Dusk : day<Dawn;
            if (!dark && hand.Empty) return null;
            if (dark && !hand.Empty)
            {
                bool more=false;
                foreach (var lamp in village.Dark(this)) // The last one stays in the hand. To light one that the rain has put out costs none.
                    if (hand.StackSize<2 && World.BlockAccessor.GetBlock(lamp.At).Code?.Path.Contains("-extinct-",StringComparison.Ordinal)!=true) more=true;
                    else if (Under(lamp.At) is not { } spot) continue;
                    else if (AmbientAtTarget(spot)) { heads=default; Hang(lamp.At,lamp.Wall,hand); return null; }
                    else if (Tries(spot)) return (spot,"Lighting the torches");
                if (!more) return null; // They fetch another one.
            }
            BlockPos chest=null; bool sparks=village.Sparks(owner);
            foreach (var box in village.TorchChest(this,owner,!dark,sparks))
                if (Beside(box) is not { } stand) continue;
                else if (AmbientAtTarget(stand)) { chest=box; break; }
                else if (Tries(stand)) return (stand,dark ? "Fetching a torch" : "Putting the torch away");
            if (chest==null || village.TorchesIn(chest,owner) is not { } goods) return null;
            heads=default;
            if (!dark) { hand.TryPutInto(World,goods.FirstOrDefault(s=>!s.Empty && Lit(s) && s.StackSize<s.MaxSlotStackSize) ?? goods.First(s=>s.Empty),hand.StackSize); Shown(hand); Kept(); return null; }
            if (Membership.ToTake(goods,sparks) is not { } from || World.GetBlock(new AssetLocation("game:torch-basic-lit-up")) is not { } lit) return null;
            int keeps=Lit(from) && !sparks ? 1 : 0;
            int wants=Math.Min(Bundle,1+village.Lamps.Count(l=>!village.Shines(l.At)))-hand.StackSize;
            hand.Itemstack=new ItemStack(lit,hand.StackSize+from.TakeOut(Math.Clamp(from.StackSize-keeps,1,Math.Max(1,wants))).StackSize);
            from.MarkDirty(); Shown(hand); Kept();
            return null;

            void Kept() => World.BlockAccessor.GetBlockEntity(chest)?.MarkDirty(true);
            // Asked each time that they stand somewhere else. The third time in a row nobody gets there.
            bool Tries(BlockPos to)
            {
                long now=World.ElapsedMilliseconds;
                if (vainly.TryGetValue(to,out long until) && now<until) return false;
                heads=to.Equals(heads.To) ? (to,heads.Times+1) : (to,1);
                if (heads.Times<=3) return true;
                vainly[to]=now+300000; heads=default;
                return false;
            }

            // Where somebody stands who reaches it.
            BlockPos Under(BlockPos lamp) => new[] {lamp.DownCopy()}.Concat(BlockFacing.HORIZONTALS.Select(f=>lamp.AddCopy(f.Normali.X,-1,f.Normali.Z))).FirstOrDefault(p=>Footing(p));
            BlockPos Beside(BlockPos box) => BlockFacing.HORIZONTALS.Select(f=>box.AddCopy(f)).Where(p=>Footing(p)).OrderBy(p=>Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)).FirstOrDefault();
        }

        // One that the rain has put out burns again. In place of one that has burnt out there is a new one.
        void Hang(BlockPos at,BlockFacing wall,ItemSlot hand)
        {
            var map=World.BlockAccessor; var there=map.GetBlock(at);
            if (there.Id!=0 && !Torch(there) || !map.GetBlock(at.AddCopy(wall)).SideSolid[wall.Opposite.Index] || World.GetBlock(new AssetLocation("game:torch-basic-lit-"+wall.Code)) is not { } hangs) return;
            if (!there.Code.Path.Contains("-extinct-",StringComparison.Ordinal))
            {
                if (hand.StackSize<2) hand.Itemstack=null; else hand.TakeOut(1);
                Shown(hand);
            }
            if (there.Id==hangs.Id) map.SetBlock(0,at); // The hours of the old one go with it.
            map.SetBlock(hangs.Id,at);
        }
    }
}
