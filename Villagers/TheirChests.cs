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
        // The chest that the builder takes the goods from. With several builders it is that of the first one, as in a camp.
        Site Bench(Register v) => (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="builder" && w.Places.ContainsKey("supply")).OrderBy(w=>v.Active(w.Person,Hour)==null).Select(w=>w.Places["supply"]).FirstOrDefault();

        // The first chest that somebody who lives there works from.
        Site FirstChest(Register v) => (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>v.Active(w.Person,Hour)!=null).SelectMany(w=>new[] {"supply","store",Trade.Chest,"tools"}.Select(k=>w.Places.GetValueOrDefault(k)))
            .FirstOrDefault(p=>p!=null && api.World.BlockAccessor.GetBlockEntity(Block(p)) is Vintagestory.GameContent.BlockEntityGenericTypedContainer);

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

        // Where food lies in a village of a player: also with those who work with it.
        IEnumerable<Site> Larders(Register v) => Alone ? Array.Empty<Site>() : (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty is "cook" or "baker" or "butcher" or "farmer")
            .SelectMany(w=>w.Places.Where(p=>p.Key is "store" or "supply" or Trade.Chest).Select(p=>p.Value));
    }
}
