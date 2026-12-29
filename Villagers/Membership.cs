using System;
using System.Collections.Generic;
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
        readonly int number; // Of this village, from nought.
        string Kept(string what, string mod = "kinandcraft:") => number == 0 ? mod + what : $"{mod}{what}:{number}";
        string Key => Kept("membership");
        readonly ICoreServerAPI api;
        readonly ISaveGame save;
        byte[] observed;
        Register roster;
        Site bed;
        BlockPos supply, store;
        IInventory supplySlots, storeSlots;
        BlockPos selectedMill, selectedKiln;
        string supplyFor, storeFor, kilnFor; // Who the player already tried to give an order with this selection.
        IInventory selectedSlots;
        long millDeadline;
        string reviewed;
        SettlementSnapshot scanSnapshot;
        long scanAtMs;

        internal bool LivingEnabled => Read()!=null; // #467. Nobody can switch it off any more, also where somebody did so once.
        internal bool DayActive => dayActive;

        // Owner-selected release time for subsequent specialist orders in this session.
        // This neither extends a grant nor changes a decision already in flight.
        internal double DispatchAt { get; private set; }

        // Who lets the villagers do things, and who hears about it. Only the first one is always there.
        IPlayer Rights(Register v) => Founder.Of(api.World,v.Owner,v.Centre.Dimension);
        IServerPlayer Listener(Register v) => api.World.PlayerByUid(v.Owner) is IServerPlayer here && Founder.Here(here) ? here : null;

        internal IPlayer ResolveOwner()
        {
            var v = Read();
            return v == null ? null : Rights(v);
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
        sealed record Pending(Resident Person, IPlayer Issuer, Proposal Offer, Task<Endorsement> Decision, Register Draft = null);
        Pending pending; // Draft: the village that only begins if they agree on this.
        readonly HashSet<string> admitting=new(); // Tickets that the simulation is working on.
        // A local receipt reserves the bed. No physical authority until the matching
        // engine admission completes. A save taken in between stays pending on reopen.
        async Task CompleteAdmission(Endorsement answer,Resident resident)
        {
            var terms=answer.Terms;
            int energy;
            string wrong=null;
            try { energy=await Society.ResidentClock.Confirm(answer).ConfigureAwait(false); }
            catch(Exception e) { energy=-1; wrong=e.Message; }
            api.Event.EnqueueMainThreadTask(() =>
            {
                if (!ReferenceEquals(api.WorldManager.SaveGame,save)) return;
                admitting.Remove(terms.Ticket);
                var v=Read();
                var g=v?.History.SingleOrDefault(x=>x.Terms==terms && x.Evidence==answer.Evidence);
                if (g==null || g.Released || !g.AwaitingReceipt) return;
                var owner=Founder.Of(api.World,terms.Owner,terms.Bed.Dimension);
                if (energy<0 || !Current(resident) || resident.Read("identity")!=terms.Person ||
                    owner==null || Hour>=terms.Ends || Hour<terms.Starts || !UsableBed(owner,terms.Bed))
                {
                    Store(v,v.Release(terms.Owner,terms.Ticket));
                    wrong ??= energy<0 ? "the simulation refused" : !Current(resident) || resident.Read("identity")!=terms.Person ? "they are not here any more" :
                        owner==null ? "the founder is not here" : Hour>=terms.Ends || Hour<terms.Starts ? "it was for another time" : "the bed cannot be used";
                    api.Logger.Warning("Village admission failed or expired. No work rights granted. {0}: {1}.",resident.GetName(),wrong);
                    Tell(v,$"{v.Name}: {resident.GetName()} did not move in after all. Ask them again."); // Before that they read "Joined" (#392).
                    return;
                }
                Store(v,v.Admission(terms.Ticket,false));
                resident.Admitted(energy);
                try { Welcome(resident,owner,terms.Duty); }
                catch (Exception e) { api.Logger.Warning("No workplace for a new villager: {0}",e); } // The first order looks again.
            },"village-admission");
        }

        internal static bool Allowed(ISaveGame game) => Settings.Here(game);

        internal Membership(ICoreServerAPI api, ISaveGame game, int number)
        {
            this.api = api;
            save = game;
            this.number = number;
            MapRevision = number * 1000000 + 1; // No answer about one village is mistaken for one about another.
        }

        double Hour => api.World.Calendar.TotalHours;
        string Clock(double hour)
        {
            int minutes = (int)Math.Floor((hour % api.World.Calendar.HoursPerDay) * 60);
            return $"{minutes/60:00}:{minutes%60:00}";
        }
        static Site Place(BlockPos p) => new Site(p.X, p.Y, p.Z, p.dimension);

        // The middle of the village, once there is one.
        internal Site Centre => Known()?.Centre;
        internal string Title => Known()?.Name;
        internal string Mark => Known()?.Id;
        bool Ours(Resident who) => ReferenceEquals(who.OurVillage, this);
        internal string Begun => Known()?.Owner; // By whom.
        // A record that cannot be read is no free place for another village.
        internal bool Unfounded => save.GetData(Key) == null;
        Register Known() { try { return Read(); } catch (Exception) { return null; } }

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
            if (before==null) Villages.Of(api)?.Begins(this);
            save.StoreData(Key, bytes);
            // #254. Said once in the life of a world, before there is anything to lose.
            if (before==null) Listener(next)?.SendLocalisedMessage(GlobalConstants.GeneralChatGroup,"kinandcraft:keep-a-copy");
        }

        bool Current(Resident person) => person != null && person.Alive && person.InVillageWorld() &&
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

        internal void ReconcileDead(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            var v = Read();
            var g = v?.Active(id, Hour);
            var next = g == null ? v : v.Release(v.Owner, g.Terms.Ticket);
            next = next?.Vacate(id);
            if (!ReferenceEquals(next, v)) Store(v, next);
            if (v!=null) Coming=Coming.Without(id,Hour,Day,Members(Read()).Length);
            Forget(id);
            if (People.Count>0 || save.GetData(PeopleKey)!=null) save.StoreData(PeopleKey,JsonSerializer.SerializeToUtf8Bytes(People));
        }

        internal void Died(Resident person)
        {
            string id = person.Read("identity");
            if (string.IsNullOrEmpty(id)) return;
            FallenLedger.Record(save.SavegameIdentifier, id, person.EntityId, msg => api.Logger.Warning(msg));
            ReconcileDead(id);
        }

        // #673. Persist bloomery coordinates on the village so a replacement glassmaker can rebuild after death.
        internal void RememberBloomery(Site at)
        {
            if (at == null || Read() is not { } v || (v.Bloomeries != null && v.Bloomeries.Contains(at))) return;
            Store(v, v.RememberBloomery(at));
        }

        internal Site[] BloomerySites() => Read() is { } v ? BloomerySites(v) : Array.Empty<Site>();

        internal Site[] BloomerySites(Register v)
        {
            if (v == null) return Array.Empty<Site>();
            var fromBuildings = (v.Buildings ?? Array.Empty<Building>())
                .Where(b => b.Done && !b.Quit)
                .SelectMany(b => Standing(b).Pieces.Where(p => p.Role == "bloomery")
                    .Select(p => new Site(p.At.X, p.At.Y, p.At.Z, b.At.Dimension)));
            return (v.Bloomeries ?? Array.Empty<Site>()).Concat(fromBuildings).Distinct().ToArray();
        }

        internal bool HasBloomerySite(Site at) => at != null && Read() is { } v && BloomerySites(v).Contains(at);

        // #675. Once a camp/village glassworks furnace is broken and <12 firebricks remain, stop hoarding quartz or charcoal and help instead.
        internal bool CanWorkGlass(Register v, Resident who, Workshop home, IPlayer owner)
        {
            if (home == null) return true;
            if (home.Places.TryGetValue("bloomery", out var site) &&
                api.World.BlockAccessor.GetBlock(new BlockPos(site.X, site.Y, site.Z, site.Dimension)) is BlockBloomery)
                return true;
            if (SettlementScan.Stations(api,v.Estate).Any(s =>
                s.Entity is BlockEntityBloomery &&
                !(v.Workplaces ?? Array.Empty<Workshop>()).Any(w => w.Person != home.Person && w.Places.GetValueOrDefault("bloomery") == Place(s.At) && v.Active(w.Person, Hour) != null && Loaded(w.Person) != null) &&
                Resident.ValidBloomery(api.World, s.At, owner)))
                return true;
            var chests = Supplies(Trade.All["glass"], home, owner).Values
                .Concat(Stores(v, owner).Select(s => s.Goods))
                .Concat(Alone ? Nobodys(v).Select(p => ChestAt(p, owner)).Where(c => c != null).Select(c => Resident.Contents(c)) : Enumerable.Empty<Stock[]>())
                .ToArray();
            return who.KnownBloomeries().Any(p => who.CanRebuild(p, owner, out bool basePlaced) && GlassParts.CanRebuildFrom(chests, basePlaced));
        }

        // #673. Take down an abandoned non-empty bloomery (finished glass or leftover charge) and return its contents to a village chest.
        bool ClearOldFurnace(Register v, Resident who, string duty, Workshop home, IPlayer owner)
        {
            if (duty is "guard" || who.FreePockets(duty) < 3 || (duty == "smith" && who.Spare(duty) < 6)) return false;
            var people = api.World.LoadedEntities.Values.OfType<Resident>().Where(r => r != who && r.Alive && Ours(r)).ToArray();
            var can = Reach(who, owner, v.Centre);
            Site bloomery = null;
            foreach (var s in SettlementScan.Stations(api,v.Estate).Where(s => s.Entity is BlockEntityBloomery))
            {
                var p = Place(s.At);
                if (people.Any(r => r.Uses(p))) continue;
                bool liveOwner = (v.Workplaces ?? Array.Empty<Workshop>()).Any(w =>
                    w.Duty == "glass" && w.Places.GetValueOrDefault("bloomery") == p &&
                    v.Active(w.Person, Hour) != null && Loaded(w.Person) != null);
                if (liveOwner) continue;
                if (Resident.AbandonedFurnace(api.World, s.At, owner) && can(p)) { bloomery = p; break; }
            }
            if (bloomery == null) return false;

            string PickCode(IInventory box) => box?.Where(s => !s.Empty && s.Itemstack.Collectible.Code is { Domain: "game" } c &&
                c.Path.StartsWith("pickaxe-", StringComparison.Ordinal) &&
                s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack) > 2)
                .OrderByDescending(s => s.Itemstack.Collectible.Code.Path == "pickaxe-copper")
                .ThenBy(s => s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack))
                .Select(s => s.Itemstack.Collectible.Code.ToString()).FirstOrDefault();

            var toolCandidates = new List<Site>();
            if (duty == "glass" && home?.Places.GetValueOrDefault("supply") is { } sup) toolCandidates.Add(sup);
            if (ToolChest(v, "pickaxe", owner, 2) is { } tc) toolCandidates.Add(tc);
            foreach (var w in v.Workplaces ?? Array.Empty<Workshop>())
                if (w.Duty == "glass" && w.Places.GetValueOrDefault("supply") is { } gs) toolCandidates.Add(gs);
            toolCandidates.AddRange(Piles);
            if (Trunk != null) toolCandidates.Add(Trunk);

            Site toolsSite = null; string pickCode = null;
            foreach (var tcSite in toolCandidates.Where(s => s != null).Distinct())
            {
                if (!can(tcSite) || ChestAt(tcSite, owner) is not { } box) continue;
                if (PickCode(box) is { } pc) { toolsSite = tcSite; pickCode = pc; break; }
            }
            if (toolsSite == null || pickCode == null) return false;

            var storeCandidates = new List<Site>();
            if (duty == "glass")
            {
                if (home?.Places.GetValueOrDefault("store") is { } st) storeCandidates.Add(st);
                if (home?.Places.GetValueOrDefault("supply") is { } sp) storeCandidates.Add(sp);
            }
            if (Aside(v, owner)?.At is { } asideAt) storeCandidates.Add(asideAt);
            storeCandidates.AddRange(Piles);
            if (home?.Places.GetValueOrDefault("store") is { } hStore) storeCandidates.Add(hStore);
            if (home?.Places.GetValueOrDefault("supply") is { } hSupply) storeCandidates.Add(hSupply);
            foreach (var w in v.Workplaces ?? Array.Empty<Workshop>())
            {
                if (w.Places.GetValueOrDefault("store") is { } ws) storeCandidates.Add(ws);
                if (w.Places.GetValueOrDefault("supply") is { } wsp) storeCandidates.Add(wsp);
            }
            if (Trunk != null) storeCandidates.Add(Trunk);
            foreach (var st in SettlementScan.Stations(api,v.Estate))
                if (st.Entity is BlockEntityGenericTypedContainer)
                    storeCandidates.Add(Place(st.At));

            Site storeSite = storeCandidates.Where(s => s != null).Distinct()
                .FirstOrDefault(s => can(s) && ChestAt(s, owner)?.Count(slot => slot.Empty) >= 2);
            if (storeSite == null) return false;

            return who.TakeDownFurnace(duty, owner, toolsSite, new BlockPos(bloomery.X, bloomery.Y, bloomery.Z, bloomery.Dimension), storeSite, pickCode);
        }

        internal void Report(Resident resident, string order = null, BlockPos destination = null)
        {
            try
            {
                if (!Current(resident)) return;
                var v = Read();
                string id = resident.Read("identity");
                var terms = v?.Active(id,Hour)?.Terms;
                if (terms == null || Listener(v) is not { } owner ||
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
                    Listener(v) is not { } owner || owner.Entity?.Alive!=true ||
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

        bool Near(IPlayer who, Resident r) => Around(who, r) && r.Pos.SquareDistanceTo(who.Entity.Pos) <= 144;
        bool Around(IPlayer who, Resident r) => Current(r) && r.Pos.Dimension == who.Entity.Pos.Dimension && api.World.LoadedEntities.Values.OfType<Resident>()
                .Count(x => x.Alive && x.Read("identity") == r.Read("identity")) == 1;

        bool Available(Register v, IPlayer owner, Site site)
        {
            if (site == null || site.Dimension != v.Centre.Dimension || site.Dimension != owner.Entity.Pos.Dimension ||
                !SettlementLogic.InBounds(v.Estate,v.Centre.Dimension,site.X,site.Y,site.Z) ||
                v.History.Any(g => (g.Current(Hour) || g.AwaitingReceipt && !g.Released) && g.Terms.Bed == site) || ComesDown(v,site)) return false;
            return UsableBed(As(owner,v),site);
        }

        bool UsableBed(IPlayer owner, Site site, Resident occupant = null)
        {
            var map = api.World.BlockAccessor;
            var p = new BlockPos(site.X, site.Y, site.Z, site.Dimension);
            bool Allowed(BlockPos here) => map.GetChunkAtBlockPos(here) != null &&
                api.World.Claims.TestAccess(owner, here, EnumBlockAccessFlags.Use) == EnumWorldAccessResponse.Granted;
            if (!Allowed(p) || map.GetBlockEntity(p) is not BlockEntityBed head || head.MountedBy != occupant) return false;
            if (Resident.BedFoot(map, p) is not { } foot || !Allowed(foot)) return false;
            bool Clear(BlockPos cell) => map.GetChunkAtBlockPos(cell) != null && map.GetBlock(cell).Id==0;
            // They get in and out beside the head or the foot (#180).
            bool approach = BedAccess.Sides(new Cell(p.X, p.Y, p.Z), new Cell(foot.X, foot.Y, foot.Z), c =>
            {
                var next = new BlockPos(c.X, c.Y, c.Z, p.dimension);
                return Resident.Footing(map, next) && Allowed(next);
            }).Length > 0;
            return Clear(p.UpCopy()) && Clear(foot.UpCopy()) && approach;
        }

        static string OrderOf(string word) => word switch { "hammer"=>"smith", "timber"=>"arborist", "build"=>"builder",
            "potter" or "glass" or "cook" or "baker"=>word, _=>null };

        internal TextCommandResult Command(IPlayer who, string text)
        {
            try
            {
                if (Villages.Of(api)?.Has(this) != true || who?.Entity?.Alive != true ||
                    string.IsNullOrWhiteSpace(who.PlayerUID) || !ReferenceEquals(api.World.PlayerByUid(who.PlayerUID), who))
                    return TextCommandResult.Error("Village session unavailable.");
                return TextCommandResult.Success(Handle(who, text.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
            }
            catch (InvalidOperationException ex) { return TextCommandResult.Error(ex.Message); }
            catch (Exception ex)
            {
                api.Logger.Warning("Village agreement suspended: {0}", ex.GetType().Name);
                return TextCommandResult.Error(Unread);
            }
        }

        internal const string Unread = "Village data unavailable. Review the save before continuing.";

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        // One order for this villager. What happens now, for the player and in their own words.
        (string Text,string Said) TakeOrder(IPlayer who,Register v,Resident worker,string trade)
        {
            worker.Told=true;
            string prevBuyer=chosenBuyerUid;
            chosenBuyerUid=who?.PlayerUID;
            try { return Order(who,v,worker,trade); }
            finally { chosenBuyerUid=prevBuyer; worker.Told=false; }
        }
        (string Text,string Said) Order(IPlayer who,Register v,Resident worker,string trade)
        {
            // They work at their own workplace. The first order finds what they do not have yet.
            var home=v.Home(worker.Read("identity"));
            var chosen=Pointed(who,worker,trade,home?.Duty==trade ? home : null);
            string result;
            IReadOnlyDictionary<string,Site> places;
            var founder=As(who,v);
            try { result=worker.StartOrder(trade,founder,v.Centre,chosen,out places); }
            catch (InvalidOperationException) when (Fetches(v,worker,trade,home,chosen,founder) is { } errand)
            {
                worker.StartErrand(trade,founder,errand);
                worker.Fetched=(worker.Read(trade+"Order"),0);
                worker.Ask();
                string from=$"{errand.List} from {(errand.Owner==worker.GetName() ? "the store" : errand.Owner)}";
                return ($"{worker.GetName()} gets {from} first, and begins after that.",$"I will get {from} first, and begin after that.");
            }
            catch (InvalidOperationException) when (WaitsFor(v,worker,trade,home,chosen,founder) is { } others)
            {
                // Asking again changes nothing.
                if (worker.Asked>0) return ($"{worker.GetName()} still waits for {others}.",$"I am still waiting for {others}.");
                worker.Ask();
                return ($"{worker.GetName()} waits for {others}, and begins after that.",$"I have to wait for {others}. I will begin after that.");
            }
            catch (InvalidOperationException e)
            {
                // The next order may then use another chest.
                bool Gone(BlockPos p) => p!=null && api.World.BlockAccessor.GetBlockEntity(p) is not IBlockEntityContainer;
                bool supplies=Gone(supply), storage=Gone(store);
                if (supplies) { supply=null; supplySlots=null; }
                if (storage) { store=null; storeSlots=null; }
                if (supplies || storage) throw new InvalidOperationException(e.Message+" A chest you selected is gone. It is not selected any more.");
                throw;
            }
            if (Settle(worker,trade,places) is { } news) Say(who,news);
            Deselect(worker);
            return (result,"I will begin right away.");
        }

        internal PactReply Discuss(IServerPlayer who, Resident person, PactRequest request)
        {
            PactReply Result(string state, string message, string ticket = "", string said = "", string spot = "") =>
                new PactReply(request.Request,request.Person,state,message,ticket,said,spot);
            try
            {
                Require(ReferenceEquals(api.World.PlayerByUid(who.PlayerUID),who) && who.Entity.Alive &&
                    (request.Action=="noplace" || (Shows(request) ? Around(who,person) : Near(who,person))) && person.Read("identity")==request.Person,
                    "This conversation is no longer available.");
                var v = Read();
                if (Talk(who,person,request,v) is { } talked) return talked;
                var draft = v==null && pending is { Draft: { } planned } && ReferenceEquals(pending.Person,person) &&
                    pending.Offer.Ticket==request.Ticket ? planned : null;
                v ??= draft;
                Require(v != null, "There is no village here yet. Ask somebody whether they would live in one with you.");
                Ask(v,who,Right.Hire);
                string duty=Duties.Offered(person.Read("trade"),request.Action,person.InVillageWorld(),out string length);
                if (duty!=null)
                {
                    Require(string.IsNullOrEmpty(request.Ticket),"Unexpected receipt.");
                    var id=person.EntityId.ToString();
                    Handle(who,length!="" ? new[] {"offer",id,duty,length} : new[] {"offer",id,duty});
                    return Result("waiting","Considering your offer…",pending.Offer.Ticket);
                }
                Require(request.Action is "confirm" or "review" && Guid.TryParseExact(request.Ticket,"N",out _),
                    "Unknown invitation.");
                var existing = v.History.SingleOrDefault(g => g.Terms.Ticket==request.Ticket);
                if (existing != null)
                {
                    Require(existing.Terms.Person==request.Person,"Different resident.");
                    if (existing.AwaitingReceipt && !existing.Released) return Result("waiting","Checking the receipt…",request.Ticket);
                    return existing.Current(Hour) ? Result("joined",person.GetName()+" already joined "+v.Name+".",said:$"Then {v.Name} is my home now.")
                        : Result("closed","That agreement has ended.");
                }
                Require(pending != null && ReferenceEquals(pending.Person,person) && pending.Offer.Ticket==request.Ticket,
                    "Offer changed. Please start again.");
                if (request.Action=="review" && !pending.Decision.IsCompleted)
                    return Result("waiting","Considering your offer…",request.Ticket);
                string answer = Handle(who,new[] {request.Action,request.Ticket},draft);
                if (request.Action=="confirm") return Result("waiting","Checking the receipt…",request.Ticket);
                var (said,spot)=pending is { Decision.IsCompletedSuccessfully:true } p ? Spoken(p.Offer,p.Decision.Result,who) : ("","");
                return reviewed==request.Ticket ? Result("review",answer,request.Ticket,said,spot) : Result("closed",answer,said:said);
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
            SettlementLogic.InBounds(v.Estate,p.dimension,p.X,p.Y,p.Z) &&
            owner.Entity.Pos.SquareDistanceTo(p.X+.5, p.Y, p.Z+.5) <= 25;

        // Nobody has claimed it, or only this player and those who let them build there. An admin in creative mode is no exception.
        // The game answers null where it knows of no claims.
        bool Free(BlockPos p, IPlayer who) => api.World.Claims.Get(p)?.All(c => who != null && c.TestPlayerAccess(who, EnumBlockAccessFlags.BuildOrBreak)
            is EnumPlayerAccessResult.OkOwner or EnumPlayerAccessResult.OkGroup or EnumPlayerAccessResult.OkGrantedPlayer or EnumPlayerAccessResult.OkGrantedGroup) != false;

        // Without what others have already.
        Estate Beginning(Site middle)
        {
            var others=(Villages.Of(api)?.Founded ?? Array.Empty<Membership>()).Where(v=>v!=this && v.Centre.Dimension==middle.Dimension).Select(v=>v.Estate).ToArray();
            return Estate.New(middle,p=>others.Any(o=>o.Plots.Contains(p)));
        }
        // A village begins where the player stands.
        Register Founding(IPlayer who, string name)
        {
            var p = who.Entity.Pos.AsBlockPos;
            Require(Settings.MayFound(who), NoFounder);
            if (Villages.Of(api)?.Refuses(who, Place(p), name) is { } why) throw new InvalidOperationException(why);
            Require(api.World.BlockAccessor.GetChunkAtBlockPos(p) != null &&
                api.World.BlockAccessor.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] &&
                Free(p,who) && Free(p.DownCopy(),who) &&
                api.World.Claims.TestAccess(who,p,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted,
                "Choose solid ground that nobody else has claimed.");
            Require(VillageTitles.Allowed(name), "Use a short name for the village: letters, digits and spaces, 30 at most.");
            return Register.Found(save.SavegameIdentifier, who.PlayerUID, name, Place(p), Beginning(Place(p))).SetLiving(true); // Nobody has to switch village life on.
        }

        string Handle(IPlayer who, string[] words, Register draft = null)
        {
            var v = Read();
            var uid = who.PlayerUID;
            if (words.Length > 0 && words[0] == "found")
            {
                Require(v == null, "This world already has a village.");
                Require(Settings.MayFound(who), NoFounder); // Before anybody looks at the land.
                string name = VillageTitles.Tidy(string.Join(' ', words.Skip(1)));
                if (name == "") name = Villages.Of(api).Name(save.SavegameIdentifier, Place(who.Entity.Pos.AsBlockPos));
                Store(null, Founding(who, name));
                return "Founded " + name + ".";
            }
            v ??= draft;
            Require(v != null, "Found a village first.");
            Ask(v,who,Charter.For(words) ?? throw new InvalidOperationException("Unknown agreement action."));
            uid = v.Owner; // Every agreement is one with the founder.
            var founder = As(who,v);
            if (words.Length>0 && words[0]=="helper") return HelperCommand(who,v,words);
            if (words.Length>0 && words[0]=="newcomer") return NewcomerCommand(who,v,words);
            if (words.Length>0 && words[0].StartsWith("day",StringComparison.Ordinal))
                return DayCommand(who,v,words);
            Require(!dayActive || words.Length==0 || words[0] is "roster" or "end" or "scan" or "map" or "room" or "building" ||
                words is ["workplace"], "A shared day is active.");
            if (words.Length is 1 or 2 or 3 && words[0]=="workplace") return WorkplaceCommand(who,v,words);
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
                if (words[0] == "supply") { supply = p.Copy(); supplySlots = slots; supplyFor = null; }
                else { store = p.Copy(); storeSlots = slots; storeFor = null; }
                return $"Selected {words[0]} at {Location(p)}.";
            }
            if (words.Length is 1 or 2 && words[0] == "house") return HouseCommand(who,v,words);
            if (words.Length>0 && words[0] == "keep") return KeepCommand(v,words);
            if (words.Length>0 && words[0] == "home") return HomeCommand(who,v,words);
            if (words.Length==1 && words[0] == "wolf") return GiveWolf(who,v);
            if (words.Length>0 && words[0] is "map" or "room" or "building") return MapCommand(who,v,words);
            if (words.SequenceEqual(new[] { "clear" }))
            {
                Outline(who,null);
                supply=store=selectedMill=selectedKiln=null;
                supplySlots=storeSlots=selectedSlots=null;
                return "Nothing is selected now.";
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
                var result = r.RecoverDelivery(founder,words[2],store,storeSlots);
                store = selectedMill = null;
                storeSlots = selectedSlots = null;
                return result;
            }
            // Without a number, whoever is closest and has nothing to do.
            if (words.Length==1 && OrderOf(words[0]) is { } wanted)
            {
                var near=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>Near(who,r) && Permit(r,uid,wanted)!=null)
                    .OrderBy(r=>r.Pos.SquareDistanceTo(who.Entity.Pos)).ToArray();
                // Someone who is awake and has the strength for it. Otherwise the first one says what is in the way.
                var free=near.Where(r=>r.CannotStart(wanted)==null).OrderBy(r=>r.Tired(wanted)).ThenBy(r=>r.MountedOn!=null).FirstOrDefault();
                if ((free==null || free.Tired(wanted)) && wanted!="builder" && near.Where(r=>r.OpenOrder!=null).OrderBy(r=>r.Asked).FirstOrDefault() is { } busy)
                {
                    busy.Ask();
                    return $"{busy.GetName()} does that after the work they have now.";
                }
                Require(free!=null,$"Nobody near you can do that now. It takes a {(wanted=="glass" ? "glassmaker" : wanted)} who lives in {v.Name} and is free.");
                words=new[] {words[0],free.EntityId.ToString(),free.Read(wanted+"Order")}.Where(w=>w!="").ToArray();
            }
            if (words.Length is 2 or 3 && OrderOf(words[0]) is { } trade)
            {
                string role=trade=="glass" ? "glassmaker" : trade;
                Require(long.TryParse(words[1], out long id), $"Specify the {role}.");
                var worker=api.World.GetEntityById(id) as Resident;
                Require(Near(who,worker) && Permit(worker,uid,trade)!=null, $"Need a nearby contracted {role}.");
                string current=worker.Read(trade+"Order");
                Require(OrderRequest.Matches(current,words.Length==3 ? words[2] : null),
                    current=="" ? $"No prior {words[0]} order." :
                    $"Order already recorded. Say which one was the last: {words[0]} {id} {current}");
                return TakeOrder(who,v,worker,trade).Text;
            }
            if (words.SequenceEqual(new[] { "kiln" }))
            {
                var floor = who.CurrentBlockSelection?.Position;
                var pit = floor?.UpCopy();
                Require(InBounds(who, v, floor) && Resident.ValidKilnPit(api.World, pit, who),
                    "Look at the floor of a valid 1x1x1 pit kiln. Clear fuel within two blocks of the flame.");
                selectedKiln = pit.Copy();
                kilnFor = null;
                return $"Selected kiln at {Location(selectedKiln)}.";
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
                string result = boards ? r.Boards(founder,supply,supplySlots) : r.Linen(founder,supply,supplySlots);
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
                string result = r.PlantOak(founder,supply,supplySlots,soil);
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
                return r.CheckSeedling(founder, target);
            }
            if (words.Length == 2 && words[0] is "deliver" or "retry")
            {
                Require(long.TryParse(words[1], out var id), "Specify the resident ID.");
                var r = api.World.GetEntityById(id) as Resident;
                Require(Near(who,r) && Permit(r,uid,"mill") != null, "Need a nearby contracted miller.");
                if (words[0] == "retry") return r.RetryDelivery(founder);
                var mill = selectedMill ?? who.CurrentBlockSelection?.Position;
                Require((selectedMill == null ? InBounds(who,v,mill) :
                    Environment.TickCount64 < millDeadline && ReferenceEquals(selectedSlots,Resident.Quern(api.World,mill,who))) &&
                    supply != null && store != null && !supply.Equals(store),
                    "Select separate supply and store chests, then look at the quern.");
                Require(ReferenceEquals(supplySlots, Resident.Storehouse(api.World,supply,who)) &&
                    ReferenceEquals(storeSlots, Resident.Storehouse(api.World,store,who)), "Select the chests again.");
                var result = r.StartDelivery(founder,supply,mill.Copy(),store);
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
            if (words.SequenceEqual(new[] { "bed" }))
            {
                bed = null;
                pending = null;
                reviewed = null;
                var p = who.CurrentBlockSelection?.Position;
                Require(p != null && who.Entity.Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)<=25 && Available(v,who,Place(p)),
                    "Look at the head of an available bed in this village. It needs a clear place to stand beside it.");
                bed = Place(p);
                return $"Selected bed {Location(p)}.";
            }
            string until = words.Length==4 ? words[3] : "";
            if (words.Length is 3 or 4 && words[0] == "offer" && (words.Length==3 || until is "day" or "stay") && Duties.Lasts(words[2],until))
            {
                Require(long.TryParse(words[1], out long id) && words[2] is "home" or "mill" or "garden" or "workshop" or "weave" or "carpentry" or "smith" or "arborist" or "potter" or "glass" or "cook" or "baker" or "builder" or "guard" or "breeder" or "farmer" or "butcher" || Crafters.Has(words[2]),
                    "Choose a nearby resident and home, mill, garden, workshop, weave, carpentry, smith, arborist, potter, glass, cook, baker, builder, guard, breeder, farmer or butcher.");
                var r = api.World.GetEntityById(id) as Resident;
                Require(Near(who,r) && !r.Assigned && !r.Settling && v.Active(r.Read("identity"),Hour)==null,
                    "Resident unavailable or already a member.");
                Require(Villages.Of(api)?.Elsewhere(r.Read("identity"),this) != true, "This resident lives in another village.");
                Require(Duties.CanOffer(r.Read("trade"),words[2],r.InVillageWorld()) ||
                    (r.Read("trade") is "Miller" or "Botanist" && words[2] is "mill" or "garden" or "workshop"),
                    "This resident cannot take that duty.");
                if (words[2] == "weave")
                    Require(r.InVillageWorld() && r.Read("trade")=="Weaver", "Need a test weaver.");
                if (words[2] == "smith")
                    Require(r.InVillageWorld() && r.Read("trade")=="Smith", "Need a test smith.");
                if (words[2] == "carpentry")
                    Require(r.InVillageWorld() && r.Read("trade")=="Carpenter", "Need a test carpenter.");
                if (words[2] == "arborist")
                    Require(r.InVillageWorld() && r.Read("trade")=="Arborist", "Need a test arborist.");
                if (words[2] == "potter")
                    Require(r.InVillageWorld() && r.Read("trade")=="Potter", "Need a test potter.");
                if (words[2] == "glass")
                    Require(r.InVillageWorld() && r.Read("trade")=="Glassmaker", "Need a test glassmaker.");
                if (words[2] == "cook")
                    Require(r.InVillageWorld() && r.Read("trade")=="Cook", "Need a test cook.");
                if (words[2] == "builder")
                    Require(r.InVillageWorld() && r.Read("trade")=="Builder", "Need a test builder.");
                if (words[2] == "baker")
                    Require(r.InVillageWorld() && r.Read("trade")=="Baker", "Need a test baker.");
                Require(Available(v,who,bed), "Select a free bed first.");
                Require(pending == null || pending.Decision.IsCompleted, "A decision is still pending.");
                var start = Hour;
                var offer = new Proposal(v.World,v.Id,v.Revision,uid,r.Read("identity"),words[2],bed,
                    Guid.NewGuid().ToString("N"), Environment.TickCount64 + 120000, start, until switch { "stay"=>Proposal.Never, "day"=>start+24, _=>start+8 });
                string training = Duties.Training(r.Read("trade"));
                int energy = r.WatchedAttributes.GetInt("village:energy");
                var decision = Task.Run(() => offer.Consider(training,energy));
                string name = r.GetName();
                _ = decision.ContinueWith(d => api.Logger.Warning("Village: {0} could not decide about an offer: {1}", name, d.Exception?.GetBaseException().ToString() ?? "it took too long"),
                    TaskContinuationOptions.NotOnRanToCompletion);
                pending = new Pending(r, who, offer, decision, ReferenceEquals(v,draft) ? draft : null);
                if (Founder.Here(who)) r.Listen(uid,60000); // #313. They do not walk off before it is settled.
                return $"Considering {offer.Ticket}. Review before confirming.";
            }
            Require(words.Length==2 && Guid.TryParseExact(words[1],"N",out _), "Review, confirm or end with the exact ticket.");
            var ticket = words[1];
            var previous = v.History.SingleOrDefault(g => g.Terms.Ticket == ticket);
            if (words[0] == "end")
            {
                Require(previous != null && (previous.Current(Hour) ||
                    (previous.AwaitingReceipt && !previous.Released)), "No active agreement.");
                Store(v,v.Release(uid,ticket).Vacate(previous.Terms.Person));
                pending = null;
                return "Agreement ended. Rights withdrawn."+CheckInterruptedDoor(previous,founder);
            }
            Require(words[0] is "review" or "confirm", "Unknown agreement action.");
            if (previous is { AwaitingReceipt:true,Released:false }) return "Pending confirmation. Receipt "+ticket;
            if (previous != null)
                return previous.Current(Hour) ? "Joined previously. Receipt " + ticket : "Closed receipt " + ticket;
            var pnd = pending;
            Require(pnd != null && pnd.Offer.Ticket == ticket && ReferenceEquals(pnd.Issuer,who), "No current matching offer.");
            Require(pnd.Offer.Revision==v.Revision, "Somebody joined or left the village since. Make the offer again.");
            Require(Environment.TickCount64 < pnd.Offer.Deadline, "The offer has run out. Make it again.");
            Require(Current(pnd.Person) && pnd.Person.Read("identity")==pnd.Offer.Person, "They are not here any more.");
            Require(Near(who,pnd.Person), $"{pnd.Person.GetName()} is too far away. Go closer.");
            Require(pnd.Decision.IsCompleted, "Decision pending.");
            if (!pnd.Decision.IsCompletedSuccessfully)
            {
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
                    "builder" => "Building in exchange for lodging.",
                    "guard" => "Keeping watch in exchange for lodging.",
                    "breeder" => "Looking after animals in exchange for lodging.",
                    "farmer" => "Farming in exchange for lodging.",
                    "butcher" => "Slaughtering in exchange for lodging.",
                    _ => Crafters.Of(t.Duty) is { } file ? char.ToUpperInvariant(file.Doing[0])+file.Doing[1..]+" in exchange for lodging." : "Workshop duty in exchange for lodging."
                };
                string bedAt = Location(new BlockPos(t.Bed.X,t.Bed.Y,t.Bed.Z,t.Bed.Dimension));
                if (t.Stays) return $"{pnd.Person.GetName()} accepts your offer in {v.Name}.\n{duty} No pay or meals.\n" +
                    $"From now on, until you end it   ·   Bed {bedAt}";
                string nextDay = Math.Floor(t.Ends / api.World.Calendar.HoursPerDay) > Math.Floor(t.Starts / api.World.Calendar.HoursPerDay)
                    ? " next day" : "";
                if (t.Nights) duty += " Full 24-hour agreement with a sleep window.";
                return $"{pnd.Person.GetName()} accepts your offer in {v.Name}.\n{duty} No pay or meals.\n" +
                    $"{Clock(t.Starts)} to {Clock(t.Ends)}{nextDay}   ·   Bed {bedAt}";
            }
            Require(reviewed == ticket, "Review accepted terms before confirming.");
            Require(!pnd.Person.Assigned && !pnd.Person.Settling, "Resident is busy.");
            Require(Villages.Of(api)?.Elsewhere(pnd.Person.Read("identity"),this) != true, "This resident lives in another village.");
            var next = v.Confirm(answer, uid, pnd.Person.Read("identity"),ticket,Environment.TickCount64,Hour,Available(v,who,t.Bed));
            if (draft!=null && ReferenceEquals(v,draft))
            {
                Store(null,draft);
                v=Read();
            }
            Store(v,next.Admission(t.Ticket,true));
            if (Founder.Here(who)) pnd.Person.Listen(uid); // They still answer before they go to work.
            pnd.Person.Forget();
            admitting.Add(ticket);
            _=Task.Run(()=>CompleteAdmission(answer,pnd.Person));
            bed = null;
            pending = null;
            return "Joined " + v.Name + ". Receipt " + ticket + ". Rights pending Society Sim confirmation.";
        }
    }
}
