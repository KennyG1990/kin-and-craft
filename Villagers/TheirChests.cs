using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    // #892. Every village acts by itself from the first person on, whoever founded it. What a player asks for comes first. The one thing that differs is what belongs to whom: the chests in a camp
    // belong to all of them, and in a village of a player those that the player put up are the player's.
    internal sealed partial class Membership
    {
        // The chest that the builder takes the goods from. With several builders it is that of the first one, as in a camp. As long as no builder has one, they gather for their first house in
        // the chest that all of them use (#902).
        Site Bench(Register v) => (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="builder" && w.Places.ContainsKey("supply")).OrderBy(w=>v.Active(w.Person,Hour)==null).Select(w=>w.Places["supply"]).FirstOrDefault()
            ?? (Rising(v)!=null ? FirstChest(v) : null);

        // The first chest that somebody who lives there works from. A cook without a fire has no workplace, and nobody could lay one without a place for the wood. So as long as nobody works
        // from a chest it is the nearest one that stands in the open. One under a roof may be the player's own.
        // #941. The basket of the first builder has only eight slots, and is the last choice.
        Site FirstChest(Register v)
        {
            if (CottageRises(v)) return null;
            var theirs=Worked(v);
            return theirs.FirstOrDefault(NoBasket) ?? OpenChest(v) ?? theirs.FirstOrDefault();
        }
        Site[] Worked(Register v) => (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>v.Active(w.Person,Hour)!=null).SelectMany(w=>new[] {"supply","store",Trade.Chest,"tools"}.Select(k=>w.Places.GetValueOrDefault(k))).Where(p=>p!=null && IsChest(p)).ToArray();
        bool NoBasket(Site p) => api.World.BlockAccessor.GetBlock(Block(p)).FirstCodePart()!="stationarybasket";
        // #943. Only for lack of another one do all of them use this chest. The first one who can work from it does, whatever their trade is, and it stays the chest of all.
        bool Stopgap(Register v,Site p) => Villages.Of(api)?.CampOf(v.Id)?.Heap==null && !Worked(v).Any(NoBasket) && p==OpenChest(v);
        bool IsChest(Site p) => api.World.BlockAccessor.GetBlockEntity(Block(p)) is Vintagestory.GameContent.BlockEntityGenericTypedContainer;

        const int LookAround=10000; // Milliseconds. It goes through all that stands in the village.
        (long Until,Site At) outside;
        Site OpenChest(Register v)
        {
            long now=api.World.ElapsedMilliseconds;
            if (now<outside.Until && (outside.At==null || IsChest(outside.At))) return outside.At;
            var seen=SettlementScan.Stations(api,v.Estate).ToArray();
            var stations=seen.Select(s=>(Kind:Resident.StationKind(s.Entity),At:Place(s.At))).Where(s=>s.Kind is not (null or "chest")).ToArray();
            // #943. One that is filled for the station beside it comes last. As the chest of all of them nobody could work from it.
            outside=(now+LookAround,seen.Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityGenericTypedContainer && !KeptOut(Place(s.At)) &&
                    api.World.BlockAccessor.GetBlock(s.At).FirstCodePart()=="chest" && api.World.BlockAccessor.GetRainMapHeightAt(s.At)<=s.At.Y)
                .OrderBy(s=>TradePlaces.Meant(Place(s.At),((Vintagestory.GameContent.BlockEntityGenericTypedContainer)s.Entity).Inventory.Select(Resident.Stocked).ToArray(),stations))
                .ThenBy(s=>s.At.DistanceTo(Block(v.Centre))).Select(s=>Place(s.At)).FirstOrDefault());
            return outside.At;
        }

        // The chests of a player are the player's. All of them use only those that they put up themselves, and those in the houses that they built for themselves.
        (Register Of,HashSet<Site> All) indoors;
        bool Common(Site p)
        {
            if (Alone || Spares.Contains(p)) return true;
            if (Read() is not { } v) return false;
            if (!ReferenceEquals(indoors.Of,v))
                indoors=(v,(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Done && b.Land && !b.Asked && !b.Quit && !b.Room).SelectMany(b=>
                {
                    try { return Standing(b).Pieces.Where(q=>q.Role=="chest").Select(q=>new Site(q.At.X,q.At.Y,q.At.Z,b.At.Dimension)).ToArray(); }
                    catch (InvalidOperationException) { return Array.Empty<Site>(); } // Its plan is not here any more.
                }).ToHashSet());
            return indoors.All.Contains(p);
        }

        // #902. The closed room of a player's house in which this stands, and whether there is a bed in it and none of the people sleeps there. 0 in the open, in what the people built for themselves, and in a camp.
        // The village looks at new buildings only now and then. A chest under a roof that it has not looked at since then may be the player's as well.
        long seenSince=-1; // When the last look that is done began.
        readonly Dictionary<Site,long> roofed=new();
        internal (int Room,bool Slept) HouseRoom(Site p)
        {
            if (Alone || Common(p)) return default;
            if (Map.At(new(p.X,p.Y,p.Z))?.Room is { } room) return room.Shape is { Cover: Cover.Closed } shape ? (room.Id,shape.Count("bed")>0 && !SleepIn(room)) : default;
            if (api.World.BlockAccessor.GetRainMapHeightAt(Block(p))<=p.Y) return default;
            if (!roofed.TryGetValue(p,out long since)) roofed[p]=since=api.World.ElapsedMilliseconds;
            return seenSince>since ? default : (-1,true);
        }

        (long Until,HashSet<KnownRoom> Rooms) bedrooms=(0,new());
        bool SleepIn(KnownRoom room)
        {
            long now=api.World.ElapsedMilliseconds;
            if (now>=bedrooms.Until && Read() is { } v)
                bedrooms=(now+2000,Members(v).Select(g=>g.Terms.Bed).Where(p=>p!=null).Select(p=>Map.At(new(p.X,p.Y,p.Z))?.Room).Where(r=>r!=null).ToHashSet());
            return bedrooms.Rooms.Contains(room);
        }

        // Nobody opens a chest in a room where only the player sleeps, for a building site or for anything else. The one that somebody works from is not meant.
        internal bool InBedroom(Site p) => p!=null && !Alone && Read()?.Workplaces?.Any(w=>w.Places.ContainsValue(p))!=true && HouseRoom(p).Slept;

        // Where food lies in a village of a player: also with those who work with it.
        IEnumerable<Site> Larders(Register v) => Alone ? Array.Empty<Site>() : (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty is "cook" or "baker" or "butcher" or "farmer")
            .SelectMany(w=>w.Places.Where(p=>p.Key is "store" or "supply" or Trade.Chest).Select(p=>p.Value));
    }
}
