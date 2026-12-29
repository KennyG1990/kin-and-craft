using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageSample
{
    internal sealed record ChroniclePerson(int Ref,string Name,string Role,bool Present,int Stage,int Home);
    internal sealed record ChronicleLink(int From,int To,string Relation);
    internal sealed record ChronicleLine(double Hour,int Who,string Kind,string Detail,bool Fresh);
    internal sealed record ChronicleView(string Village,double Day,double Now,ChroniclePerson[] People,
        ChronicleLink[] Links,ChronicleLine[] Lines,int Finished,bool Limited,uint Seal,ChronicleSite[] Sites,
        double Since,int Previous,int Entered,int Left,int Total);

    internal sealed partial class Membership
    {
        sealed record DeathObservation(string Village,string Person,string Name,double Hour);
        string DeathKey(Grant grant) => Kept("death-"+grant.Terms.Ticket);

        T Receipt<T>(string key,ref bool limited) where T:class
        {
            var raw=save.GetData(key);
            if (raw==null) return null;
            try
            {
                if (raw.Length>0 && raw.Length<=512*1024 && JsonSerializer.Deserialize<T>(raw) is { } item) return item;
            }
            catch (JsonException) { }
            limited=true;
            return null;
        }

        internal void ObserveDeath(Resident person)
        {
            var village=Read();
            var id=person.Read("identity");
            if (village?.Active(id,Hour) is not { } grant) return;
            string key=DeathKey(grant);
            bool bad=false;
            if (Receipt<DeathObservation>(key,ref bad) is { } stored && stored.Person==id && stored.Village==village.Id) return;
            var observation=new DeathObservation(village.Id,id,Label(person.GetName()),Hour);
            save.StoreData(key,JsonSerializer.SerializeToUtf8Bytes(observation));
        }

        static string Label(string value)
        {
            string s=new string((value ?? "").Where(c=>!char.IsControl(c)).Take(48).ToArray()).Trim();
            return s.Length>0 && char.IsHighSurrogate(s[^1]) ? s[..^1] : s;
        }

        // This is a bounded reading of native records. Society Sim owns the durable
        // history, social decisions and event feed (#684 and #686).
        internal ChronicleView Chronicle(IServerPlayer reader,out Action acknowledge)
        {
            acknowledge=null;
            var v=Read();
            if (v==null || !May(v,reader,Right.See)) return null;
            double now=Hour;
            bool limited=false;
            var family=Families;
            string key=Kept("chronicle-"+v.Id), mark=Kept("reading-"+v.Id+"-"+reader.PlayerUID);
            var prev=Receipt<Bookmark>(mark,ref limited);
            if (prev?.Village!=v.Id || prev.Members==null || prev.Facts==null || prev.When>now || !double.IsFinite(prev.When)) prev=null;
            var old=Receipt<ChronicleLabels>(key,ref limited);
            if (old?.Village!=v.Id || old.Names==null || old.Seen==null) old=new(v.Id,new(),new(),Array.Empty<ObservedCouple>());
            var last=prev?.Facts.ToHashSet() ?? new();
            var keys=new HashSet<string>();
            var current=Members(v).Where(g=>g.Current(now)).ToDictionary(g=>g.Terms.Person);
            var active=current.Keys.ToArray();
            var known=v.History.Select(g=>g.Terms.Person).ToHashSet();
            foreach (var person in api.World.LoadedEntities.Values.OfType<Resident>())
            {
                string id=person.Read("identity");
                if (string.IsNullOrEmpty(id) || !known.Contains(id)) continue;
                string name=Label(person.GetName());
                if (name.Length>0) old.Names[id]=name;
            }
            var homes=HouseOfBed(v);
            var people=new Dictionary<string,ChroniclePerson>();
            var links=new List<ChronicleLink>();
            var lines=new List<ChronicleLine>();
            int Person(string id,string knownName=null,string duty=null)
            {
                if (string.IsNullOrEmpty(id)) return 0;
                if (people.TryGetValue(id,out var entry))
                {
                    // A later record (e.g. a foster placement) may carry a missing name.
                    if (entry.Name=="Name unknown" && Label(knownName) is { Length:>0 } found)
                        people[id]=entry with {Name=found};
                    return entry.Ref;
                }
                if (people.Count>=192) { limited=true; return 0; }
                var kid=family.Of(id);
                string name=Label(old.Names.GetValueOrDefault(id) ?? knownName ?? kid?.Name);
                int index=people.Count+1;
                bool present=current.TryGetValue(id,out var grant);
                people.Add(id,new(index,name.Length==0 ? "Name unknown" : name,
                    Label(grant?.Terms.Duty ?? duty),present,kid?.Age ?? -1,
                    grant?.Terms.Bed is { } bed ? homes.GetValueOrDefault(bed) : 0));
                return index;
            }
            void Join(int a,int b,string forward,string back)
            {
                if (a==0 || b==0 || a==b) return;
                if (links.Count>=512) { limited=true; return; }
                links.Add(new(a,b,forward)); links.Add(new(b,a,back));
            }
            void Event(double hour,int who,string kind,string detail,string basis)
            {
                if ((who==0 && kind is not ("build" or GuildCommissions.SightingKind or GuildCommissions.CommissionKind)) || hour<0 || !double.IsFinite(hour) || hour>now) return;
                string token=kind+"-"+basis;
                if (!keys.Add(token)) return;
                lines.Add(new(hour,who,kind,Label(detail),prev!=null && !last.Contains(token) && hour>=prev.When));
            }
            foreach (var id in active) Person(id);
            // Scan each distinct agreement for its own native receipt, independently of
            // ordinary timeline paging. Old releases alone never imply death.
            foreach (var g in v.History.Reverse())
            {
                var t=g.Terms;
                if (g.AwaitingReceipt || t.Starts>now) continue;
                var d=Receipt<DeathObservation>(DeathKey(g),ref limited);
                if (d!=null && d.Village==v.Id && d.Person==t.Person && d.Hour>=t.Starts && d.Hour<=now)
                    Event(d.Hour,Person(t.Person,Label(d.Name),t.Duty),"death",t.Duty,t.Ticket);
            }
            foreach (var child in family.Kids.OrderByDescending(k=>k.Born))
            {
                int who=Person(child.Id);
                Event(child.Born,who,"birth","",child.Id);
                Join(who,Person(child.Mother),"Mother","Child");
                Join(who,Person(child.Father),"Father","Child");
                if (string.IsNullOrEmpty(child.By)) continue;
                Join(who,Person(child.By,child.Then),"Taken in by","Foster child");
                if (!string.IsNullOrEmpty(child.And))
                    Join(who,Person(child.And),"Guardian","Ward");
            }
            var couples=family.Couples.Select(c=>new ObservedCouple(c.Mother,c.Father,c.Since))
                .Concat(old.Couples ?? Array.Empty<ObservedCouple>())
                .Where(c=>!string.IsNullOrEmpty(c.Mother) && !string.IsNullOrEmpty(c.Father) && c.Mother!=c.Father)
                .DistinctBy(c=>string.CompareOrdinal(c.Mother,c.Father)<=0 ? (c.Mother,c.Father) : (c.Father,c.Mother))
                .Take(128).ToArray();
            foreach (var pair in couples)
            {
                int a=Person(pair.Mother), b=Person(pair.Father);
                Join(a,b,"Partner","Partner");
                if (a!=0 && b!=0) Event(pair.Since,a,"couple",people[pair.Father].Name,pair.Mother+pair.Father+pair.Since.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            }
            // A second agreement for the same resident can be a move, not an arrival.
            var first=v.History.Where(g=>!g.AwaitingReceipt && g.Terms.Starts<=now).OrderBy(g=>g.Terms.Starts)
                .DistinctBy(g=>g.Terms.Person).Reverse();
            foreach (var g in first)
            {
                var t=g.Terms;
                if (family.Of(t.Person)==null) Event(t.Starts,Person(t.Person,null,t.Duty),"trade",t.Duty,t.Person);
            }
            var houses=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Quit && !b.Razes).OrderBy(b=>b.Done).ToArray();
            var places=new List<ChronicleSite>();
            foreach (var b in houses)
            {
                if (b.Drawing==null && !Plans.ContainsKey(b.Plan)) { limited=true; continue; }
                if (b.Done)
                {
                    if (!old.Seen.TryGetValue(b.Id,out double when) || when>now || !double.IsFinite(when))
                        old.Seen[b.Id]=when=now;
                    int worker=known.Contains(b.Person) ? Person(b.Person) : 0;
                    Event(when,worker,"build",Standing(b)?.Name ?? b.Plan,b.Id);
                }
                if (places.Count>=96) { limited=true; continue; }
                if (Describe(b,reader) is { } site)
                {
                    limited |= site.Left>site.Cells.Length;
                    places.Add(site);
                }
            }
            if (TheirWall is { } wall)
            {
                foreach (var part in wall.Parts)
                {
                    if (Of(v,part)!=null) continue;
                    if (places.Count>=96) { limited=true; break; }
                    if (SurveyWall(part,reader) is { } site)
                    {
                        limited |= site.Left>site.Cells.Length;
                        places.Add(site);
                    }
                }
            }
            // Keep a portion of every unbuilt section visible on long perimeter plans.
            int budget=3200/Math.Max(1,places.Count(site=>site.Cells.Length>0));
            for (int i=0;i<places.Count;i++)
            {
                var site=places[i];
                if (site.Cells.Length<=budget) continue;
                limited=true;
                places[i]=site with {Cells=site.Cells.Take(budget).ToArray()};
            }
            foreach (var entry in GuildLedger(v))
            {
                if (entry==null) continue;
                int who=0;
                if (entry.Kind==GuildCommissions.SightingKind)
                {
                    if (!string.IsNullOrEmpty(entry.WitnessId) && known.Contains(entry.WitnessId))
                        who=Person(entry.WitnessId,entry.WitnessName);
                    else if (!string.IsNullOrEmpty(entry.WitnessName))
                        who=people.Values.FirstOrDefault(p=>p.Name.Equals(entry.WitnessName,StringComparison.OrdinalIgnoreCase))?.Ref ?? 0;
                }
                Event(entry.Hour,who,entry.Kind,entry.Detail,entry.Key);
            }
            limited |= lines.Count>256;
            var recent=lines.OrderByDescending(e=>e.Hour).ThenBy(e=>e.Who).ToArray();
            var selected=recent.Where(e=>e.Kind=="death").Take(128).Concat(recent).Distinct().Take(256).OrderByDescending(e=>e.Hour).ToArray();
            var bookmark=new Bookmark(v.Id,now,active,keys.Take(1024).ToArray());
            // Retain only a compact label cache and observed standing structures.
            var survey=new ChronicleLabels(v.Id,old.Names.Where(n=>people.ContainsKey(n.Key)).ToDictionary(n=>n.Key,n=>Label(n.Value)),
                old.Seen.Where(n=>houses.Any(b=>b.Id==n.Key)).Take(512).ToDictionary(n=>n.Key,n=>n.Value),couples);
            acknowledge=()=>{
                if (Read() is not { } live || live.Id!=v.Id || !May(live,reader,Right.See)) return;
                save.StoreData(key,JsonSerializer.SerializeToUtf8Bytes(survey));
                save.StoreData(mark,JsonSerializer.SerializeToUtf8Bytes(bookmark));
            };
            return new(Label(v.Name),Math.Max(1,Day),now,people.Values.ToArray(),links.Distinct().ToArray(),
                selected,houses.Count(b=>b.Done),limited,Colours(v.Id),places.ToArray(),
                prev?.When ?? -1,prev?.Members.Length ?? 0,prev==null ? 0 : active.Except(prev.Members).Count(),
                prev==null ? 0 : prev.Members.Except(active).Count(),active.Length);
        }
    }
}
