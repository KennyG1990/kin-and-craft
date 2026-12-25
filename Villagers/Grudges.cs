using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #370. The guards go for a player who hurts somebody of the village, and so do their animals. The founder and the helpers belong to it.
    internal sealed partial class Membership
    {
        readonly Dictionary<string,(double Harm,double At,long Until)> grudges=new();

        static bool Fair(EntityPlayer who) => (who.Player as IServerPlayer)?.WorldData.CurrentGameMode==EnumGameMode.Survival; // Nobody goes for whoever only builds or looks on.
        internal bool Angry(Entity at) => at is EntityPlayer { Alive: true } who && Fair(who) && grudges.TryGetValue(who.PlayerUID,out var g) && api.World.ElapsedMilliseconds<g.Until;
        // Whom they go for now.
        Entity[] Enemies() => grudges.Count==0 ? System.Array.Empty<Entity>() : api.World.AllOnlinePlayers.Select(p=>p.Entity).Where(Angry).ToArray<Entity>();

        internal void Wronged(Entity person,EntityPlayer by,double damage)
        {
            if (Read() is not { } v || !Fair(by)) return;
            bool ours=v.Managed(by.PlayerUID), dead=person is Resident && !person.Alive; string whom=person is Resident ? person.GetName() : person.WatchedAttributes.GetString(PetName) is { Length: >0 } pet ? pet+", a wolf of ours" : "a wolf of ours";
            var old=grudges.GetValueOrDefault(by.PlayerUID);
            double hour=api.World.Calendar.TotalHours, harm=Grudge.Add(old.Harm,hour-old.At,damage,dead);
            long now=api.World.ElapsedMilliseconds, until=Grudge.Turns(ours,harm) ? System.Math.Max(old.Until,now+(dead ? Grudge.Murder : Grudge.Angry)) : 0;
            grudges[by.PlayerUID]=(harm,hour,until);
            bool guards=api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r.Guards && Ours(r));
            if (until==0) { if (hour-old.At>.1 || old.Harm==0) Say(by.Player,(person is Resident ? $"{whom}: That hurt!" : $"{v.Name}: You hurt {whom}.")+(guards ? " Do it again and the guards will come for you." : "")); return; }
            if (!guards || now<old.Until) return;
            Tell(v,$"{v.Name}: The guards go for {by.Player.PlayerName}, who {(dead ? "killed" : "hurt")} {whom}.");
            if (!ours) Say(by.Player,$"The guards of {v.Name} go for you, because you {(dead ? "killed" : "hurt")} {whom}.");
        }
        // They paid for it, whoever or whatever it was that killed them.
        internal void Paid(EntityPlayer who) => grudges.Remove(who.PlayerUID);
    }
}
