using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #875. What somebody can want a building of the pattern book for. Called: how they say it. Group: all of this group of the book, or null where it is a finer choice.
    internal sealed record Purpose(string Name,string Called,Predicate<Pattern> Fits,string Group=null)
    {
        internal string Trade {get;init;} // Who works in it, when it is for one trade.
        internal Use Needs {get;init;} // What has to stand in its rooms for that.
    }

    internal static class Purposes
    {
        static Purpose Whole(string group,string name,string called) => new(name,called,p=>p.Group==group,group);
        static readonly Purpose[] groups=
        {
            Whole("home","house","a house"), Whole("empty","shell","a house that they furnish themselves"), Whole("levels","house on levels","a house on several levels"), Whole("hall","house with a hallway","a house around a hallway"),
            Whole("hearth","house around a hearth","a house around a large hearth"), Whole("balcony","house with a balcony","a house with a balcony or a veranda"), Whole("spiral","house with winding stairs","a house with winding stairs"),
            Whole("antechamber","house with an antechamber","a house with a room before the others"), Whole("basement","house over a cellar","a house over a cellar"),
            Whole("workshop","workshop","a workshop"), Whole("storage","storehouse","a storehouse"), Whole("community","house for everybody","a house for everybody"),
            Whole("barn","farm building","a building for the harvest or for animals"), Whole("farm","farm","a farm"), Whole("pen","yard for animals","a yard for animals"), Whole("field","field","a field or a garden"), Whole("glasshouse","glasshouse","a glasshouse"),
            Whole("outdoors","square","a square or a green"), Whole("way","path","a path"), Whole("bridge","bridge","a bridge"), Whole("gully","waterside","a building by the water"),
            Whole("defence","fortification","a guard house or a gate"), Whole("outpost","outpost","an outpost"), Whole("tower","tower","a tower"),
            Whole("hillside","house on a slope","a building on a slope"), Whole("mountain","hall in the rock","a hall in the rock"), Whole("tunnel","tunnel","a tunnel"), Whole("secret","hidden room","a house with a hidden room"), Whole("maze","maze","a maze")
        };

        static bool Indoors(Pattern p) => !p.Lives && p.Modules.Any(m=>m.Closed);
        // Somebody works there and nobody sleeps, and everything that the trade needs stands behind walls. What only another trade works at is not in there.
        static readonly (string Trade,string Kind)[] stations={("smith","anvil"),("smith","forge"),("glass","bloomery"),("baker","oven"),("potter","pit")};
        static Purpose Shop(string trade,params (string Kind,int Count)[] needs) => new("closed workshop for "+trade,"a closed workshop for a "+(trade=="glass" ? "glassmaker" : trade=="arborist" ? "wood cutter" : trade),
            p=>p.Group is "workshop" or "storage" or "levels" or "farm" && !p.Lives && p.Trades.Contains(trade) && stations.All(s=>s.Trade==trade || p.Of(s.Kind)==0) && needs.All(n=>(n.Kind=="pit" ? p.Of(n.Kind) : p.Inside(n.Kind))>=n.Count)) /* A pit kiln burns in the open. */ {Trade=trade,Needs=new(trade+" workshop",needs)};
        static readonly Purpose[] finer=
        {
            // The same things as in the open shelters of these trades: see Membership.Craft.
            Shop("smith",("anvil",1),("forge",1),("mold",1),("firepit",1),("chest",3)), Shop("potter",("pit",1),("chest",2)), Shop("baker",("oven",1),("chest",2)), Shop("glass",("bloomery",1),("chest",2)),
            Shop("cook",("firepit",1),("chest",2)), Shop("butcher",("chest",1)), Shop("builder",("chest",2)), Shop("arborist",("chest",2)), Shop("weaver",("chest",2)),
            new("barn","a barn",p=>p.Group is "barn" or "farm" or "hillside" && Indoors(p) && p.Says("barn")),
            new("granary","a granary",p=>p.Group is "barn" or "farm" or "storage" or "hillside" && !p.Lives && new[] {"granary","corn crib","rice store","grain"}.Any(p.Says)),
            // A roof over the animals. A fold or a yard alone is none.
            new("stable","a stable",p=>p.Group is "barn" or "farm" or "pen" && !p.Lives && p.Modules.Any(m=>m.Keeps.Length>0 && m.Covered)),
            new("hall","a hall for everybody",p=>p.Group is "community" or "levels" or "mountain" or "hearth" && Indoors(p) && p.Says("hall")),
            new("watchtower","a watchtower",p=>p.Group is "defence" or "tower" or "outpost" && !p.Lives && new[] {"watch","signal","beacon","lookout"}.Any(p.Says))
        };
        internal static readonly Purpose[] All=finer.Concat(groups).ToArray();
        internal static Purpose Of(string name) => All.FirstOrDefault(p=>p.Name==name);
        internal static Purpose Workshop(string trade) => finer.FirstOrDefault(p=>p.Trade==trade);
        // What a whole group is good for. Every group has one, so nothing in the book is out of reach for good.
        internal static Purpose Group(string group) => groups.FirstOrDefault(p=>p.Group==group);
    }
}
