using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // #548. Everything that somebody may do in a community. The numbers are saved, so a new one goes to the end.
    internal enum Right
    {
        See=0, Days=1, Jobs=2, Hire=3, Dismiss=4, Places=5,      // People: needs and plans, their day, who does what, taking in, sending away, beds and workplaces.
        Orders=6, Stock=7,                                       // Work: single orders, and how much of each good they keep.
        Build=8, Raze=9, Names=10, Land=11,                      // Building: what comes next and where, moving and pulling down, names of rooms, how far the land goes.
        PutIn=12, TakeOut=13, Trade=14,                          // Goods: the shared chests, and trade in the name of all.
        Gates=15, Alarm=16, Enemies=17, Wolves=18,               // Defence.
        Invite=19, Ranks=20, Ticks=21, Rename=22                 // The community: taking in players, giving ranks, what a rank may do, its name.
    }

    // #549. A rank has rights as ticks. Without a name of its own it is one of the first five, and the window has a word for it in each language.
    internal sealed record Rank(string Id,string Name,int Colour,long May)
    {
        internal bool Has(Right right) => (May>>(int)right&1)!=0;
        internal Rank With(Right right,bool on) => this with {May=on ? May|1L<<(int)right : May&~(1L<<(int)right)};
    }
    // A player with a rank, and what they may do more or less than it says.
    internal sealed record Ranked(string Uid,string Name,string Rank,long More=0,long Less=0);
    // Who changed what, so that the owner can look it up.
    internal sealed record Change(double Hour,string By,string What,string Whom,string To);

    // The ranks of one community, the highest first, and who has them. The owner stands above all of them and is in no list. Whoever is in none is a guest.
    internal sealed record Charter(Rank[] Ranks,Ranked[] People=null,Change[] Changes=null)
    {
        internal const string Guest="guest", Helper="helper", Deputy="deputy", Member="member";
        internal const int MostRanks=12, MostPeople=64, Kept=100, Long=20;
        internal static readonly Right[] All=Enum.GetValues<Right>();
        // Those that something in the mod asks for. The window shows no others. tests/rights_check.py compares this with the code.
        internal static readonly Right[] Asked={Right.See,Right.Days,Right.Places,Right.Hire,Right.Dismiss,Right.Orders,Right.Stock,Right.Build,Right.Names,Right.Land,Right.PutIn,Right.TakeOut,Right.Gates,Right.Wolves,Right.Ranks,Right.Ticks,Right.Rename};
        static long Of(params Right[] rights) => rights.Aggregate(0L,(sum,r)=>sum|1L<<(int)r);
        // A helper may do what helpers could do before there were ranks. A guest can bring something, because that is how somebody earns a rank.
        internal static readonly Charter First=new(new Rank[]
        {
            new(Deputy,"",0xb9743a,All.Aggregate(0L,(sum,r)=>sum|1L<<(int)r)),
            new(Helper,"",0x7d9450,All.Except(new[] {Right.Invite,Right.Ranks,Right.Ticks,Right.Rename}).Aggregate(0L,(sum,r)=>sum|1L<<(int)r)),
            new(Member,"",0x4f7f8f,Of(Right.See,Right.PutIn,Right.TakeOut,Right.Gates,Right.Names)),
            new(Guest,"",0x8a8172,Of(Right.PutIn))
        });
        internal Ranked[] Everybody => People ?? Array.Empty<Ranked>();
        internal Change[] Log => Changes ?? Array.Empty<Change>();
        internal Ranked Person(string uid) => Everybody.FirstOrDefault(p=>p.Uid==uid);
        internal Rank Of(string uid) => Ranks.FirstOrDefault(r=>r.Id==Person(uid)?.Rank) ?? Ranks[^1];
        // The lower the number, the higher they stand. The owner is above the first one.
        internal int Height(string uid,string owner) => uid==owner ? -1 : Array.IndexOf(Ranks,Of(uid));

        internal bool May(string uid,Right right,string owner)
        {
            if (uid==owner) return true;
            long bit=1L<<(int)right; var p=Person(uid);
            return (p?.Less & bit) is null or 0 && ((p?.More & bit) is not (null or 0) || Of(uid).Has(right));
        }

        // What somebody does with it, or why they cannot. Nobody touches a rank or a person at their own height or above, and nobody gives what they do not have.
        internal (Charter New,string Problem) Give(string by,string owner,string uid,string name,string rank,double hour)
        {
            if (Asks(by,owner,Right.Ranks) is { } no) return (null,no);
            if (uid==owner) return (null,"owner");
            int mine=Height(by,owner), to=Array.FindIndex(Ranks,r=>r.Id==rank);
            if (to<0) return (null,"norank");
            if (uid==by || Height(uid,owner)<=mine || to<=mine) return (null,"above");
            if (Of(uid).Id==rank) return (this,null);
            // #849. A rank is nothing else than many rights at once. What they had before nobody gives them.
            if (Asked.Any(r=>Ranks[to].Has(r) && !May(by,r,owner) && !May(uid,r,owner))) return (null,"lacks");
            var rest=Everybody.Where(p=>p.Uid!=uid).ToArray();
            if (rank!=Guest && rest.Length>=MostPeople) return (null,"many");
            // Single rights belong to what they were. They begin with the new rank alone.
            return (Told(this with {People=rank==Guest ? rest : rest.Append(new(uid,name,rank)).ToArray()},hour,by,"rank",name,rank),null);
        }

        // One right more or less than their rank has.
        internal (Charter New,string Problem) Single(string by,string owner,string uid,Right right,bool? on,double hour)
        {
            if (Asks(by,owner,Right.Ranks) is { } no) return (null,no);
            if (uid==owner) return (null,"owner");
            if (Person(uid) is not { } p) return (null,"guest"); // They get a rank first, so that there is a list with all who may do something.
            if (uid==by || Height(uid,owner)<=Height(by,owner)) return (null,"above");
            long bit=1L<<(int)right; bool has=Of(uid).Has(right);
            if ((on ?? has) && !May(uid,right,owner) && !May(by,right,owner)) return (null,"lacks"); // Also when it only becomes as their rank has it (#849).
            var next=p with {More=p.More&~bit,Less=p.Less&~bit};
            if (on is { } wish && wish!=has) next=wish ? next with {More=next.More|bit} : next with {Less=next.Less|bit};
            return next==p ? (this,null) : (Told(this with {People=Everybody.Select(q=>q==p ? next : q).ToArray()},hour,by,on==null ? "asrank" : on.Value ? "single" : "nosingle",p.Name,right.ToString()),null);
        }

        internal (Charter New,string Problem) Tick(string by,string owner,string rank,Right right,bool on,double hour)
        {
            if (Mine(by,owner,rank) is { } no) return (null,no);
            if (on && rank==Guest && right is Right.Ranks or Right.Ticks) return (null,"guests");
            if (on && !May(by,right,owner)) return (null,"lacks");
            var old=Ranks.First(r=>r.Id==rank); var next=old.With(right,on);
            return next==old ? (this,null) : (Told(Put(old,next),hour,by,on ? "tick" : "untick",Label(old),right.ToString()),null);
        }

        // A new one stands just above the guests, and may do nothing yet.
        internal (Charter New,string Problem) Add(string by,string owner,string id,string name,int colour,double hour)
        {
            if (Asks(by,owner,Right.Ticks) is { } no) return (null,no);
            if (Ranks.Length>=MostRanks) return (null,"many");
            name=VillageTitles.Tidy(name);
            if (string.IsNullOrEmpty(id) || Ranks.Any(r=>r.Id==id) || Named(name,null) is { }) return (null,"name");
            if (Height(by,owner)>=Ranks.Length-1) return (null,"above");
            return (Told(this with {Ranks=Ranks[..^1].Append(new(id,name,colour&0xffffff,0)).Append(Ranks[^1]).ToArray()},hour,by,"add",name,""),null);
        }
        internal (Charter New,string Problem) Call(string by,string owner,string rank,string name,int colour,double hour)
        {
            if (Mine(by,owner,rank) is { } no) return (null,no);
            name=VillageTitles.Tidy(name); var old=Ranks.First(r=>r.Id==rank);
            if (!(name=="" && old.Name=="") && Named(name,rank) is { }) return (null,"name");
            var next=old with {Name=name,Colour=colour&0xffffff};
            return next==old ? (this,null) : (Told(Put(old,next),hour,by,"name",Label(old),name),null);
        }
        // One place up or down, among those below whoever does it. The guests stay last.
        internal (Charter New,string Problem) Move(string by,string owner,string rank,int down,double hour)
        {
            if (Mine(by,owner,rank) is { } no) return (null,no);
            int at=Array.FindIndex(Ranks,r=>r.Id==rank), to=at+Math.Sign(down);
            if (rank==Guest || to<=Height(by,owner) || to>=Ranks.Length-1) return (null,"above");
            var all=Ranks.ToArray(); (all[at],all[to])=(all[to],all[at]);
            return (Told(this with {Ranks=all},hour,by,down>0 ? "down" : "up",Label(all[to]),""),null);
        }
        // Whoever had it is a guest then. Nobody gets more than before because a rank goes.
        internal (Charter New,string Problem) Drop(string by,string owner,string rank,double hour)
        {
            if (Mine(by,owner,rank) is { } no) return (null,no);
            if (rank==Guest) return (null,"guest");
            var old=Ranks.First(r=>r.Id==rank);
            return (Told(this with {Ranks=Ranks.Where(r=>r!=old).ToArray(),People=Everybody.Where(p=>p.Rank!=rank).ToArray()},hour,by,"drop",Label(old),""),null);
        }

        // Which right an order needs, by its words. Null for one that nobody knows, and then nobody may give it.
        internal static Right? For(string[] words) => words.Length==0 ? Right.See : words[0] switch
        {
            "roster" or "scan" or "map" => Right.See,
            "helper" => words.Length==1 ? Right.See : Right.Ranks,
            "newcomer" => words.Length==1 ? Right.See : Right.Hire,
            "keep" => words.Length==1 ? Right.See : Right.Stock,
            "workplace" => words.Length==1 ? Right.See : Right.Places,
            "room" or "building" => words.Length==1 ? Right.See : Right.Names,
            "bed" or "offer" or "review" or "confirm" => Right.Hire,
            "end" => Right.Dismiss,
            "house" or "home" or "build" => Right.Build,
            "wolf" => Right.Wolves,
            "hammer" or "timber" or "potter" or "glass" or "cook" or "baker" or "supply" or "store" or "quern" or "kiln" or "clear" or "startat" or "linen" or "boards" or
                "plant" or "check-seedling" or "deliver" or "retry" or "recover" => Right.Orders,
            var day when day.StartsWith("day",StringComparison.Ordinal) => Right.Orders,
            _ => null
        };

        string Asks(string by,string owner,Right right) => May(by,right,owner) ? null : "mayNot";
        string Mine(string by,string owner,string rank) => Asks(by,owner,Right.Ticks) ?? (Array.FindIndex(Ranks,r=>r.Id==rank) is var at && at<0 ? "norank" : at<=Height(by,owner) ? "above" : null);
        string Named(string name,string but) => !VillageTitles.Allowed(name) || name.Length>Long || Ranks.Any(r=>r.Id!=but && string.Equals(r.Name,name,StringComparison.OrdinalIgnoreCase)) ? "name" : null;
        static string Label(Rank r) => r.Name!="" ? r.Name : r.Id;
        Charter Put(Rank old,Rank next) => this with {Ranks=Ranks.Select(r=>r==old ? next : r).ToArray()};
        static Charter Told(Charter now,double hour,string by,string what,string whom,string to) => now with {Changes=now.Log.Append(new(Math.Round(hour,2),by,what,whom,to)).TakeLast(Kept).ToArray()};

        // Whoever helped before there were ranks is a helper.
        internal static Charter From(IEnumerable<(string Uid,string Name)> helpers) => First with {People=helpers.DistinctBy(h=>h.Uid).Take(MostPeople).Select(h=>new Ranked(h.Uid,h.Name,Helper)).ToArray()};

        internal byte[] Save() => JsonSerializer.SerializeToUtf8Bytes(this);
        // Null when it cannot be read. Then nobody but the owner may do anything, which is the safe side.
        internal static Charter Read(byte[] raw)
        {
            if (raw is not { Length: >0 }) return null;
            try
            {
                if (JsonSerializer.Deserialize<Charter>(raw) is not { Ranks: { } ranks } all) return null;
                ranks=ranks.Where(r=>!string.IsNullOrEmpty(r?.Id) && r.Name!=null).DistinctBy(r=>r.Id).ToArray();
                if (ranks.Length==0 || ranks[^1].Id!=Guest) return null;
                return new(ranks,all.Everybody.Where(p=>!string.IsNullOrEmpty(p?.Uid) && p.Name!=null && p.Rank!=Guest && ranks.Any(r=>r.Id==p.Rank)).DistinctBy(p=>p.Uid).ToArray(),all.Log.Where(c=>c!=null).TakeLast(Kept).ToArray());
            }
            catch (JsonException) { return null; }
        }
    }
}
