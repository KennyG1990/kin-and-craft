using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;

namespace VillageSample
{
    // #592. The bars of a draw gate. They only move when a winch pulls them.
    public class BlockGateBars : Block
    {
        internal bool Along => Variant["side"]=="we";

        public override bool TryPlaceBlock(IWorldAccessor world,IPlayer who,ItemStack from,BlockSelection at,ref string failure)
        {
            // Beside other bars they lie like those. Otherwise they stand across the way of whoever puts them there.
            var next=BlockFacing.ALLFACES.Select(f=>world.BlockAccessor.GetBlock(at.Position.AddCopy(f))).OfType<BlockGateBars>().FirstOrDefault();
            bool along=next?.Along ?? SuggestedHVOrientation(who,at)[0].Axis==EnumAxis.Z;
            var way=world.GetBlock(CodeWithVariants(new[] {"state","side"},new[] {"full0",along ? "we" : "ns"}));
            return way!=null && way.CanPlaceBlock(world,who,at,ref failure) && way.DoPlaceBlock(world,who,at,from);
        }

        public override ItemStack OnPickBlock(IWorldAccessor world,BlockPos at) => new(world.GetBlock(CodeWithVariants(new[] {"state","side"},new[] {"full0","we"})));
        // The upper end of a bar belongs to the one below it, so that nobody gets two out of one.
        public override ItemStack[] GetDrops(IWorldAccessor world,BlockPos at,IPlayer who,float much=1) =>
            Variant["state"].StartsWith("head",StringComparison.Ordinal) ? Array.Empty<ItemStack>() : new[] {OnPickBlock(world,at)};
    }

    // The winch beside it. An axle turns it, or somebody by hand.
    public class BlockGateWinch : BlockMPBase
    {
        BlockFacing Side => BlockFacing.FromCode(Variant["side"]);
        static GateWinch Of(IWorldAccessor world,BlockSelection at) => at==null ? null : world.BlockAccessor.GetBlockEntity(at.Position) as GateWinch;

        // An axle goes in on the side across from the crank.
        public override bool HasMechPowerConnectorAt(IWorldAccessor world,BlockPos at,BlockFacing face,BlockMPBase other) => face==Side;
        public override void DidConnectAt(IWorldAccessor world,BlockPos at,BlockFacing face) { }

        public override bool TryPlaceBlock(IWorldAccessor world,IPlayer who,ItemStack from,BlockSelection at,ref string failure)
        {
            if (!base.TryPlaceBlock(world,who,from,at,ref failure)) return false;
            if (world.BlockAccessor.GetBlock(at.Position) is BlockGateWinch put) put.tryConnect(world,who,at.Position,put.Side);
            if (world.Side==EnumAppSide.Server && Of(world,at) is { } winch) winch.PutBy(who);
            return true;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world,IPlayer who,BlockSelection at)
        {
            if (Of(world,at) is not { } winch || !world.Claims.TryAccess(who,at.Position,EnumBlockAccessFlags.Use)) return false;
            if (world.Side==EnumAppSide.Server && (who.Entity.Controls.ShiftKey ? winch.Bar(null,who) : winch.Turn(who)) is { } problem)
                (who as IServerPlayer)?.SendIngameError("drawgate",Lang.GetL((who as IServerPlayer).LanguageCode,"kinandcraft:drawgate-"+problem));
            else if (world.Side==EnumAppSide.Server) winch.ByPlayer(who);
            return true;
        }
        public override bool OnBlockInteractStep(float seconds,IWorldAccessor world,IPlayer who,BlockSelection at)
        {
            if (Of(world,at) is not { } winch || who.Entity.Controls.ShiftKey) return false;
            if (world.Side==EnumAppSide.Server) winch.Crank(.4f);
            return true;
        }
        public override void OnBlockInteractStop(float seconds,IWorldAccessor world,IPlayer who,BlockSelection at) { if (world.Side==EnumAppSide.Server) Of(world,at)?.LetGo(seconds); }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world,BlockSelection at,IPlayer who) => new[]
        {
            new WorldInteraction {ActionLangCode="kinandcraft:drawgate-turn",MouseButton=EnumMouseButton.Right},
            new WorldInteraction {ActionLangCode="kinandcraft:drawgate-lock",MouseButton=EnumMouseButton.Right,HotKeyCode="shift"}
        }.Concat(base.GetPlacedBlockInteractionHelp(world,at,who) ?? Array.Empty<WorldInteraction>()).ToArray();
    }

    public class GateWinch : BlockEntity
    {
        internal const int Reach=DrawGate.Reach;
        const float Turns=4; // Notches in a second for one full turn of the axle in that time.
        const float ByHand=.4f; // As fast as a mild wind.
        DrawGate gate; int raised; string wants=""; float turned; double hand; string stuck="", maker=""; bool halfway; long asked; int troubles;
        internal bool Barred { get; private set; }
        internal bool Known => gate!=null;
        internal bool Down => gate!=null && raised==0;
        internal bool Up => gate!=null && raised==gate.Top;
        internal int Raised => raised;
        internal string Wants => wants;
        internal string Stuck => stuck;
        BEBehaviorMPConsumer Axle => GetBehavior<BEBehaviorMPConsumer>();
        IBlockAccessor Map => Api.World.BlockAccessor;

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (api.Side!=EnumAppSide.Server) return;
            RegisterGameTickListener(Pull,100);
            All(api).Add(this);
        }
        // All that are loaded right now.
        internal static HashSet<GateWinch> All(ICoreAPI api) => Vintagestory.API.Util.ObjectCacheUtil.GetOrCreate(api,"kinandcraft.winches",()=>new HashSet<GateWinch>());
        public override void OnBlockRemoved() { base.OnBlockRemoved(); All(Api).Remove(this); if (Api.Side==EnumAppSide.Server) LetDown(); }
        internal void PutBy(IPlayer who) { maker=who?.PlayerUID ?? ""; MarkDirty(); }
        internal string Maker => maker; // Who has put it there. Nothing for one of the villagers.
        public override void OnBlockUnloaded() { base.OnBlockUnloaded(); if (Api!=null) All(Api).Remove(this); }

        // One that nobody has used so far looks for its bars by itself, now and then.
        long looked=long.MinValue/2;
        internal bool Knows(IPlayer owner)
        {
            if (gate==null && Api.World.ElapsedMilliseconds-looked>=20000) { looked=Api.World.ElapsedMilliseconds; Find(owner); }
            return gate!=null;
        }
        // When something is in the way of it, or somebody stands below it for long, the villagers leave it for a while, and longer each time.
        internal long Paused;
        internal void Trouble() => Paused=Api.World.ElapsedMilliseconds+(60000L<<Math.Min(troubles++,4));
        internal bool Slow => wants=="down" && Api.World.ElapsedMilliseconds-asked>30000;
        internal (string Who,long Until) Keeper; // One of them at a time.
        internal bool Along => gate?.Along==true;
        internal Vec3d Middle => gate==null ? null : new Vec3d(gate.X+(gate.Along ? gate.Wide/2.0 : .5),gate.Y,gate.Z+(gate.Along ? .5 : gate.Wide/2.0));
        internal bool Below(BlockPos p) => gate!=null && (gate.Along ? p.Z==gate.Z && p.X>=gate.X && p.X<gate.X+gate.Wide : p.X==gate.X && p.Z>=gate.Z && p.Z<gate.Z+gate.Wide);

        // #593. What a player has done with it stays until the villagers want it another way than they did then. With somebody outside it stays for an hour,
        // and with something close by that hunts them not at all.
        string kept=""; double keptAt;
        internal void ByPlayer(IPlayer who)
        {
            if (Village is { } village && !village.Manages(who)) return; // A guest does not say how a village keeps its gate.
            (kept,keptAt)=("now",Api.World.Calendar.TotalHours);
        }
        // The village that this gate belongs to, or null.
        Membership Village => Villages.Of(Api as ICoreServerAPI)?.At(new EntityPos(Pos.X,Pos.Y,Pos.Z)) is { } village && village.OurGate(this) ? village : null;
        internal bool Leaves(bool open,bool outside,bool alarm)
        {
            if (kept=="") return false;
            if (kept=="now") kept=open ? "open" : "shut";
            if (!alarm && kept==(open ? "open" : "shut") && (!outside || Api.World.Calendar.TotalHours-keptAt is >=0 and <Gatekeeping.Hour)) return true;
            kept="";
            return false;
        }

        BlockGateBars Bars(BlockPos at) => Map.GetBlock(at) as BlockGateBars;
        BlockPos At(int x,int y,int z) => new(x,y,z,Pos.dimension);

        bool Loaded(int x,int y,int z) => Map.GetChunkAtBlockPos(At(x,y,z))!=null;
        bool Free(int x,int y,int z) => Map.GetBlock(At(x,y,z)).Replaceable>=6000;

        // The gate that hangs on this winch: the bars that are closest, and all that touch them. By: who uses it, or whom somebody of a village does it for.
        // They have to be allowed to use what stands where the bars are, because the winch may stand outside of a claim.
        string Find(IPlayer by=null)
        {
            bool May(IEnumerable<(int X,int Y,int Z)> places) => by==null || places.All(p=>Api.World.Claims.TestAccess(by,At(p.X,p.Y,p.Z),EnumBlockAccessFlags.Use)==EnumWorldAccessResponse.Granted);
            if (gate!=null)
            {
                // Far away from every player only one of the two may be there. Then nobody can tell how the gate stands.
                var cells=gate.Cells(raised).Select(c=>(c.X,c.Y,c.Z)).ToArray();
                if (!cells.All(c=>Loaded(c.X,c.Y,c.Z))) return "far";
                int there=cells.Count(c=>Bars(At(c.X,c.Y,c.Z))!=null);
                if (there==cells.Length) return May(cells) ? null : "claimed";
                if (there>0) return "broken";
            }
            const int around=2*Reach+DrawGate.Widest;
            foreach (int x in new[] {-around,0,around}) foreach (int z in new[] {-around,0,around}) if (!Loaded(Pos.X+x,Pos.Y,Pos.Z+z)) return "far";
            // One winch for each gate. A second one would not know how high it hangs.
            var others=All(Api).Where(w=>w!=this && w.gate!=null && w.Pos.dimension==Pos.dimension).ToArray(); bool taken=false;
            bool Taken(int x,int y,int z) => others.Any(w=>w.Below(At(x,y,z)) && y>=w.gate.Y && y<=w.gate.Y+2*w.gate.High) && (taken=true);
            BlockPos first=null; double far=double.MaxValue;
            Map.WalkBlocks(Pos.AddCopy(-Reach,-Reach,-Reach),Pos.AddCopy(Reach,Reach,Reach),(block,x,y,z)=>
            {
                if (block is not BlockGateBars || Taken(x,y,z)) return;
                double off=(x-Pos.X)*(x-Pos.X)+(y-Pos.Y)*(y-Pos.Y)+(z-Pos.Z)*(z-Pos.Z);
                if (off<far) (first,far)=(At(x,y,z),off);
            });
            (gate,raised,Barred,wants)=(null,0,false,"");
            if (first==null) return taken ? "taken" : "none";
            bool along=Bars(first).Along; var all=new HashSet<(int,int,int)>(); var next=new Queue<BlockPos>(new[] {first});
            while (next.TryDequeue(out var p) && all.Count<=DrawGate.Widest*(DrawGate.Highest+1))
                if (Bars(p)?.Along==along && !Taken(p.X,p.Y,p.Z) && all.Add((p.X,p.Y,p.Z)))
                    foreach (var side in along ? new[] {BlockFacing.UP,BlockFacing.DOWN,BlockFacing.EAST,BlockFacing.WEST} : new[] {BlockFacing.UP,BlockFacing.DOWN,BlockFacing.NORTH,BlockFacing.SOUTH}) next.Enqueue(p.AddCopy(side));
            string State((int X,int Y,int Z) p) => Bars(At(p.X,p.Y,p.Z)).Variant["state"];
            if (DrawGate.Read(all.Select(p=>(p.Item1,p.Item2,p.Item3,State(p))).ToArray(),along,Free) is not { } found) return "shape";
            if (!May(all.Select(p=>(p.Item1,p.Item2,p.Item3)))) return "claimed";
            // A bar across it stays, also when somebody has put up another winch.
            (gate,raised,Barred)=(found.Gate,found.Raised,found.Raised==0 && all.Any(p=>State(p)=="barred"));
            Show(raised);
            MarkDirty(true);
            return null;
        }

        // What somebody does with it. Null when it works, or what is wrong. Whoever cranks goes on in the same direction.
        internal string Turn(IPlayer who)
        {
            halfway=false;
            if (Find(who) is { } wrong) return wrong;
            if (Barred) return "barred";
            halfway=wants=="up" && !Up && (Axle?.TrueSpeed ?? 0)<.01f;
            return halfway ? null : Ask(wants=="up" || Up ? "down" : wants=="down" || Down ? "up" : "down");
        }
        // Whoever only clicks on a gate that hangs halfway lets it down. Whoever holds on brings it further up.
        internal void LetGo(float seconds) { if (halfway && seconds<.4f && !Up) Ask("down"); halfway=false; }
        internal string Ask(string way,IPlayer owner=null)
        {
            if (Find(owner) is { } wrong) return wrong;
            if (Barred && way=="up") return "barred";
            (wants,stuck,turned,asked)=(way,"",0,Api.World.ElapsedMilliseconds);
            if (Axle is { } axle) axle.Resistance=way=="up" ? .05f+.01f*gate.Wide*gate.High : .005f;
            MarkDirty(true);
            return null;
        }
        internal void Crank(float seconds) => hand=Api.World.ElapsedMilliseconds+seconds*1000;

        // A bar across the shut gate. In a village only those who help to lead it can take it away. Null: the other way round than it is. A new winch only sees
        // what is there when it looks. (#684)
        internal string Bar(bool? put,IPlayer who=null,IPlayer owner=null)
        {
            if (Find(who ?? owner) is { } wrong) return wrong;
            bool on=put ?? !Barred;
            if (on && !Down) return "notdown";
            if (who!=null && Village is { } village && !village.Manages(who)) return "notyours";
            if (Barred==on) return null;
            Barred=on; wants="";
            Show(raised);
            Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"),Pos.X+.5,Pos.Y+.5,Pos.Z+.5,null,true,24);
            MarkDirty(true);
            return null;
        }

        long counted;
        void Pull(float dt)
        {
            // #664. When a bar is gone the others come down, so that somebody can put a new one in.
            if (gate!=null && raised>0 && Api.World.ElapsedMilliseconds-counted>=2000)
            {
                counted=Api.World.ElapsedMilliseconds;
                var all=gate.Cells(raised).ToArray();
                if (all.All(c=>Loaded(c.X,c.Y,c.Z)) && all.Count(c=>Bars(At(c.X,c.Y,c.Z))!=null) is > 0 and var there && there<all.Length) { LetDown(); Rest("broken"); return; }
            }
            if (gate==null || wants=="") return;
            if (!gate.Cells(raised).All(c=>Map.GetChunkAtBlockPos(At(c.X,c.Y,c.Z))!=null)) return;
            // Down it goes by its own weight.
            float speed=wants=="down" ? 1.6f : Math.Max(Axle?.TrueSpeed ?? 0,Api.World.ElapsedMilliseconds<hand ? ByHand : 0);
            turned=Math.Min(turned+dt*speed*Turns,2);
            while (turned>=1 && wants!="") { turned--; Notch(wants=="up" ? 1 : -1); }
        }

        void Notch(int by)
        {
            int to=raised+by;
            if (to<0 || to>gate.Top) { Rest(""); return; }
            if (!gate.Cells(raised).All(c=>Bars(At(c.X,c.Y,c.Z))!=null)) { Rest("broken"); return; }
            var now=gate.Cells(raised).Select(c=>(c.X,c.Y,c.Z)).ToHashSet();
            // Above there may be a beam, and below somebody can stand. Nobody gets crushed: it waits until they have gone.
            if (gate.Cells(to).Any(c=>!now.Contains((c.X,c.Y,c.Z)) && !Free(c.X,c.Y,c.Z))) { Rest("blocked"); return; }
            if (by<0 && Under(to)) return;
            raised=to;
            Show(to,now);
            bool end=raised==0 || raised==gate.Top;
            Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/woodswitch"),Pos.X+.5,Pos.Y+.5,Pos.Z+.5,null,.9f+.2f*(float)Api.World.Rand.NextDouble(),32,.8f);
            if (raised==0) Api.World.PlaySoundAt(new AssetLocation("game:sounds/block/heavyice"),gate.X+.5,gate.Y+.5,gate.Z+.5,null,.6f,32);
            Step(by);
            if (end) Rest(""); else MarkDirty(true);
        }
        // Without its winch a gate comes down, as far as nothing is in the way and nobody stands below. It stops at a whole block, so that no bar is in two places.
        void LetDown()
        {
            if (gate==null || raised==0 || !gate.Cells(raised).All(c=>Loaded(c.X,c.Y,c.Z))) return;
            var gone=gate.Gone(raised,(x,y,z)=>Bars(At(x,y,z))!=null);
            var now=gate.Cells(raised).Select(c=>(c.X,c.Y,c.Z)).Where(c=>Bars(At(c.X,c.Y,c.Z))!=null).ToHashSet(); int to=raised;
            while (to>0 && gate.Cells(to-1).All(c=>now.Contains((c.X,c.Y,c.Z)) || Free(c.X,c.Y,c.Z)) && !Under(to-1)) to--;
            raised=(to+DrawGate.Notches-1)/DrawGate.Notches*DrawGate.Notches;
            Show(raised,now,gone);
        }

        void Rest(string why) { if (why!="") Trouble(); else troubles=0; (wants,stuck,turned)=("",why,0); if (Axle is { } axle) axle.Resistance=.005f; MarkDirty(true); }

        bool Under(int to)
        {
            double low=gate.Y+(double)to/DrawGate.Notches, wide=gate.Along ? gate.Wide : 1, deep=gate.Along ? 1 : gate.Wide;
            var room=new Cuboidd(gate.X,low,gate.Z,gate.X+wide,low+.5,gate.Z+deep);
            return Api.World.GetEntitiesAround(new Vec3d(gate.X+wide/2,low,gate.Z+deep/2),gate.Wide+2,gate.High+2,e=>e is EntityAgent && e.Alive &&
                room.Intersects(e.CollisionBox.ToDouble().Translate(e.Pos.X,e.Pos.Y,e.Pos.Z))).Length>0;
        }

        void Show(int at,HashSet<(int X,int Y,int Z)> before=null,HashSet<(int I,int N)> gone=null)
        {
            var next=(gone==null ? gate.Cells(at) : gate.Left(at,gone)).ToArray(); string side=gate.Along ? "we" : "ns";
            foreach (var p in (before ?? new()).Except(next.Select(c=>(c.X,c.Y,c.Z)))) Map.SetBlock(0,At(p.X,p.Y,p.Z));
            foreach (var c in next)
            {
                var block=Api.World.GetBlock(new AssetLocation("kinandcraft",$"gatebars-{(Barred && c.State=="foot0" ? "barred" : c.State)}-{side}")); var p=At(c.X,c.Y,c.Z);
                if (block==null || Map.GetBlock(p) is var was && was.Id==block.Id) continue;
                if (was is BlockGateBars) Map.ExchangeBlock(block.Id,p); else Map.SetBlock(block.Id,p); // Where there are bars already, the blocks beside them have nothing to learn.
            }
        }

        // The drum turns on by a quarter.
        void Step(int by)
        {
            if (!int.TryParse(Block.Variant["turn"],out int turn) || Api.World.GetBlock(Block.CodeWithVariant("turn",((turn+by+4)%4).ToString())) is not { } next) return;
            Map.ExchangeBlock(next.Id,Pos);
            Block=next;
        }

        public override void GetBlockInfo(IPlayer who,StringBuilder text)
        {
            base.GetBlockInfo(who,text);
            text.AppendLine(gate==null ? Lang.Get("kinandcraft:drawgate-new") : Lang.Get("kinandcraft:drawgate-"+(Barred ? "isbarred" : Up ? "isup" : Down ? "isdown" : "ishalf"),raised,gate.Top));
            if (stuck!="") text.AppendLine(Lang.Get("kinandcraft:drawgate-"+stuck));
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            if (gate!=null) tree["gate"]=new IntArrayAttribute(new[] {gate.X-Pos.X,gate.Y-Pos.Y,gate.Z-Pos.Z,gate.Along ? 1 : 0,gate.Wide,gate.High});
            tree.SetInt("raised",raised); tree.SetString("wants",wants); tree.SetString("stuck",stuck); tree.SetBool("barred",Barred); tree.SetString("kept",kept); tree.SetDouble("keptAt",keptAt); tree.SetString("maker",maker);
        }
        public override void FromTreeAttributes(ITreeAttribute tree,IWorldAccessor world)
        {
            base.FromTreeAttributes(tree,world);
            gate=(tree["gate"] as IntArrayAttribute)?.value is { Length: 6 } g ? new(Pos.X+g[0],Pos.Y+g[1],Pos.Z+g[2],g[3]==1,g[4],g[5]) : null;
            raised=Math.Clamp(tree.GetInt("raised"),0,gate?.Top ?? 0); wants=tree.GetString("wants",""); stuck=tree.GetString("stuck",""); Barred=tree.GetBool("barred"); kept=tree.GetString("kept",""); keptAt=tree.GetDouble("keptAt"); maker=tree.GetString("maker","");
        }
    }
}
