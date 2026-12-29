using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #548. The chests, crates and piles of a village that a player founded open for whoever may take from them. Everybody else can put in what they hold in their hand,
    // when their rank allows that. The game asks here for each access, also for each thing that somebody moves in an open chest.
    internal static class SharedChests
    {
        const string Says="custommessage-villagechest";
        const int Shuts=1001; // What the game calls it when a chest is closed.

        // The chest, crate or pile that this block is a part of. A trunk fills two blocks, and only one of them knows what lies in it (#850).
        static BlockEntity Store(ICoreServerAPI api,BlockPos at)
        {
            var map=api.World.BlockAccessor; var found=map.GetBlockEntity(at);
            if (found==null && map.GetBlock(at) is BlockMultiblock half) found=map.GetBlockEntity(at.AddCopy(half.OffsetInv));
            return found is BlockEntityGenericTypedContainer or BlockEntityCrate or BlockEntityGroundStorage ? found : null;
        }

        // The village whose chest this is, when it stays shut for this player. Null when it opens.
        static Membership Shut(ICoreServerAPI api,IPlayer who,BlockPos at)
        {
            if (!Settings.Now.ChestsNeedRank || who?.PlayerUID is not { } uid || at==null || who.WorldData?.CurrentGameMode==EnumGameMode.Creative) return null;
            if (Villages.Of(api)?.Owning(at,v=>!v.May(who,Right.TakeOut)) is not { } village || village.Whose(at)==uid) return null;
            // Where somebody else has claimed the land, only their claim counts (#851).
            return api.World.Claims.Get(at)?.Any(c=>!village.Owned(c.OwnedByPlayerUid))==true ? null : village;
        }

        internal static void Keep(ICoreServerAPI api)
        {
            api.Event.OnTestBlockAccess+=(IPlayer who,BlockSelection at,EnumBlockAccessFlags what,ref string claimant,EnumWorldAccessResponse said)=>
            {
                if (said!=EnumWorldAccessResponse.Granted || who?.PlayerUID==null || at?.Position==null) return said;
                bool digs=(what&EnumBlockAccessFlags.BuildOrBreak)!=0;
                var store=Store(api,at.Position);
                // A chute down there would empty a chest, and a pile would fall.
                var above=digs ? Store(api,at.Position.UpCopy()) : null;
                if (store==null && above==null) { if (digs) Watch(api,who,at.Position); return said; }
                bool shut=store!=null && Shut(api,who,store.Pos)!=null;
                // The click itself may arrive. Only a click says which side of the block was meant, and the game asks once more, without that, before anything opens. Then Give sees it.
                // A packet about the block never says it, so nobody gets in with one.
                if (shut && !digs && at.Face!=null && store is not BlockEntityCrate) return said;
                if (shut || above!=null && Shut(api,who,above.Pos)!=null) { claimant=Says; return EnumWorldAccessResponse.DeniedByMod; }
                if (store is BlockEntityGenericTypedContainer { Inventory: { } chest } && Villages.Of(api)?.Owning(store.Pos)!=null) ChestVisits.Watch(api,chest);
                return said;
            };
            api.Event.DidUseBlock+=(who,at)=>Give(api,who,at);
            api.Event.OnEntityDeath+=(foe,by)=>ChestVisits.Fell(api,foe,by);
            api.Event.RegisterGameTickListener(_=>{ foreach (var v in Villages.Of(api)?.Founded.ToArray() ?? Array.Empty<Membership>()) v.Gone(at=>api.World.BlockAccessor.GetChunkAtBlockPos(at)!=null && Store(api,at)==null); },2000);
        }

        // Right after a click. Whoever may not take from this chest can still put something in.
        static void Give(ICoreServerAPI api,IServerPlayer who,BlockSelection at)
        {
            if (at?.Position==null || Store(api,at.Position) is not BlockEntityGenericTypedContainer chest || Shut(api,who,chest.Pos) is not { } village) return;
            void Tell(string text) => who.SendIngameError("villagechest",text);
            var hand=who.InventoryManager.ActiveHotbarSlot;
            if (!village.May(who,Right.PutIn) || village.Whose(chest.Pos)!=null) return; // The game has told them already that it is not for them.
            if (hand?.Empty!=false) { Tell("Your rank does not let you open this chest. Click it with something in your hand to put that in."); return; }
            if (api.ModLoader.GetModSystem<ModSystemBlockReinforcement>()?.IsLockedForInteract(chest.Pos,who)==true) { Tell("There is a padlock on this chest."); return; }
            var gift=hand.Itemstack.Clone(); int many=hand.StackSize;
            // Where some of it lies already first, so that one stack stays one stack.
            foreach (var slot in chest.Inventory.OrderBy(s=>s.Empty)) { if (hand.Empty) break; hand.TryPutInto(api.World,slot,hand.StackSize); }
            many-=hand.StackSize;
            if (many<=0) { Tell("There is no room for that in this chest."); return; }
            hand.MarkDirty(); chest.MarkDirty();
            village.Brought(who,many/(double)Math.Max(1,gift.Collectible.MaxStackSize));
            Tell($"You put {many} {gift.GetName()} into a chest of {village.Title}. Your rank does not let you open it.");
        }

        // #851. What somebody puts down who may not take from shared chests stays theirs. The game has no word for a pile on the ground, so this looks a moment later whether there is one.
        static readonly HashSet<(string Who,BlockPos At)> looks=new();
        static void Watch(ICoreServerAPI api,IPlayer who,BlockPos at)
        {
            if (!Settings.Now.ChestsNeedRank || who.WorldData?.CurrentGameMode==EnumGameMode.Creative || Villages.Of(api)?.Around(at) is not { } village || village.May(who,Right.TakeOut)) return;
            var key=(who.PlayerUID,at.Copy());
            if (!looks.Add(key)) return;
            api.Event.RegisterCallback(_=>
            {
                looks.Remove(key);
                foreach (var spot in new[] {key.Item2,key.Item2.UpCopy()}) if (Store(api,spot) is { } own) village.Leaves(own.Pos,key.PlayerUID);
            },100);
        }

        // Somebody has another rank now. What they have open and may not open any more is closed.
        internal static void Again(ICoreServerAPI api)
        {
            foreach (var who in api.World.AllOnlinePlayers.OfType<IServerPlayer>())
                foreach (var chest in who.InventoryManager.OpenedInventories.OfType<InventoryBase>().Where(i=>i.Pos!=null && Shut(api,who,i.Pos)!=null).ToArray())
                {
                    who.InventoryManager.CloseInventory(chest);
                    who.InventoryManager.Inventories.Remove(chest.InventoryID);
                    api.Network.SendBlockEntityPacket(who,chest.Pos,Shuts);
                }
        }
    }

    internal sealed partial class Membership
    {
        const int MostLeft=500;
        string LeftKey(Register v) => Kept("left-"+v.Id);
        (string Id,Dictionary<string,string> All) left; // Where something stands, and whose it is.
        static string Spot(BlockPos at) => $"{at.X},{at.Y},{at.Z},{at.dimension}";
        Dictionary<string,string> Left(Register v)
        {
            if (left.Id==v.Id) return left.All;
            Dictionary<string,string> all=null;
            try { if (save.GetData(LeftKey(v)) is { Length: >0 } raw) all=JsonSerializer.Deserialize<Dictionary<string,string>>(raw); }
            catch (JsonException) { }
            left=(v.Id,all ?? new());
            return left.All;
        }
        internal bool Owned(string uid) => Read() is { } v && v.Owner==uid;
        internal string Whose(BlockPos at) => Read() is { } v ? Left(v).GetValueOrDefault(Spot(at)) : null;
        internal void Leaves(BlockPos at,string uid)
        {
            if (Read() is not { } v) return;
            var all=Left(v);
            if (all.Count>=MostLeft || !all.TryAdd(Spot(at),uid)) return;
            save.StoreData(LeftKey(v),JsonSerializer.SerializeToUtf8Bytes(all));
        }
        // What is not there any more belongs to nobody, before somebody else puts something there.
        internal void Gone(System.Func<BlockPos,bool> gone)
        {
            if (Read() is not { } v || Left(v) is not { Count: >0 } all) return;
            var none=all.Keys.Where(k=>k.Split(',').Select(int.Parse).ToArray() is { Length: 4 } n && gone(new BlockPos(n[0],n[1],n[2],n[3]))).ToArray();
            if (none.Length==0) return;
            foreach (var k in none) all.Remove(k);
            save.StoreData(LeftKey(v),JsonSerializer.SerializeToUtf8Bytes(all));
        }
    }
}
