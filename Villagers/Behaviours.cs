using System.Linq;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #517. The game tells players about new entities on a thread of its own, and goes through their behaviours for that. When the
    // list changes meanwhile the players hear nothing about any of them. So it never changes: a new one takes its place.
    internal static class Behaviours
    {
        internal static void Add(Entity to,EntityBehavior made,string instead=null)
        {
            var all=to.SidedProperties.Behaviors.Where(b=>instead==null || b.PropertyName()!=instead).Append(made).ToList();
            to.SidedProperties.Behaviors=all;
            if (to.Api is ICoreServerAPI) to.CacheServerBehaviors();
        }
    }
}
