using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    // #279. What a village works toward now, so that a player can read it and ask about it. It is a code for the language file, and
    // for how many people. The order in which a camp wants things is in Camps.cs, until the simulation can decide about it.
    internal sealed partial class Membership
    {
        string goal; long goalAt; const long GoalLasts=5000;

        internal string Goal(Register v)
        {
            if (goal!=null && api.World.ElapsedMilliseconds-goalAt<GoalLasts) return goal;
            goalAt=api.World.ElapsedMilliseconds;
            return goal=Wanted(v);
        }

        string Wanted(Register v)
        {
            if (Open(v).FirstOrDefault() is { } house)
            {
                if (house.Razes) return "raze";
                if (Ringwork.OfWall(house.Plan)) return "wall";
                if (house.Plan==PondPlan.Name) return "fishpond";
                if (house.Plan is Kiln or Barn or Pen or Garden.Name or Garden.Field) return house.Plan;
                if (house.Was is { } was) return "room:"+System.Math.Max(1,Standing(house).Pieces.Count(p=>p.Role=="bed")-Drawn(was).Pieces.Count(p=>p.Role=="bed"));
                int beds=System.Math.Clamp(Standing(house).Pieces.Count(p=>p.Role=="bed"),1,MostPeople);
                return (house.Land ? "gather" : "roof")+":"+beds;
            }
            if (homeThinking!=null) return "think";
            var members=Members(v);
            // #892. A player hires whoever comes, so they say who is missing. A camp takes in somebody like that by itself.
            if (!Alone && !CreativeConstruction && new[] {"builder","arborist"}.FirstOrDefault(d=>members.All(g=>g.Terms.Duty!=d)) is { } lacks) return lacks;
            if (members.Any(g=>Unsure(g.Terms.Bed))) return goal ?? "content"; // They have only just looked around.
            if (members.Any(g=>!Indoors(g.Terms.Bed))) return "wantroof";
            if (Rights(v) is not { } self) return "content";
            return FreeBeds(v,self)>Expected ? "guest" : MayGrow(v,members,self) ? Thrives(v,members.Length+2,self) ? "more" : "food" : members.Any(g=>g.Terms.Duty=="arborist") && Bare(v,self) ? "bare" : "content";
        }

        // As somebody who lives there says it.
        internal static string Say(string goal)
        {
            var parts=(goal ?? "").Split(':');
            return parts[0]=="" ? "" : Vintagestory.API.Config.Lang.Get("kinandcraft:goal-"+parts[0],parts.Length>1 && int.TryParse(parts[1],out int people) ? people : 0);
        }
    }
}
