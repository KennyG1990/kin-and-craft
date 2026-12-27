using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #731. A reading of what the game already knows. References only have meaning in this
    // response. No save keys, player identities, tickets or private memories go to the reader.
    internal sealed record ChroniclePerson(int Ref, string Name, string Role, bool Present, int Stage);
    internal sealed record ChronicleLink(int From, int To, string Relation);
    internal sealed record ChronicleLine(double Hour, int Who, string Kind, string Detail);
    internal sealed record ChronicleView(string Village, double Day, double Now, ChroniclePerson[] People,
        ChronicleLink[] Links, ChronicleLine[] Lines, int Finished, bool Limited);

    internal sealed partial class Membership
    {
        // Removal and dismissal also call Died(). Only the server's physical death event is
        // evidence. Bind the attestation to this village and this exact agreement. No inferred
        // cause, achievement, social memory or family change. See Society Sim #684.
        sealed record DeathObservation(string Village, string Person, string Name, double Hour);
        string DeathKey(Grant grant) => Kept("death-"+grant.Terms.Ticket);

        internal void ObserveDeath(Resident person)
        {
            var village=Read();
            var id=person.Read("identity");
            if (village?.Active(id,Hour) is not { } grant) return;
            string key=DeathKey(grant);
            if (save.GetData(key)!=null) return;
            var observation=new DeathObservation(village.Id,id,Label(person.GetName()),Hour);
            save.StoreData(key,JsonSerializer.SerializeToUtf8Bytes(observation));
        }

        static string Label(string value) => new string((value ?? "").Where(c=>!char.IsControl(c)).Take(48).ToArray()).Trim();

        internal ChronicleView Chronicle(IServerPlayer reader)
        {
            var v=Read();
            if (v==null || !Manages(v,reader)) return null;
            double now=Hour;
            var family=Families;
            var current=Members(v).Where(g=>g.Current(now)).ToDictionary(g=>g.Terms.Person);
            var loaded=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r.Read("identity") is { Length:>0 } id && current.ContainsKey(id))
                .DistinctBy(r=>r.Read("identity")).ToDictionary(r=>r.Read("identity"),r=>Label(r.GetName()));
            var people=new Dictionary<string,ChroniclePerson>();
            var links=new List<ChronicleLink>();
            var lines=new List<ChronicleLine>();
            bool limited=false;
            int Person(string id, string known=null, string duty=null)
            {
                if (string.IsNullOrEmpty(id)) return 0;
                if (people.TryGetValue(id,out var entry)) return entry.Ref;
                if (people.Count>=256) { limited=true; return 0; }
                var kid=family.Of(id);
                var name=loaded.GetValueOrDefault(id) ?? known ?? Label(kid?.Name);
                int index=people.Count+1;
                bool present=current.TryGetValue(id,out var grant);
                people.Add(id,new(index,string.IsNullOrWhiteSpace(name) ? $"Resident {index}" : name,
                    grant?.Terms.Duty ?? duty ?? "",present,kid?.Age ?? -1));
                return index;
            }
            void Join(int a,int b,string forward,string back)
            {
                if (a==0 || b==0 || a==b) return;
                links.Add(new(a,b,forward));
                links.Add(new(b,a,back));
            }
            void Event(double hour,int who,string kind,string detail)
            {
                if (who!=0 && double.IsFinite(hour) && hour<=now) lines.Add(new(hour,who,kind,detail));
            }
            foreach (var id in current.Keys) Person(id);
            // History contains signed agreements, including those whose end reason is unknown.
            // The current census must not count a past or pending agreement.
            var history=v.History.TakeLast(512).ToArray();
            limited |= history.Length<v.History.Length;
            foreach (var g in history.Reverse())
            {
                var t=g.Terms;
                if (g.AwaitingReceipt || t.Starts>now || save.GetData(DeathKey(g)) is not { } raw) continue;
                var d=JsonSerializer.Deserialize<DeathObservation>(raw);
                if (d!=null && d.Village==v.Id && d.Person==t.Person && d.Hour>=t.Starts && d.Hour<=now)
                    Event(d.Hour,Person(t.Person,Label(d.Name),t.Duty),"death",t.Duty);
            }
            foreach (var pair in family.Couples)
            {
                int a=Person(pair.Mother), b=Person(pair.Father);
                Join(a,b,"Partner","Partner");
                if (a!=0 && b!=0) Event(pair.Since,a,"couple",people[pair.Father].Name);
            }
            foreach (var child in family.Kids)
            {
                int who=Person(child.Id);
                Event(child.Born,who,"birth","");
                Join(who,Person(child.Mother),"Mother","Child");
                Join(who,Person(child.Father),"Father","Child");
                if (!string.IsNullOrEmpty(child.By))
                    foreach (var carer in Orphans.Carers(child,family).Distinct())
                        Join(who,Person(carer),"Guardian","Ward");
            }
            foreach (var g in history.Reverse())
            {
                var t=g.Terms;
                if (!g.AwaitingReceipt && t.Starts<=now && t.Duty!="home")
                    Event(t.Starts,Person(t.Person,null,t.Duty),"trade",t.Duty);
            }
            return new(Label(v.Name),Day,now,people.Values.ToArray(),links.Distinct().ToArray(),
                lines.OrderByDescending(e=>e.Hour).ThenBy(e=>e.Who).ToArray(),
                v.Buildings?.Count(b=>b.Done && !b.Quit) ?? 0, limited);
        }
    }
}
