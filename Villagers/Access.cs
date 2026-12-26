using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #256. On a server everybody can talk with villagers and look at their buildings. Only the founder and those whom they
    // chose as helpers give orders, hire and send away. Villagers work with the rights of the founder, whoever asks them.
    internal sealed partial class Membership
    {
        internal static bool Manages(Register v,IPlayer who) => v!=null && v.Managed(who.PlayerUID);
        internal bool Manages(IPlayer who) => Manages(Read(),who);

        // Villagers do with a chest or a door what the founder may do in survival mode, whoever asks them.
        IPlayer As(IPlayer who,Register v) => v==null ? who : Rights(v) ?? who;

        // helper: who helps. helper add <name>, helper remove <name>: only the founder decides that.
        string HelperCommand(IPlayer who,Register v,string[] words)
        {
            var now=v.Helpers ?? Array.Empty<Helper>();
            if (words.Length==1) return now.Length==0 ? "Nobody helps you to manage "+v.Name+"." : "These players help to manage "+v.Name+": "+string.Join(", ",now.Select(h=>h.Name))+".";
            Require(v.Owner==who.PlayerUID,"Only the founder of the village chooses helpers.");
            Require(words.Length==3 && words[1] is "add" or "remove","Use helper add or helper remove, and the name of the player.");
            if (words[1]=="remove")
            {
                var gone=now.FirstOrDefault(h=>h.Name.Equals(words[2],StringComparison.OrdinalIgnoreCase));
                Require(gone!=null,words[2]+" does not help you.");
                Store(v,v.Helped(now.Where(h=>h!=gone).ToArray()));
                return gone.Name+" does not manage "+v.Name+" any more.";
            }
            // They must have been on this server before. A name alone could be anybody.
            // Two accounts can have had the same name. Whoever is here now is meant first.
            var known=api.World.AllOnlinePlayers.OfType<IServerPlayer>().FirstOrDefault(p=>string.Equals(p.PlayerName,words[2],StringComparison.OrdinalIgnoreCase))?.ServerData ?? api.PlayerData.GetPlayerDataByLastKnownName(words[2]);
            Require(known!=null,"This server knows no player with the name "+words[2]+".");
            Require(known.PlayerUID!=v.Owner,"You founded this village yourself.");
            Require(now.All(h=>h.Uid!=known.PlayerUID),known.LastKnownPlayername+" helps you already.");
            Require(now.Length<Helper.Most,"You have too many helpers.");
            Store(v,v.Helped(now.Append(new(known.PlayerUID,known.LastKnownPlayername)).ToArray()));
            if (api.World.PlayerByUid(known.PlayerUID) is IServerPlayer there && Founder.Here(there)) Say(there,$"{who.PlayerName} asks you to help manage {v.Name}. You can give its villagers work now.");
            return known.LastKnownPlayername+" can manage "+v.Name+" now.";
        }
    }
}
