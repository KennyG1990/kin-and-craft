using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #672. Coordinates potter firebrick restocking, natural fire clay gathering, and synthetic fire clay (flint calcining -> grinding -> mixing).
    internal sealed partial class Membership
    {
        bool NeedsGlassForFirebricks(Register v, IPlayer owner)
        {
            if (Alone)
                return Someone(v, "glass") && (Placed(v, Glassworks) || Furnace != null || BloomerySites(v).Length > 0 || Shut.Length > 0);
            return Members(v).Any(g => g.Terms.Duty == "glass" && g.Current(Hour)) &&
                (BloomerySites(v).Length > 0 || v.Workplaces?.Any(w => w.Duty == "glass") == true ||
                    SettlementScan.Stations(api, v.Centre).Any(s => s.Entity is BlockEntityBloomery));
        }

        int LacksBowlsForFirebricks(Register v, Workshop home, IPlayer owner)
        {
            if (Alone) return LacksBowls(v, owner);
            int wanted = StockLevel.Wanted(v.Wanted, Usual, "potter");
            int there = InStore(Trade.All["potter"], home, owner);
            return Math.Max(0, wanted - there) + Awaited(v, Trade.All["potter"], home, owner).Count;
        }

        IInventory[] AllBrickChests(Register v, IPlayer owner, Site include)
        {
            var sites = new HashSet<Site>();
            if (include != null) sites.Add(include);
            if (Alone)
            {
                foreach (var s in Stocks(v)) sites.Add(s);
            }
            else
            {
                foreach (var w in v.Workplaces ?? Array.Empty<Workshop>())
                    foreach (var p in w.Places.Values)
                        sites.Add(p);
                foreach (var s in SettlementScan.Stations(api, v.Centre))
                    if (s.Entity is BlockEntityGenericTypedContainer && !KeptOut(Place(s.At)))
                        sites.Add(Place(s.At));
            }
            var list = new List<IInventory>();
            foreach (var p in sites)
            {
                if (api.World.BlockAccessor.GetBlockEntity(Block(p)) is not BlockEntityGenericTypedContainer box) continue;
                if (api.World.AllOnlinePlayers.Any(pl => box.Inventory.HasOpened(pl))) return null;
                var inv = ChestAt(p, owner);
                if (inv != null) list.Add(inv);
            }
            return list.ToArray();
        }

        (Site At, IInventory Chest)[] ReachableBrickSources(Register v, Resident who, IPlayer owner, Site supply)
        {
            var can = Reach(who, owner, v.Centre);
            var sites = new HashSet<Site>();
            if (Alone)
            {
                foreach (var p in Stocks(v)) if (p != supply) sites.Add(p);
            }
            else
            {
                var otherSupplies = (v.Workplaces ?? Array.Empty<Workshop>())
                    .Where(w => w.Person != who.Read("identity"))
                    .SelectMany(w => w.Places.Where(kv => kv.Key != "store").Select(kv => kv.Value))
                    .ToHashSet();
                foreach (var w in v.Workplaces ?? Array.Empty<Workshop>())
                    if (w.Places.TryGetValue("store", out var st) && st != supply)
                        sites.Add(st);
                foreach (var s in SettlementScan.Stations(api, v.Centre))
                {
                    if (s.Entity is not BlockEntityGenericTypedContainer) continue;
                    var p = Place(s.At);
                    if (p != supply && !KeptOut(p) && !otherSupplies.Contains(p)) sites.Add(p);
                }
            }
            var found = new List<(Site At, IInventory Chest)>();
            foreach (var p in sites)
                if (can(p) && ChestAt(p, owner) is { } chest)
                    found.Add((p, chest));
            return found.ToArray();
        }

        int InProgressBricks(Register v)
        {
            int total = 0;
            foreach (var r in api.World.LoadedEntities.Values.OfType<Resident>().Where(r => r.Alive && Ours(r)))
            {
                if (r.OpenOrder is { Duty: "potter", More: true } note)
                    total += Math.Max(0, note.Count("bricks"));
                else
                    total += r.Carries().Where(s => !s.Empty && Resident.Plain(s) == Firebricks.BurnedBrick).Sum(s => s.StackSize);
            }
            return total;
        }

        static int CountPath(IEnumerable<IInventory> chests, string path) =>
            chests.SelectMany(c => c).Where(s => !s.Empty && Resident.Plain(s) == path).Sum(s => s.StackSize);

        static int CountPath(IInventory chest, string path) =>
            chest.Where(s => !s.Empty && Resident.Plain(s) == path).Sum(s => s.StackSize);

        bool FetchBrickItem(Register v, Resident who, string duty, IPlayer owner, Site supply, IInventory supplyChest,
            (Site At, IInventory Chest)[] sources, string path, int need, string label = null)
        {
            if (need <= 0 || !Fits(supplyChest, path)) return false;
            var best = sources
                .Select(c => (c.At, c.Chest, Have: CountPath(c.Chest, path)))
                .Where(c => c.Have > 0)
                .OrderByDescending(c => c.Have)
                .FirstOrDefault();
            if (best.Chest == null) return false;
            int space = supplyChest.Sum(s => s.Empty ? who.StackOf(path) :
                Resident.Plain(s) == path ? Math.Max(0, s.Itemstack.Collectible.MaxStackSize - s.StackSize) : 0);
            int load = Math.Min(Math.Min(need, best.Have), Math.Min(space, who.FreePockets(duty) * who.StackOf(path)));
            if (load <= 0) return false;
            who.StartErrand(duty, owner, new(best.At, supply, best.At == Trunk ? Shelf.House : Shelf.Common,
                new[] { new Parcel(Codes.Full(path), load, label ?? who.NameOf(path).ToLowerInvariant()) }));
            return true;
        }

        Site AnyQuern(Register v, Resident who, IPlayer owner, System.Func<Site, bool> can)
        {
            if (Quern(v, can) is { } own) return own;
            var people = api.World.LoadedEntities.Values.OfType<Resident>().Where(r => r != who && r.Alive).ToArray();
            return SettlementScan.Stations(api, v.Centre)
                .Where(s => s.Entity is Vintagestory.GameContent.BlockEntityQuern &&
                    Resident.Mills(api.World.BlockAccessor.GetBlock(s.At)) &&
                    !KeptOut(Place(s.At)) && !people.Any(r => r.Uses(Place(s.At))) &&
                    who.MayHandle(s.At, owner) && can(Place(s.At)))
                .Select(s => Place(s.At))
                .FirstOrDefault();
        }

        BlockPos CalcineFireFor(Register v, Resident who, IPlayer owner, System.Func<Site, bool> can)
        {
            var others = api.World.LoadedEntities.Values.OfType<Resident>().Where(r => r != who && r.Alive).ToArray();
            // #868. In a player's village flint and charcoal in a firepit belong to whoever put them there. Their own they know again after an interruption.
            var theirs = others.Append(who).Select(r => r.Read("calcines")).Where(at => at != "").ToHashSet();
            return SettlementScan.Stations(api, v.Centre)
                .Where(s => s.Entity is Vintagestory.GameContent.BlockEntityFirepit pit &&
                    (Alone || pit.Inventory.All(sl => sl.Empty) || theirs.Contains(Resident.Pit(s.At))) &&
                    !api.World.BlockAccessor.GetBlock(s.At).Code.Path.StartsWith("firepit-construct", StringComparison.Ordinal) &&
                    !pit.IsBurning && !pit.IsSmoldering &&
                    pit.Inventory.All(sl => sl.Empty || (sl == pit.fuelSlot && Resident.Plain(sl) == Coal.Good) || Resident.Plain(sl) is Firebricks.Flint or Firebricks.CalcinedFlint) &&
                    !KeptOut(Place(s.At)) && !others.Any(r => r.Uses(Place(s.At))) &&
                    who.MayHandle(s.At, owner) && can(Place(s.At)) && who.StaysDry(s.At))
                .OrderBy(s => s.At.DistanceSqTo(v.Centre.X, v.Centre.Y, v.Centre.Z))
                .Select(s => s.At)
                .FirstOrDefault();
        }

        internal int FirebrickBatchFor(Resident who)
        {
            if (who.Asked > 0 || who.Told || Read() is not { } v || Rights(v) is not { } owner) return 0;
            if (!Alone && StockLevel.Wanted(v.Wanted, Usual, "potter") == 0) return 0;
            var home = v.Home(who.Read("identity")) is { Duty: "potter" } own ? own : null;
            if (home?.Places.GetValueOrDefault("supply") is not { } supply || Looking(home)) return 0;
            if (LacksPot || LacksBowlsForFirebricks(v, home, owner) > 0 || !NeedsGlassForFirebricks(v, owner)) return 0;
            var allChests = AllBrickChests(v, owner, supply);
            if (allChests == null) return 0;
            int current = CountPath(allChests, Firebricks.BurnedBrick);
            int inProgress = InProgressBricks(v);
            if (CreativeConstruction)
                return Math.Min(Firebricks.BatchMax, Math.Max(0, Firebricks.Threshold - current - inProgress));
            var supplyChest = ChestAt(supply, owner);
            if (supplyChest == null) return 0;
            int rawInSupply = CountPath(supplyChest, Firebricks.RawBrick);
            int rawInVillage = CountPath(allChests, Firebricks.RawBrick);
            int fireClayInVillage = CountPath(allChests, Firebricks.FireClay);
            int batch = Firebricks.BatchSize(false, false, 0, true, current, inProgress, fireClayInVillage, rawInVillage);
            if (batch <= 0) return 0;
            if (rawInSupply >= batch) return batch;
            if (rawInSupply > 0)
            {
                int fireClayInSupply = CountPath(supplyChest, Firebricks.FireClay);
                bool canCraftMore = fireClayInSupply >= Firebricks.ClayPerBrick && Fits(supplyChest, Firebricks.RawBrick);
                bool canFetchMore = (rawInVillage > rawInSupply || fireClayInVillage > fireClayInSupply) &&
                    (Fits(supplyChest, Firebricks.RawBrick) || Fits(supplyChest, Firebricks.FireClay));
                if (!canCraftMore && !canFetchMore) return Math.Min(rawInSupply, batch);
            }
            return 0;
        }

        // #672. Prepares raw firebricks, natural fire clay, or synthetic fire clay (flint -> calcined -> powder -> clay-fire).
        bool ForFirebricks(Register v, Resident who, string duty, Workshop home, IPlayer owner)
        {
            if (duty != "potter" || who.Asked > 0 || who.Told ||
                home?.Places.GetValueOrDefault("supply") is not { } supply || Looking(home) ||
                ChestAt(supply, owner) is not { } supplyChest || who.FreePockets(duty) == 0)
                return false;
            if (!Alone && StockLevel.Wanted(v.Wanted, Usual, "potter") == 0) return false;
            if (LacksPot || LacksBowlsForFirebricks(v, home, owner) > 0 || !NeedsGlassForFirebricks(v, owner)) return false;

            var allChests = AllBrickChests(v, owner, supply);
            if (allChests == null) return false;
            int current = CountPath(allChests, Firebricks.BurnedBrick);
            int inProgress = InProgressBricks(v);
            int deficit = Firebricks.Threshold - current - inProgress;
            if (deficit <= 0) return false;

            var sources = ReachableBrickSources(v, who, owner, supply);
            var coalSources = NoFire(v, duty, sources);
            var reachableChests = sources.Select(s => s.Chest).Prepend(supplyChest).ToArray();
            int rawInSupply = CountPath(supplyChest, Firebricks.RawBrick);
            int rawInVillage = CountPath(reachableChests, Firebricks.RawBrick);
            int fireClayInSupply = CountPath(supplyChest, Firebricks.FireClay);
            int fireClayInVillage = CountPath(reachableChests, Firebricks.FireClay);
            int batch = Firebricks.BatchSize(false, false, 0, true, current, inProgress, fireClayInVillage, rawInVillage);

            // Tier 1: raw bricks already available or craftable from fire clay.
            if (batch > 0)
            {
                if (rawInSupply >= batch) return false; // Ready for kiln via Needs("potter").
                if (FetchBrickItem(v, who, duty, owner, supply, supplyChest, sources, Firebricks.RawBrick, batch - rawInSupply, "raw firebricks"))
                    return true;
                int needRaw = Firebricks.RawToCraft(batch, rawInVillage);
                if (needRaw > 0)
                {
                    if (fireClayInSupply >= Firebricks.ClayPerBrick && Fits(supplyChest, Firebricks.RawBrick))
                    {
                        int craft = Math.Min(needRaw, fireClayInSupply / Firebricks.ClayPerBrick);
                        var work = Handwork.Of(Firebricks.RawBrick);
                        if (work != null && who.Make(duty, owner, supply, supply, new(work, craft))) return true;
                    }
                    int clayNeed = needRaw * Firebricks.ClayPerBrick - fireClayInSupply;
                    if (FetchBrickItem(v, who, duty, owner, supply, supplyChest, sources, Firebricks.FireClay, clayNeed, "fire clay"))
                        return true;
                }
                if (rawInSupply > 0) return false; // Fire whatever raw bricks sit in supply.
            }

            // Tier 2: dig natural fire clay when in reach.
            var people = api.World.LoadedEntities.Values.OfType<Resident>().Where(r => r != who && r.Alive && Ours(r)).ToArray();
            if (Fits(supplyChest, Firebricks.FireClay) &&
                Patch(Look(v), v, who, owner, Firebricks.FireClay, supply, people) is { } fireClayPatch)
                return who.Gather(duty, owner, supply, fireClayPatch.At, Firebricks.FireClay,
                    Math.Min(Firebricks.BatchMax * Firebricks.ClayPerBrick, Find.For(Firebricks.FireClay).Trip));

            // Tier 3: synthetic fire clay (craft_clay -> grind_flint -> calcine_flint).
            int blueClay = CountPath(reachableChests, "clay-blue");
            int redClay = CountPath(reachableChests, "clay-red");
            int regularClay = Math.Max(blueClay, redClay);
            int powderFlint = CountPath(reachableChests, Firebricks.PowderFlint);
            int calcinedFlint = CountPath(reachableChests, Firebricks.CalcinedFlint);
            int rawFlint = CountPath(reachableChests, Firebricks.Flint);
            int charcoalInSupply = CountPath(supplyChest, Coal.Good);
            int charcoal = charcoalInSupply + coalSources.Sum(c => CountPath(c.Chest, Coal.Good));
            string step = Firebricks.NextSynthStep(false, false, 0, true, current, inProgress, fireClayInVillage, rawInVillage,
                regularClay, powderFlint, calcinedFlint, rawFlint, charcoal);
            var can = Reach(who, owner, v.Centre);

            if (step == "craft_clay")
            {
                int needBatches = Math.Max(1, (Math.Min(Firebricks.BatchMax, deficit) * Firebricks.ClayPerBrick + Firebricks.SynthClayOut - 1) / Firebricks.SynthClayOut);
                string regClay = Firebricks.PickRegularClay(blueClay, redClay);
                if (CountPath(supplyChest, Firebricks.PowderFlint) < 1 &&
                    FetchBrickItem(v, who, duty, owner, supply, supplyChest, sources, Firebricks.PowderFlint, needBatches, "powdered flint"))
                    return true;
                if (regClay != null && CountPath(supplyChest, regClay) < Firebricks.SynthClayOut &&
                    FetchBrickItem(v, who, duty, owner, supply, supplyChest, sources, regClay, needBatches * Firebricks.SynthClayOut - CountPath(supplyChest, regClay)))
                    return true;
                int supplyBlue = CountPath(supplyChest, "clay-blue");
                int supplyRed = CountPath(supplyChest, "clay-red");
                int supplyPowder = CountPath(supplyChest, Firebricks.PowderFlint);
                string haveClay = Firebricks.PickRegularClay(supplyBlue, supplyRed);
                if (haveClay != null && supplyPowder >= 1 && Fits(supplyChest, Firebricks.FireClay))
                {
                    int batches = Firebricks.SynthClayBatches(haveClay == "clay-blue" ? supplyBlue : supplyRed, supplyPowder, deficit);
                    var have = new Dictionary<string, int> { [haveClay] = Firebricks.SynthClayOut * batches, [Firebricks.PowderFlint] = supplyPowder };
                    var work = Handwork.Of(Firebricks.FireClay, have: have);
                    if (batches > 0 && work != null && who.Make(duty, owner, supply, supply, new(work, batches))) return true;
                }
            }
            else if (step == "grind_flint")
            {
                if (AnyQuern(v, who, owner, can) is { } quern && Fits(supplyChest, Firebricks.PowderFlint))
                {
                    var from = sources.Prepend((At: supply, Chest: supplyChest))
                        .Select(c => (c.At, c.Chest, Have: CountPath(c.Chest, Firebricks.CalcinedFlint)))
                        .Where(c => c.Have > 0)
                        .OrderByDescending(c => c.At == supply)
                        .ThenByDescending(c => c.Have)
                        .FirstOrDefault();
                    if (from.Chest != null)
                    {
                        who.GrindFlint(duty, owner, from.At, quern, supply, Math.Min(6, from.Have));
                        return true;
                    }
                }
            }
            else if (step == "calcine_flint")
            {
                int flintToBurn = Firebricks.CalcineBatch(rawFlint, charcoal, deficit);
                int coalNeed = Firebricks.CalcineFuel(flintToBurn);
                if (flintToBurn > 0 && who.FreePockets(duty) >= 4 && CalcineFireFor(v, who, owner, can) is { } fire)
                {
                    if (CountPath(supplyChest, Firebricks.Flint) < flintToBurn &&
                        FetchBrickItem(v, who, duty, owner, supply, supplyChest, sources, Firebricks.Flint, flintToBurn - CountPath(supplyChest, Firebricks.Flint), "flint"))
                        return true;
                    if (charcoalInSupply < coalNeed &&
                        FetchBrickItem(v, who, duty, owner, supply, supplyChest, coalSources, Coal.Good, coalNeed - charcoalInSupply, "charcoal"))
                        return true;
                    var light = supplyChest.Where(s => !s.Empty && (Resident.Plain(s) == "firestarter" || Resident.Lit(s)))
                        .OrderBy(s => !Resident.Lit(s)).FirstOrDefault();
                    if (light == null)
                    {
                        if (FetchBrickItem(v, who, duty, owner, supply, supplyChest, sources, "firestarter", 1, "firestarter"))
                            return true;
                        if (Alone && Prepare(who, duty, owner, reachableChests.Length > 0 ? sources.Prepend((At: supply, Chest: supplyChest)).ToArray() : Array.Empty<(Site, IInventory)>(), "firestarter", v, 1, supply))
                            return true;
                        return false;
                    }
                    who.CalcineFlint(duty, owner, supply, fire, supply, flintToBurn, coalNeed, light);
                    return true;
                }
            }

            // Tier 4: camp fallback gathering for missing regular clay or flint when a quern is available.
            if (Alone && step == null && AnyQuern(v, who, owner, can) != null)
            {
                if (regularClay < Firebricks.SynthClayOut)
                {
                    foreach (string clay in new[] { "clay-blue", "clay-red" })
                        if (Fits(supplyChest, clay) && Patch(Look(v), v, who, owner, clay, supply, people) is { } patch)
                            return who.Gather(duty, owner, supply, patch.At, clay,
                                Math.Min(Firebricks.BatchMax * Firebricks.ClayPerBrick, Find.For(clay).Trip));
                }
                if (rawFlint < 1 && powderFlint == 0 && calcinedFlint == 0 && charcoal >= Firebricks.CalcineFuel(1) &&
                    Fits(supplyChest, Firebricks.Flint) && Patch(Look(v), v, who, owner, Firebricks.Flint, supply, people) is { } flintPatch)
                    return who.Gather(duty, owner, supply, flintPatch.At, Firebricks.Flint,
                        Math.Min(6, Find.For(Firebricks.Flint).Trip));
            }
            return false;
        }
    }

    public partial class Resident
    {
        internal void GrindFlint(string duty, IPlayer owner, Site from, Site quern, Site to, int count) =>
            StartAside(Society.Actions.MakeJob(duty, NewTicket()), owner,
                new() { ["goods"] = Block(from), ["tools"] = Block(quern), ["store"] = Block(to) },
                new[] { new Parcel(Codes.Full(Firebricks.CalcinedFlint), count, "calcined flint") },
                null, Firebricks.PowderFlint);

        internal void CalcineFlint(string duty, IPlayer owner, Site chest, BlockPos fire, Site to, int flintCount, int charcoalCount, ItemSlot light) =>
            StartAside(Society.Actions.MakeJob(duty, NewTicket()), owner,
                new() { ["goods"] = Block(chest), ["tools"] = fire, ["store"] = Block(to) },
                new[]
                {
                    new Parcel(Codes.Full(Firebricks.Flint), flintCount, "flint"),
                    new Parcel(Codes.Full(Coal.Good), charcoalCount, "charcoal"),
                    new Parcel(SmithCode(light), 1, Lit(light) ? "torch" : "firestarter")
                },
                null, Firebricks.CalcinedFlint);

        internal static string Pit(BlockPos at) => $"{at.X},{at.Y},{at.Z},{at.dimension}";

        // Heats raw flint over charcoal (1300 C >= 1000 C) until calcined-flint is ready, then collects output and tools.
        bool Calcine(Execution a, SideJob b, IPlayer owner)
        {
            var pit = World.BlockAccessor.GetBlockEntity(a.Site) as BlockEntityFirepit ?? throw new InvalidOperationException("The fire is gone");
            var pockets = Pockets(b.Pack, b.Job.Duty).ToArray();
            ItemSlot Mine(System.Func<ItemSlot, bool> what) => pockets.FirstOrDefault(s => !s.Empty && what(s));
            void Done() { pit.MarkDirty(true); foreach (var s in pockets) s.MarkDirty(); Carrier().storeInv(); KeepOrder(b.Job.Duty); }
            void Take(ItemSlot from)
            {
                foreach (var to in pockets.Where(s => !s.Empty && s.CanTakeFrom(from)).Concat(pockets.Where(s => s.Empty)).ToArray())
                    if (!from.Empty) from.TryPutInto(World, to, from.StackSize);
                VerifyCook(from.Empty, "My pack is full");
            }
            bool Smoulders() => pit.IsBurning || pit.IsSmoldering && !pit.fuelSlot.Empty;
            var raw = Mine(s => Plain(s) == Firebricks.Flint);
            var coal = Mine(s => Plain(s) == Coal.Good);
            bool hasFuel = !pit.fuelSlot.Empty || coal != null;

            if (pit.inputSlot.Empty && raw != null && (hasFuel || Smoulders()))
            {
                if (!Smoulders() && !Dry(a, a.Site, HoursOf(240))) return false;
                Write("unsettled", a.Intent.Token);
                Write("calcines", Pit(a.Site));
                raw.TryPutInto(World, pit.inputSlot, raw.StackSize);
                VerifyCook(pit.canSmeltInput(), "Over a fire flint does not calcine");
                Done();
            }
            if (coal != null && (pit.fuelSlot.Empty || pit.fuelSlot.CanTakeFrom(coal)))
            {
                var props = coal.Itemstack.Collectible.GetCombustibleProperties(World, coal.Itemstack, null);
                VerifyCook(props != null && props.BurnTemperature >= Firebricks.MinCalcineTemp, "Fuel is not hot enough to calcine flint");
                Write("unsettled", a.Intent.Token);
                coal.TryPutInto(World, pit.fuelSlot, coal.StackSize);
                Done();
            }
            if (!pit.inputSlot.Empty)
            {
                if (!Smoulders() && pit.fuelSlot.Empty)
                {
                    Write("unsettled", a.Intent.Token);
                    foreach (var from in new[] { pit.outputSlot, pit.inputSlot }.Where(s => !s.Empty).ToArray()) Take(from);
                    Done();
                }
                else
                {
                    Write("activity", $"Calcining flint · {pit.InputStackTemp:0} C");
                    FirepitBurns(a, pit, 180, () => Strike(pockets), Plain(pit.outputSlot) == Firebricks.CalcinedFlint);
                    return false;
                }
            }
            if (!pit.outputSlot.Empty || Plain(pit.fuelSlot) == Coal.Good)
            {
                Write("unsettled", a.Intent.Token);
                if (!pit.outputSlot.Empty) Take(pit.outputSlot);
                if (Plain(pit.fuelSlot) == Coal.Good) Take(pit.fuelSlot);
                Done();
            }
            Write("calcines", "");
            b.Goods = pockets.Where(s => !s.Empty)
                .GroupBy(SmithCode)
                .OrderByDescending(g => Codes.Short(g.Key) == Firebricks.CalcinedFlint)
                .Select(g => new Parcel(g.Key, g.Sum(s => s.StackSize), Thing(g.First().Itemstack.GetName())))
                .ToArray();
            VerifyCook(b.Goods.Length > 0, "There is nothing to bring home");
            return true;
        }
    }
}
