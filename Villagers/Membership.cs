using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // One server-thread authority per open save. Never copy the owner UID into chat
    // or watched attributes. Pending decisions retain the exact live entity and player.
    internal sealed partial class Membership
    {
        const string Key = "villagersample:membership";
        static readonly ConditionalWeakTable<ISaveGame, Membership> open = new();
        readonly ICoreServerAPI api;
        readonly ISaveGame save;
        byte[] observed;
        Register roster;
        Site bed;
        BlockPos supply, store;
        IInventory supplySlots, storeSlots;
        BlockPos selectedMill, selectedKiln;
        IInventory selectedSlots;
        long millDeadline;
        string reviewed;
        SettlementSnapshot scanSnapshot;
        long scanAtMs;

        internal bool LivingEnabled => Read()?.Living == true;
        internal bool DayActive => dayActive;

        // Owner-selected release time for subsequent specialist orders in this session.
        // This neither extends a grant nor changes a decision already in flight.
        internal double DispatchAt { get; private set; }

        internal IPlayer ResolveOwner()
        {
            var v = Read();
            return v == null ? null : api.World.PlayerByUid(v.Owner);
        }

        internal SettlementSnapshot GetSettlementSnapshot(IPlayer owner, bool force = false)
        {
            var v = Read();
            if (v == null || v.World != save.SavegameIdentifier) return null;
            if (!force && scanSnapshot != null && Environment.TickCount64 - scanAtMs < 10_000)
                return scanSnapshot;
            scanSnapshot = SettlementScan.Scan(api, v, owner);
            scanAtMs = Environment.TickCount64;
            return scanSnapshot;
        }
        sealed record Pending(Resident Person, IPlayer Issuer, Proposal Offer, Task<Endorsement> Decision);
        Pending pending;
        // A local receipt reserves the bed. No physical authority until the matching
        // engine admission completes. A save taken in between stays pending on reopen.
        async Task CompleteAdmission(Endorsement answer,Resident resident)
        {
            var terms=answer.Terms;
            int energy;
            try { energy=await Society.ResidentClock.Confirm(answer).ConfigureAwait(false); }
            catch(Exception) { energy=-1; }
            api.Event.EnqueueMainThreadTask(() =>
            {
                if (!ReferenceEquals(api.WorldManager.SaveGame,save)) return;
                var v=Read();
                var g=v?.History.SingleOrDefault(x=>x.Terms==terms && x.Evidence==answer.Evidence);
                if (g==null || g.Released || !g.AwaitingReceipt) return;
                var owner=api.World.PlayerByUid(terms.Owner);
                if (energy<0 || !Current(resident) || resident.Read("identity")!=terms.Person ||
                    owner==null || Hour>=terms.Ends || Hour<terms.Starts || !UsableBed(owner,terms.Bed))
                {
                    Store(v,v.Release(terms.Owner,terms.Ticket));
                    api.Logger.Warning("Village admission failed or expired. No work rights granted.");
                    return;
                }
                Store(v,v.Admission(terms.Ticket,false));
                resident.Admitted(energy);
            },"village-admission");
        }

        internal static Membership For(ICoreServerAPI api)
        {
            var game = api.WorldManager.SaveGame;
            return Allowed(game) ? open.GetValue(game, key => new Membership(api, key)) : null;
        }

        internal static bool Allowed(ISaveGame game) => game != null &&
            game.WorldName == Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") &&
            game.WorldName.StartsWith("vs-live-test-", StringComparison.Ordinal);

        Membership(ICoreServerAPI api, ISaveGame game)
        {
            this.api = api;
            save = game;
            api.ChatCommands.Create("villagepact").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
                .WithDescription("Found a settlement, select a bed, offer terms, review or confirm.")
                .WithArgs(api.ChatCommands.Parsers.OptionalAll("action"))
                .HandleWith(args => Command(args.Caller.Player, (string)args[0] ?? ""));
            RestoreDay();
        }

        double Hour => api.World.Calendar.TotalHours;
        string Clock(double hour)
        {
            int minutes = (int)Math.Floor((hour % api.World.Calendar.HoursPerDay) * 60);
            return $"{minutes/60:00}:{minutes%60:00}";
        }
        static Site Place(BlockPos p) => new Site(p.X, p.Y, p.Z, p.dimension);

        Register Read()
        {
            var raw = save.GetData(Key);
            if (!ReferenceEquals(observed, raw))
            {
                roster = Register.Decode(raw, save.SavegameIdentifier);
                observed = raw;
            }
            return roster;
        }

        void Store(Register before, Register next)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(next);
            Register.Decode(bytes, save.SavegameIdentifier);
            if (!ReferenceEquals(Read(), before)) throw new InvalidOperationException("Village changed. Review again.");
            save.StoreData(Key, bytes);
        }

        bool Current(Resident person) => person != null && person.Alive && person.InTestWorld() &&
            ReferenceEquals(api.World.GetEntityById(person.EntityId), person);

        internal string Permit(Resident person, string uid, string duty)
        {
            if (dayActive || !Current(person) || string.IsNullOrWhiteSpace(uid)) return null;
            try
            {
                var v = Read();
                var id = person.Read("identity");
                var hour = Hour;
                var grant = v?.Active(id, hour);
                return grant != null && v.Allows(uid, id, duty, hour, grant.Terms.Ticket) ? grant.Terms.Ticket : null;
            }
            catch (Exception) { return null; }
        }

        internal void Died(Resident person)
        {
            var v = Read();
            var g = v?.Active(person.Read("identity"), Hour);
            if (g != null) Store(v, v.Release(v.Owner, g.Terms.Ticket));
        }

        internal void Report(Resident resident, string order = null, BlockPos destination = null)
        {
            try
            {
                if (!Current(resident)) return;
                var v = Read();
                string id = resident.Read("identity");
                var terms = v?.Active(id,Hour)?.Terms;
                if (terms == null || api.World.PlayerByUid(v.Owner) is not IServerPlayer owner ||
                    owner.Entity?.Alive != true || resident.Pos.Dimension != owner.Entity.Pos.Dimension ||
                    !Notices.Allowed(v,owner.PlayerUID,api.World.SavegameIdentifier,id,terms.Ticket,Hour,order!=null))
                    return;
                var attrs = resident.Attributes;
                string key = order == null ? "village:bedReport" : "village:storeReport";
                string incident = terms.Ticket + order;
                string previous = attrs.GetString(key,"");
                string message;
                bool blocked;
                if (order == null)
                {
                    var b = terms.Bed;
                    var at = new BlockPos(b.X,b.Y,b.Z,b.Dimension);
                    var map = api.World.BlockAccessor;
                    if (owner.Entity.Pos.Dimension != b.Dimension || map.GetChunkAtBlockPos(at)==null ||
                        map.GetChunkAtBlockPos(at.UpCopy())==null ||
                        api.World.Claims.TestAccess(owner,at,EnumBlockAccessFlags.Use)!=EnumWorldAccessResponse.Granted)
                        return;
                    bool missing = map.GetBlock(at).Id==0;
                    if (!missing && (map.GetBlockEntity(at) is not BlockEntityBed bedHead || bedHead.MountedBy!=null))
                        return;
                    blocked = missing || map.GetBlock(at.UpCopy()).Id!=0;
                    if (!blocked && (previous!=incident || !UsableBed(owner,b))) return;
                    message = missing ? $"My bed is missing at {Location(at)}. Please replace it." :
                        blocked ? $"My bed at {Location(at)} is blocked. Please clear the space above it." :
                        $"I can use my bed at {Location(at)} again.";
                }
                else
                {
                    if (!resident.HasPermit(terms.Ticket) || order!=resident.Read("delivery") ||
                        !Guid.TryParseExact(order,"N",out _)) return;
                    blocked = destination!=null;
                    message = blocked
                        ? $"I'm carrying flour. Please free a slot in the store chest at {Location(destination)} and retry my delivery."
                        : "I delivered the flour. Thanks for making room.";
                }
                int change = Notices.Change(previous,incident,blocked);
                if (change==0 || api.World.LoadedEntities.Values.OfType<Resident>()
                    .Count(r => r.Alive && r.Read("identity")==id)!=1) return;
                owner.SendMessage(GlobalConstants.GeneralChatGroup, resident.GetName()+": "+message, EnumChatType.Notification);
                attrs.SetString(key,change>0 ? incident : "");
            }
            catch (Exception ex)
            {
                // A chat failure must never interrupt settlement or initiate another transfer.
                api.Logger.Warning("Village report unavailable: {0}",ex.GetType().Name);
            }
        }

        internal void ReportDoor(Resident resident, DayIntent step, BlockPos door)
        {
            try
            {
                var v=Read();
                if (!Current(resident) || v==null || step.Person!=resident.Read("identity") ||
                    !present.TryGetValue(step.Person,out var known) || !ReferenceEquals(known,resident) ||
                    api.World.PlayerByUid(v.Owner) is not IServerPlayer owner || owner.Entity?.Alive!=true ||
                    owner.Entity.Pos.Dimension!=door.dimension ||
                    !Notices.Allowed(v,owner.PlayerUID,api.World.SavegameIdentifier,step.Person,step.Ticket,Hour,true))
                    return;
                const string key="village:doorReport";
                if (Notices.Change(resident.Attributes.GetString(key,""),step.Token,true)==0) return;
                owner.SendMessage(GlobalConstants.GeneralChatGroup,
                    $"{resident.GetName()}: I can't get through the door at {Location(door)}. Please clear the doorway.",
                    EnumChatType.Notification);
                resident.Attributes.SetString(key,step.Token);
            }
            catch (Exception ex)
            {
                api.Logger.Warning("Village door report unavailable: {0}",ex.GetType().Name);
            }
        }

        string CheckInterruptedDoor(Grant grant,IPlayer owner)
        {
            try
            {
                if (schedule==null || !schedule.Residents.Any(a=>a.Grant==grant) ||
                    !present.TryGetValue(grant.Terms.Person,out var r) || !Current(r) ||
                    r.Read("identity")!=grant.Terms.Person) return "";
                return r.InterruptPassage(owner,Location);
            }
            catch (Exception ex)
            {
                // Withdrawal is already durable. Never ask for another release.
                api.Logger.Warning("Village entrance check failed: {0}",ex.GetType().Name);
                return " Door state uncertain. Check the workshop entrance.";
            }
        }

        // #59. Only format at the presentation boundary. Agreement sites and
        // inventory witnesses always use the original block and dimension.
        internal static string DisplayLocation(IWorldAccessor world, BlockPos p)
        {
            var origin = world.DefaultSpawnPosition.AsBlockPos;
            return $"{p.X-origin.X}, {p.Y}, {p.Z-origin.Z}";
        }

        string Location(BlockPos p) => DisplayLocation(api.World,p);

        bool Near(IPlayer who, Resident r) => Current(r) && r.Pos.Dimension == who.Entity.Pos.Dimension &&
            r.Pos.SquareDistanceTo(who.Entity.Pos) <= 144 && api.World.LoadedEntities.Values.OfType<Resident>()
                .Count(x => x.Alive && x.Read("identity") == r.Read("identity")) == 1;

        bool Available(Register v, IPlayer owner, Site site)
        {
            if (site == null || site.Dimension != v.Centre.Dimension || site.Dimension != owner.Entity.Pos.Dimension ||
                Math.Abs(site.X-v.Centre.X)>48 || Math.Abs(site.Z-v.Centre.Z)>48 || Math.Abs(site.Y-v.Centre.Y)>24 ||
                v.History.Any(g => g.Current(Hour) && g.Terms.Bed == site)) return false;
            return UsableBed(owner,site);
        }

        bool UsableBed(IPlayer owner, Site site, Resident occupant = null)
        {
            var map = api.World.BlockAccessor;
            var p = new BlockPos(site.X, site.Y, site.Z, site.Dimension);
            bool Allowed(BlockPos here) => map.GetChunkAtBlockPos(here) != null &&
                api.World.Claims.TestAccess(owner, here, EnumBlockAccessFlags.Use) == EnumWorldAccessResponse.Granted;
            if (!Allowed(p) || map.GetBlockEntity(p) is not BlockEntityBed head || head.MountedBy != occupant) return false;
            var code = map.GetBlock(p).Code.ToString();
            if (!code.StartsWith("game:bed-") || !code.Contains("-head-")) return false;
            var face = BlockFacing.FromCode(code.Split('-').Last());
            if (face == null) return false;
            var foot = p.AddCopy(face);
            bool Clear(BlockPos cell) => map.GetChunkAtBlockPos(cell) != null && map.GetBlock(cell).Id==0;
            bool Approach(BlockPos cell) => BlockFacing.HORIZONTALS.Any(side => {
                var next = cell.AddCopy(side);
                return Clear(next) && Clear(next.UpCopy()) && Allowed(next) &&
                    map.GetBlock(next.DownCopy()).SideSolid[BlockFacing.UP.Index];
            });
            return Allowed(foot) && map.GetBlock(foot).Code.ToString() == code.Replace("-head-", "-feet-") &&
                Clear(p.UpCopy()) && Clear(foot.UpCopy()) && (Approach(p) || Approach(foot));
        }

        TextCommandResult Command(IPlayer who, string text)
        {
            try
            {
                if (!ReferenceEquals(For(api), this) || who?.Entity?.Alive != true ||
                    string.IsNullOrWhiteSpace(who.PlayerUID) || !ReferenceEquals(api.World.PlayerByUid(who.PlayerUID), who))
                    return TextCommandResult.Error("Village session unavailable.");
                return TextCommandResult.Success(Handle(who, text.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
            }
            catch (InvalidOperationException ex) { return TextCommandResult.Error(ex.Message); }
            catch (Exception ex)
            {
                api.Logger.Warning("Village agreement suspended: {0}", ex.GetType().Name);
                return TextCommandResult.Error("Village data unavailable. Review the save before continuing.");
            }
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal PactReply Discuss(IServerPlayer who, Resident person, PactRequest request)
        {
            PactReply Result(string state, string message, string ticket = "") =>
                new PactReply(request.Request,request.Person,state,message,ticket);
            try
            {
                Require(ReferenceEquals(api.World.PlayerByUid(who.PlayerUID),who) && who.Entity.Alive &&
                    Near(who,person) && person.Read("identity")==request.Person && who.HasPrivilege(Privilege.controlserver),
                    "This conversation is no longer available.");
                var v = Read();
                Require(v != null, "Found a village first. Use /villagepact found and a name.");
                Require(who.PlayerUID == v.Owner, "Only the village owner can invite residents.");
                string duty=Duties.Offered(person.Read("trade"),request.Action,person.InTestWorld(),out bool day);
                if (duty!=null)
                {
                    Require(string.IsNullOrEmpty(request.Ticket),"Unexpected receipt.");
                    var id=person.EntityId.ToString();
                    Handle(who,day ? new[] {"offer",id,duty,"day"} : new[] {"offer",id,duty});
                    return Result("waiting","Considering your offer…",pending.Offer.Ticket);
                }
                Require(request.Action is "confirm" or "review" && Guid.TryParseExact(request.Ticket,"N",out _),
                    "Unknown invitation.");
                var existing = v.History.SingleOrDefault(g => g.Terms.Ticket==request.Ticket);
                if (existing != null)
                {
                    Require(existing.Terms.Person==request.Person,"Different resident.");
                    if (existing.AwaitingReceipt && !existing.Released) return Result("waiting","Checking the receipt…",request.Ticket);
                    return existing.Current(Hour) ? Result("joined",person.GetName()+" already joined "+v.Name+".")
                        : Result("closed","That agreement has ended.");
                }
                Require(pending != null && ReferenceEquals(pending.Person,person) && pending.Offer.Ticket==request.Ticket,
                    "Offer changed. Please start again.");
                if (request.Action=="review" && !pending.Decision.IsCompleted)
                    return Result("waiting","Considering your offer…",request.Ticket);
                string answer = Handle(who,new[] {request.Action,request.Ticket});
                if (request.Action=="confirm") return Result("waiting","Checking the receipt…",request.Ticket);
                return reviewed==request.Ticket ? Result("review",answer,request.Ticket) : Result("closed",answer);
            }
            catch (InvalidOperationException ex) { return Result("closed",ex.Message); }
            catch (Exception ex)
            {
                api.Logger.Warning("Village invitation suspended: {0}",ex.GetType().Name);
                return Result("closed","Village unavailable. Check the roster before retrying.");
            }
        }

        static bool InBounds(IPlayer owner, Register v, BlockPos p) =>
            p != null && p.dimension == v.Centre.Dimension && p.dimension == owner.Entity.Pos.Dimension &&
            Math.Abs(p.X-v.Centre.X) <= 48 && Math.Abs(p.Z-v.Centre.Z) <= 48 && Math.Abs(p.Y-v.Centre.Y) <= 24 &&
            owner.Entity.Pos.SquareDistanceTo(p.X+.5, p.Y, p.Z+.5) <= 25;

        string Handle(IPlayer who, string[] words)
        {
            var v = Read();
            var uid = who.PlayerUID;
            if (words.Length == 2 && words[0] == "found")
            {
                Require(v == null, "This world already has a village.");
                var p = who.Entity.Pos.AsBlockPos;
                Require(api.World.BlockAccessor.GetChunkAtBlockPos(p) != null &&
                    api.World.BlockAccessor.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] &&
                    // WorldMap.Get returns null for a region with no registered claims.
                    api.World.Claims.Get(p) is not { Length: > 0 } &&
                    api.World.Claims.Get(p.DownCopy()) is not { Length: > 0 } &&
                    api.World.Claims.TestAccess(who,p,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted,
                    "Choose unclaimed solid ground.");
                Require(words[1].Length <= 30 && words[1].All(char.IsLetterOrDigit), "Use a short village name.");
                Store(null, Register.Found(save.SavegameIdentifier, uid, words[1], Place(p)));
                return "Founded " + words[1] + ".";
            }
            Require(v != null, "Found a village first.");
            Require(v.Owner == uid, "Only the village owner may manage this settlement.");
            if (words.Length>0 && words[0].StartsWith("day",StringComparison.Ordinal))
                return DayCommand(who,v,words);
            Require(!dayActive || words.Length==0 || words[0] is "roster" or "end" or "scan" or "life", "A shared day is active.");
            if (words.Length==2 && words[0]=="startat")
            {
                Require(TimeOnly.TryParseExact(words[1],"HH:mm",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,out var at),"Use startat HH:mm.");
                double length=api.World.Calendar.HoursPerDay;
                double now=Hour;
                double when=(Math.Floor(now/length)+at.ToTimeSpan().TotalDays)*length;
                Require(when>now && when-now<=length/24,"Choose a time later today within one hour.");
                DispatchAt=when;
                return "New specialist orders start at "+words[1]+".";
            }
            if (words.Length == 1 && words[0] is "supply" or "store")
            {
                var p = who.CurrentBlockSelection?.Position;
                Require(InBounds(who, v, p), "Look at a village chest within five blocks.");
                var slots = Resident.Storehouse(api.World, p, who);
                Require(slots != null, "Choose an accessible, closed village chest.");
                selectedMill = null;
                selectedSlots = null;
                if (words[0] == "supply") { supply = p.Copy(); supplySlots = slots; }
                else { store = p.Copy(); storeSlots = slots; }
                return $"Selected {words[0]} at {Location(p)}.";
            }
            if (words.SequenceEqual(new[] { "quern" }))
            {
                var p = who.CurrentBlockSelection?.Position;
                Require(InBounds(who,v,p) && supply != null && store != null && !supply.Equals(store),
                    "Select separate supply and store chests, then look at the quern.");
                var slots = Resident.Quern(api.World,p,who);
                Require(slots != null && slots[0].Empty && slots[1].Empty, "Choose an empty quern.");
                selectedMill = p.Copy();
                selectedSlots = slots;
                selectedKiln = null;
                millDeadline = Environment.TickCount64 + 120000;
                return $"Selected quern {Location(p)}. Request delivery from the miller within two minutes.";
            }
            if (words.Length == 3 && words[0] == "recover")
            {
                Require(long.TryParse(words[1], out var id), "Specify the resident ID and order.");
                var r = api.World.GetEntityById(id) as Resident;
                Require(Near(who,r) && Permit(r,uid,"mill") != null, "Need a nearby contracted miller.");
                var result = r.RecoverDelivery(who,words[2],store,storeSlots);
                store = selectedMill = null;
                storeSlots = selectedSlots = null;
                return result;
            }
            if (words.Length is 2 or 3 && words[0]=="hammer")
            {
                Require(long.TryParse(words[1], out long smithId), "Specify a smith.");
                var smith = api.World.GetEntityById(smithId) as Resident;
                Require(Near(who,smith) && Permit(smith,uid,"smith")!=null, "Need a nearby contracted smith.");
                string current=smith.Read("smithOrder");
                Require(SmithRequest.Matches(current,words.Length==3 ? words[2] : null),
                    current=="" ? "No prior hammer order." :
                    $"Order already recorded. To request another, use /villagepact hammer {smithId} {current}");
                return smith.StartSmith(who,v.Centre);
            }
            if (words.Length is 2 or 3 && words[0]=="timber")
            {
                Require(long.TryParse(words[1], out long arboristId), "Specify an arborist.");
                var arborist = api.World.GetEntityById(arboristId) as Resident;
                Require(Near(who,arborist) && Permit(arborist,uid,"arborist")!=null, "Need a nearby contracted arborist.");
                string current=arborist.Read("arboristOrder");
                Require(ArboristRequest.Matches(current,words.Length==3 ? words[2] : null),
                    current=="" ? "No prior timber order." :
                    $"Order already recorded. To request another, use /villagepact timber {arboristId} {current}");
                Require(supply != null && store != null && !supply.Equals(store) &&
                    supplySlots != null && storeSlots != null &&
                    ReferenceEquals(supplySlots,Resident.Storehouse(api.World,supply,who)) &&
                    ReferenceEquals(storeSlots,Resident.Storehouse(api.World,store,who)),
                    "Select separate tool and store chests first.");
                var tree = who.CurrentBlockSelection?.Position;
                Require(InBounds(who,v,tree), "Look at the marked tree base within five blocks.");
                string result = arborist.StartArborist(who,supply,supplySlots,tree.Copy(),store,storeSlots);
                supply = store = null;
                supplySlots = storeSlots = null;
                return result;
            }
            if (words.SequenceEqual(new[] { "kiln" }))
            {
                var floor = who.CurrentBlockSelection?.Position;
                var pit = floor?.UpCopy();
                Require(InBounds(who, v, floor) && Resident.ValidKilnPit(api.World, pit, who),
                    "Look at the floor of a valid 1x1x1 pit kiln. Clear fuel within two blocks of the flame.");
                selectedKiln = pit.Copy();
                return $"Selected kiln at {Location(selectedKiln)}.";
            }
            if (words.Length is 2 or 3 && words[0]=="potter")
            {
                Require(long.TryParse(words[1], out long potterId), "Specify a potter.");
                var potter = api.World.GetEntityById(potterId) as Resident;
                Require(Near(who,potter) && Permit(potter,uid,"potter")!=null, "Need a nearby contracted potter.");
                string current=potter.Read("potterOrder");
                Require(PotterRequest.Matches(current,words.Length==3 ? words[2] : null),
                    current=="" ? "No prior potter order." :
                    $"Order already recorded. To request another, use /villagepact potter {potterId} {current}");
                Require(supply != null && store != null && !supply.Equals(store) &&
                    supplySlots != null && storeSlots != null &&
                    ReferenceEquals(supplySlots,Resident.Storehouse(api.World,supply,who)) &&
                    ReferenceEquals(storeSlots,Resident.Storehouse(api.World,store,who)),
                    "Select separate supply and store chests first.");
                Require(selectedKiln != null && Resident.ValidKilnPit(api.World, selectedKiln, who),
                    "Select a valid 1x1x1 pit kiln site first.");
                Require(Resident.KilnCoveredForShift(api.World, selectedKiln, v.Active(potter.Read("identity"), Hour)),
                    Resident.KilnCoverRequired);
                var benchFloor = who.CurrentBlockSelection?.Position;
                Require(InBounds(who, v, benchFloor), "Look at a clear clayforming floor within five blocks.");
                string result = potter.StartPotter(who, supply, supplySlots, benchFloor.UpCopy(), selectedKiln, store, storeSlots);
                supply = store = selectedKiln = null;
                supplySlots = storeSlots = null;
                return result;
            }
            if (words.Length is 2 or 3 && words[0]=="glass")
            {
                Require(long.TryParse(words[1], out long glassId), "Specify a glassmaker.");
                var glassmaker = api.World.GetEntityById(glassId) as Resident;
                Require(Near(who,glassmaker) && Permit(glassmaker,uid,"glass")!=null, "Need a nearby contracted glassmaker.");
                string current=glassmaker.Read("glassOrder");
                Require(GlassRequest.Matches(current,words.Length==3 ? words[2] : null),
                    current=="" ? "No prior glass order." :
                    $"Order already recorded. To request another, use /villagepact glass {glassId} {current}");
                Require(supply != null && store != null && !supply.Equals(store) &&
                    supplySlots != null && storeSlots != null &&
                    ReferenceEquals(supplySlots,Resident.Storehouse(api.World,supply,who)) &&
                    ReferenceEquals(storeSlots,Resident.Storehouse(api.World,store,who)),
                    "Select separate supply and store chests first.");
                var bloomery = who.CurrentBlockSelection?.Position;
                if (current!="" && who.CurrentBlockSelection?.Face==BlockFacing.UP && InBounds(who,v,bloomery) &&
                    glassmaker.SpentSite(bloomery.UpCopy(),who))
                    bloomery=bloomery.UpCopy();
                Require(InBounds(who, v, bloomery) && InBounds(who,v,bloomery.UpCopy()) &&
                    (Resident.ValidBloomery(api.World,bloomery,who) || glassmaker.SpentSite(bloomery,who)),
                    "Look at an empty, unlit bloomery with chimney within five blocks.");
                string result = glassmaker.StartGlass(who, supply, supplySlots, bloomery.Copy(), store, storeSlots);
                supply = store = null;
                supplySlots = storeSlots = null;
                return result;
            }
            if (words.Length is 2 or 3 && words[0] == "cook")
            {
                Require(long.TryParse(words[1], out long cookId), "Specify a cook.");
                var cook = api.World.GetEntityById(cookId) as Resident;
                Require(Near(who, cook) && Permit(cook, uid, "cook") != null, "Need a nearby contracted cook.");
                string current = cook.Read("cookOrder");
                Require(CookRequest.Matches(current, words.Length == 3 ? words[2] : null),
                    current == "" ? "No prior cook order." :
                    $"Order already recorded. To request another, use /villagepact cook {cookId} {current}");
                Require(supply != null && store != null && !supply.Equals(store) &&
                    supplySlots != null && storeSlots != null &&
                    ReferenceEquals(supplySlots, Resident.Storehouse(api.World, supply, who)) &&
                    ReferenceEquals(storeSlots, Resident.Storehouse(api.World, store, who)),
                    "Select separate supply and store chests first.");
                var firepit = who.CurrentBlockSelection?.Position;
                Require(InBounds(who, v, firepit) && Resident.ValidFirepit(api.World, firepit, who),
                    "Look at an empty, cold firepit within five blocks.");
                string result = cook.StartCook(who, supply, supplySlots, firepit.Copy(), store, storeSlots);
                supply = store = null;
                supplySlots = storeSlots = null;
                return result;
            }
            if (words.Length is 2 or 3 && words[0] == "baker")
            {
                Require(long.TryParse(words[1], out long bakerId), "Specify a baker.");
                var baker = api.World.GetEntityById(bakerId) as Resident;
                Require(Near(who, baker) && Permit(baker, uid, "baker") != null, "Need a nearby contracted baker.");
                string current = baker.Read("bakerOrder");
                Require(BakerRequest.Matches(current, words.Length == 3 ? words[2] : null),
                    current == "" ? "No prior baker order." :
                    $"Order already recorded. To request another, use /villagepact baker {bakerId} {current}");
                Require(supply != null && store != null && !supply.Equals(store) &&
                    supplySlots != null && storeSlots != null &&
                    ReferenceEquals(supplySlots, Resident.Storehouse(api.World, supply, who)) &&
                    ReferenceEquals(storeSlots, Resident.Storehouse(api.World, store, who)),
                    "Select separate supply and store chests first.");
                var oven = who.CurrentBlockSelection?.Position;
                Require(InBounds(who, v, oven) && Resident.ValidOven(api.World, oven, who),
                    "Look at an empty, unlit clay oven within five blocks.");
                string result = baker.StartBaker(who, supply, supplySlots, oven.Copy(), store, storeSlots);
                supply = store = null;
                supplySlots = storeSlots = null;
                return result;
            }
            if (words.Length == 2 && words[0] is "linen" or "boards")
            {
                Require(long.TryParse(words[1],out var id), "Specify the resident ID.");
                var r = api.World.GetEntityById(id) as Resident;
                bool boards = words[0]=="boards";
                Require(Near(who,r) && Permit(r,uid,boards ? "carpentry" : "weave") != null,
                    boards ? "Need a nearby contracted carpenter." : "Need a nearby contracted weaver.");
                Require(InBounds(who,v,supply) && supplySlots != null &&
                    ReferenceEquals(supplySlots,Resident.Storehouse(api.World,supply,who)),
                    boards ? "Select the timber chest first." : "Select the flax chest first.");
                string result = boards ? r.Boards(who,supply,supplySlots) : r.Linen(who,supply,supplySlots);
                supply = null;
                supplySlots = null;
                return result;
            }
            if (words.Length == 2 && words[0] == "plant")
            {
                Require(long.TryParse(words[1],out var id), "Specify the resident ID.");
                var r = api.World.GetEntityById(id) as Resident;
                Require(Near(who,r) && Permit(r,uid,"garden") != null, "Need a nearby contracted gardener.");
                var soil = who.CurrentBlockSelection?.Position;
                Require(InBounds(who,v,soil) && InBounds(who,v,supply) && supplySlots != null &&
                    ReferenceEquals(supplySlots,Resident.Storehouse(api.World,supply,who)),
                    "Select a nearby seed chest and look at the soil.");
                string result = r.PlantOak(who,supply,supplySlots,soil);
                supply = null;
                supplySlots = null;
                return result;
            }
            if (words.Length == 2 && words[0] == "check-seedling")
            {
                Require(long.TryParse(words[1], out var id), "Specify the resident ID.");
                var r = api.World.GetEntityById(id) as Resident;
                Require(Near(who, r) && Permit(r, uid, "garden") != null, "Need a nearby contracted gardener.");
                var target = who.CurrentBlockSelection?.Position;
                Require(InBounds(who, v, target), "Look at the nursery bed or oak.");
                return r.CheckSeedling(who, target);
            }
            if (words.Length == 2 && words[0] is "deliver" or "retry")
            {
                Require(long.TryParse(words[1], out var id), "Specify the resident ID.");
                var r = api.World.GetEntityById(id) as Resident;
                Require(Near(who,r) && Permit(r,uid,"mill") != null, "Need a nearby contracted miller.");
                if (words[0] == "retry") return r.RetryDelivery(who);
                var mill = selectedMill ?? who.CurrentBlockSelection?.Position;
                Require((selectedMill == null ? InBounds(who,v,mill) :
                    Environment.TickCount64 < millDeadline && ReferenceEquals(selectedSlots,Resident.Quern(api.World,mill,who))) &&
                    supply != null && store != null && !supply.Equals(store),
                    "Select separate supply and store chests, then look at the quern.");
                Require(ReferenceEquals(supplySlots, Resident.Storehouse(api.World,supply,who)) &&
                    ReferenceEquals(storeSlots, Resident.Storehouse(api.World,store,who)), "Select the chests again.");
                var result = r.StartDelivery(who,supply,mill.Copy(),store);
                supply = store = selectedMill = null;
                supplySlots = storeSlots = selectedSlots = null;
                return result;
            }
            if (words.Length == 0 || words.SequenceEqual(new[] { "roster" }))
            {
                var active = v.History.Where(g => g.Current(Hour)).ToArray();
                return $"{v.Name} · population {active.Length} · revision {v.Revision}. " +
                    string.Join(", ", active.Select(g => g.Terms.Person[..8] + " " + g.Terms.Duty));
            }
            if (words.SequenceEqual(new[] { "scan" }))
            {
                var snap = GetSettlementSnapshot(who, force: true);
                return SettlementScan.FormatSummary(v, snap);
            }
            if (words.Length is 1 or 2 && words[0] == "life")
            {
                if (words.Length == 1)
                    return $"Village life {(v.Living ? "on" : "off")} for {v.Name}.";
                Require(words[1] is "on" or "off", "Use /villagepact life on or /villagepact life off.");
                bool on = words[1] == "on";
                if (v.Living != on) Store(v, v.SetLiving(on));
                if (!on)
                {
                    foreach (var r in api.World.LoadedEntities.Values.OfType<Resident>())
                        if (r.Alive && !r.Assigned && !r.HasDelivery) r.StopAmbient();
                }
                return $"Village life {(on ? "on" : "off")} for {v.Name}.";
            }
            if (words.SequenceEqual(new[] { "bed" }))
            {
                bed = null;
                pending = null;
                reviewed = null;
                var p = who.CurrentBlockSelection?.Position;
                Require(p != null && who.Entity.Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)<=25 && Available(v,who,Place(p)),
                    "Look at the head of an available bed in this village.");
                bed = Place(p);
                return $"Selected bed {Location(p)}.";
            }
            bool fullDay = words.Length==4 && Duties.Day(words[2]) && words[3]=="day";
            if ((words.Length == 3 || fullDay) && words[0] == "offer")
            {
                Require(long.TryParse(words[1], out long id) && words[2] is "home" or "mill" or "garden" or "workshop" or "weave" or "carpentry" or "smith" or "arborist" or "potter" or "glass" or "cook" or "baker",
                    "Choose a nearby resident and home, mill, garden, workshop, weave, carpentry, smith, arborist, potter, glass, cook or baker.");
                var r = api.World.GetEntityById(id) as Resident;
                Require(Near(who,r) && !r.Assigned && !r.Settling && v.Active(r.Read("identity"),Hour)==null,
                    "Resident unavailable or already a member.");
                Require(Duties.CanOffer(r.Read("trade"),words[2],r.InTestWorld()) ||
                    (r.Read("trade") is "Miller" or "Botanist" && words[2] is "mill" or "garden" or "workshop"),
                    "This resident cannot take that duty.");
                if (words[2] == "weave")
                    Require(r.InTestWorld() && r.Read("trade")=="Weaver", "Need a test weaver.");
                if (words[2] == "smith")
                    Require(r.InTestWorld() && r.Read("trade")=="Smith", "Need a test smith.");
                if (words[2] == "carpentry")
                    Require(r.InTestWorld() && r.Read("trade")=="Carpenter", "Need a test carpenter.");
                if (words[2] == "arborist")
                    Require(r.InTestWorld() && r.Read("trade")=="Arborist", "Need a test arborist.");
                if (words[2] == "potter")
                    Require(r.InTestWorld() && r.Read("trade")=="Potter", "Need a test potter.");
                if (words[2] == "glass")
                    Require(r.InTestWorld() && r.Read("trade")=="Glassmaker", "Need a test glassmaker.");
                if (words[2] == "cook")
                    Require(r.InTestWorld() && r.Read("trade")=="Cook", "Need a test cook.");
                if (words[2] == "baker")
                    Require(r.InTestWorld() && r.Read("trade")=="Baker", "Need a test baker.");
                Require(Available(v,who,bed), "Select a free bed first.");
                Require(pending == null || pending.Decision.IsCompleted, "A decision is still pending.");
                var start = Hour;
                var offer = new Proposal(v.World,v.Id,v.Revision,uid,r.Read("identity"),words[2],bed,
                    Guid.NewGuid().ToString("N"), Environment.TickCount64 + 120000, start, start + (fullDay ? 24 : 8));
                string training = Duties.Training(r.Read("trade"));
                int energy = r.WatchedAttributes.GetInt("village:energy");
                pending = new Pending(r, who, offer, Task.Run(() => offer.Consider(training,energy)));
                return $"Considering {offer.Ticket}. Review before confirming.";
            }
            Require(words.Length==2 && Guid.TryParseExact(words[1],"N",out _), "Review, confirm or end with the exact ticket.");
            var ticket = words[1];
            var previous = v.History.SingleOrDefault(g => g.Terms.Ticket == ticket);
            if (words[0] == "end")
            {
                Require(previous != null && (previous.Current(Hour) ||
                    (previous.AwaitingReceipt && !previous.Released)), "No active agreement.");
                Store(v,v.Release(uid,ticket));
                pending = null;
                return "Agreement ended. Rights withdrawn."+CheckInterruptedDoor(previous,who);
            }
            Require(words[0] is "review" or "confirm", "Unknown agreement action.");
            if (previous is { AwaitingReceipt:true,Released:false }) return "Pending confirmation. Receipt "+ticket;
            if (previous != null)
                return previous.Current(Hour) ? "Joined previously. Receipt " + ticket : "Closed receipt " + ticket;
            var pnd = pending;
            Require(pnd != null && pnd.Offer.Ticket == ticket && ReferenceEquals(pnd.Issuer,who) &&
                pnd.Offer.Revision==v.Revision && Environment.TickCount64 < pnd.Offer.Deadline &&
                Near(who,pnd.Person) && pnd.Person.Read("identity")==pnd.Offer.Person, "No current matching offer.");
            Require(pnd.Decision.IsCompleted, "Decision pending.");
            if (!pnd.Decision.IsCompletedSuccessfully)
            {
                _ = pnd.Decision.Exception;
                throw new InvalidOperationException("Society Sim unavailable. No agreement.");
            }
            var answer = pnd.Decision.Result;
            var t = pnd.Offer;
            Require(answer.Terms == t, "Offer changed.");
            if (words[0] == "review")
            {
                if (answer.Answer == "counter") return "Counteroffer. Ask about " + answer.Option + " instead.";
                if (answer.Answer=="defer") return "Decision deferred. Try later.";
                if (answer.Answer != "endorse") return "Offer declined.";
                reviewed = t.Ticket;
                string duty = t.Duty switch {
                    "home" => "Housing only. No work.",
                    "mill" => "Milling in exchange for lodging.",
                    "garden" => "Gardening in exchange for lodging.",
                    "weave" => "Weaving in exchange for lodging.",
                    "smith" => "Smithing in exchange for lodging.",
                    "carpentry" => "Carpentry in exchange for lodging.",
                    "arborist" => "Forestry in exchange for lodging.",
                    "potter" => "Pottery in exchange for lodging.",
                    "glass" => "Glassmaking in exchange for lodging.",
                    "cook" => "Cooking in exchange for lodging.",
                    "baker" => "Baking in exchange for lodging.",
                    _ => "Workshop duty in exchange for lodging."
                };
                string nextDay = Math.Floor(t.Ends / api.World.Calendar.HoursPerDay) > Math.Floor(t.Starts / api.World.Calendar.HoursPerDay)
                    ? " next day" : "";
                if (t.Ends-t.Starts>8.01) duty += " Full 24-hour agreement with a sleep window.";
                return $"{pnd.Person.GetName()} accepts your offer in {v.Name}.\n{duty} No pay or meals.\n" +
                    $"{Clock(t.Starts)} to {Clock(t.Ends)}{nextDay}   ·   Bed {Location(new BlockPos(t.Bed.X,t.Bed.Y,t.Bed.Z,t.Bed.Dimension))}";
            }
            Require(reviewed == ticket, "Review accepted terms before confirming.");
            Require(!pnd.Person.Assigned && !pnd.Person.Settling, "Resident is busy.");
            var next = v.Confirm(answer, uid, pnd.Person.Read("identity"),ticket,Environment.TickCount64,Hour,Available(v,who,t.Bed));
            Store(v,next.Admission(t.Ticket,true));
            _=Task.Run(()=>CompleteAdmission(answer,pnd.Person));
            bed = null;
            pending = null;
            return "Joined " + v.Name + ". Receipt " + ticket + ". Rights pending Society Sim confirmation.";
        }
    }
}
