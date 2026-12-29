using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #549. What players do for a village, as far as the game shows it: they are there, they put something into a shared chest, they kill what attacks.
    internal sealed partial class Membership
    {
        string DeedsKey(Register v) => Kept("deeds-"+v.Id);
        (string Id,Dictionary<string,Deeds> All) deeds;
        Dictionary<string,Deeds> Did(Register v)
        {
            if (deeds.Id!=v.Id) deeds=(v.Id,Deeds.Read(save.GetData(DeedsKey(v))));
            return deeds.All;
        }
        void Note(IPlayer who,System.Func<Deeds,Deeds> did)
        {
            // The owner needs no word from anybody, and whoever only looks on or builds with everything at hand helps nobody.
            if (Read() is not { } v || Alone || who?.PlayerUID is not { } uid || uid==v.Owner || who.WorldData?.CurrentGameMode is not EnumGameMode.Survival) return;
            var all=Did(v); var old=all.GetValueOrDefault(uid) ?? new(uid,who.PlayerName);
            var now=did(old) with {Name=who.PlayerName};
            if (now==old) return;
            all[uid]=now;
            save.StoreData(DeedsKey(v),Deeds.Save(all.Values));
        }
        internal void Around(IPlayer who) => Note(who,d=>d.There((int)Math.Floor(Hour/Day)));
        internal void Beat(IPlayer who) => Note(who,d=>d.There((int)Math.Floor(Hour/Day)) with {Beaten=d.Beaten+1});
        internal void Brought(IPlayer who,double loads) => Note(who,d=>d.There((int)Math.Floor(Hour/Day)) with {Loads=Math.Round(d.Loads+loads,3)});
        // For the page: everybody who did something, and what they could be.
        internal DeedsLine[] Helpful(Register v) => Did(v).Values.Where(d=>d.Uid!=v.Owner).OrderByDescending(d=>d.Help+d.Days).Take(20)
            .Select(d=>new DeedsLine(d.Uid,d.Name,d.Days,(int)Math.Floor(d.Loads),d.Beaten,d.Earned(Ranks(v)))).ToArray();
    }
    internal sealed record DeedsLine(string Uid,string Name,int Days,int Loads,int Beaten,string Earned);

    // What goes into and out of a shared chest while a player has it open.
    internal static class ChestVisits
    {
        sealed class Visits { internal readonly Dictionary<string,(Dictionary<string,int> Had,Dictionary<string,int> Held)> Open=new(); }
        static readonly ConditionalWeakTable<InventoryBase,Visits> watched=new();

        static Dictionary<string,int> Count(IEnumerable<ItemSlot> slots)
        {
            var sum=new Dictionary<string,int>();
            foreach (var s in slots) if (s?.Itemstack is { StackSize: >0, Collectible.Code: { } code } stack) sum[code.ToString()]=sum.GetValueOrDefault(code.ToString())+stack.StackSize;
            return sum;
        }
        static Dictionary<string,int> Carried(IPlayer who) => Count(new[] {"hotbar","backpack","mouse","craftinggrid"}.Select(n=>who.InventoryManager.GetOwnInventory(n)).Where(i=>i!=null).SelectMany(i=>i));

        // The first time that somebody may use it.
        internal static void Watch(ICoreServerAPI api,InventoryBase chest)
        {
            if (chest==null || watched.TryGetValue(chest,out _)) return;
            var visits=new Visits(); watched.Add(chest,visits);
            chest.OnInventoryOpened+=who=>
            {
                if (who is IServerPlayer) visits.Open[who.PlayerUID]=(Carried(who),Count(chest));
            };
            chest.OnInventoryClosed+=who=>
            {
                if (who?.PlayerUID==null || !visits.Open.Remove(who.PlayerUID,out var then) || chest.Pos==null) return;
                try
                {
                    double loads=Deeds.Brought(then.Had,Carried(who),then.Held,Count(chest),code=>(api.World.GetItem(new AssetLocation(code)) as CollectibleObject ?? api.World.GetBlock(new AssetLocation(code)))?.MaxStackSize ?? 64);
                    if (loads!=0 && Villages.Of(api)?.Owning(chest.Pos) is { } village && village.Whose(chest.Pos)!=who.PlayerUID) village.Brought(who,loads);
                }
                catch (Exception e) { api.Logger.Warning("Village: nobody saw what somebody brought. {0}",e.Message); }
            };
        }

        // Somebody killed what would have gone for the people.
        internal static void Fell(ICoreServerAPI api,Entity foe,DamageSource by)
        {
            if (by?.GetCauseEntity() is not EntityPlayer { Player: IServerPlayer who } || foe is EntityPlayer or Resident || !Danger.Kind(api,foe.Properties)) return;
            Villages.Of(api)?.At(foe.Pos)?.Beat(who);
        }
    }
}
