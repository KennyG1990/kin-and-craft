using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // One slot of a chest. Left is how often a tool can still be used, or how much there is of what it Holds.
    // Room is how many more fit on the stack.
    internal readonly record struct Stock(string Code,int Count,int Left=int.MaxValue,string Holds=null,int Room=int.MaxValue);

    // #144, #158. What a villager can see of a village, without any game types so it can be checked offline.
    // Busy says why it cannot be used right now, and is null when it can. Goods are all slots of a chest.
    // Something with a higher Rank is taken only if there is nothing better. Order is what an order at this
    // main place needs, when that depends on the place.
    internal sealed record Part(string Kind,Site At,string Busy=null,Stock[] Goods=null,int Rank=0,Trade Order=null);

    // Goods that must lie in the chest at Place, in one stack. A tool needs more than Uses left. A Count of 0
    // asks only for Room for that many, and a negative one for nothing.
    internal sealed record Good(string Place,string Code,int Count,string Name,int Uses=0,string Holds=null)
    {
        public int Room {get;init;}
    }

    // What one order of a trade needs around its main place. The names of the places are those of Society Sim.
    internal sealed record Trade(string Place,string Kind,string Name,Good[] Goods,params string[] Makes)
    {
        public (string Place,string Kind,string Name)[] Stations {get;init;}=Array.Empty<(string,string,string)>();
        public int Free {get;init;}=1; // Empty slots in the store.
        public int Reach {get;init;}=12;
        public bool Owns {get;init;} // A chest near another place of this kind belongs to that one.
        internal string Supply => Goods[0].Place;

        // An order that does not need these goods, or needs another number of them.
        internal Trade With(int count,params string[] codes) =>
            this with {Goods=Goods.Select(g=>codes.Contains(g.Code) ? g with {Count=count} : g).ToArray()};
        // A tree wears the axe once and gives one log for each piece of its trunk. They lie on the ground beside
        // sticks and seeds.
        internal Trade Fell(int logs) => this with {Free=Math.Max(Free,(logs+15)/16+2),
            Goods=Goods.Select(g=>g with {Uses=logs}).ToArray()};

        internal static readonly IReadOnlyDictionary<string,Trade> All=new Dictionary<string,Trade>
        {
            ["smith"]=new("anvil","anvil","anvil",new Good[] {
                new("yard","firewood",1,"firewood"), new("yard","charcoal",10,"charcoal"),
                new("yard","nugget-nativecopper",20,"copper nuggets"), new("yard","firestarter",1,"firestarter",2),
                new("yard","tongs",1,"pair of tongs",2), new("yard","crucible-blue-fired",1,"crucible"),
                new("bench","hammer-copper",1,"copper hammer",38), new("bench","stick",1,"stick")},"hammer-copper")
                { Stations=new[] {("fire","firepit","firepit"),("mold","mold","ingot mold"),("forge","forge","forge")}, Owns=true },
            ["arborist"]=new("tree","tree","grown tree",new Good[] {
                new("tools","axe-felling-copper",1,"copper felling axe",1)},"log-placed-","stick","treeseed-")
                { Free=3, Reach=48 },
            ["potter"]=new("kiln","pit","kiln pit",new Good[] {
                new("supply","clay-blue",1,"blue clay"), new("supply","drygrass",10,"dry grass"), new("supply","stick",8,"sticks"),
                new("supply","firewood",4,"firewood"), new("supply","firestarter",1,"firestarter",1)},"bowl-blue-fired")
                { Stations=new[] {("bench","floor","clear floor to work on")} },
            ["glass"]=new("bloomery","bloomery","bloomery",new Good[] {
                new("supply","ore-quartz",4,"quartz"), new("supply","charcoal",1,"charcoal"), new("supply","firestarter",1,"firestarter",1),
                new("supply","pickaxe-copper",1,"copper pickaxe",1), new("supply","burnedbrick-fire",0,"firebricks") {Room=12}},"glass-plain"),
            ["cook"]=new("firepit","firepit","firepit",new Good[] {
                new("supply","claypot-blue-fired",1,"fired clay pot"), new("supply","bowl-blue-fired",1,"empty fired bowl"),
                new("supply","grain-spelt",4,"spelt grain"), new("supply","firewood",3,"firewood"),
                new("supply","firestarter",1,"firestarter",1)},"bowl-blue-meal","claypot-blue-cooked") { Free=2 },
            ["baker"]=new("oven","oven","clay oven",new Good[] {
                new("supply","flour-spelt",1,"spelt flour"), new("supply","woodbucket",1,"bucket with a litre of water",99,"waterportion"),
                new("supply","firewood",4,"firewood"), new("supply","firestarter",1,"firestarter",1)},"bread-spelt-")
        };
    }

    // Slots says in which slot of its chest each of the goods lies, in the order of the trade, or -1.
    internal sealed record Found(IReadOnlyDictionary<string,Site> Places,int[] Slots);

    internal static class TradePlaces
    {
        static int Away(Site a,Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z);

        // Close enough to belong to one workplace, on the same floor. Villagers do not climb yet.
        internal static bool Near(Trade trade,Site a,Site main) =>
            a.Dimension==main.Dimension && a.Y==main.Y && Away(a,main)<=trade.Reach;

        static bool Is(Stock s,Good g) => s.Code=="game:"+g.Code && s.Holds==g.Holds;

        static int[] Slots(Stock[] chest,Good[] wanted) => wanted.Select(g=>
        {
            int slot=g.Count<0 ? -1 : Array.FindIndex(chest,s=>Is(s,g) && s.Count>=g.Count && s.Left>g.Uses && (g.Count>0 || s.Room>=g.Room));
            return slot<0 && g.Count==0 ? Array.FindLastIndex(chest,s=>s.Code==null) : slot;
        }).ToArray();

        static string List(IEnumerable<Good> goods,Stock[] chest=null)
        {
            var words=goods.Where(g=>g.Count>=0).Select(g=>
            {
                var there=(chest??Array.Empty<Stock>()).Where(s=>Is(s,g)).ToArray();
                return g.Count==0 ? $"room for {g.Room} {g.Name}" : there.Length>0 && g.Uses>0 && g.Holds==null ? "a less worn "+g.Name :
                    g.Count+" "+g.Name+(there.Sum(s=>(long)s.Count)>=g.Count && g.Count>1 ? " in one stack" : "");
            }).ToArray();
            return words.Length==1 ? words[0] : string.Join(", ",words[..^1])+" and "+words[^1];
        }

        // The nearest main place with everything else around it. Several villages, floors or workers never mix.
        // A place in chosen was picked by the player, so nothing else is taken for it. Check looks at one
        // complete workplace more closely and says what is wrong with it, or null.
        internal static (Found Found,string Problem) Find(Site from,Trade trade,IEnumerable<Part> seen,Func<Site,string> location,
            IReadOnlyDictionary<string,Site> chosen=null,Func<Found,string> check=null)
        {
            var parts=seen.ToArray();
            var problems=new List<string>();
            var pick=chosen?.GetValueOrDefault(trade.Place);
            var mains=parts.Where(p=>p.Kind==trade.Kind && p.At.Dimension==from.Dimension)
                .OrderBy(p=>Away(p.At,from)+Math.Abs(p.At.Y-from.Y)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ThenBy(p=>p.At.Y).ToArray();
            foreach (var main in mains.Where(p=>pick==null || p.At==pick))
            {
                string where=trade.Name+" at "+location(main.At);
                var found=Complete(main.Order ?? trade,main,parts,mains,where,location,chosen,out var problem);
                if (found!=null && check?.Invoke(found) is { } why) problem=$"The {where} cannot be used yet. {why.TrimEnd('.')}.";
                if (problem==null) return (found,null);
                problems.Add(problem);
            }
            // The two nearest are the ones the player most likely means.
            return (null,problems.Count>0 ? string.Join(" ",problems.Take(2)) :
                pick!=null ? Gone(trade.Name,location(pick)) : $"This village has no {trade.Name}.");
        }

        static string Gone(string name,string at) => $"The {name} you chose at {at} is gone or out of reach.";

        static Found Complete(Trade trade,Part main,Part[] parts,Part[] mains,string where,Func<Site,string> location,
            IReadOnlyDictionary<string,Site> chosen,out string problem)
        {
            problem=main.Busy==null ? null : $"The {where} is {main.Busy}.";
            if (problem!=null) return null;
            var near=parts.Where(p=>Near(trade,p.At,main.At)).OrderBy(p=>p.Rank).ThenBy(p=>Away(p.At,main.At))
                .ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ToArray();
            var places=new Dictionary<string,Site> {[trade.Place]=main.At};
            string around=$"within {trade.Reach} blocks on the same floor";

            var kept=chosen?.GetValueOrDefault("store");
            Part[] For(string place,string kind,string name,out string gone)
            {
                gone=null;
                if (chosen?.GetValueOrDefault(place) is not { } at) return near.Where(p=>p.Kind==kind && p.At!=kept).ToArray();
                var only=parts.Where(p=>p.Kind==kind && p.At==at).ToArray();
                if (only.Length==0) gone=Gone(name,location(at));
                else if (!Near(trade,at,main.At)) gone=$"The {name} you chose at {location(at)} is not {around} of the {where}.";
                return only;
            }
            string Pick(string place,Part[] fitting,string name,string none)
            {
                if (fitting.FirstOrDefault(p=>p.Busy==null) is { } one) { places[place]=one.At; return null; }
                return fitting.Length==0 ? none : $"The {name} near the {where} is {fitting[0].Busy}.";
            }

            foreach (var (place,kind,name) in trade.Stations)
            {
                var fitting=For(place,kind,name,out problem);
                problem??=Pick(place,fitting,name,$"The {where} has no {name} {around}.");
                if (problem!=null) return null;
            }

            // A chest is known by what is in it.
            var slots=new List<int>();
            foreach (var group in trade.Goods.GroupBy(g=>g.Place))
            {
                var wanted=group.ToArray();
                string name=group.Key is "bench" or "tools" ? "tool chest" : "supply chest";
                bool Lacks(int slot,int i) => slot<0 && wanted[i].Count>=0;
                var chests=For(group.Key,"chest",name,out problem).Select(p=>(Part:p,Slots:Slots(p.Goods,wanted))).ToArray();
                if (problem!=null) return null;
                var full=chests.Where(c=>!c.Slots.Where(Lacks).Any()).ToArray();
                if (full.Length==0)
                {
                    // The one with the most of it is the one that the player still has to fill.
                    int Some(Part p) => wanted.Count(g=>p.Goods.Any(s=>Is(s,g)));
                    var (best,own)=chests.OrderByDescending(c=>c.Slots.Where((slot,i)=>slot>=0 && wanted[i].Count>0).Count())
                        .ThenByDescending(c=>Some(c.Part)).FirstOrDefault();
                    problem=parts.Any(p=>p.At==kept && p.Kind=="chest" && !Slots(p.Goods,wanted).Where(Lacks).Any()) ?
                        $"The {where} has no other {name} than the store chest you chose at {location(kept)}." :
                        best==null || (Some(best)==0 && chosen?.ContainsKey(group.Key)!=true) ? $"The {where} has no chest with {List(wanted)} {around}." :
                        $"The {where} has no complete {name}. The chest at {location(best.At)} still needs {List(wanted.Where((g,i)=>Lacks(own[i],i)),best.Goods)}.";
                    return null;
                }
                if ((problem=Pick(group.Key,full.Select(c=>c.Part).ToArray(),name,null))!=null) return null;
                slots.AddRange(full.First(c=>c.Part.At==places[group.Key]).Slots);
            }

            // A chest with nothing but earlier products comes first, so they do not end up among someone's supplies.
            var used=trade.Goods.Select(g=>places[g.Place]).ToHashSet();
            bool Clear(Part p) => p.Goods.All(s=>s.Code==null || trade.Makes.Any(m=>s.Code.StartsWith("game:"+m,StringComparison.Ordinal)));
            int Space(Part p) => p.Goods.Count(s=>s.Code==null);
            var stores=For("store","chest","store chest",out problem);
            if (problem!=null) return null;
            string room=trade.Free==1 ? "a free slot" : trade.Free+" free slots";
            if (kept!=null && (used.Contains(kept) || Space(stores[0])<trade.Free))
                problem=$"The store chest you chose at {location(kept)} {(used.Contains(kept) ? "is also the supply chest. Choose another one" : "needs "+room)}.";
            problem??=Pick("store",stores.Where(p=>kept!=null || (Space(p)>=trade.Free && !used.Contains(p.At) &&
                    !(trade.Owns && mains.Any(m=>Near(trade,p.At,m.At) && Away(p.At,m.At)<Away(p.At,main.At)))))
                .OrderBy(p=>!Clear(p)).ToArray(),"store chest",$"The {where} has no other chest with {room} {around}.");
            return problem==null ? new(places,slots.ToArray()) : null;
        }
    }
}
