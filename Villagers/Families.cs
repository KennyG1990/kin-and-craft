using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #283, #285. Two people who live together become a couple and have children. A child has a bed of its own from the first day,
    // and lives there like everybody else. When it is older it gets another body, and in the end a trade. The rules are in Family.cs.
    internal sealed partial class Membership
    {
        string FamiliesKey => Kept("families");
        Households families;
        double nextFamily, crowdedAt;

        internal Households Families
        {
            get
            {
                if (families!=null) return families;
                try { if (save.GetData(FamiliesKey) is { } raw) families=Households.Usable(JsonSerializer.Deserialize<Households>(raw)); }
                catch (Exception e) { api.Logger.Warning("The families of the village cannot be read, so they begin anew: {0}",e.Message); }
                return families??=Households.None;
            }
            private set
            {
                if (ReferenceEquals(value,families)) return;
                save.StoreData(FamiliesKey,JsonSerializer.SerializeToUtf8Bytes(value));
                families=value;
            }
        }

        // In hours. The admin decides, or else it takes a season.
        double Season => 3*Math.Max(1,api.World.Calendar.DaysPerMonth);
        double Carrying => Settings.Now.DaysToBirth>0 ? Settings.Now.DaysToBirth : Season;
        double Growing => Settings.Now.DaysToGrowUp>0 ? Settings.Now.DaysToGrowUp : Season;

        // For whom a bed has to stay free.
        internal int Expected => Families.Couples.Count(c=>c.Due>0);

        // Each second. Everything here takes days, so a look now and then is enough.
        internal void WatchFamilies()
        {
            if (!Settings.Now.Children || Read() is not { } v || dayActive || Rights(v)==null) { called.Clear(); LetGo(); return; }
            // In a camp whoever has no bed gets one anyway.
            if (!Alone && Families.Kids.Where(k=>!k.Settled && v.Active(k.Id,Hour)==null).Select(k=>new Guest(k.Id,k.Name,k.Duty,Hour)).ToArray() is { Length: >0 } homeless) TakeIn(v,homeless);
            Tend(v);
            StayHome(v);
            TalkItOver(v);
            LetGo();
            if (Hour<nextFamily && nextFamily-Hour<1) return;
            nextFamily=Hour+.25;
            var members=Members(v);
            bool Lives(string id) => members.Any(g=>g.Terms.Person==id) || Coming.Waiting.Any(g=>g.Person==id && !g.Sent);

            // Who died or left is no longer part of a couple. A child on its way still comes.
            if (Families.Couples.Where(c=>Lives(c.Mother) && (Lives(c.Father) || c.Due>0)).ToArray() is var still && still.Length<Families.Couples.Length) Families=Families with {Couples=still};
            // From before a child kept the names of its parents.
            foreach (var k in Families.Kids.Where(k=>string.IsNullOrEmpty(k.Of))) if (Families.With(k.Mother) is { } two && two.Has(k.Father)) { Families=Families.Now(k with {Of=Both(two)}); break; }
            if (GrowUp(v,members,Lives) || Bear(v)) return;
            Orphaned(v,members,Lives);
            Crowded(v);
            Pair(v,members);
            bool spare=Families.Couples.Select(c=>Loaded(c.Mother)).FirstOrDefault(p=>p!=null) is { } one && Founder.Beside(one,v.Owner) is { } self && FreeBeds(v,self)>Expected;
            lacks=Everybody+Expected>=Settings.Now.MostVillagers ? "there is no room for more people in this land" : spare ? null : "we have no bed for it";
            foreach (var g in members) if (Loaded(g.Terms.Person) is { } who && Kin(g.Terms.Person) is var said && who.Read("family")!=said) who.Write("family",said);
        }

        string lacks="we have no bed for it"; // Why nobody can have a child now, or null. Looked at each quarter of an hour.
        // What somebody says about the people closest to them.
        string Kin(string id)
        {
            string Name(string other) => Loaded(other)?.GetName() ?? Families.Of(other)?.Name;
            string All(IEnumerable<string> names) => names.Where(n=>n!=null).ToArray() is { Length: >0 } them ? them.Length==1 ? them[0] : string.Join(", ",them[..^1])+" and "+them[^1] : null;
            var said=new List<string>();
            if (Families.With(id) is { } c)
            {
                if (Name(c.Mother==id ? c.Father : c.Mother) is { } other) said.Add($"{other} and I are a couple.");
                if (c.Due>0) said.Add("We expect a child.");
                if (Family.Wish(c,id,Name(c.Mother==id ? c.Father : c.Mother) ?? "the other",Hour,Day,Growing,lacks) is { } wish) said.Add(wish);
            }
            if (All(Families.Kids.Where(k=>(k.Mother==id || k.Father==id) && LivesHere(k.Id)).Select(k=>k.Name)) is { } children) said.Add($"{(children.Contains(" and ") ? "My children are" : "My child is")} {children}.");
            if (All(Families.Kids.Where(k=>!string.IsNullOrEmpty(k.By) && Orphans.Carers(k,Families).Contains(id) && LivesHere(k.Id)).Select(k=>k.Name)) is { } taken) said.Add($"We took in {taken}.".Replace("We",Families.With(id)==null ? "I" : "We"));
            if (Families.Of(id) is { } me)
            {
                if (me.Alone>0 && !string.IsNullOrEmpty(me.Of)) said.Add($"{me.Of} were my parents.{(string.IsNullOrEmpty(me.Then) ? "" : $" {me.Then} took me in.")}");
                else if (All(new[] {Name(me.Mother),Name(me.Father)}) is { } parents) said.Add($"{parents} {(parents.Contains(" and ") ? "are my parents" : "is one of my parents")}.");
                if (All(Families.Kids.Where(k=>k.Id!=id && k.Mother==me.Mother && k.Father==me.Father && LivesHere(k.Id)).Select(k=>k.Name)) is { } others) said.Add($"I grew up with {others}.");
            }
            if (Pet(id) is { } pet) said.Add($"We have a wolf called {pet}.");
            return string.Join(" ",said);
        }

        // Only those who came to stay, and who are there to be asked.
        void Pair(Register v,Grant[] members)
        {
            var souls=new List<Soul>();
            foreach (var g in members.Where(g=>g.Terms.Ends>=Proposal.Never && Families.With(g.Terms.Person)==null))
            {
                if (Families.Of(g.Terms.Person) is { Settled: false }) continue;
                if (Loaded(g.Terms.Person) is not { } who) return;
                var kid=Families.Of(g.Terms.Person);
                souls.Add(new(g.Terms.Person,who.Woman,who is Child,v.History.Where(h=>h.Terms.Person==g.Terms.Person).Min(h=>h.Terms.Starts),kid?.Mother ?? "",kid?.Father ?? "",
                    who.Sheet.Faith=="none" ? "" : who.Sheet.Faith,who.Nature.Greet<1,new[] {kid?.By,kid?.And}.Where(f=>!string.IsNullOrEmpty(f)).ToArray()));
            }
            if (Family.Pair(souls,Families.Couples,Hour,Day) is not { } two) return;
            string both=Loaded(two.Mother).GetName()+" and "+Loaded(two.Father).GetName();
            Families=Families.Now(two with {Names=both});
            api.Logger.Notification("Village: {0} in {1} are a couple now. They would like {2} children.",both,v.Name,Family.Wishes(two));
            Tell(v,$"{both} are a couple now.");
        }

        static string Both(Couple c) => c.Names;

        // A couple that only waits for a bed.
        Couple Longing(Register v,IPlayer self) => Everybody+Expected<Settings.Now.MostVillagers && FreeBeds(v,self)<=Expected ?
            Families.Couples.FirstOrDefault(c=>Family.Wants(c,Hour,Day,Growing) && Loaded(c.Mother)!=null && Loaded(c.Father)!=null) : null;

        // Somebody wants a child and there is no bed for it. Said once in a while, for whoever builds there.
        void Crowded(Register v)
        {
            if (Alone || Hour<crowdedAt || Everybody+Expected>=Settings.Now.MostVillagers) return;
            foreach (var c in Families.Couples)
            {
                if (!Family.Wants(c,Hour,Day,Growing) || Loaded(c.Mother) is not { } mother || Loaded(c.Father)==null || Founder.Beside(mother,v.Owner) is not { } self || FreeBeds(v,self)>Expected) continue;
                crowdedAt=Hour+Day*3;
                Tell(v,$"{Both(c)} would like to have a child. It needs a bed of its own in a house."+
                    (HouseOf(v,c)!=null && Members(v).Any(g=>g.Terms.Duty=="builder") ? " A builder can add a room to theirs. Ask one of them." : ""));
                return;
            }
        }

        // A child needs a bed under a roof that nobody else was promised, and the server has to have room for one more. False when it has not.
        bool Expect(Register v,Couple c)
        {
            if (Loaded(c.Mother) is not { } mother || Founder.Beside(mother,v.Owner) is not { } self || Everybody+Expected>=Settings.Now.MostVillagers || FreeBeds(v,self)<=Expected) { lacks="we have no bed for it"; return false; }
            Families=Families.Now(c with {Due=Hour+Carrying*Day,Talked=Hour,Later=0});
            string when=Carrying<1.5 ? "tomorrow" : $"in about {Math.Round(Carrying)} days";
            api.Logger.Notification("Village: {0} in {1} expect a child {2}.",Both(c),v.Name,when);
            Tell(v,$"{Both(c)} expect a child. It will be born {when}, and one free bed is for it.");
            return true;
        }

        int FreeBeds(Register v,IPlayer self) => SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityBed).Select(s=>Place(s.At))
            .Count(p=>!KeptOut(p) && Indoors(p) && Available(v,self,p));

        // #457. A child sleeps in the house of its mother or its father, and otherwise as close to them as there is a bed.
        Site Cot(Register v,IPlayer self,string mother,string father)
        {
            var houses=HouseOfBed(v); var (hers,his)=(v.Active(mother,Hour)?.Terms.Bed,v.Active(father,Hour)?.Terms.Bed);
            int House(Site p) => p==null ? 0 : houses.GetValueOrDefault(p);
            bool With(Site p,Site bed) => House(bed) is >0 and var house && House(p)==house;
            if ((hers ?? his) is not { } theirs) return FreeBed(v,self,false);
            double Far(Site p) => Math.Pow(p.X-theirs.X,2)+Math.Pow(p.Y-theirs.Y,2)+Math.Pow(p.Z-theirs.Z,2);
            return SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityBed).Select(s=>Place(s.At)).Where(p=>!KeptOut(p) && !promised.ContainsValue(p) && !cots.Any(o=>o.Key!=mother && o.Value==p) && Indoors(p))
                .OrderBy(p=>With(p,hers) ? 0 : With(p,his) ? 1 : 2).ThenBy(Far).FirstOrDefault(p=>Available(v,self,p)) ?? FreeBed(v,self,false);
        }

        // True when a child was born.
        bool Bear(Register v)
        {
            foreach (var c in Families.Couples.Where(c=>Care.Comes(c.Due,Hour,Home(c))))
            {
                if (Loaded(c.Mother) is not { } mother || Founder.Beside(mother,v.Owner) is not { } self) continue;
                if ((cots.TryGetValue(c.Mother,out var ready) && Available(v,self,ready) ? ready : Cot(v,self,c.Mother,c.Father)) is not { } cot || !Indoors(cot)) continue; // It comes as soon as there is one.
                string id=Guid.NewGuid().ToString("N"); bool girl=TraitList.Draw(id,"family-girl").Next(2)==0;
                var father=Loaded(c.Father);
                var type=api.World.GetEntityType(new AssetLocation("kinandcraft","baby-"+(girl ? "girl" : "boy")));
                if (type==null || api.World.ClassRegistry.CreateEntity(type) is not Child baby) throw new InvalidOperationException("The game knows no baby.");
                baby.Lie(cot,api.World);
                baby.Begin(id,Family.Child(id,mother.Sheet,father?.Sheet),$"I was born in {v.Name}. My parents are {Both(c)}.");
                api.World.SpawnEntity(baby);
                if (!ReferenceEquals(api.World.GetEntityById(baby.EntityId),baby)) throw new InvalidOperationException("The game did not take the baby.");
                baby.Christen();
                baby.Cared=Hour-Care.Baby; // #459. They stay with it at first.
                Families=Families.Now(c with {Due=0,Last=Hour,Children=c.Children+1}).Now(new Kid(id,baby.GetName(),girl,c.Mother,c.Father,Hour,Of:Both(c)));
                if (Alone) Coming=Coming.Come(new(id,baby.GetName(),"home",Hour));
                api.Logger.Notification("Village: {0}, a {1}, was born in {2} to {3}, at {4}. {5}",baby.GetName(),girl ? "girl" : "boy",v.Name,Both(c),Location(Block(cot)),mother.Near(cot) ? "Its mother is with it." : mother.InBed && mother.Pos.SquareDistanceTo(baby.Pos)<100 ? "Its mother sleeps in the same house." : "Its mother was somewhere else.");
                Tell(v,$"{Both(c)} have a {(girl ? "daughter" : "son")}: {baby.GetName()}.");
                return true;
            }
            return false;
        }

        // True when somebody has another body now.
        bool GrowUp(Register v,Grant[] members,System.Func<string,bool> lives)
        {
            foreach (var kid in Families.Kids.Where(k=>!k.Settled))
            {
                var grant=members.FirstOrDefault(g=>g.Terms.Person==kid.Id);
                if (kid.Age==Family.Grown)
                {
                    // From now on they are one of the people who work here.
                    if (grant?.Terms.Duty==kid.Duty && !grant.AwaitingReceipt) { Families=Families.Now(kid with {Settled=true}); return true; }
                    continue;
                }
                int age=Family.Age((Hour-kid.Born)/Day,Growing);
                if (age<=kid.Age || grant==null || grant.AwaitingReceipt || Loaded(kid.Id) is not Child { MountedOn: null, InTalk: false } child) continue;
                bool grown=age==Family.Grown;
                if (grown)
                {
                    bool There(string p) => !string.IsNullOrEmpty(kid.By) || About(p,lives); // Whoever was taken in has said so already.
                    (string traits,string story)=child.Raised(There(kid.Mother),There(kid.Father));
                    child.Write("traits",traits); child.Write("story",story);
                }
                string duty=grown ? Family.Trade(child.Sheet,child.Watched(),members.Where(g=>g!=grant).Select(g=>g.Terms.Duty)) : "home";
                var next=Become(child,grown ? "resident-"+Arrivals.Kind(duty,kid.Girl ? "woman" : "man") : $"child-{(age==Family.Small ? "small" : "older")}-{(kid.Girl ? "girl" : "boy")}",grown);
                if (grown) next.Practise(duty,true);
                if (grown) foreach (string by in (string.IsNullOrEmpty(kid.By) ? new[] {kid.Mother,kid.Father} : new[] {kid.By,kid.And}).Where(p=>!string.IsNullOrEmpty(p))) Loaded(by)?.Did("raised"); // #549
                Families=Families.Now(kid with {Age=age,Duty=duty});
                api.Logger.Notification("Village: {0} in {1} is {2} now.",next.GetName(),v.Name,grown ? "grown up, and wants to be "+Duties.A(duty) : age==Family.Small ? "a small child" : "an older child");
                Tell(v,grown ? $"{next.GetName()} has grown up and is {Duties.A(duty)} now." : age==Family.Small ? $"{next.GetName()} can walk now." : $"{next.GetName()} is getting big.");
                if (!grown) return true;
                // They keep their bed: the best one that is free is the one that they had.
                Store(Read(),Read().Release(v.Owner,grant.Terms.Ticket));
                next.Write("came",$"{v.Centre.X},{v.Centre.Y},{v.Centre.Z}"); // Without work they look for it elsewhere, like anybody else.
                if (Alone) Coming=Coming.Come(new(kid.Id,next.GetName(),duty,Hour));
                return true;
            }
            return false;
        }

        // The same person in another body.
        Resident Become(Child before,string code,bool grown)
        {
            var type=api.World.GetEntityType(new AssetLocation("kinandcraft",code));
            if (type==null || api.World.ClassRegistry.CreateEntity(type) is not Resident after) throw new InvalidOperationException("The game knows no "+code+".");
            string id=before.Read("identity");
            after.Follow(before,grown);
            before.StopAmbient();
            before.Write("identity",""); // Whoever goes takes no agreement with them.
            api.World.SpawnEntity(after);
            if (!ReferenceEquals(api.World.GetEntityById(after.EntityId),after)) { before.Write("identity",id); throw new InvalidOperationException("The game did not take them."); }
            after.Dress(before);
            api.World.DespawnEntity(before,new EntityDespawnData {Reason=EnumDespawnReason.Removed});
            return after;
        }

        // The baby that they stay close to: the mother, and when she is not there any more whoever comes after her. The others only visit it. (#460)
        internal Child Baby(Resident who) => Families.Kids.Where(k=>k.Age==Family.Baby && Orphans.Carers(k,Families).FirstOrDefault(id=>Loaded(id) is { Alive: true })==who.Read("identity"))
            .Select(k=>Loaded(k.Id)).OfType<Child>().FirstOrDefault();
    }
}
