using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #549. Once an hour a village looks at what each of its people has done, and everybody can read it off them. Somebody who has just come is not kept waiting for that.
    internal sealed partial class Membership
    {
        double stood=-1;
        readonly Dictionary<string,int> esteem=new(); // Whose turn it is when something is free. The first ones have the lowest number.
        internal void Stand()
        {
            if (Read() is not { } v) return;
            var folk=Members(v).Select(g=>g.Terms.Person).ToHashSet();
            var here=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r is not Child).Select(r=>(Person:r.Read("identity"),Who:r)).Where(p=>folk.Contains(p.Person)).DistinctBy(p=>p.Person).ToArray();
            if (here.Length==0 || Math.Abs(Hour-stood)<1 && here.All(p=>p.Who.Read("standing")!="")) return;
            stood=Hour;
            var all=here.Select(p=>p.Who.Merit(Math.Max(0,(Hour-p.Who.Since(v,Hour))/Day))).ToArray();
            esteem.Clear();
            foreach (var m in Esteem.Order(all)) esteem[m.Person]=esteem.Count;
            var first=Esteem.First(all);
            foreach (var (person,who) in here)
            {
                var m=all.First(a=>a.Person==person); string old=who.Read("standing"), now=Esteem.Of(m);
                // Newcomers ask whoever has been there longest and did most. Nobody asks themselves.
                who.Write("guide",now==Esteem.Steps[0] && first!=null && first.Person!=person ? first.Name : "");
                if (old==now) continue;
                who.Write("standing",now);
                if (old!="" && Esteem.Step(m)>=2 && Esteem.Step(m)>Array.IndexOf(Esteem.Steps,old)) Tell(v,$"{v.Name}: {m.Name} is {Esteem.Told(now)} here now, after {(int)m.Days} days.");
            }
        }
        // Somebody with a higher standing goes first.
        int Turn(string person) => esteem.TryGetValue(person,out int n) ? n : int.MaxValue;
    }

    public partial class Resident
    {
        internal void Did(string deed) => Stat(deed,Stat(deed)+1);
        internal Merit Merit(double days) => new(Read("identity"),GetName(),days,Stat("orders"),Stat("homes"),Stat("kills"),Stat("saved"),Stat("raised"));

        // The hour since which they live in this village. Those who lived there before this was kept have it from their oldest agreement.
        internal double Since(Register v,double hour)
        {
            if (Read("since").Split('|') is { Length: 2 } kept && kept[0]==v.Id && double.TryParse(kept[1],NumberStyles.Float,CultureInfo.InvariantCulture,out double at)) return Math.Min(at,hour);
            string me=Read("identity");
            double first=(v.History ?? Array.Empty<Grant>()).Where(g=>g.Terms.Person==me).Select(g=>g.Terms.Starts).Append(hour).Min();
            Write("since",v.Id+"|"+first.ToString("R",CultureInfo.InvariantCulture));
            return first;
        }

        // It is dead, and in the minute before it had hurt somebody else.
        void Rescued(Entity foe)
        {
            long now=World.ElapsedMilliseconds;
            if (Api is ICoreServerAPI api && api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r!=this && ReferenceEquals(r.bite.By,foe) && now-r.bite.At<60000)) Did("saved");
        }
    }
}
