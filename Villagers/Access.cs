using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #256. On a server everybody can talk with villagers and look at their buildings. The founder may do everything, and others
    // what their rank allows (#548). Villagers work with the rights of the founder, whoever asks them.
    internal sealed partial class Membership
    {
        // What a gate asks before it opens or locks for somebody.
        internal bool Manages(Register v,IPlayer who) => May(v,who,Right.Gates);
        internal bool Manages(IPlayer who) => Manages(Read(),who);

        // Villagers do with a chest or a door what the founder may do in survival mode, whoever asks them.
        IPlayer As(IPlayer who,Register v) => v==null ? who : Rights(v) ?? who;

        // helper: who helps. helper add <name>, helper remove <name>: the short way to the rank of a helper, and back to none.
        string HelperCommand(IPlayer who,Register v,string[] words)
        {
            var now=Ranks(v).Everybody;
            if (words.Length==1) return now.Length==0 ? "Nobody helps you to manage "+v.Name+"." : "These players have a rank in "+v.Name+": "+string.Join(", ",now.Select(h=>$"{h.Name} ({RankTitle(Ranks(v).Of(h.Uid))})"))+".";
            Require(words.Length==3 && words[1] is "add" or "remove","Use helper add or helper remove, and the name of the player.");
            if (words[1]=="remove")
            {
                var gone=now.FirstOrDefault(h=>h.Name.Equals(words[2],StringComparison.OrdinalIgnoreCase));
                Require(gone!=null,words[2]+" does not help you.");
                DecideRanks(who,"rank",gone.Uid+"|"+Charter.Guest,0);
                return gone.Name+" does not manage "+v.Name+" any more.";
            }
            // They must have been on this server before. A name alone could be anybody.
            // Two accounts can have had the same name. Whoever is here now is meant first.
            var known=api.World.AllOnlinePlayers.OfType<IServerPlayer>().FirstOrDefault(p=>string.Equals(p.PlayerName,words[2],StringComparison.OrdinalIgnoreCase))?.ServerData ?? api.PlayerData.GetPlayerDataByLastKnownName(words[2]);
            Require(known!=null,"This server knows no player with the name "+words[2]+".");
            Require(known.PlayerUID!=v.Owner,"You founded this village yourself.");
            Require(now.All(h=>h.Uid!=known.PlayerUID),known.LastKnownPlayername+" helps you already.");
            DecideRanks(who,"rank",known.PlayerUID+"|"+Charter.Helper,0);
            return known.LastKnownPlayername+" can manage "+v.Name+" now.";
        }
    }
}
