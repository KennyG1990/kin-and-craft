using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // Who has which rank, for the page. Names: how the players are called whose numbers stand in it. Here: who plays now and could get a rank.
    // Help: what players have done for the village, for those who give ranks. Height and May are those of whoever looks. Nothing of it gives a right: the server asks again each time.
    internal sealed record RanksReply(Charter Now,string Owner,int Height,long May,Dictionary<string,string> Names,string[] Here,DeedsLine[] Help=null);

    // #548. The chests, crates and piles of a village that a player founded open for whoever may take from them. What a click does for everybody else is up to
    // ChestGift. The game asks again for each thing that somebody moves, so a right that is taken away counts at once, also while the chest is open.
    internal static class SharedChests
    {
        const string Says="custommessage-villagechest";
        // The village whose chest this is, when it stays shut for this player. Null when it opens.
        internal static Membership Shut(ICoreServerAPI api,IPlayer who,Vintagestory.API.MathTools.BlockPos at) =>
            !Settings.Now.ChestsNeedRank || who?.PlayerUID==null || at==null || who.WorldData?.CurrentGameMode==EnumGameMode.Creative || Villages.Of(api)?.Owning(at) is not { } village || village.May(who,Right.TakeOut) ? null : village;

        internal static void Keep(ICoreServerAPI api)
        {
            ChestGift.Keep(api);
            api.Event.OnTestBlockAccess+=(IPlayer who,BlockSelection at,EnumBlockAccessFlags what,ref string claimant,EnumWorldAccessResponse said)=>
            {
                if (said!=EnumWorldAccessResponse.Granted || who?.PlayerUID==null || at?.Position==null || api.World.BlockAccessor.GetBlockEntity(at.Position) is not { } store ||
                    store is not (BlockEntityGenericTypedContainer or BlockEntityCrate or BlockEntityGroundStorage)) return said;
                var chest=(store as BlockEntityGenericTypedContainer)?.Inventory;
                if (Shut(api,who,at.Position)==null)
                {
                    if (chest!=null && Villages.Of(api)?.Owning(at.Position)!=null) ChestVisits.Watch(api,chest);
                    return said;
                }
                // The click itself may arrive.
                if (what==EnumBlockAccessFlags.Use && chest?.HasOpened(who)==false) return said;
                claimant=Says;
                return EnumWorldAccessResponse.DeniedByMod;
            };
            api.Event.OnEntityDeath+=(foe,by)=>ChestVisits.Fell(api,foe,by);
        }
    }

    // #548, #549. Each place that lets a player do something asks here for exactly one right.
    internal sealed partial class Membership
    {
        // With the village in it, so that another one in the same place of the save never gets these rights.
        string RanksKey(Register v) => Kept("ranks-"+v.Id);
        (string Id,Charter Now) charter;
        internal Charter Ranks(Register v)
        {
            if (charter.Id==v.Id) return charter.Now;
            var raw=save.GetData(RanksKey(v));
            // What cannot be read gives nobody a right but the owner.
            charter=(v.Id,raw is { Length: >0 } ? Charter.Read(raw) ?? Charter.First : Charter.From((v.Helpers ?? Array.Empty<Helper>()).Select(h=>(h.Uid,h.Name))));
            return charter.Now;
        }
        void Keep(Register v,Charter next)
        {
            save.StoreData(RanksKey(v),next.Save());
            charter=(v.Id,next);
            // Everybody with a rank belongs to the village. Those who are guests again do not.
            var people=next.Everybody.Select(p=>new Helper(p.Uid,p.Name)).ToArray();
            if (!people.SequenceEqual(v.Helpers ?? Array.Empty<Helper>())) Store(v,v.Helped(people));
        }

        internal bool May(Register v,IPlayer who,Right right) => v!=null && who!=null && Ranks(v).May(who.PlayerUID,right,v.Owner);
        internal bool May(IPlayer who,Right right) => May(Read(),who,right);
        // They founded the village, or have a rank in it.
        internal static bool HasRank(Register v,IPlayer who) => v!=null && who!=null && v.Managed(who.PlayerUID);
        internal bool HasRank(IPlayer who) => HasRank(Read(),who);

        string Named(string uid) => api.PlayerData.GetPlayerDataByUid(uid)?.LastKnownPlayername ?? "?";
        // Whom they can ask, the highest first.
        string Refusal(Register v,Right right)
        {
            var may=Ranks(v).Everybody.Where(p=>Ranks(v).May(p.Uid,right,v.Owner)).OrderBy(p=>Ranks(v).Height(p.Uid,v.Owner)).Select(p=>p.Name).Prepend(Named(v.Owner)).Take(4);
            return $"You may not do that in {v.Name}. These players may: {string.Join(", ",may)}.";
        }
        void Ask(Register v,IPlayer who,Right right) => Require(May(v,who,right),Refusal(v,right));

        // What the page about the ranks asks for. Value has the parts with a line between them.
        void DecideRanks(IPlayer who,string what,string value,int count)
        {
            var v=Read();
            Require(HasRank(v,who),"You have no rank in this village.");
            string by=who.PlayerUID, owner=v.Owner; double hour=Hour; var now=Ranks(v);
            var part=(value ?? "").Split('|'); string At(int n) => n<part.Length ? part[n] : "";
            Right? Which(string name) => Enum.TryParse<Right>(name,out var r) && Charter.Asked.Contains(r) ? r : null;
            (Charter New,string Problem) did=(null,"unclear");
            if (what=="rank") did=Known(At(0)) is { } name ? now.Give(by,owner,At(0),name,At(1),hour) : (null,"unknown");
            else if (what=="single" && Which(At(1)) is { } one) did=now.Single(by,owner,At(0),one,count<0 ? null : count>0,hour);
            else if (what=="tick" && Which(At(1)) is { } right) did=now.Tick(by,owner,At(0),right,count>0,hour);
            else if (what=="addrank") did=now.Add(by,owner,Guid.NewGuid().ToString("N")[..8],At(0),count,hour);
            else if (what=="callrank") did=now.Call(by,owner,At(0),At(1),count,hour);
            else if (what=="moverank") did=now.Move(by,owner,At(0),count,hour);
            else if (what=="droprank") did=now.Drop(by,owner,At(0),hour);
            Require(did.New!=null,Sorry(did.Problem));
            if (ReferenceEquals(did.New,now)) return;
            string before=now.Of(At(0)).Id;
            Keep(v,did.New);
            if (what=="rank" && api.World.PlayerByUid(At(0)) is IServerPlayer there && Founder.Here(there)) Say(there,At(1)==Charter.Guest ? $"You have no rank in {v.Name} any more." :
                $"{who.PlayerName} gives you a rank in {v.Name}: {RankTitle(did.New.Of(there.PlayerUID))}.{(before==Charter.Guest ? " Press K to see what you may do there." : "")}");
        }
        static string RankTitle(Rank r) => r.Name!="" ? r.Name : char.ToUpperInvariant(r.Id[0])+r.Id[1..];
        // They must have been on this server before.
        string Known(string uid) => string.IsNullOrEmpty(uid) ? null : api.PlayerData.GetPlayerDataByUid(uid)?.LastKnownPlayername;
        static string Sorry(string problem) => problem switch
        {
            "mayNot" => "Your rank does not allow that.",
            "owner" => "The owner has all rights, always.",
            "above" => "Only somebody with a higher rank can do that.",
            "lacks" => "You cannot give a right that you do not have.",
            "guest" => "Guests have no rights of their own. Give them a rank first.",
            "norank" => "There is no such rank any more.",
            "many" => $"There is no room for more. A village has {Charter.MostRanks} ranks and {Charter.MostPeople} people with a rank at most.",
            "name" => $"Use a short name that no other rank has: letters, digits and spaces, {Charter.Long} at most.",
            "unknown" => "This server does not know that player.",
            _ => "That is not possible."
        };

        RanksReply RanksFor(Register v,IPlayer who,bool changes)
        {
            if (!HasRank(v,who)) return null;
            var now=Ranks(v); long may=Charter.All.Where(r=>now.May(who.PlayerUID,r,v.Owner)).Aggregate(0L,(sum,r)=>sum|1L<<(int)r);
            bool gives=now.May(who.PlayerUID,Right.Ranks,v.Owner), reads=changes && who.PlayerUID==v.Owner;
            var here=gives ? api.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(p=>Founder.Here(p) && !v.Managed(p.PlayerUID)).ToArray() : Array.Empty<IServerPlayer>();
            var names=now.Everybody.ToDictionary(p=>p.Uid,p=>p.Name);
            names[v.Owner]=Named(v.Owner);
            foreach (var p in here) names[p.PlayerUID]=p.PlayerName;
            if (reads) foreach (var uid in now.Log.Select(c=>c.By).Distinct().Where(u=>!names.ContainsKey(u))) names[uid]=Named(uid);
            return new(now with {Changes=reads ? now.Log : null},v.Owner,now.Height(who.PlayerUID,v.Owner),may,names,here.Select(p=>p.PlayerUID).ToArray(),gives ? Helpful(v) : null);
        }
    }
}
