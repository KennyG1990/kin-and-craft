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
    // main place needs, when that depends on the place. Barred means that it will not be free later either.
    // Theirs is a station where someone else works who still needs chests. Those around it are for them. Roof is how high the first
    // ceiling above it is. Room is a closed room that a player built, or 0. Slept: there is a bed in it, and none of the people sleeps there (#902).
    internal sealed record Part(string Kind,Site At,string Busy=null,Stock[] Goods=null,int Rank=0,Trade Order=null,bool Barred=false,bool Theirs=false,int Roof=int.MaxValue,int Room=0,bool Slept=false);

    // Goods that must lie in the chest at Place, in one stack. A tool needs more than Uses left. A Count of 0
    // asks only for Room for that many, and a negative one for nothing.
    internal sealed record Good(string Place,string Code,int Count,string Name,int Uses=0,string Holds=null)
    {
        public int Room {get;init;}
        public System.Func<string,bool> Fits {get;init;} // Anything that will do, instead of one Code.
        public string Or {get;init;} // Does as well when it lies there already.
        public bool PreferOr {get;init;} // Prefer Or over Code when a matching stack of Or is present (#303).
    }

    // What one order of a trade needs around its main place. The names of the places are those of Society Sim.
    internal sealed record Trade(string Place,string Kind,string Name,Good[] Goods,params string[] Makes)
    {
        public (string Place,string Kind,string Name)[] Stations {get;init;}=Array.Empty<(string,string,string)>();
        internal bool FreeInputs {get;init;}
        public int Free {get;init;}=1; // Empty slots in the store.
        internal const int Around=12; // How far the things of one workplace stand from its station.
        // #305. In steps from one end of a large community to the other. What lies outside of its land is left out before.
        internal const int Anywhere=2*(80+88);
        // #322. As far as the village reaches in both directions. The trees close by are used up after a few days.
        internal const int Wood=2*64;
        // #413. And as far as the wood cutters of a camp walk when no other tree is left.
        internal const int Afar=2*(Wilds.Afar+Wilds.Beyond+88);
        public int Reach {get;init;}=Around;
        public string Only {get;init;} // #604. The one wood that somebody fells just now.
        public int Climb {get;init;}=3;
        public bool Stores {get;init;}=true; // What they make goes to another chest.
        public bool Owns {get;init;} // A chest near another place of this kind belongs to that one.
        internal string Supply => Goods.Length==0 ? Place : Goods[0].Place;
        public string Duty {get;init;} // Only for a trade out of a file. The others are known by their station.
        internal static string Without(string name) => $"This village has no {name}.";
        // #444. Nobody fills the chests of a camp for them, so they do not say where a chest should stand. They say what they are missing.
        internal static string AtCamp(string duty,string problem)
        {
            if (duty is not ("cook" or "baker" or "potter" or "smith" or "glass" or "farmer")) return problem;
            if (problem==Without(All[duty].Name)) return $"There is no {All[duty].Name} here yet, so I help where I can.";
            foreach (string says in new[] {" has no chest with "," still needs "})
                if (problem.IndexOf(says,StringComparison.Ordinal) is >0 and var at && problem[(at+says.Length)..].Split(" within ")[0].TrimEnd('.') is var list)
                    return $"I still need {list} for my trade, so I help where I can.";
            return problem;
        }
        // #892. The people gather for a house that they thought of themselves, so it does not sound as if they waited for the player.
        const string Bring=". Put it into the chest at ";
        // Nobody makes a door or firewood before somebody fells and saws. Until: what the village waits for, such as "a saw is here".
        internal static string Gathers(string problem,string until=null) => problem.IndexOf(Bring,StringComparison.Ordinal) is >0 and var at ?
            $"{problem[..at]}. We gather it ourselves{(until!=null && Wooden.Any(w=>problem[..at].Contains(w,StringComparison.Ordinal)) ? $" as soon as {until}" : "")}, and what you put into the chest at {problem[(at+Bring.Length)..].TrimEnd('.')} helps" : problem;
        static readonly string[] Wooden={"door","firewood"," log"," board","plank","of wood"};
        internal static string Awaits(bool cutter,bool saw) => (cutter,saw) switch { (true,true)=>null, (false,true)=>"a wood cutter is here", (true,false)=>"a saw is here", _=>"a wood cutter and a saw are here" };
        static string ChestName(string place) => place switch { "bench" or "tools"=>"tool chest", "store"=>"store chest", _=>"supply chest" };
        // What a villager keeps from one order to the next. A tree is gone afterwards, and any clear floor will do.
        internal IEnumerable<(string Place,string Kind,string Name)> Keeps => Stations.Prepend((Place,Kind,Name)).Where(s=>s.Kind is not ("tree" or "floor" or "site"))
            .Concat(Goods.Select(g=>g.Place).Concat(Stores ? new[] {"store"} : Array.Empty<string>()).Distinct().Select(p=>(p,"chest",ChestName(p))));

        // An order that does not need these goods, or needs another number of them.
        internal Trade With(int count,params string[] codes) =>
            this with {Goods=Goods.Select(g=>codes.Contains(g.Code) ? g with {Count=count} : g).ToArray()};
        // A tree wears the axe once and gives one log for each piece of its trunk. They lie on the ground beside
        // sticks and seeds. When the axe does not last for the whole trunk, they do the rest another time. (#640)
        internal const int Worn=8;
        // #691. Whether somebody who carries so many logs goes on to a tree with so many more. Left: what the axe still lasts for. Pack and store: the empty places there. Things: how many kinds of things they carry, because each may take a place of its own at home.
        internal static bool Another(int carried,int logs,int left,int pack,int store,int things,int most) =>
            logs>0 && carried+logs<=most && left-logs>Worn && pack>(logs+15)/16 && store>=Math.Max(All["arborist"].Fell(carried+logs).Free,things+(logs+15)/16+1);
        internal static string Felled(int trees,int logs,string at,string to) =>
            trees<2 ? $"I felled marked timber ({logs} logs) at {at} and delivered it to {to}." : $"I felled {trees} trees ({logs} logs), the last one at {at}, and delivered the wood to {to}.";
        internal Trade Fell(int logs) => this with {Free=Math.Max(Free,(logs+15)/16+2),
            Goods=Goods.Select(g=>g with {Uses=Math.Min(logs,Worn)}).ToArray()};

        // #419. A smith keeps these in the last three pockets from one order to the next. Sticks and everything else in there came from the land.
        internal static bool Stays(string duty,int pocket,string code) => duty=="smith" && pocket>=3 && All["smith"].Goods.Skip(3).Take(3).Any(g=>Codes.Full(g.Code)==code);

        internal static IReadOnlyDictionary<string,Trade> All => all;
        // #425. Whoever makes things by a file of a mod works at a chest: with what lies in it, and with what they fetch for it.
        internal const string Chest="bench";
        static Trade From(TradeFile file) => new(Chest,"chest","work chest",Array.Empty<Good>(),file.Makes.Select(m=>Codes.Short(m.Code)).ToArray()) {Duty=file.Trade,Stores=false};
        internal static void Add(IEnumerable<TradeFile> files) => all=files.Select(f=>KeyValuePair.Create(f.Trade,From(f))).Concat(own).ToDictionary(t=>t.Key,t=>t.Value);

        static readonly Dictionary<string,Trade> own=new()
        {
            ["smith"]=new("anvil","anvil","anvil",new Good[] {
                new("yard","firewood",1,"firewood"), new("yard","charcoal",10,"charcoal"),
                new("yard","nugget-nativecopper",20,"copper nuggets") {Or="metalbit-copper",PreferOr=true}, new("yard","firestarter",1,"firestarter",2),
                new("yard","tongs",1,"pair of tongs",2), new("yard","crucible-blue-fired",1,"crucible"),
                new("bench","hammer-copper",1,"copper hammer",45), new("bench","stick",1,"stick")},"hammer-copper")
                { Stations=new[] {("fire","firepit","firepit"),("mold","mold","ingot mold"),("forge","forge","forge")}, Owns=true },
            ["arborist"]=new("tree","tree","grown tree",new Good[] {
                new("tools","axe-felling-copper",1,"copper felling axe",1) {Or=Handwork.FlintAxe}},"log-placed-","stick","treeseed-","firewood")
                { Free=3, Reach=Wood, Climb=24 },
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
                new("supply","flour-spelt",1,"flour") {Fits=Bread.Flour}, new("supply","woodbucket",1,"bucket with a litre of water",99,"waterportion"),
                new("supply","firewood",4,"firewood"), new("supply","firestarter",1,"firestarter",1)},"bread-"),
            // #366. They have no goods to make. What stands in the store is what the animals have in front of them.
            ["breeder"]=new("trough","trough","trough",new Good[] {
                new("supply","drygrass",Fodder.Portion,"dry grass")}) { Stores=false },
            // #620. The seeds lie in the same chest that the harvest goes into.
            ["farmer"]=new("field","farmland","field with dug beds",new Good[] {
                new("supply","",1,"seeds") {Fits=c=>c.StartsWith("seeds-",StringComparison.Ordinal)}}) { Stores=false },
            // #205. The knife lies in the same chest that the meat goes into.
            ["butcher"]=new(Chest,"chest","work chest",Array.Empty<Good>(),"redmeat-raw","hide-raw-") {Duty="butcher",Stores=false},
            // Which materials and how many depends on the building.
            ["builder"]=new("site","site","building site",new Good[] {
                new("supply","",1,"building materials") {Fits=Material.Any}}) { Reach=Anywhere, Climb=48, Stores=false }
        };
        static IReadOnlyDictionary<string,Trade> all=own;
    }

    // Slots says in which slot of its chest each of the goods lies, in the order of the trade, or -1.
    internal sealed record Found(IReadOnlyDictionary<string,Site> Places,int[] Slots);

    internal static class TradePlaces
    {
        const int Beside=6; // One that stands further away may be meant for something else.
        static int Beyond(Site a,Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z);
        static int Away(Site a,Site b) => Beyond(a,b)+Math.Abs(a.Y-b.Y);

        // Close enough to belong to one workplace. It may stand on a slope, but not on several floors of a house.
        internal static bool Near(Trade trade,Site a,Site main) =>
            a.Dimension==main.Dimension && Math.Abs(a.Y-main.Y)<=trade.Climb && Beyond(a,main)<=trade.Reach;
        static bool SameFloor(Part a,Part b) => a.At.Y<b.At.Y ? b.At.Y<=a.Roof : a.At.Y<=b.Roof;
        static bool Near(Trade trade,Part a,Part main) => Near(trade,a.At,main.At) && SameFloor(a,main);

        internal static bool Is(Stock s,Good g) => (g.Fits==null ? s.Code==Codes.Full(g.Code) || g.Or!=null && s.Code==Codes.Full(g.Or) :
            s.Code?.StartsWith("game:",StringComparison.Ordinal)==true && g.Fits(s.Code["game:".Length..])) && s.Holds==g.Holds;

        static bool Match(Stock s,Good g) => s.Count>=g.Count && s.Left>g.Uses && (g.Count>0 || s.Room>=g.Room);
        static int[] Slots(Stock[] chest,Good[] wanted) => wanted.Select(g=>
        {
            if (g.Count<0) return -1;
            int slot=g.Or!=null && g.PreferOr
                ? Array.FindIndex(chest,s=>s.Code==Codes.Full(g.Or) && s.Holds==g.Holds && Match(s,g))
                : -1;
            if (slot<0) slot=Array.FindIndex(chest,s=>Is(s,g) && Match(s,g));
            return slot<0 && g.Count==0 ? Array.FindLastIndex(chest,s=>s.Code==null) : slot;
        }).ToArray();

        static string List(IEnumerable<Good> goods,Stock[] chest=null)
        {
            var words=goods.Where(g=>g.Count>=0).Select(g=>
            {
                var there=(chest??Array.Empty<Stock>()).Where(s=>Is(s,g)).ToArray();
                return g.Fits!=null ? g.Name : g.Count==0 ? $"room for {g.Room} {g.Name}" : there.Length>0 && g.Uses>0 && g.Holds==null ? "a less worn "+g.Name :
                    g.Count+" "+g.Name+(there.Sum(s=>(long)s.Count)>=g.Count && g.Count>1 ? " in one stack" : "");
            }).ToArray();
            return words.Length==1 ? words[0] : string.Join(", ",words[..^1])+" and "+words[^1];
        }

        static Part[] Mains(Trade trade,IEnumerable<Part> parts,Site from) => parts.Where(p=>p.Kind==trade.Kind && p.At.Dimension==from.Dimension)
            .OrderBy(p=>p.Rank).ThenBy(p=>Away(p.At,from)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ThenBy(p=>p.At.Y).ToArray();

        // Where someone will work from now on, or null, and what is still missing there. Other workplaces do not matter then.
        internal static (Dictionary<string,Site> Places,string Problem) Home(Site from,Trade trade,IEnumerable<Part> seen,
            Func<Site,string> location,Chosen chosen)
        {
            var parts=seen.ToArray();
            var (found,problem)=Find(from,trade,parts,location,chosen);
            var home=Settle(from,trade,parts,chosen,found);
            return (home,found==null && home?.ContainsKey(trade.Place)==true ? Find(from,trade,parts,location,chosen.With(home)).Problem : problem);
        }

        // #908. The goods lie in a chest that all of them share. The own chest comes first when there are some in it too. Otherwise any near one will do that has room for what comes back.
        internal const int Harvest=2; // Empty slots.
        internal static (Dictionary<string,Site> Places,string Problem) Shared(Site from,Trade trade,IEnumerable<Part> seen,
            Func<Site,string> location,Chosen chosen)
        {
            var parts=seen.ToArray();
            var home=Home(from,trade,parts,location,chosen);
            if (home.Places?.ContainsKey(trade.Place)!=true || home.Places.ContainsKey(trade.Supply)) return home;
            var roomy=parts.Where(p=>p.Kind!="chest" || p.Goods?.Count(s=>s.Code==null)>=Harvest);
            var near=Home(from,trade with {Goods=trade.Goods.Select(g=>g with {Count=0}).ToArray()},roomy,location,chosen);
            return near.Places?.ContainsKey(trade.Supply)==true ? near :
                (home.Places,$"We have {List(trade.Goods)}, but no chest with room for the harvest stands within {trade.Reach} blocks of the {trade.Name}");
        }

        // #943. A player has put this chest right beside a station, with more than half of the goods in it that are worked with there. It is meant for whoever works there.
        internal static bool Meant(Site chest,IReadOnlyCollection<Stock> goods,IEnumerable<(string Kind,Site At)> stations) => Trade.All.Values.Any(t=>
            t.Goods.Where(g=>g.Count>0).GroupBy(g=>g.Place).Any(group=>2*group.Count(g=>goods.Any(s=>Is(s,g)))>group.Count()) &&
            stations.Any(s=>s.Kind==t.Kind && Near(t,chest,s.At) && Away(chest,s.At)<=Beside));

        // #913. The nearest station with an empty chest beside it for each kind of goods that has none yet. Null when everything is there already, when a chest is missing,
        // or when no other one has room for what they make.
        internal static Dictionary<string,Site> Begin(Site from,Trade trade,IEnumerable<Part> seen,Func<Site,string> location,Chosen chosen)
        {
            var parts=seen.ToArray();
            if (Find(from,trade,parts,location,chosen).Found!=null) return null;
            var pick=chosen.GetValueOrDefault(trade.Place);
            foreach (var main in Mains(trade,parts.Where(p=>!p.Barred),from).Where(p=>pick==null || p.At==pick))
                if (Fitted(trade,parts,main,Settle(from,trade,parts,chosen.With(new Dictionary<string,Site> {[trade.Place]=main.At}),null)) is { } places) return places;
            return null;
        }

        static Dictionary<string,Site> Fitted(Trade trade,Part[] parts,Part main,Dictionary<string,Site> home)
        {
            if (home==null) return null;
            int known=home.Count;
            var chests=parts.Where(p=>p is {Kind: "chest",Barred: false,Busy: null,Goods: not null} && Near(trade,p,main) && (!p.Slept || p.Room==main.Room))
                .OrderBy(p=>p.Rank).ThenBy(p=>Away(p.At,main.At)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ToArray();
            foreach (string place in trade.Goods.Select(g=>g.Place).Distinct().Where(p=>!home.ContainsKey(p)))
            {
                if (chests.FirstOrDefault(p=>p.Goods.All(s=>s.Code==null) && !home.ContainsValue(p.At)) is not { } empty) return null;
                home[place]=empty.At;
            }
            return home.Count>known && (home.ContainsKey("store") || chests.Any(p=>!home.ContainsValue(p.At) && p.Goods.Count(s=>s.Code==null)>=trade.Free)) ? home : null;
        }

        internal static bool StoreReady(Trade trade,IEnumerable<Part> seen,Site store,IEnumerable<Site> used) =>
            !used.Contains(store) &&
            seen.FirstOrDefault(p=>p.Kind=="chest" && p.At==store) is { Barred: false, Busy: null, Goods: { } goods } &&
            goods.Count(s=>s.Code==null)>=trade.Free;

        // #181. Keep the previous store when only another chest or station changed, unless that old store cannot be used any more.
        internal static (Dictionary<string,Site> Places,string Problem) UpdateWorkplace(Site from,Trade trade,IEnumerable<Part> seen,
            Func<Site,string> location,Chosen chosen,bool storeExplicit)
        {
            var parts=seen.ToArray();
            var (places,problem)=Home(from,trade,parts,location,chosen);
            if (!trade.Stores || problem==null || storeExplicit || !chosen.Owns("store") || !chosen.TryGetValue("store",out var oldStore))
                return (places,problem);
            var used=(places ?? (IReadOnlyDictionary<string,Site>)chosen).Where(kv=>kv.Key!="store").Select(kv=>kv.Value);
            if (StoreReady(trade,parts,oldStore,used)) return (places,problem);
            var alt=Home(from,trade,parts,location,chosen.Without("store"));
            return alt.Places!=null && alt.Places.TryGetValue("store",out var replacement) && replacement!=oldStore ? alt : (places,problem);
        }

        // That is the complete workplace that was found, or else the nearest station that nobody has, with the
        // smaller stations beside it. A chest is known then if more than half of the goods are in it.
        static Dictionary<string,Site> Settle(Site from,Trade trade,IEnumerable<Part> seen,Chosen chosen,Found found)
        {
            var own=trade.Keeps.ToDictionary(o=>o.Place,o=>o.Kind);
            if (found!=null) return found.Places.Where(p=>own.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
            var free=seen.Where(p=>!p.Barred).ToArray();
            var home=chosen.Where(c=>own.TryGetValue(c.Key,out var kind) && free.Any(p=>p.Kind==kind && p.At==c.Value))
                .ToDictionary(c=>c.Key,c=>c.Value);
            if (own.ContainsKey(trade.Place))
            {
                if (!home.ContainsKey(trade.Place) && (chosen.ContainsKey(trade.Place) || Mains(trade,free,from).Length==0)) return null;
                var main=home.TryGetValue(trade.Place,out var picked) ? free.First(p=>p.Kind==trade.Kind && p.At==picked) : Mains(trade,free,from)[0];
                home=home.Where(h=>Near(trade,free.First(p=>p.Kind==own[h.Key] && p.At==h.Value),main)).ToDictionary(h=>h.Key,h=>h.Value);
                home[trade.Place]=main.At;
                foreach (var (place,kind,_) in trade.Stations.Where(o=>own.ContainsKey(o.Place) && !home.ContainsKey(o.Place)))
                    if (free.Where(p=>p.Kind==kind && Near(trade,p,main) && Away(p.At,main.At)<=Beside).OrderBy(p=>Away(p.At,main.At)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z)
                        .FirstOrDefault() is { } beside) home[place]=beside.At;
                foreach (var group in trade.Goods.Where(g=>g.Count>0).GroupBy(g=>g.Place).Where(g=>!home.ContainsKey(g.Key)))
                {
                    int Some(Part p) => group.Count(g=>p.Goods.Any(s=>Is(s,g)));
                    if (free.Where(p=>p.Kind=="chest" && !home.ContainsValue(p.At) && Near(trade,p,main) && 2*Some(p)>group.Count()).OrderByDescending(Some)
                        .ThenBy(p=>Away(p.At,main.At)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).FirstOrDefault() is { } meant) home[group.Key]=meant.At;
                }
            }
            if (home.TryGetValue("store",out var store) && home.Any(h=>h.Key!="store" && h.Value==store)) home.Remove("store");
            return home.Count>0 ? home : null;
        }

        // The nearest main place with everything else around it. Several villages, floors or workers never mix.
        // Nothing else is taken for a place in chosen. Check looks at one complete workplace more closely and says
        // what is wrong with it, or null.
        internal static (Found Found,string Problem) Find(Site from,Trade trade,IEnumerable<Part> seen,Func<Site,string> location,
            Chosen chosen=null,Func<Found,string> check=null)
        {
            chosen??=new();
            var parts=seen.ToArray();
            var problems=new List<(bool Barred,string Text)>();
            var pick=chosen.GetValueOrDefault(trade.Place);
            var mains=Mains(trade,parts,from);
            foreach (var main in mains.Where(p=>pick==null || p.At==pick))
            {
                string where=trade.Name+" at "+location(main.At);
                var found=Complete(main.Order ?? trade,main,parts,mains,where,location,chosen,out var problem);
                if (found!=null && check?.Invoke(found) is { } why) problem=$"The {where} cannot be used yet. {why.TrimEnd('.')}.";
                if (problem==null) return (found,null);
                problems.Add((main.Barred,problem));
            }
            // The two nearest are the ones the player most likely means, unless they can never be used.
            return (null,problems.Count>0 ? string.Join(" ",problems.OrderBy(p=>p.Barred).Select(p=>p.Text).Distinct().Take(2)) :
                pick!=null ? Gone(chosen,trade.Place,trade.Name,location(pick)) : Trade.Without(trade.Name));
        }

        static string Start(string text) => char.ToUpperInvariant(text[0])+text[1..];
        static string Gone(Chosen chosen,string place,string name,string at) => $"{Start(chosen.Name(place,name))} at {at} is gone or out of reach.";

        static Found Complete(Trade trade,Part main,Part[] parts,Part[] mains,string where,Func<Site,string> location,
            Chosen chosen,out string problem)
        {
            problem=main.Busy==null ? null : $"The {where} is {main.Busy}.";
            if (problem!=null) return null;
            var near=parts.Where(p=>Near(trade,p,main)).OrderBy(p=>p.Rank).ThenBy(p=>Away(p.At,main.At))
                .ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ToArray();
            var places=new Dictionary<string,Site> {[trade.Place]=main.At};
            string around=trade.Reach>=Trade.Anywhere ? "in this village" : $"within {trade.Reach} blocks and {trade.Climb} up or down";

            var kept=chosen.GetValueOrDefault("store");
            Part[] For(string place,string kind,string name,out string gone)
            {
                gone=null;
                if (chosen.GetValueOrDefault(place) is not { } at) return near.Where(p=>p.Kind==kind && p.At!=kept).ToArray();
                var only=parts.Where(p=>p.Kind==kind && p.At==at).ToArray();
                if (only.Length==0) gone=Gone(chosen,place,name,location(at));
                else if (!Near(trade,at,main.At)) gone=$"{Start(chosen.Name(place,name))} at {location(at)} is not {around} of the {where}.";
                else if (!SameFloor(only[0],main)) gone=$"{Start(chosen.Name(place,name))} at {location(at)} is on another floor than the {where}.";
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
                // Virtual indices refer only to the batch. Leave real room for output and recovered bricks.
                int[] Inputs(Stock[] stock) => trade.FreeInputs ? wanted.Select((g,i)=>g.Count<0 ? -1 :
                    g.Room>0 && !stock.Any(s=>s.Code==null || Is(s,g) && s.Room>=g.Room) ? -1 : i).ToArray() : Slots(stock,wanted);
                string name=trade.Keeps.First(o=>o.Place==group.Key).Name;
                bool Lacks(int slot,int i) => slot<0 && wanted[i].Count>=0;
                var chests=For(group.Key,"chest",name,out problem).Where(p=>!p.Slept || p.Room==main.Room || chosen.ContainsKey(group.Key)).Select(p=>(Part:p,Slots:Inputs(p.Goods))).ToArray();
                if (problem!=null) return null;
                var full=chests.Where(c=>!c.Slots.Where(Lacks).Any()).ToArray();
                // #871. The tool chest was full, and so the axe lies with their wood. They take it from there.
                if (full.Length==0 && group.Key=="tools" && !chosen.ContainsKey(group.Key))
                    full=near.Where(p=>p.Kind=="chest" && p.At==kept).Select(p=>(Part:p,Slots:Inputs(p.Goods))).Where(c=>!c.Slots.Where(Lacks).Any()).ToArray();
                if (full.Length==0)
                {
                    // The one with the most of it is the one that the player still has to fill.
                    int Some(Part p) => wanted.Count(g=>p.Goods.Any(s=>Is(s,g)));
                    var (best,own)=chests.Where(c=>!c.Part.Barred || chosen.ContainsKey(group.Key)).OrderByDescending(c=>c.Slots.Where((slot,i)=>slot>=0 && wanted[i].Count>0).Count())
                        .ThenByDescending(c=>Some(c.Part)).FirstOrDefault();
                    problem=parts.Any(p=>p.At==kept && p.Kind=="chest" && !Inputs(p.Goods).Where(Lacks).Any()) ?
                        $"The {where} has no other {name} than {chosen.Name("store","store chest")} at {location(kept)}." :
                        best==null || (Some(best)==0 && !chosen.ContainsKey(group.Key)) ? $"The {where} has no chest with {List(wanted)} {around}." :
                        $"The {where} has no complete {name}. The chest at {location(best.At)} still needs {List(wanted.Where((g,i)=>Lacks(own[i],i)),best.Goods)}.";
                    return null;
                }
                if ((problem=Pick(group.Key,full.Select(c=>c.Part).ToArray(),name,null))!=null) return null;
                slots.AddRange(full.First(c=>c.Part.At==places[group.Key]).Slots);
            }

            if (!trade.Stores)
            {
                places["store"]=places[trade.Supply];
                return new(places,slots.ToArray());
            }
            // A chest with nothing but earlier products comes first, so they do not end up among someone's supplies.
            var used=trade.Goods.Where(g=>g.Place!="tools" || places[g.Place]!=kept).Select(g=>places[g.Place]).ToHashSet();
            bool Clear(Part p) => p.Goods.All(s=>s.Code==null || trade.Makes.Any(m=>s.Code.StartsWith(Codes.Full(m),StringComparison.Ordinal)));
            int Space(Part p) => p.Goods.Count(s=>s.Code==null);
            var stores=For("store","chest","store chest",out problem);
            if (problem!=null) return null;
            string room=trade.Free==1 ? "a free slot" : trade.Free+" free slots";
            if (kept!=null && (used.Contains(kept) || Space(stores[0])<trade.Free))
                problem=$"{Start(chosen.Name("store","store chest"))} at {location(kept)} {(used.Contains(kept) ? "is also the supply chest. Choose another one" : "needs "+room)}.";
            // An empty chest belongs to the station that it is closest to. A wood cutter has only their tool chest.
            var home=trade.Keeps.Any(o=>o.Place==trade.Place) ? main.At : places[trade.Supply];
            bool Elsewhere(Part p) => (trade.Owns ? mains.Where(m=>!m.Barred) : Array.Empty<Part>()).Concat(parts.Where(m=>m.Theirs))
                .Any(m=>Near(trade,p,m) && Away(p.At,m.At)<=Trade.Around && Away(p.At,m.At)<Away(p.At,home));
            // Nobody keeps their products between the tools of another trade, also while that work is not taken.
            bool Meant(Part p) => !Clear(p) && Trade.All.Values.Where(t=>t.Kind!=trade.Kind)
                .SelectMany(t=>t.Goods.Where(g=>g.Count>0 && g.Fits==null).GroupBy(g=>g.Place))
                .Any(goods=>2*goods.Count(g=>p.Goods.Any(s=>Is(s,g)))>goods.Count());
            // #902. What a player keeps in their house is theirs: in a room with a bed, or between other things, and nobody works in there.
            var rooms=parts.Where(p=>p.Room!=0 && (p.At==main.At || places.ContainsValue(p.At))).Select(p=>p.Room).ToHashSet();
            bool Private(Part p) => p.Room!=0 && !rooms.Contains(p.Room) && (p.Slept || !Clear(p));
            var roomy=stores.Where(p=>kept!=null || (Space(p)>=trade.Free && !used.Contains(p.At))).ToArray();
            problem??=Pick("store",roomy.Where(p=>kept!=null || p.Barred || !(Private(p) || Elsewhere(p) || Meant(p))).OrderBy(p=>!Clear(p)).ToArray(),"store chest",
                $"The {where} has no other chest with {room} {around}."+
                (roomy.Length>0 ? $" The one at {location(roomy[0].At)} {(Private(roomy[0]) ? "is in a house and may be yours" : Meant(roomy[0]) ? "holds things for another trade" : "stands closer to another workplace")}." : ""));
            return problem==null ? new(places,slots.ToArray()) : null;
        }
    }
}
