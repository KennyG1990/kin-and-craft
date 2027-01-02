using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // One kind of thing that somebody carries. Holds is what has to be in it.
    internal sealed record Parcel(string Code,int Count,string Name,string Holds=null)
    {
        static readonly string[] Uncounted={"firewood","charcoal","clay","grass","glass","quartz","grain","flour","bricks","nuggets","sticks","logs","hay","planks","stones","flint","seeds","earth"};
        static readonly string[] Several={"bricks","nuggets","sticks","logs","planks","stones","seeds"}; // Of these there can be a single one.
        static readonly string[] MorePlurals={"reeds","boards","materials","fibers","berries"};
        string Called => Count==1 && !string.IsNullOrEmpty(Name) && Several.Any(s => Name.EndsWith(s, StringComparison.OrdinalIgnoreCase)) ? Name[..^1] : Name ?? "";
        internal static string None(string name) => $"There {(Several.Any(name.EndsWith) ? "are" : "is")} no {name}"; // #695
        internal bool Plural => !string.IsNullOrEmpty(Name) && (Several.Any(s => Name.EndsWith(s, StringComparison.OrdinalIgnoreCase)) ||
            MorePlurals.Any(s => Name.EndsWith(s, StringComparison.OrdinalIgnoreCase)));
        internal string NoneLeft(string shop) => $"There {(Plural ? "are" : "is")} no {Name} left in {shop}";
        internal string NotEnough(string shop) => $"There {(Plural ? "are" : "is")} not enough {Name} left in {shop}";
        internal static bool IsShortage(string reason) => !string.IsNullOrEmpty(reason) &&
            (reason.StartsWith("There is no", StringComparison.Ordinal) || reason.StartsWith("There are no", StringComparison.Ordinal)) &&
            reason.Contains(" left in ", StringComparison.Ordinal);
        public override string ToString()
        {
            if (Meat.Called(Code, Count) is { } meat) return meat;
            string name = Name ?? "";
            return $"{Count} {(Count == 1 ? Called : Uncounted.Any(u => name.EndsWith(u, StringComparison.OrdinalIgnoreCase)) ? name : Many(name))}";
        }
        // Two torches (extinguished).
        internal static string Many(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int at=name.IndexOf(" (",StringComparison.Ordinal);
            var (what,more)=at<0 ? (name,"") : (name[..at],name[at..]);
            if (what.EndsWith("glass",StringComparison.OrdinalIgnoreCase)) return what+more;
            return (what.EndsWith("berry",StringComparison.Ordinal) ? what[..^1]+"ies" : what.EndsWith("ch",StringComparison.Ordinal) || what.EndsWith("sh",StringComparison.Ordinal) || what.EndsWith('x') ? what+"es" : what+"s")+more;
        }
    }

    // The store chest of one workplace, or the chest that somebody's furniture was in.
    internal sealed record Shelf(Site At,string Owner,Stock[] Goods)
    {
        internal const string Moved=""; // The owner of that chest.
        internal const string Common="*"; // It belongs to all of them.
        internal const string House="#"; // What the builder builds with.
        internal const string Oven="="; // #622. Bread that somebody left behind in there.
        internal const string Furnace="|"; // #673, #683. An abandoned bloomery taken down for its glass and bricks.
        internal const string Loose="%"; // A chest that nobody needs any more, once there is a store.
        internal const string Hay="+"; // #366. It goes from there into the trough.
        internal const string Game="^"; // #203. They hunt it.
        internal const string Pond="@"; // #703. Fish out of their own pond.
        internal const string Stock="!"; // #205. An animal out of their own pen.
        internal const string Wild="~"; // #365. It is an animal, and it comes from around the village.
        internal static string ShopName(string whose, string selfName) => whose switch
        {
            Hay => "the hay chest",
            Moved => "the chest with my things",
            Common => "the chest with our finds",
            House => "the building materials",
            Furnace => "the old furnace",
            Loose => "the old chest",
            null => "my store",
            _ when whose == selfName => "my store",
            _ => whose + "'s store"
        };
    }

    // #187. Something that is missing at a workplace lies in a store of the same village.
    internal sealed record Errand(Site From,Site To,string Owner,Parcel[] Goods)
    {
        internal const int Orders=4; // They bring enough for some orders at once, because they walk far for it.
        internal string List => string.Join(" and ",Goods.Select(g=>g.ToString()));

        // What one order needs that is not there. A place with nothing known about it needs nothing yet. Vessels are buckets
        // with something in them. Those are only for somebody who moves their own things into a room.
        internal static (string Place,Good What,int Short)[] Missing(Trade trade,IReadOnlyDictionary<string,Stock[]> own,bool vessels=false) => trade.Goods
            .Where(g=>g.Count>0 && (g.Holds==null || vessels) && (g.Fits==null || g.Code!="") && own.ContainsKey(g.Place) &&
                !own[g.Place].Any(s=>TradePlaces.Is(s,g) && s.Count>=g.Count && s.Left>g.Uses))
            // What they bring goes on the biggest stack.
            .Select(g=>(g.Place,g,g.Count-(g.Uses>0 ? 0 : own[g.Place].Where(s=>TradePlaces.Is(s,g)).Select(s=>s.Count).DefaultIfEmpty().Max()))).ToArray();

        // Another tool does as well (#640). Of goods an order takes one kind.
        static IEnumerable<Stock> Of(Stock[] goods,Good g) => goods.Where(s=>TradePlaces.Is(s,g.Uses>0 ? g : g with {Or=null}) && s.Left>g.Uses);

        // The best way for one villager. Promised is what others are already on their way for. Pockets is how many
        // stacks they can carry. Others is what their neighbours lack for one order, which they leave there if there is
        // enough. Null when nothing that they need lies in any store, or there is no room for it.
        internal static Errand Plan(Trade trade,IReadOnlyDictionary<string,Site> places,IReadOnlyDictionary<string,Stock[]> own,
            IEnumerable<Shelf> stores,Func<Site,string,int> promised,int pockets,Func<string,int> others=null)
        {
            var shelves=stores.ToArray();
            int Free(Shelf shelf,Good g) => g.Holds!=null && shelf.Owner!=Shelf.Moved ? 0 : Of(shelf.Goods,g).GroupBy(s=>s.Code).Select(k=>Math.Max(0,k.Sum(s=>s.Count)-promised(shelf.At,k.Key))).DefaultIfEmpty().Max();
            var found=new List<(Errand Way,int Kinds,int Far)>();
            foreach (var need in Missing(trade,own,true).GroupBy(m=>m.Place))
            {
                var (to,chest)=(places[need.Key],own[need.Key]);
                // Half of what an order needs is no use, unless the rest lies somewhere else.
                var wanted=need.Where(n=>shelves.Where(s=>s.At!=to).Sum(s=>Free(s,n.What))>=n.Short).ToArray();
                // #671. Neither smith nor glassmaker fetches charcoal when the primary ore is missing from both workshop and stores.
                string ore = trade.Place == "anvil" ? "nugget-nativecopper" : trade.Place == "bloomery" ? "ore-quartz" : null;
                if (ore != null && need.Any(n => n.What.Code == ore) && !wanted.Any(n => n.What.Code == ore))
                    wanted = wanted.Where(n => n.What.Code != "charcoal").ToArray();
                foreach (var shelf in shelves.Where(s=>s.At!=to))
                {
                    int hands=pockets, empty=chest.Count(s=>s.Code==null);
                    var load=new List<Parcel>();
                    foreach (var (_,g,lack) in wanted)
                    {
                        int free=Free(shelf,g);
                        if (free==0 || hands==0) continue;
                        var one=Of(shelf.Goods,g).GroupBy(s=>s.Code).OrderByDescending(k=>k.Sum(s=>s.Count)-promised(shelf.At,k.Key)).First().First();
                        int stack=Math.Max(1,(int)Math.Min(int.MaxValue,(long)one.Count+one.Room));
                        int beside=chest.Where(s=>s.Code==one.Code && s.Holds==one.Holds && s.Left==one.Left).Sum(s=>s.Room);
                        // One good tool is enough.
                        int fair=others==null ? free : Math.Min(free,Math.Max(lack,free-others(g.Code)));
                        int count=(int)Math.Min(Math.Min(g.Uses>0 ? g.Count : g.Count*Orders,fair),
                            Math.Min((long)hands*stack,beside+(long)empty*stack));
                        if (count<=0) continue;
                        load.Add(new(one.Code,count,one.Code==Codes.Full(g.Code) ? g.Name : Named(one.Code),g.Holds));
                        hands-=(count+stack-1)/stack;
                        empty-=Math.Max(0,count-beside+stack-1)/stack;
                    }
                    if (load.Count>0) found.Add((new(shelf.At,to,shelf.Owner,load.ToArray()),load.Count,
                        Math.Abs(shelf.At.X-to.X)+Math.Abs(shelf.At.Y-to.Y)+Math.Abs(shelf.At.Z-to.Z)));
                }
            }
            return found.OrderByDescending(f=>f.Kinds).ThenBy(f=>f.Far).ThenByDescending(f=>f.Way.Goods.Sum(g=>g.Count)).FirstOrDefault().Way;
        }

        static string Named(string code) => string.Join(' ',Codes.Short(code).Split('-').Reverse()); // "axe-flint" is a flint axe.

        // How many logs to take, so that all their firewood goes back into the same chest. The smallest stacks go first.
        internal static int Splits(IEnumerable<int> stacks,int most,int empty,int beside,int each,int stack)
        {
            var piles=stacks.OrderBy(n=>n).ToArray();
            for (int count=most;count>0;count--)
            {
                int left=count, freed=0;
                foreach (int pile in piles) if (left>=pile) { left-=pile; freed++; } else break;
                if ((long)count*each<=beside+(long)(empty+freed)*stack) return count;
            }
            return 0;
        }

        // Whether one trade can use anything that another one makes.
        internal static bool Feeds(Trade maker,Trade user) =>
            user.Goods.Any(g=>g.Count>0 && g.Fits==null && g.Holds==null && maker.Makes.Any(k=>g.Code.StartsWith(k,StringComparison.Ordinal)));

        // Whether everything is there that nobody can bring, such as water.
        internal static bool Alone(Trade trade,IReadOnlyDictionary<string,Stock[]> own) => trade.Goods.All(g=>g.Count<=0 ||
            own.TryGetValue(g.Place,out var chest) && (g.Holds==null && (g.Fits==null || g.Code!="") || chest.Any(s=>TradePlaces.Is(s,g) && s.Count>=g.Count && s.Left>g.Uses)));

        internal static IEnumerable<Shelf> Without(IEnumerable<Shelf> stores, ISet<Site> blockedSites, string fullCode) =>
            blockedSites == null || blockedSites.Count == 0
                ? stores
                : stores.Select(s => blockedSites.Contains(s.At)
                    ? s with { Goods = s.Goods.Where(g => g.Code != fullCode).ToArray() }
                    : s);

        // What somebody needs that this trade makes, if it lies in no store. Reaches says to which of their chests it can get.
        internal static IEnumerable<string> Wanted(Trade maker,Trade user,IReadOnlyDictionary<string,Stock[]> own,IEnumerable<Shelf> stores,Func<string,bool> reaches=null) =>
            Missing(user,own).Where(m=>reaches?.Invoke(m.Place)!=false && maker.Makes.Any(k=>m.What.Code.StartsWith(k,StringComparison.Ordinal)) &&
                stores.Sum(s=>Of(s.Goods,m.What).Sum(g=>g.Count))<m.Short).Select(m=>m.What.Code);
    }
}
