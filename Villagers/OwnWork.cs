using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        Dictionary<string,int> usual;
        Dictionary<string,int> Usual => usual ??= api.Assets.Get("villagersample:config/villagerstock.json").ToObject<Dictionary<string,int>>();

        // Somebody who lives here and is free sees for themselves what has to be done in their trade.
        internal void LookForWork(Resident who)
        {
            if (Duties.Training(who.Read("trade")) is not { } duty || !Trade.All.TryGetValue(duty,out var trade)) return;
            try
            {
                if (dayActive) return;
                var v=Read();
                string id=who.Read("identity");
                if (v?.Active(id,Hour)?.Terms is not { } terms || terms.Duty!=duty || !Current(who) ||
                    api.World.PlayerByUid(v.Owner) is not { } owner || owner.Entity?.Alive!=true || owner.Entity.Pos.Dimension!=who.Pos.Dimension) return;
                var house=duty=="builder" ? v.Buildings?.FirstOrDefault(b=>!b.Done && b.Person==id) : null;
                if (duty=="builder" ? house==null : !terms.Stays && who.Asked==0) return;
                if (!who.MayWork(duty,house!=null || who.Asked>0)) return;
                var home=v.Home(id) is { } own && own.Duty==duty ? own : null;
                long goods=Goods(home);
                try
                {
                    if (house!=null)
                    {
                        if (!StillToBuild(who,house,home,owner)) return;
                    }
                    else if (who.Asked==0)
                    {
                        // Somebody has the chest open. It may be full.
                        if (Looking(home)) return;
                        if (InStore(trade,home,owner)>=StockLevel.Wanted(v.Wanted,Usual,duty)) return;
                    }
                    // Nothing changed since the last time it did not work, so it will not work now.
                    if (who.Tried(goods)) return;
                    if (who.GaveUp(duty) is { } reason) throw new InvalidOperationException(reason);
                    var waiting=chosenHouse; // For somebody else.
                    chosenHouse=null;
                    IReadOnlyDictionary<string,Site> places;
                    try { who.StartOrder(duty,owner,v.Centre,new Chosen(who.GetName(),home),out places); }
                    finally { chosenHouse=waiting; }
                    who.Started();
                    if (Settle(who,duty,places) is { } news) Say(owner,news);
                }
                catch (InvalidOperationException e)
                {
                    who.Failed(goods);
                    if (who.Lacking(e.Message)) Say(owner,$"{who.GetName()}: {e.Message.TrimEnd('.')}.");
                }
            }
            catch (Exception ex) { api.Logger.Warning("A villager found no work: {0}",ex.ToString()); }
        }

        IEnumerable<IInventory> Chests(Workshop home) => (home?.Places.Values ?? Enumerable.Empty<Site>())
            .Select(p=>new BlockPos(p.X,p.Y,p.Z,p.Dimension)).Distinct()
            .Select(p=>(api.World.BlockAccessor.GetBlockEntity(p) as IBlockEntityContainer)?.Inventory).Where(i=>i!=null);

        // Changes with everything that lies in the chests of a workplace.
        long Goods(Workshop home)
        {
            long all=17;
            foreach (var slot in Chests(home).SelectMany(i=>i)) all=all*31+(slot.Empty ? 0 : slot.Itemstack.Collectible.Id*1000L+slot.StackSize);
            return all;
        }

        bool Looking(Workshop home) => home?.Places.TryGetValue("store",out var at)==true &&
            api.World.BlockAccessor.GetBlockEntity(new BlockPos(at.X,at.Y,at.Z,at.Dimension)) is IBlockEntityContainer box &&
            api.World.AllOnlinePlayers.Any(p=>box.Inventory.HasOpened(p));

        int InStore(Trade trade,Workshop home,IPlayer owner) =>
            home?.Places.TryGetValue("store",out var at)==true && Resident.Storehouse(api.World,new BlockPos(at.X,at.Y,at.Z,at.Dimension),owner) is { } store ?
                StockLevel.Count(trade,store.Where(s=>!s.Empty).Select(s=>(s.Itemstack.Collectible.Code.ToString(),s.StackSize))) : 0;

        // keep, keep <number>, keep <trade> <number>
        string KeepCommand(Register v,string[] words)
        {
            var trades=Usual.Keys.OrderBy(k=>k).ToArray();
            if (words.Length>1)
            {
                Require(words.Length is 2 or 3 && int.TryParse(words[^1],out _) && (words.Length==2 || trades.Contains(words[1])),
                    "Use keep, then one of "+string.Join(", ",trades)+", and how many the village should have. With 0 they only work when you ask.");
                int count=Math.Clamp(int.Parse(words[^1]),0,StockLevel.Most);
                var said=new Dictionary<string,int>(v.Wanted ?? new());
                foreach (string duty in words.Length==3 ? new[] {words[1]} : trades) said[duty]=count;
                Store(v,v with {Wanted=said});
                v=Read();
                if (count==0)
                    foreach (var one in api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>v.Active(r.Read("identity"),Hour)?.Terms is { } t && said.GetValueOrDefault(t.Duty,1)==0))
                        one.Forget();
            }
            return "The village keeps: "+string.Join(", ",trades.Select(t=>$"{t} {StockLevel.Wanted(v.Wanted,Usual,t)}"))+".";
        }
    }

    public partial class Resident
    {
        const int Again=15000, Later=300000;
        const double Break=1, Quiet=2; // Hours between two orders of their own, and before they go to bed.
        long nextLook, retryAt;
        long? failedWith;

        // Orders of the player that came while they were busy.
        internal int Asked => Stat("asked");
        internal void Ask() => Stat("asked",Math.Min(Asked+1,9));
        internal void Forget() { if (Asked>0) Stat("asked",0); }

        // Free, awake, and not asked about it all the time. Their own work leaves them a break and the evening.
        internal bool MayWork(string duty,bool ordered)
        {
            if (World.ElapsedMilliseconds<nextLook) return false;
            nextLook=World.ElapsedMilliseconds+Again;
            double hour=World.Calendar.TotalHours, day=World.Calendar.HoursPerDay;
            if (MountedOn!=null || CannotStart(duty)!=null || Tired(duty) || Attributes.HasAttribute(Key+"slept") || Rest.Night(hour,day,out _)>=0) return false;
            return ordered || Rest.Night(hour+Quiet,day,out _)<0 && !(hour-WatchedAttributes.GetDouble(Key+"finished",double.MinValue) is >=0 and <Break);
        }

        internal bool Tired(string duty) => Stat("energy")<Society.Actions.Effort(duty);

        internal void Started()
        {
            if (Asked>0) Stat("asked",Asked-1);
            failedWith=null;
            Write("lacking","");
        }
        internal void Failed(long goods)
        {
            failedWith=goods;
            retryAt=World.ElapsedMilliseconds+Later;
        }
        internal bool Tried(long goods) => failedWith==goods && World.ElapsedMilliseconds<retryAt;

        // Why they brought everything back. They try again after a while.
        internal string GaveUp(string duty)
        {
            if (Read("result")!="order returned" || Read("gaveUp")==Read(duty+"Order")) return null;
            Write("gaveUp",Read(duty+"Order"));
            return Read(duty+"Problem") is {Length: >0} why ? why : "I had to stop my work";
        }

        // True when this is news.
        internal bool Lacking(string what)
        {
            Write("activity",what);
            if (Read("lacking")==what) return false;
            Write("lacking",what);
            return true;
        }
    }
}
