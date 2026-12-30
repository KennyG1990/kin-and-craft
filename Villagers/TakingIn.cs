using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // A player may end an agreement and make a new one. As long as they are about, they are the parents.
        bool About(string id,Func<string,bool> lives) => !string.IsNullOrEmpty(id) && (lives(id) || Loaded(id)?.Alive==true);

        // #462. A child whose parents are both gone is taken in by somebody who lives here. Looked at each quarter of an hour.
        void Orphaned(Register v,Grant[] members,Func<string,bool> lives)
        {
            foreach (var kid in Families.Kids.Where(k=>!k.Settled && k.Age<Family.Grown).ToArray())
            {
                bool There(string id) => About(id,lives);
                if (There(kid.Mother) || There(kid.Father)) { if (kid.Alone>0) Families=Families.Now(kid with {Alone=0,By="",Then="",And=""}); continue; }
                if (Orphans.Carers(kid,Families).Any(There) || Loaded(kid.Id) is not Child { Alive: true } child) continue;
                if (kid.Alone==0 || !string.IsNullOrEmpty(kid.By))
                {
                    Families=Families.Now(kid with {Alone=Hour,By="",And=""});
                    api.Logger.Notification("Village: {0} in {1} has nobody left who looks after it.",kid.Name,v.Name);
                    continue; // Whoever is closest hears of it with the next look.
                }
                var houses=HouseOfBed(v);
                int House(string id) => members.FirstOrDefault(g=>g.Terms.Person==id)?.Terms.Bed is { } bed ? houses.GetValueOrDefault(bed) : 0;
                var free=Rights(v) is { } self ? houses.Keys.Where(p=>!KeptOut(p) && !PlayersBed(p) && !promised.ContainsValue(p) && Available(v,self,p)).Select(p=>houses[p]).ToHashSet() : new();
                bool Kin(string id) => Families.Of(id) is { } k && (k.Mother==kid.Mother || k.Father==kid.Father) || new[] {kid.Mother,kid.Father}.Select(Families.Of).Any(p=>p!=null && (p.Mother==id || p.Father==id));
                var people=members.Where(g=>g.Terms.Ends>=Proposal.Never && Families.Of(g.Terms.Person) is not { Settled: false }).Select(g=>Loaded(g.Terms.Person)).Where(p=>p is { Alive: true } and not Child).Select(p=>
                {
                    string id=p.Read("identity"); var two=Families.With(id);
                    return new Guardian(id,Kin(id),Family.Wishes(id)-(two?.Children ?? 0),Families.Kids.Count(k=>k.Age<=Family.Small && !k.Settled && LivesHere(k.Id) && Orphans.Carers(k,Families).Contains(id)),
                        two!=null,p.Nature.Greet<1,House(id) is >0 and var house && (house==House(kid.Id) || free.Contains(house)));
                }).ToArray();
                if (Orphans.Takes(people,kid.Id,(Hour-kid.Alone)/Day) is not { } takes) continue;
                string name=Loaded(takes.Id).GetName(), story=child.Read("story");
                Families=Families.Now(kid with {By=takes.Id,Then=name,And=Families.With(takes.Id) is { } pair ? pair.Mother==takes.Id ? pair.Father : pair.Mother : ""});
                if (Families.With(takes.Id) is { } c) Families=Families.Now(c with {Children=c.Children+1,Last=Hour});
                child.Write("story",$"{story} When they were gone {name} took me in.");
                child.Cared=Hour-Care.Small; // Somebody comes at once.
                api.Logger.Notification("Village: {0} in {1} takes in {2}, whose parents are gone: {3}.",name,v.Name,kid.Name,string.IsNullOrEmpty(kid.Of) ? "nobody knows who they were" : kid.Of);
                Tell(v,$"{name} takes in {kid.Name}, who has lost both parents.");
            }
        }
    }
}
