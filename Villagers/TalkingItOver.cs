using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        sealed class Asking { internal int Beside; internal double Began; internal bool Agreed; }
        readonly Dictionary<string,Asking> talks=new(); // By the mother.
        readonly Dictionary<string,int> missed=new(); // Evenings on which they did not both get home.

        // #459. Before a child is on its way the two talk about it, at home in the evening. Each second.
        void TalkItOver(Register v)
        {
            double clock=Hour%Day;
            bool evening=Family.Evening(clock), room=lacks==null;
            foreach (var (id,talk) in talks.ToArray())
            {
                var c=Families.With(id);
                if (evening && Hour-talk.Began<Day/2 && c!=null && (talk.Agreed || room && Family.Talks(c,Hour,Day,Growing))) continue;
                talks.Remove(id);
                if (!talk.Agreed && c!=null) missed[id]=missed.GetValueOrDefault(id)+1;
            }
            if (!evening) return;
            foreach (var c in Families.Couples)
            {
                if (Loaded(c.Mother) is not { Alive: true } mother || Loaded(c.Father) is not { Alive: true } father) continue;
                bool Eats(Resident p) => p.Meal!=null || Alone && !Hungry && Hunger.Due(clock,Hour-p.Ate,p.Fed);
                if (!talks.TryGetValue(c.Mother,out var talk))
                {
                    // #492. They eat first, and put away what they had for it. At home they would miss the meal.
                    if (!room || Eats(mother) || Eats(father) || !Family.Talks(c,Hour,Day,Growing)) continue;
                    talks[c.Mother]=talk=new() {Began=Hour};
                }
                var bed=v.Active(c.Mother,Hour)?.Terms.Bed ?? v.Active(c.Father,Hour)?.Terms.Bed;
                if (bed==null) continue;
                var (asks,other)=Family.Asks(c)==c.Mother ? (mother,father) : (father,mother);
                // Whoever is hungry again goes to eat, and comes back.
                foreach (var (p,with) in new[] {(mother,father),(father,mother)})
                    if (!Eats(p)) Hold(p,bed,talk.Agreed ? "Spending the evening with "+with.GetName() : p==asks || talk.Beside==0 ? $"Talking with {with.GetName()} about a child" : "Listening to "+with.GetName());
                if (talk.Agreed) continue;
                // Whoever cannot get home for some evenings talks about it wherever they are.
                if (missed.GetValueOrDefault(c.Mother)<3 && !(mother.Stands(bed) && father.Stands(bed))) continue;
                if (++talk.Beside<Family.Words) continue;
                missed.Remove(c.Mother);
                bool Hurt(Resident p) => Resident.Health(p)<.7*p.Hale;
                string no=Family.NotYet(c,Hurt(mother) || Hurt(father),v.Buildings?.Any(b=>!b.Done && !b.Room && !b.Quit && !b.Razes)==true);
                string one=c.Children==0 ? "a child" : "another child";
                if (no==null) talk.Agreed=Expect(v,c);
                if (no==null && !talk.Agreed) continue;
                if (no!=null) Families=Families.Now(c with {Talked=Hour,Later=c.Later+1});
                api.Logger.Notification("Village: {0} in {1} to {2}: I would like to have {3}. {2}: {4}",asks.GetName(),v.Name,other.GetName(),one,no ?? "So would I.");
                if (no!=null) talks.Remove(c.Mother);
            }
        }
    }
}
