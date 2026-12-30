using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #467. The third page of the window of the village: what its founder decides, and the villages that a player knows. Nobody types anything for it.
    // Of: the village that the player saw. A plain look with a count brings the last changes of the ranks. What: found, name, open, close, keep, help, unhelp, mark, switch, keepday, dropday, newday, or one of the ranks (#549): rank, single, tick, addrank, callrank, moverank, droprank and changes.
    internal sealed record AffairsAsk(string Of=null,string What=null,string Value=null,int Count=0);
    // A place where nobody has been yet has no name. Ago: how many days it is since they saw it like that, or -1 when it is like that now.
    internal sealed record AffairsPlace(string Id,string Name,int People,int X,int Y,int Z,int Dimension,bool Mine,double Ago=-1);
    // Founds: they can begin a village of their own. Mine: they belong to it. What they may do there stands in the ranks. Comes: this server lets people come by themselves.
    // Runs: whether a village of a player looks after itself: on, off, or later when nobody sleeps under a roof yet (#892). Camp: it belongs to the people who live there. Asked: what the player did. An answer without it only tells how things are now.
    internal sealed record AffairsReply(string Id,string Village,bool Mine,bool Comes,bool Open,string News,Dictionary<string,int> Keeps,
        AffairsPlace[] Places,string Note=null,string Problem=null,bool Founds=false,bool Camp=false,string Asked=null,
        LinkedMod[] Mods=null,bool Admin=false,SavedDays Days=null,RanksReply Ranks=null,string Runs=null)
    {
        internal bool May(Right right) => Ranks is { } r && (r.May>>(int)right&1)!=0;
        internal static readonly AffairsReply Nothing=new(null,null,false,false,false,null,new(),Array.Empty<AffairsPlace>());
    }

    internal sealed partial class Membership
    {
        const string NoFounder="Only an admin of this server can found a village.";

        internal AffairsReply Affairs(IPlayer who,bool changes=false)
        {
            if (Read() is not { } v) return AffairsReply.Nothing;
            bool mine=HasRank(v,who) || May(v,who,Right.See); // The owner can let guests look on as well.
            return new(v.Id,v.Name,mine,Settings.Now.Newcomers,!Coming.Closed,May(v,who,Right.See) ? NewcomerCommand(who,v,new[] {"newcomer"}) : null,
                mine ? Usual.Keys.ToDictionary(t=>t,t=>StockLevel.Wanted(v.Wanted,Usual,t)) : new(),
                Array.Empty<AffairsPlace>(),Camp:Alone,Days:mine ? Days : null,Ranks:RanksFor(v,who,changes),Runs:Alone || !mine ? null : v.Runs switch { true=>"on", false=>"off", _=>"later" });
        }

        // Why something cannot be, or null when it is done.
        internal string Decide(IPlayer who,AffairsAsk ask)
        {
            string name=VillageTitles.Tidy(ask.Value ?? "");
            string[] words=ask.What switch
            {
                "found" => ("found "+name).Split(' ',StringSplitOptions.RemoveEmptyEntries),
                "open" => new[] {"newcomer","on"},
                "close" => new[] {"newcomer","off"},
                "keep" when Usual.ContainsKey(ask.Value ?? "") => new[] {"keep",ask.Value,Math.Clamp(ask.Count,0,StockLevel.Most).ToString()},
                "help" when !string.IsNullOrWhiteSpace(ask.Value) => new[] {"helper","add",ask.Value},
                "unhelp" when !string.IsNullOrWhiteSpace(ask.Value) => new[] {"helper","remove",ask.Value},
                _ => null
            };
            try
            {
                if (ask.What=="name") Rename(who,name);
                if (ask.What=="runs") Will(who,ask.Count>0);
                if (ask.What is "keepday" or "dropday" or "newday") DecideDays(who,ask.What,ask.Value);
                if (ask.What is "rank" or "single" or "tick" or "addrank" or "callrank" or "moverank" or "droprank") DecideRanks(who,ask.What,ask.Value,ask.Count);
                if (words!=null) Handle(who,words);
                return null;
            }
            catch (InvalidOperationException e) { return e.Message; }
        }

        void Rename(IPlayer who,string name)
        {
            var v=Read();
            Require(v!=null,"There is no village here.");
            Ask(v,who,Right.Rename);
            if (name==v.Name) return;
            Require(VillageTitles.Allowed(name),"Use a short name for the village: letters, digits and spaces, 30 at most.");
            Require(Villages.Of(api)?.Taken(name,this)!=true,$"There is a village with the name {name} already.");
            Store(v,v with {Name=name});
        }
    }

    internal sealed partial class Villages
    {
        // The closest ones first. An admin sees every village and also where one will begin.
        AffairsPlace[] Places(IServerPlayer who)
        {
            bool all=who.HasPrivilege(Privilege.controlserver);
            var known=Known(who); double hour=api.World.Calendar.TotalHours;
            var places=Founded.Where(v=>all || v.HasRank(who) || known.ContainsKey(v.Mark))
                .Select(v=>
                {
                    bool mine=v.HasRank(who); var seen=mine || all ? null : known[v.Mark]; // Whoever was there once knows how it was then. (#532)
                    return new AffairsPlace(v.Mark,seen?.Name ?? v.Title,seen?.People ?? v.Folk,v.Centre.X,v.Centre.Y,v.Centre.Z,v.Centre.Dimension,mine,seen==null ? -1 : Math.Max(0,hour-seen.Hour)/api.World.Calendar.HoursPerDay);
                });
            if (all) places=places.Concat(Wild.Places.Where(c=>With(c.Village)==null).Select(c=>new AffairsPlace("",null,0,c.At.X,c.At.Y,c.At.Z,c.At.Dimension,false)));
            return who.Entity?.Pos is not { } at ? Array.Empty<AffairsPlace>() : places.OrderBy(p=>p.Dimension!=at.Dimension).ThenBy(p=>at.SquareDistanceTo(p.X+.5,at.Y,p.Z+.5)).Take(Shown).ToArray();
        }

        // What an admin wants to know while there is nothing to see yet.
        string Searching(IServerPlayer who) => !who.HasPrivilege(Privilege.controlserver) ? null : Settings.Now.Villages<=0 && Wild.Places.Length==0 ? "none" :
            Wild.Places.Length>=Math.Min(Settings.Now.Villages,Settings.Now.MostVillages) ? null : Wild.Tried<Wilds.Most ? "searching" : "noplace";

        internal AffairsReply Affairs(IServerPlayer who,AffairsAsk ask)
        {
            // A village that changed while the page was open is not changed by a click that was meant for another one.
            string problem=ask.What==null ? Broken==null ? null : Membership.Unread : ask.What=="mark" ? OnMap(who,ask.Value) : ask.What=="switch" ? LinkedMods.Switch(api,who,ask.Value,ask.Count>0) : ask.What=="found" ? Next.Decide(who,ask) : With(ask.Of) is { } seen ? seen.Decide(who,ask) : Membership.Unread;
            var mine=Founded.Where(v=>v.HasRank(who)).ToArray();
            var here=At(who.Entity.Pos);
            var about=here!=null && mine.Contains(here) ? here : mine.Where(v=>v.Centre.Dimension==who.Entity.Pos.Dimension).MinBy(v=>Far(v.Centre,who.Entity.Pos.X,who.Entity.Pos.Z)) ?? here ?? mine.FirstOrDefault();
            // Whoever has a village sees that they can begin another one only where there is room for it.
            bool founds=Settings.MayFound(who) && Broken==null && Founded.Count()<Settings.Now.MostVillages &&
                (who.HasPrivilege(Privilege.controlserver) || Founded.All(v=>v.Begun!=who.PlayerUID)) && (mine.Length==0 || At(who.Entity.Pos,Strange)==null);
            return (about?.Affairs(who,ask.What=="changes" || ask.What==null && ask.Count>0) ?? AffairsReply.Nothing) with {Places=Places(who),Note=Searching(who),Problem=problem,Founds=founds,Asked=ask.What,Mods=LinkedMods.All(api),Admin=who.HasPrivilege(Privilege.controlserver)};
        }

        internal bool Helps(IPlayer who) => Founded.Any(v=>v.HasRank(who));

    }
}
