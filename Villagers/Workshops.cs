using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #159. Where one villager works. It belongs to them like their bed, until they leave the village or the
    // player gives them another. Places are named as in their trade. A chest is missing until it is known.
    internal sealed record Workshop(string Person,string Name,string Duty,Dictionary<string,Site> Places)
    {
        internal static Workshop Of(string person,string name,string duty,IReadOnlyDictionary<string,Site> places) =>
            new(person,name,duty,Trade.All[duty].Keeps.Where(o=>places.ContainsKey(o.Place)).ToDictionary(o=>o.Place,o=>places[o.Place]));

        // What a villager is found by. A wood cutter has no station of their own, so theirs is the tool chest.
        internal (string Name,Site At) Sign()
        {
            var (place,_,name)=Trade.All[Duty].Keeps.First(o=>Places.ContainsKey(o.Place));
            return (name,Places[place]);
        }

        // The other chests, as far as they are known.
        internal IEnumerable<(string Name,Site At)> Chests() => Trade.All[Duty].Keeps
            .Where(o=>o.Kind=="chest" && Places.ContainsKey(o.Place) && Places[o.Place]!=Sign().At).Select(o=>(o.Name,Places[o.Place]));

        IEnumerable<Site> Stations => Trade.All[Duty].Keeps.Where(o=>o.Kind!="chest" && Places.ContainsKey(o.Place)).Select(o=>Places[o.Place]);
        // The player may let two villagers share a chest. A station has one owner.
        internal bool Shares(Workshop other) => Stations.Intersect(other.Stations).Any();
        internal bool Same(Workshop other) => Duty==other.Duty && Name==other.Name && Places.Count==other.Places.Count &&
            Places.All(p=>other.Places.GetValueOrDefault(p.Key)==p.Value);

        // Chests and small stations that are at another place than before.
        internal IEnumerable<(string Name,Site At)> Moved(Workshop before) => Trade.All[Duty].Keeps
            .Where(o=>Places.TryGetValue(o.Place,out var at) && before.Places.TryGetValue(o.Place,out var old) && old!=at).Select(o=>(o.Name,Places[o.Place]));

        // With places that were not known yet. Nothing that is known changes.
        internal Workshop Grown(IReadOnlyDictionary<string,Site> more) => this with {Places=Trade.All[Duty].Keeps.Aggregate(new Dictionary<string,Site>(Places),(all,o)=>
        {
            if (!all.ContainsKey(o.Place) && more.TryGetValue(o.Place,out var at) && !all.ContainsValue(at)) all[o.Place]=at;
            return all;
        })};

        internal bool Valid(Site centre) => Guid.TryParseExact(Person,"N",out _) && !string.IsNullOrWhiteSpace(Name) &&
            Trade.All.TryGetValue(Duty??"",out var trade) && Places?.Count>0 &&
            Places.All(p=>trade.Keeps.Any(o=>o.Place==p.Key) && p.Value is { } at && SettlementLogic.InBounds(centre,at.Dimension,at.X,at.Y,at.Z)) &&
            (Places.ContainsKey(trade.Place) || trade.Keeps.All(o=>o.Place!=trade.Place)) &&
            !(Places.TryGetValue("store",out var store) && Places.Any(p=>p.Key!="store" && p.Value==store));

        // It gives no rights, so one that cannot be read is forgotten. The villager then gets another.
        internal static Workshop[] Usable(Workshop[] saved,Site centre)
        {
            var kept=new List<Workshop>();
            foreach (var w in saved ?? Array.Empty<Workshop>())
                if (w?.Valid(centre)==true && !kept.Any(k=>k.Person==w.Person || k.Shares(w))) kept.Add(w);
            return kept.Count>0 ? kept.ToArray() : null;
        }

        // What somebody else works with, and whether they have all their chests. As long as they do not, the chests
        // around their stations are for them.
        internal sealed record Holder(string Name,string Kind,bool Whole)
        {
            internal bool Waits => Kind!="chest" && !Whole;
        }

        // Everything that somebody else works with, in any of these villages. Gone says that a place has no chest any more.
        internal static Dictionary<Site,Holder> Others(IEnumerable<Register> villages,string person,Func<Site,bool> gone=null)
        {
            var taken=new Dictionary<Site,Holder>();
            foreach (var w in villages.Where(v=>v!=null).SelectMany(v=>v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Person!=person))
            {
                bool whole=Trade.All[w.Duty].Keeps.All(k=>w.Places.TryGetValue(k.Place,out var at) && !(k.Kind=="chest" && gone?.Invoke(at)==true));
                foreach (var (place,kind,_) in Trade.All[w.Duty].Keeps)
                    if (w.Places.TryGetValue(place,out var at)) taken.TryAdd(at,new(w.Name,kind,whole));
            }
            return taken;
        }
    }

    // The places that a search must use. A villager who has a workplace works there, and the player can pick
    // others. Nothing else is ever taken for one of them.
    internal sealed class Chosen : Dictionary<string,Site>
    {
        readonly HashSet<string> own=new();
        readonly string who;

        internal Chosen(string who=null,Workshop home=null)
        {
            this.who=who;
            foreach (var (place,at) in home?.Places ?? new()) { this[place]=at; own.Add(place); }
        }

        // The same, and also these places.
        internal Chosen With(IReadOnlyDictionary<string,Site> places)
        {
            var all=new Chosen(who);
            foreach (var (place,at) in this.Concat(places)) all[place]=at;
            all.own.UnionWith(own);
            return all;
        }

        internal Chosen Without(string place)
        {
            var all=new Chosen(who);
            foreach (var (key,at) in this.Where(p=>p.Key!=place))
            {
                all[key]=at;
                if (own.Contains(key)) all.own.Add(key);
            }
            return all;
        }

        // #181. Keep the other chests and stations of an existing workplace when only part of it changes at the same main place.
        internal static Chosen ForWorkplace(string who,string duty,Trade trade,Workshop home,Chosen picked,System.Func<string,Site,bool> gone)
        {
            var (sign,_,_)=trade.Keeps.First();
            if (home==null || home.Duty!=duty || !picked.TryGetValue(sign,out var pickedSign) || home.Places.GetValueOrDefault(sign)!=pickedSign)
                return picked;
            var merged=new Chosen(who,home);
            merged.Release(trade,gone);
            foreach (var (place,at) in picked)
            {
                if (place!=sign)
                    foreach (var other in merged.Where(p=>!picked.ContainsKey(p.Key) && merged.Owns(p.Key) && p.Value==at).Select(p=>p.Key).ToArray())
                        merged.Drop(other);
                merged.Pick(trade,place,at);
            }
            return merged;
        }

        internal bool Owns(string place) => own.Contains(place);
        void Drop(string place) { own.Remove(place); Remove(place); }

        internal void Pick(Trade trade,string place,Site at)
        {
            // Another station has other chests. What was in one chest is together in the next one too.
            if (own.Contains(place) && this[place] is var before && before!=at)
                foreach (var old in own.Where(o=>place==trade.Place || this[o]==before).ToArray()) Drop(old);
            this[place]=at;
        }

        // Something beside their station was taken away. They look for another one there, but never for another station.
        internal void Release(Trade trade,System.Func<string,Site,bool> gone)
        {
            if (!own.Contains(trade.Place)) return;
            foreach (var (place,kind,_) in trade.Keeps.Where(o=>o.Place!=trade.Place && own.Contains(o.Place)).ToArray())
                if (gone(kind,this[place])) Drop(place);
        }

        internal string Name(string place,string name) => own.Contains(place) ? $"{who}'s {name}" : $"the {name} you chose";
    }
}
