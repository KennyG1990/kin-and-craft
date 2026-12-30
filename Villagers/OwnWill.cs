using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    // #892. A village looks after itself: it gathers, eats together, lights its fire, and builds what it needs next. A camp has always done that. A village that a player founded begins with it when
    // somebody there sleeps under a roof. Until then nobody knows where the player wants anything. What a player asks for comes before all of it, and the founder can switch it off.
    internal sealed partial class Membership
    {
        internal bool Runs => Alone || Known()?.Runs==true;

        // Each second, in a village of a player.
        void WatchWill(Register v)
        {
            if (v.Runs==null && v.Living && Members(v).Any(g=>g.Current(Hour) && !Unsure(g.Terms.Bed) && Indoors(g.Terms.Bed)))
            {
                Store(v,v=v with {Runs=true});
                api.Logger.Notification("Village: {0} looks after itself from now on.",v.Name);
                Tell(v,$"The people of {v.Name} see for themselves from now on what they need: food, a fire in the evening, and what to build next. What you ask for comes first. You can switch that off in the village window.");
            }
            if (v.Runs==true) Villages.Of(api)?.LooksAfter(v.Centre,v.Id);
        }

        // What nobody has begun yet is not built any more. Of the rest, only what a player asked for goes on.
        void Will(IPlayer who,bool on)
        {
            var v=Read();
            Require(v!=null && !Alone,"There is no village here.");
            Ask(v,who,Right.Build);
            if (v.Runs==on) return;
            if (!on && homeThinking is { Asked: false }) homeThinking=null;
            foreach (var b in on ? Array.Empty<Building>() : Open(v).Where(b=>b.Land && !b.Asked && b.Was==null && !b.Mends && Resident.Missing(api.World,b,Standing(b)).Length==Standing(b).Pieces.Length).ToArray()) GiveUp(Read(),b);
            v=Read();
            Store(v,v with {Runs=on});
            api.Logger.Notification("Village: {0} {1}.",v.Name,on ? "looks after itself again" : "waits for what its founder says");
        }

        // The chest that the builder takes the goods from. With several builders it is that of the first one, as in a camp.
        Site Bench(Register v) => (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="builder" && w.Places.ContainsKey("supply")).OrderBy(w=>v.Active(w.Person,Hour)==null).Select(w=>w.Places["supply"]).FirstOrDefault();

        // The chests of a player are the player's. All of them use only those that they put up themselves, and those in the houses that they built for themselves.
        (Register Of,HashSet<Site> All) indoors;
        bool Common(Site p)
        {
            if (!Runs || Alone || Spares.Contains(p)) return true;
            if (Read() is not { } v) return false;
            if (!ReferenceEquals(indoors.Of,v))
                indoors=(v,(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Done && b.Land && !b.Asked && !b.Quit && !b.Room).SelectMany(b=>
                {
                    try { return Standing(b).Pieces.Where(q=>q.Role=="chest").Select(q=>new Site(q.At.X,q.At.Y,q.At.Z,b.At.Dimension)).ToArray(); }
                    catch (InvalidOperationException) { return Array.Empty<Site>(); } // Its plan is not here any more.
                }).ToHashSet());
            return indoors.All.Contains(p);
        }

        // Where food lies in a village of a player: also with those who work with it.
        IEnumerable<Site> Larders(Register v) => Alone || !Runs ? Array.Empty<Site>() : (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty is "cook" or "baker" or "butcher" or "farmer")
            .SelectMany(w=>w.Places.Where(p=>p.Key is "store" or "supply" or Trade.Chest).Select(p=>p.Value));
    }
}
