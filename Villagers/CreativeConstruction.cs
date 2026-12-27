using System;
using System.Linq;
using System.Collections.Generic;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #710. Only the source of building blocks changes. Founder.Of still supplies
        // the survival-mode identity for claims, stations and every placement (#267).
        internal bool CreativeConstruction
        {
            get
            {
                if (Begun is not { Length: >0 } uid) return false;
                if (uid.StartsWith(Founder.Itself,StringComparison.Ordinal))
                    return api.WorldManager.CurrentPlayStyle?.Code=="creativebuilding";
                return api.World.AllOnlinePlayers.Any(p=>p.PlayerUID==uid &&
                    p.WorldData?.CurrentGameMode==EnumGameMode.Creative);
            }
        }

        string[] catalogue;
        internal Load Palette(Building house,Plan plan)
        {
            // Use the same style, matching roof pieces and previous choices as the
            // camp's first house. Include our own two gate components.
            catalogue??=Load.Local(api.World.Blocks.Where(b=>b?.Code?.Domain=="game" && b.Id!=0 &&
                    (b.CreativeInventoryTabs?.Length>0 || b.CreativeInventoryStacks?.Length>0))
                .OrderBy(b=>b.CreativeInventoryTabs?.Length>0 ? 0 : 1).Select(b=>b.Code.Path)
                .Concat(new[] {"firewood","drygrass",DrawGate.Bar,DrawGate.Winch})
                .OrderBy(code=>code.Contains("-thatch-") ? 0 : 1),"granite","oak");
            var (first,then,made)=Load.Brought(plan,plan.Pieces,0,catalogue,out var missing,house.Used);
            foreach (var (code,count) in then) first[code]=first.GetValueOrDefault(code)+count;
            return new Load(first,made,missing.ToDictionary(k=>k,k=>1));
        }
    }
}
