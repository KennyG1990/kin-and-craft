using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #697. The settings for all ponds of a world, in ModConfig/villagers.json.
    internal sealed class PondSettings
    {
        // Whether the sea comes and goes. Without tide a little goes on all the time.
        public bool Tide { get; set; }=true;
        // Whether villages at the sea build ponds.
        public bool Villages { get; set; }=true;
        // Whether storms damage the walls of ponds.
        public bool Damage { get; set; }=true;
        // How many fish of one pond can be seen at once. With 0 there are none to see, but the pond is just as full.
        public int Visible { get; set; }=12;
        // 1 is normal, 2 twice as much.
        public float Fry { get; set; }=1;
        public float Growth { get; set; }=1;
        public float Algae { get; set; }=1;
        public float Harvest { get; set; }=1;
        public float Clogging { get; set; }=1;
        internal PondRates Rates => new(Math.Clamp(Fry,0,10),Math.Clamp(Growth,.1f,10),Math.Clamp(Algae,.1f,10),Math.Clamp(Harvest,0,10),Math.Clamp(Clogging,0,10));
    }

    // What the ponds of one world share.
    internal sealed class Ponds
    {
        internal const string Wall="kinandcraft:kuapa-", Gate="kinandcraft:makaha-";
        internal readonly HashSet<FishGate> Gates=new();
        internal FishKind[] Kinds=Array.Empty<FishKind>();
        readonly ICoreServerAPI api;
        Ponds(ICoreServerAPI api)
        {
            this.api=api;
            // The list says how large they get and which of them hunt. Where each one lives, the game itself knows.
            var kinds=new List<FishKind>();
            foreach (var one in api.Assets.TryGet(new AssetLocation("kinandcraft","config/villagerpondfish.json"))?.ToObject<Listed[]>() ?? Array.Empty<Listed>())
            {
                var type=api.World.GetEntityType(new AssetLocation(one.Entity)); var item=api.World.GetItem(new AssetLocation(one.Item));
                if (type==null || item==null) { api.Logger.VerboseDebug("Village: there is no fish {0} for ponds here.",one.Entity); continue; }
                var climate=type.Server?.SpawnConditions?.Climate;
                kinds.Add(new(one.Entity,one.Full,climate?.MinTemp ?? 4,climate?.MaxTemp ?? 40,one.Hunts)); items[one.Entity]=one.Item;
            }
            Kinds=kinds.ToArray();
            api.Event.DidPlaceBlock+=(_,_,at,_)=>Changed(at?.Position);
            api.Event.DidBreakBlock+=(_,_,at)=>Changed(at?.Position);
            // One that was still there when the server ended suddenly. Its pond has counted it all the time.
            api.Event.OnEntityLoaded+=fish=>{ if (fish.WatchedAttributes.HasAttribute(FishGate.Mark)) api.Event.EnqueueMainThreadTask(()=>fish.Die(EnumDespawnReason.Removed),"pondfish"); };
        }
        sealed class Listed { public string Entity; public string Item; public float Full=1; public bool Hunts; }
        readonly Dictionary<string,string> items=new();
        internal Item Raw(FishKind kind) => api.World.GetItem(new AssetLocation(items[kind.Code]));
        internal static Ponds Of(ICoreServerAPI api) => Vintagestory.API.Util.ObjectCacheUtil.GetOrCreate(api,"kinandcraft.ponds",()=>new Ponds(api));
        internal void Changed(BlockPos at) { if (at!=null) foreach (var gate in Gates) if (gate.Near(at)) gate.LookSoon(); }

        // What a block is for a pond. Water counts as water also where a plant or coral stands in it.
        internal static Matter Matter(IBlockAccessor map,BlockPos at)
        {
            var solid=map.GetBlock(at,BlockLayersAccess.Solid);
            if (solid is BlockFishGate) return new(VillageSample.Matter.Gate);
            if (solid is BlockPondWall wall) return new(VillageSample.Matter.Solid,wall.Leak,wall.Hold);
            if (solid is Vintagestory.GameContent.BlockMicroBlock) return new(VillageSample.Matter.Solid,.3f,2); // Somebody who carves a wall does not open the pond.
            var fluid=map.GetBlock(at,BlockLayersAccess.Fluid);
            if (fluid.LiquidCode=="saltwater") return new(VillageSample.Matter.Sea);
            if (fluid.LiquidCode=="water" || fluid.BlockMaterial==EnumBlockMaterial.Ice) return new(VillageSample.Matter.Fresh);
            if (solid.Id==0 || !solid.SideSolid.Any) return new(VillageSample.Matter.Air);
            if (solid.Attributes?["pond"] is { Exists: true } says) return new(VillageSample.Matter.Solid,Math.Clamp(says["leak"].AsFloat(.3f),0,1),Math.Max(.1f,says["hold"].AsFloat(1)));
            return solid.BlockMaterial switch
            {
                EnumBlockMaterial.Soil or EnumBlockMaterial.Sand => new(VillageSample.Matter.Solid,.1f,1), EnumBlockMaterial.Gravel => new(VillageSample.Matter.Solid,.4f,1), EnumBlockMaterial.Wood => new(VillageSample.Matter.Solid,.2f,1.5f),
                _ => new(VillageSample.Matter.Solid,solid.Code.Path.StartsWith("cobblestone",StringComparison.Ordinal) || solid.Code.Path.StartsWith("drystone",StringComparison.Ordinal) ? .3f : .05f,3)
            };
        }
    }

    // The wall. A damaged block is mended with two stones.
    public class BlockPondWall : Block
    {
        internal float Leak => Attributes?["pond"]["leak"].AsFloat(.5f) ?? .5f;
        internal float Hold => Attributes?["pond"]["hold"].AsFloat(1) ?? 1;
        internal bool Cracked => Variant["state"]=="cracked";
        internal const int Stones=2;

        public override bool OnBlockInteractStart(IWorldAccessor world,IPlayer who,BlockSelection at)
        {
            var hand=who.InventoryManager.ActiveHotbarSlot;
            if (!Cracked || hand?.Itemstack?.Collectible.Code.Path.StartsWith("stone-",StringComparison.Ordinal)!=true) return base.OnBlockInteractStart(world,who,at);
            if (!world.Claims.TryAccess(who,at.Position,EnumBlockAccessFlags.BuildOrBreak)) return false;
            if (world.Side!=EnumAppSide.Server) return true;
            bool free=who.WorldData.CurrentGameMode==EnumGameMode.Creative;
            if (!free && hand.StackSize<Stones) { (who as IServerPlayer)?.SendIngameError("fishpond",Lang.GetL((who as IServerPlayer).LanguageCode,"kinandcraft:fishpond-stones",Stones)); return true; }
            if (!free) { hand.TakeOut(Stones); hand.MarkDirty(); }
            Mend(world,at.Position);
            return true;
        }
        internal void Mend(IWorldAccessor world,BlockPos at)
        {
            world.BlockAccessor.ExchangeBlock(world.GetBlock(CodeWithVariant("state","whole")).Id,at);
            world.PlaySoundAt(new AssetLocation("game:sounds/block/rock-break-pickaxe"),at.X+.5,at.Y+.5,at.Z+.5,null,true,16,.6f);
            if (world.Api is ICoreServerAPI server) Ponds.Of(server).Changed(at);
        }
        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world,BlockSelection at,IPlayer who) =>
            (Cracked ? new[] {new WorldInteraction {ActionLangCode="kinandcraft:fishpond-mend",MouseButton=EnumMouseButton.Right,Itemstacks=new[] {new ItemStack(world.GetItem(new AssetLocation("game:stone-"+Variant["rock"])),Stones)}}} : Array.Empty<WorldInteraction>())
                .Concat(base.GetPlacedBlockInteractionHelp(world,at,who) ?? Array.Empty<WorldInteraction>()).ToArray();
    }

    // The gate with its slats. Water stands in it.
    public class BlockFishGate : Block
    {
        internal static readonly string[] Slots={"narrow","standard","wide"};
        internal int Slot => Math.Max(0,Array.IndexOf(Slots,Variant["slot"]));
        internal bool Along => Variant["side"] is "north" or "south";
        static FishGate Of(IWorldAccessor world,BlockSelection at) => at==null ? null : world.BlockAccessor.GetBlockEntity(at.Position) as FishGate;

        public override bool DoPlaceBlock(IWorldAccessor world,IPlayer who,BlockSelection at,ItemStack from)
        {
            if (!base.DoPlaceBlock(world,who,at,from)) return false;
            if (world.Side==EnumAppSide.Server) Of(world,at)?.PutBy(who);
            return true;
        }

        internal static bool Catches(ItemStack hand) => hand?.Collectible is { } tool && (tool.Code.Path.StartsWith("dipnet",StringComparison.Ordinal) || tool.Code.Path.StartsWith("bugnet",StringComparison.Ordinal) || tool.Tool==EnumTool.Spear);
        static bool Cuts(ItemStack hand) => hand?.Collectible?.Tool==EnumTool.Knife;
        const float Clear=1.5f, Dip=1.2f;

        public override bool OnBlockInteractStart(IWorldAccessor world,IPlayer who,BlockSelection at)
        {
            if (Of(world,at) is not { } gate || !world.Claims.TryAccess(who,at.Position,EnumBlockAccessFlags.Use)) return false;
            if (who.Entity.Controls.ShiftKey && Cuts(who.InventoryManager.ActiveHotbarSlot?.Itemstack))
            {
                if (world.Side==EnumAppSide.Server && world.Claims.TryAccess(who,at.Position,EnumBlockAccessFlags.BuildOrBreak)) gate.Cut(who);
                return true;
            }
            if (world.Side==EnumAppSide.Client) (who as IClientPlayer)?.TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
            return true;
        }
        public override bool OnBlockInteractStep(float seconds,IWorldAccessor world,IPlayer who,BlockSelection at)
        {
            if (Of(world,at) is not { } gate || who.Entity.Controls.ShiftKey) return false;
            float needs=gate.Busy && !Catches(who.InventoryManager.ActiveHotbarSlot?.Itemstack) ? Clear : Dip;
            return seconds<needs+.1f;
        }
        public override void OnBlockInteractStop(float seconds,IWorldAccessor world,IPlayer who,BlockSelection at)
        {
            if (world.Side!=EnumAppSide.Server || Of(world,at) is not { } gate || who.Entity.Controls.ShiftKey) return;
            var hand=who.InventoryManager.ActiveHotbarSlot; bool net=Catches(hand?.Itemstack);
            if (seconds<(net ? Dip : Clear)*.9f) return;
            string said=net ? gate.Dip(who,hand) : gate.Clear();
            if (said!=null) (who as IServerPlayer)?.SendIngameError("fishpond",Lang.GetL((who as IServerPlayer).LanguageCode,"kinandcraft:fishpond-"+said));
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world,BlockSelection at,IPlayer who)
        {
            var nets=Vintagestory.API.Util.ObjectCacheUtil.GetOrCreate(world.Api,"kinandcraft.nets",()=>world.Collectibles.Where(c=>c.Code!=null && !c.IsMissing && Catches(new ItemStack(c))).Select(c=>new ItemStack(c)).ToArray());
            var knives=Vintagestory.API.Util.ObjectCacheUtil.GetOrCreate(world.Api,"kinandcraft.knives",()=>world.Collectibles.Where(c=>c.Code!=null && !c.IsMissing && c.Tool==EnumTool.Knife).Select(c=>new ItemStack(c)).ToArray());
            return new[]
            {
                new WorldInteraction {ActionLangCode="kinandcraft:fishpond-harvest",MouseButton=EnumMouseButton.Right,Itemstacks=nets},
                new WorldInteraction {ActionLangCode="kinandcraft:fishpond-clear",MouseButton=EnumMouseButton.Right,ShouldApply=(_,_,_)=>Of(world,at)?.Busy==true},
                new WorldInteraction {ActionLangCode="kinandcraft:fishpond-slots",MouseButton=EnumMouseButton.Right,HotKeyCode="shift",Itemstacks=knives}
            }.Concat(base.GetPlacedBlockInteractionHelp(world,at,who) ?? Array.Empty<WorldInteraction>()).ToArray();
        }
    }

    // #698, #699. The gate keeps everything about its pond. Where several gates belong to one pond, the oldest of them does.
    public partial class FishGate : BlockEntity
    {
        const double Step=1/6.0; // Hours between two looks at the life in it.
        const long Again=60000; // It looks at its water at least this often while somebody is there.
        PondLife life=new(); string stored=""; Basin basin; PondShape shape; float sun=1; string owner="", problem="new"; (int X,int Y,int Z)[] where=Array.Empty<(int,int,int)>();
        double made, freed=double.MinValue; long looked=long.MinValue/2; bool soon=true; Task<(Basin Basin,float Sun,double Took)> looking; BlockPos chief; // Chief: the gate that keeps the pond, when it is another one.
        int fish, grown; string troubles=""; // What the players see.
        ICoreServerAPI server; Ponds ponds;

        internal PondLife Life => Keeper().life;
        internal Basin Basin => basin;
        internal PondShape Shape => shape;
        internal string Problem => problem;
        internal double Took { get; private set; }
        internal string Owner => owner;
        internal bool Sound => problem=="";
        // #844. The blocks of water that would close the pond where it is open to the sea. Empty when that is too wide to say, and null when it is not open or has not been looked at yet.
        internal (int X,int Y,int Z)[] Leak => basin==null ? null : problem=="open" ? where : problem=="wide" ? Array.Empty<(int,int,int)>() : null;
        internal bool Whole => basin!=null && Sound;
        BlockFishGate Gate => Block as BlockFishGate;
        // Whether there is something for a hand to do here: weed or ice.
        internal bool Busy => Block?.Variant["state"] is "weedy" or "iced";
        internal bool TideOn => (Api as ICoreServerAPI)==null || Settings.Now.Fishponds.Tide;

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (api is not ICoreServerAPI s) { RegisterGameTickListener(Splash,400); return; }
            server=s; ponds=Ponds.Of(s); ponds.Gates.Add(this);
            life=PondLife.Read(stored,ponds.Kinds);
            if (made==0) made=api.World.Calendar.TotalHours;
            RegisterGameTickListener(Tick,1000,GameMath.Mod(Pos.GetHashCode(),1000)); // Not all of them in the same moment.
            RegisterGameTickListener(_=>{ if (basin!=null && Keeper()==this) Display(); else HideAll(); },2000,GameMath.Mod(Pos.GetHashCode(),2000));
        }
        internal void PutBy(IPlayer who) { owner=who?.PlayerUID ?? ""; MarkDirty(); }
        public override void OnBlockUnloaded() { base.OnBlockUnloaded(); HideAll(); ponds?.Gates.Remove(this); }
        public override void OnBlockRemoved()
        {
            base.OnBlockRemoved(); if (server==null) return;
            ponds.Gates.Remove(this); HideAll();
            // The next gate of the same pond takes over. Without one its fish are gone.
            if (chief==null && basin?.Sound==true && Others().FirstOrDefault() is { } next) { next.life=life; next.chief=null; next.LookSoon(); next.MarkDirty(); }
            foreach (var other in Others()) other.LookSoon();
        }
        IEnumerable<FishGate> Others() => (basin?.Gates ?? new()).Select(g=>Api.World.BlockAccessor.GetBlockEntity(new BlockPos(g.X,g.Y,g.Z,Pos.dimension))).OfType<FishGate>().Where(g=>g!=this).OrderBy(g=>g.made);
        internal FishGate Keeper() => chief!=null && Api.World.BlockAccessor.GetBlockEntity(chief) is FishGate { chief: null } other ? other : this;

        internal bool Near(BlockPos at) => at.dimension==Pos.dimension && Math.Abs(at.X-Pos.X)<=PondScan.Across+PondScan.Thick && Math.Abs(at.Z-Pos.Z)<=PondScan.Across+PondScan.Thick && Math.Abs(at.Y-Pos.Y)<=PondScan.Deep+2;
        internal void LookSoon() => soon=true;

        void Tick(float _)
        {
            if (looking is { IsCompleted: true }) Looked();
            long now=Api.World.ElapsedMilliseconds; double hours=Api.World.Calendar.TotalHours;
            if (looking==null && now-looked>(soon ? 1500 : Again)) Look(now);
            if (basin==null) return; // Not before it has seen its water once since the world was loaded.
            if (Keeper() is var keeper && keeper!=this) { Show(keeper); return; }
            if (!Sound) { if (life.Count>0) Lost(hours); life.At=hours; return; }
            Live(hours); Blow(hours);
            Show(this);
        }

        void Look(long now)
        {
            // Water that is not loaded looks like air, and a pond at the edge would be open to nothing.
            // Beside the game new land and land that nobody has used for a while look empty. So all of it is opened first.
            const int reach=PondScan.Across+PondScan.Thick+1, size=GlobalConstants.ChunkSize; var map=Api.World.BlockAccessor;
            for (int x=(Pos.X-reach)/size;x<=(Pos.X+reach)/size;x++) for (int z=(Pos.Z-reach)/size;z<=(Pos.Z+reach)/size;z++) for (int y=(Pos.Y-PondScan.Deep-4)/size;y<=(Pos.Y+4)/size;y++)
            {
                if (map.GetChunkAtBlockPos(new BlockPos(x*size,y*size,z*size,Pos.dimension)) is not { } chunk) { looked=now-Again+5000; return; }
                Membership.Open(chunk);
            }
            looked=now; soon=false;
            var gate=Together(map); bool along=Gate?.Along ?? true; var reader=Api.World.GetLockFreeBlockAccessor(); int dimension=Pos.dimension, top=gate.Max(g=>g.Y);
            looking=Task.Run(()=>
            {
                var watch=System.Diagnostics.Stopwatch.StartNew(); var at=new BlockPos(0,0,0,dimension);
                var seen=PondScan.Look(gate,along,(x,y,z)=>Ponds.Matter(reader,at.Set(x,y,z)));
                var columns=seen.Water.Where(p=>p.Y==top).ToArray(); int open=columns.Count(p=>reader.GetRainMapHeightAt(p.X,p.Z)<=top+1);
                return (seen,columns.Length==0 ? 1 : (float)open/columns.Length,watch.Elapsed.TotalMilliseconds);
            });
        }
        // The pieces of one gate stand side by side and on top of each other.
        List<(int X,int Y,int Z)> Together(IBlockAccessor map)
        {
            var all=new List<(int X,int Y,int Z)> {(Pos.X,Pos.Y,Pos.Z)}; bool along=Gate?.Along ?? true;
            for (int i=0;i<all.Count && all.Count<9;i++) foreach (var (d,y) in new[] {(1,0),(-1,0),(0,1),(0,-1)})
            {
                var n=(X:all[i].X+(along ? d : 0),Y:all[i].Y+y,Z:all[i].Z+(along ? 0 : d));
                if (!all.Contains(n) && map.GetBlock(new BlockPos(n.X,n.Y,n.Z,Pos.dimension)) is BlockFishGate other && other.Along==along) all.Add(n);
            }
            return all;
        }

        void Looked()
        {
            var done=looking; looking=null;
            if (done.IsFaulted) { Api.Logger.Warning("The pond at {0} cannot be looked at: {1}",Pos,done.Exception.InnerException); return; }
            var before=basin; string was=problem; (basin,sun,Took)=done.Result;
            (problem,where)=(basin.Problem,basin.Where);
            // The oldest gate keeps the pond, and this one when it is the oldest.
            var first=Others().Append(this).Where(g=>g.basin==null || g.Pos.Equals(Pos) || g.basin.Gates.Contains((Pos.X,Pos.Y,Pos.Z)) || basin.Gates.Contains((g.Pos.X,g.Pos.Y,g.Pos.Z))).OrderBy(g=>g.made).ThenBy(g=>g.Pos.X).ThenBy(g=>g.Pos.Z).First();
            var old=chief; chief=!Sound || first==this ? null : first.Pos.Copy();
            if (chief!=null && old==null && life.Count>0 && first.life.Count==0) first.life=life; // It had kept the pond so far.
            if (chief!=null) life=new();
            shape=new(basin.Volume,basin.Floor,basin.Mean,basin.Deepest,basin.Seep,Gate?.Slot ?? 1,Math.Max(1,basin.Gates.Count));
            if (Sound) { stay=0; Lay(); } else if (stay==0 || was=="") stay=life.Count*.2;
            if (was!=problem || before==null) Api.Logger.VerboseDebug("Village: pond at {0}: {1}, {2} blocks of water, seen in {3:0.0} ms.",Pos,problem=="" ? "sound" : problem,basin.Volume,Took);
            MarkDirty();
        }

        // Through an opening they go back to the sea, half of them in six hours. A few stay.
        void Lost(double hours)
        {
            if (!double.IsNaN(life.At) && problem is "open" or "wide" && life.Count>stay) life.Flush(Math.Min(1-Math.Pow(.5,Math.Clamp(hours-life.At,0,240)/6),1-stay/life.Count));
            Show(this);
        }

        void Live(double hours)
        {
            if (double.IsNaN(life.At) || life.At>hours+1) life.At=hours;
            life.At=Math.Max(life.At,hours-PondLife.Untended*24);
            var rates=Settings.Now.Fishponds.Rates; double left=hours-life.At;
            // A long absence is caught up with in steps of an hour, ten days in one second.
            for (int i=0;i<240 && hours-life.At>=(left>3 ? 1 : Step);i++) { float step=(float)(left>3 ? 1 : Step); life.Step(shape,Weather(life.At+step/2),ponds.Kinds,step,rates); }
        }

        double airAt=double.NaN; float air, sea;
        PondWeather Weather(double hours)
        {
            var calendar=Api.World.Calendar; double day=calendar.HoursPerDay, slot=Math.Floor(hours/3);
            if (slot!=airAt)
            {
                airAt=slot; var map=Api.World.BlockAccessor;
                float At(double h) => map.GetClimateAt(Pos,EnumGetClimateMode.ForSuppliedDate_TemperatureOnly,h/day)?.Temperature ?? 10;
                air=At(hours);
                // The sea is slow: half the mean of the whole year, and half of what these days are like.
                float always=map.GetClimateAt(Pos,EnumGetClimateMode.WorldGenValues)?.Temperature ?? 10; double midnight=Math.Floor(hours/day)*day;
                sea=always*.55f+(At(midnight+day*.25)+At(midnight+day*.75))*.5f*.45f;
            }
            double hour=hours%day/day*24; float light=(float)Math.Max(0,Math.Sin((hour-6)/12*Math.PI))*(.15f+.85f*sun);
            return new(TideOn ? Tide.Flow(hours,day*calendar.DaysPerMonth) : (Tide.Turn(hours)&1)==0 ? .6f : -.6f,air,sea,light);
        }

        bool IceBroken => Api.World.Calendar.TotalHours<freed;
        void Show(FishGate keeper)
        {
            var l=keeper.life; int all=(int)Math.Round(l.Count), old=(int)Math.Round(l.Shoals.Where(s=>s.Catchable).Sum(s=>s.Count)); string wrong=keeper.Sound ? string.Join(",",l.Troubles(keeper.shape)) : "";
            string look=keeper.Sound && l.Iced && !IceBroken ? "iced" : l.Clog>.35f ? "weedy" : "clear";
            if (Block.Variant["state"]!=look && Api.World.GetBlock(Block.CodeWithVariant("state",look)) is { } next) { Api.World.BlockAccessor.ExchangeBlock(next.Id,Pos); Block=next; }
            if (all==fish && old==grown && wrong==troubles) return;
            (fish,grown,troubles)=(all,old,wrong); MarkDirty();
        }

        // What somebody does here. Each one returns what they are told when it does not work.
        internal string Clear()
        {
            var keeper=Keeper(); bool did=false;
            if (Block.Variant["state"]=="iced") { foreach (var g in Others().Append(this)) g.freed=Api.World.Calendar.TotalHours+12; keeper.life.Warmth=Math.Max(keeper.life.Warmth,-.4f); did=true; Sound_("game:sounds/block/glass"); }
            else if (keeper.life.Clog>.05f)
            {
                if (keeper.life.Clog>.3f && Api.World.GetItem(new AssetLocation("game:drygrass")) is { } weed) Api.World.SpawnItemEntity(new ItemStack(weed,1+(int)(keeper.life.Clog*3)),Pos.ToVec3d().Add(.5,1.2,.5));
                keeper.life.Clog=0; did=true; Sound_("game:sounds/block/plant");
            }
            if (did) { Show(keeper); foreach (var g in Others()) g.Show(keeper); MarkDirty(); }
            return did ? null : "nothing";
        }
        internal string Dip(IPlayer who,ItemSlot hand)
        {
            var keeper=Keeper(); if (!keeper.Sound || keeper.basin==null) return "nopond";
            if (Block.Variant["state"]=="iced") return "ice";
            double hours=Api.World.Calendar.TotalHours; var random=Api.World.Rand;
            if (hand?.Itemstack!=null && who.WorldData.CurrentGameMode!=EnumGameMode.Creative) hand.Itemstack.Collectible.DamageItem(Api.World,who.Entity,hand,1);
            Sound_("game:sounds/environment/smallsplash");
            if (Take(random.NextDouble(),random.NextDouble()) is not { } got) return keeper.grown<1 ? "young" : TideOn && !Tide.Gather(hours) ? "tide" : "missed";
            if (!who.InventoryManager.TryGiveItemstack(got,true)) Api.World.SpawnItemEntity(got,who.Entity.Pos.XYZ);
            return null;
        }
        // What somebody can expect here within so many hours. (#703)
        internal double Hope(double ahead=0) => Keeper().life.Hope(Api.World.Calendar.TotalHours,ahead,TideOn,Settings.Now.Fishponds.Rates);
        internal double Grown => Keeper().life.Grown;
        // One fish out of the pond, for a player or a villager.
        internal ItemStack Take(double luck,double pick)
        {
            var keeper=Keeper(); double hours=Api.World.Calendar.TotalHours;
            var got=keeper.life.Harvest(hours,TideOn,luck,Settings.Now.Fishponds.Rates,pick); if (got==null) return null;
            keeper.MarkDirty(); keeper.Show(keeper); if (keeper!=this) Show(keeper);
            return ponds.Raw(got.Value.Kind) is { } item ? new ItemStack(item) : null;
        }
        internal void Cut(IPlayer who)
        {
            string slot=BlockFishGate.Slots[((Gate?.Slot ?? 1)+1)%3];
            foreach (var p in Together(Api.World.BlockAccessor).Select(g=>new BlockPos(g.X,g.Y,g.Z,Pos.dimension)))
                if (Api.World.BlockAccessor.GetBlockEntity(p) is FishGate gate && Api.World.GetBlock(gate.Block.CodeWithVariant("slot",slot)) is { } next) { Api.World.BlockAccessor.ExchangeBlock(next.Id,p); gate.Block=next; gate.shape=gate.shape with {Slot=((BlockFishGate)next).Slot}; gate.MarkDirty(true); }
            if (Keeper() is var keeper && keeper!=this) keeper.shape=keeper.shape with {Slot=Gate.Slot};
            Sound_("game:sounds/block/planks");
        }
        void Sound_(string name) => Api.World.PlaySoundAt(new AssetLocation(name),Pos.X+.5,Pos.Y+1,Pos.Z+.5,null,true,20,.8f);

        // #702. The water that runs through the slats, the way that the tide goes. Only what one sees and hears.
        void Splash(float _)
        {
            var player=(Api as ICoreClientAPI)?.World.Player?.Entity; if (player!=null) Signs(player);
            if (player==null || problem!="" || Block.Variant["state"]=="iced" || player.Pos.SquareDistanceTo(Pos.X+.5,Pos.Y+.5,Pos.Z+.5)>32*32) return;
            double hours=Api.World.Calendar.TotalHours; float flow=tideOn ? Tide.Flow(hours,Api.World.Calendar.HoursPerDay*Api.World.Calendar.DaysPerMonth) : 0;
            if (Math.Abs(flow)<.15f) return;
            int way=flow>0 ? 1 : -1; var (dx,dz)=(inside.X*way,inside.Z*way); float strong=Math.Abs(flow);
            var water=new SimpleParticleProperties(2*strong,6*strong,ColorUtil.ToRgba(130,235,245,250),new Vec3d(Pos.X+(dx!=0 ? .5+dx*.3 : .1),Pos.Y+.72,Pos.Z+(dz!=0 ? .5+dz*.3 : .1)),new Vec3d(Pos.X+(dx!=0 ? .5+dx*.5 : .9),Pos.Y+.86,Pos.Z+(dz!=0 ? .5+dz*.5 : .9)),
                new Vec3f(dx*.5f*strong-.05f,.02f,dz*.5f*strong-.05f),new Vec3f(dx*1.3f*strong+.05f,.25f*strong,dz*1.3f*strong+.05f),.7f,.12f,.12f,.4f,EnumParticleModel.Quad) {OpacityEvolve=new EvolvingNatFloat(EnumTransformFunction.LINEAR,-140),SizeEvolve=new EvolvingNatFloat(EnumTransformFunction.LINEAR,.35f)};
            Api.World.SpawnParticles(water);
            if (strong>.6f && Api.World.Rand.NextDouble()<.08) Api.World.PlaySoundAt(new AssetLocation("game:sounds/environment/smallsplash"),Pos.X+.5,Pos.Y+.8,Pos.Z+.5,null,true,14,.18f*strong);
        }

        (int X,int Z) inside; bool tideOn=true; int volume, deepest; float warmth, oxygen;
        public override void GetBlockInfo(IPlayer who,StringBuilder text)
        {
            base.GetBlockInfo(who,text);
            if (problem!="")
            {
                var at=where.Length==0 ? null : new BlockPos(where[0].X,where[0].Y,where[0].Z,Pos.dimension).ToLocalPosition(Api as ICoreClientAPI);
                text.AppendLine(Lang.Get("kinandcraft:fishpond-is-"+problem,at?.X,at?.Y,at?.Z,where.Length));
                return;
            }
            text.AppendLine(Lang.Get("kinandcraft:fishpond-size",volume,deepest,Lang.Get("kinandcraft:fishpond-slot-"+Block.Variant["slot"])));
            text.AppendLine(fish==0 ? Lang.Get("kinandcraft:fishpond-empty") : Lang.Get("kinandcraft:fishpond-fish",fish,grown));
            double hours=Api.World.Calendar.TotalHours;
            if (tideOn) text.AppendLine(Lang.Get("kinandcraft:fishpond-"+(Tide.Gather(hours) ? grown>0 ? "gather" : "strong" : Tide.Flow(hours,216)>0 ? "comes" : "goes")));
            text.AppendLine(Lang.Get("kinandcraft:fishpond-water",warmth.ToString("0"),Lang.Get("kinandcraft:fishpond-air-"+(oxygen>.7f ? "good" : oxygen>.35f ? "low" : "bad"))));
            foreach (var t in troubles.Split(',',StringSplitOptions.RemoveEmptyEntries)) text.AppendLine(Lang.Get("kinandcraft:fishpond-trouble-"+t));
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            var keeper=server!=null ? Keeper() : this;
            tree.SetInt("schema",1); tree.SetString("life",server==null ? stored : chief==null ? life.Store() : ""); tree.SetString("owner",owner); tree.SetDouble("made",made); tree.SetDouble("freed",freed); tree.SetDouble("stay",stay);
            tree.SetString("problem",problem); tree["where"]=new IntArrayAttribute(where.Take(12).SelectMany(w=>new[] {w.X,w.Y,w.Z}).ToArray());
            tree["inside"]=new IntArrayAttribute(new[] {basin?.DX ?? inside.X,basin?.DZ ?? inside.Z}); tree.SetBool("tide",TideOn);
            tree.SetInt("fish",fish); tree.SetInt("grown",grown); tree.SetString("troubles",troubles);
            tree.SetInt("volume",basin?.Volume ?? volume); tree.SetInt("deepest",basin?.Deepest ?? deepest); tree.SetFloat("warmth",keeper.life.Warmth is var w && float.IsNaN(w) ? 0 : w); tree.SetFloat("oxygen",keeper.life.Oxygen);
            if (chief!=null) tree["chief"]=new IntArrayAttribute(new[] {chief.X,chief.Y,chief.Z}); else tree.RemoveAttribute("chief");
        }
        public override void FromTreeAttributes(ITreeAttribute tree,IWorldAccessor world)
        {
            base.FromTreeAttributes(tree,world);
            stored=tree.GetString("life",""); owner=tree.GetString("owner",""); made=tree.GetDouble("made"); freed=tree.GetDouble("freed",double.MinValue); stay=tree.GetDouble("stay"); problem=tree.GetString("problem","new");
            var w=(tree["where"] as IntArrayAttribute)?.value ?? Array.Empty<int>(); where=Enumerable.Range(0,w.Length/3).Select(i=>(w[i*3],w[i*3+1],w[i*3+2])).ToArray();
            inside=(tree["inside"] as IntArrayAttribute)?.value is { Length: 2 } i2 ? (i2[0],i2[1]) : (0,0); tideOn=tree.GetBool("tide",true);
            (fish,grown,troubles)=(tree.GetInt("fish"),tree.GetInt("grown"),tree.GetString("troubles","")); (volume,deepest,warmth,oxygen)=(tree.GetInt("volume"),tree.GetInt("deepest"),tree.GetFloat("warmth"),tree.GetFloat("oxygen"));
            chief=(tree["chief"] as IntArrayAttribute)?.value is { Length: 3 } c ? new BlockPos(c[0],c[1],c[2],Pos.dimension) : null;
        }
    }
}
