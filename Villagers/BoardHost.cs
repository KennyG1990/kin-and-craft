using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // Between a hiring board and the server.
    internal sealed record BoardAsk(Site At,Posting Put=null,string Down=null);
    // Hours: until somebody comes, and 0 for soon. Who: the name of somebody who came for it.
    internal sealed record BoardNote(Posting Notice,double Hours,string Who=null);
    // Trades: whom it can ask for. Only the server knows which trades of other mods have something to make. (#425)
    internal sealed record BoardReply(string Village,bool Mine,BoardNote[] Notes,string Problem=null,string[] Trades=null);
    // What a village keeps: its first board, its notices, and its other boards.
    internal sealed record Boarded(Site At,Posting[] Notices,Site[] More=null);

    // #286. What the hiring board of a village says, and who comes because of it.
    internal sealed partial class Membership
    {
        string BoardKey => Kept("board");
        Boarded boarded;
        static Crowd crowd; static TraitList crowdOf;
        static Crowd Many(TraitList list) => ReferenceEquals(list,crowdOf) ? crowd : crowd=new(crowdOf=list);

        Boarded OnBoard
        {
            get
            {
                if (boarded!=null) return boarded;
                try { if (save.GetData(BoardKey) is { } raw) boarded=JsonSerializer.Deserialize<Boarded>(raw); }
                catch (Exception e) { api.Logger.Warning("The notices of the village cannot be read, so its board is empty: {0}",e.Message); }
                // Somebody may have taken a trait off the list since. Nobody could ever answer such a notice.
                bool Sense(Posting p) => p is { Id: not null, Duty: not null, Sex: not null, Must: not null, Never: not null } && double.IsFinite(p.Ready) && (p.Duty=="" || Arrivals.Works(p.Duty)) && Many(Resident.Traits(api)).Knows(p);
                var all=boarded?.Notices ?? Array.Empty<Posting>();
                boarded=new(boarded?.At,all.Where(Sense).ToArray(),boarded?.More);
                if (boarded.Notices.Length<all.Length) api.Logger.Notification("Village: {0} of the notices came down, because there is nobody like that any more.",all.Length-boarded.Notices.Length);
                return boarded;
            }
            set
            {
                save.StoreData(BoardKey,JsonSerializer.SerializeToUtf8Bytes(value));
                boarded=value;
            }
        }
        Posting[] Postings
        {
            get => OnBoard.Notices;
            set { if (!value.SequenceEqual(Postings)) OnBoard=OnBoard with {Notices=value}; }
        }

        // A board stands there. A village can have several, and all of them show the same.
        internal void Hangs(Site at)
        {
            var known=Boards.ToArray();
            if (known.Contains(at)) return;
            var stand=known.Where(b=>BlockHiringBoard.Stands(api.World,b)).Append(at).TakeLast(8).ToArray();
            OnBoard=OnBoard with {At=stand[0],More=stand[1..]};
        }
        IEnumerable<Site> Boards => (OnBoard.More ?? Array.Empty<Site>()).Prepend(OnBoard.At).Where(b=>b!=null);
        // Where whoever read a notice goes, or null when no board stands.
        Site Hanging => Boards.FirstOrDefault(b=>BlockHiringBoard.Stands(api.World,b));

        internal BoardReply Board(IPlayer player,BoardAsk ask)
        {
            if (Read() is not { } v) return new(null,false,Array.Empty<BoardNote>(),"village");
            bool mine=May(v,player,Right.Hire);
            string problem=null;
            if (ask?.Down!=null || ask?.Put!=null) problem=mine ? Put(ask) : "owner";
            problem??=!Settings.Now.Newcomers ? "off" : Everybody>=Settings.Now.MostVillagers ? "full" : null;
            return new(v.Name,mine,Postings.Select(p=>new BoardNote(p,Math.Max(0,p.Ready-Hour),Coming.Waiting.FirstOrDefault(g=>g.Person==p.Applicant)?.Name)).ToArray(),problem,Arrivals.Trades.ToArray());
        }

        string Put(BoardAsk ask)
        {
            if (ask.Down is { } down) { Postings=Postings.Where(p=>p.Id!=down).ToArray(); return null; }
            if (Posting.Read(ask.Put,Resident.Traits(api)) is not { } notice) return "unclear";
            if (Postings.Length>=Posting.Most) return "many";
            if (!double.IsFinite(Many(Resident.Traits(api)).Hours(notice))) return "nobody";
            Postings=Postings.Append(notice with {Ready=Hour+Many(Resident.Traits(api)).Wait(notice,0)}).ToArray();
            api.Logger.Notification("Village: {0} looks for somebody: {1} {2} {3} not {4}, in {5:0} hours.",Read().Name,notice.Duty,notice.Sex,string.Join(",",notice.Must),string.Join(",",notice.Never),Postings[^1].Ready-Hour);
            return null;
        }

        // Each second, after those who come by themselves.
        void WatchBoard(Register v)
        {
            if (Postings.Length==0) return;
            var members=Members(v);
            Posting Again(Posting p) => p with {Applicant=null,Ready=Hour+Many(Resident.Traits(api)).Wait(p,(int)Hour)};
            Postings=Postings.Select(p=>
            {
                if (p.Applicant==null || Coming.Waiting.Any(g=>g.Person==p.Applicant)) return p;
                // They were hired, and nobody has to look any more. Or they are gone, and somebody else reads it.
                if (members.FirstOrDefault(g=>g.Terms.Person==p.Applicant) is not { } hired) return Again(p);
                return hired.AwaitingReceipt ? p : Again(p) with {Count=p.Count-1};
            }).Where(p=>p.Count>0).ToArray();
            if (!Settings.Now.Newcomers || Everybody>=Settings.Now.MostVillagers || !Arrivals.Light(Hour,Day) || !Somebody(v) || Hanging==null) return;
            if (Coming.Waiting.Count(g=>g.Noticed)>=Posting.AtOnce) return; // The others wait until somebody was hired or went on.
            if (Postings.Where(p=>p.Applicant==null && Hour>=p.Ready).MinBy(p=>p.Ready) is { } next) Answers(v,next);
        }

        // Somebody who fits comes because of it.
        Resident Answers(Register v,Posting next)
        {
            void Change(System.Func<Posting,Posting> how) => Postings=Postings.Select(p=>p.Id==next.Id ? how(p) : p).ToArray();
            Change(p=>p with {Ready=Hour+1}); // Whatever goes wrong is not tried again each second.
            string id=Many(Resident.Traits(api)).Somebody(next,()=>Guid.NewGuid().ToString("N"));
            if (id==null) { api.Logger.Warning("Nobody is as a notice of {0} wants it.",v.Name); return null; }
            var who=Arrive(v,next.Duty!="" ? next.Duty : Arrivals.Lacks(Members(v).Select(g=>g.Terms.Duty).Concat(Coming.Waiting.Select(g=>g.Duty))),next.Sex,id,next);
            if (who!=null) Change(p=>p with {Applicant=who.Read("identity")});
            return who;
        }
    }

    internal sealed partial class Villages
    {
        // Somebody stands before a hiring board.
        internal BoardReply Board(IPlayer who,BoardAsk ask)
        {
            var nothing=Array.Empty<BoardNote>();
            if (who.Entity is not { } here || here.Pos.Dimension!=ask.At.Dimension || here.Pos.SquareDistanceTo(ask.At.X+.5,ask.At.Y,ask.At.Z+.5)>100 || !BlockHiringBoard.Stands(api.World,ask.At)) return new(null,false,nothing,"far");
            if (Hung(ask.At) is not { } village) return new(null,false,nothing,"village");
            village.Hangs(ask.At);
            return village.Board(who,ask);
        }
        internal Membership Hung(Site at) => At(new EntityPos(at.X+.5,at.Y,at.Z+.5) {Dimension=at.Dimension},SettlementLogic.HorizontalRadius);
    }

    // Two blocks high, so that it can be read. It stands in a village, and everybody can read it.
    public class BlockHiringBoard : Block
    {
        // #286. Whoever comes along can read it, also where somebody claimed the land. What a village lets them change is another matter.
        internal static EnumWorldAccessResponse Reads(ICoreAPI api,BlockSelection at,EnumBlockAccessFlags what,EnumWorldAccessResponse said)
        {
            if (said!=EnumWorldAccessResponse.LandClaimed || what!=EnumBlockAccessFlags.Use || at?.Position is not { } p) return said;
            var block=api.World.BlockAccessor.GetBlock(p);
            if (block is BlockMultiblock half) block=api.World.BlockAccessor.GetBlock(p.AddCopy(half.OffsetInv));
            return block is BlockHiringBoard ? EnumWorldAccessResponse.Granted : said;
        }

        internal static bool Stands(IWorldAccessor world,Site at) => world.BlockAccessor.GetBlock(new BlockPos(at.X,at.Y,at.Z,at.Dimension)) is BlockHiringBoard;

        public override void OnBlockPlaced(IWorldAccessor world,BlockPos at,ItemStack from=null)
        {
            base.OnBlockPlaced(world,at,from);
            var here=new Site(at.X,at.Y,at.Z,at.dimension);
            if (world.Api is ICoreServerAPI api) Villages.Of(api)?.Hung(here)?.Hangs(here);
        }

        public override bool OnBlockInteractStart(IWorldAccessor world,IPlayer who,BlockSelection at)
        {
            if (world.Api is ICoreClientAPI api) api.ModLoader.GetModSystem<Village>()?.Read(new(at.Position.X,at.Position.Y,at.Position.Z,at.Position.dimension));
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world,BlockSelection at,IPlayer who) =>
            new[] {new WorldInteraction {ActionLangCode="kinandcraft:board-read",MouseButton=EnumMouseButton.Right}}.Concat(base.GetPlacedBlockInteractionHelp(world,at,who) ?? Array.Empty<WorldInteraction>()).ToArray();
    }

    public partial class Resident
    {
        // Who they are, when somebody looked for them before they came.
        internal string Born;
    }
}
