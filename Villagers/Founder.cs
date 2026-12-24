using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #256. Villagers work with the rights of the player who runs the village. Those rights do not end when that player logs
    // off, dies or travels. The game can make a player from what it knows about them, without a connection: the same person
    // with the same role, groups and denials, in survival mode, so never with more than they have themselves. #267. That one
    // is always the one who acts. The founder can be far away, and an admin in creative mode may ignore the claims of others.
    internal static class Founder
    {
        static readonly ConcurrentDictionary<(IWorldAccessor,string,int),IServerPlayer> known=new();
        static bool told;

        // #277. A village that nobody founded acts for itself. What follows is its own.
        internal const string Itself="village-";

        // Null for somebody whom the server never saw.
        internal static IPlayer Of(IWorldAccessor world,string uid,int dimension)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            if (known.TryGetValue((world,uid,dimension),out var stand)) return stand;
            if (world.Api is not ICoreServerAPI api) return null;
            bool itself=uid.StartsWith(Itself,StringComparison.Ordinal);
            var data=api.PlayerData?.GetPlayerDataByUid(uid);
            if (data==null && !itself) return null;
            try
            {
                stand=Make(world,uid,itself ? "the village" : data.LastKnownPlayername,dimension);
                if (itself && data==null) Unlist(api,uid);
                return known.GetOrAdd((world,uid,dimension),stand);
            }
            catch (Exception e)
            {
                // Another version of the game. The village then rests while its founder does not play like everybody else.
                if (!told) api.Logger.Warning("The villagers cannot work while the founder of their village is away or in creative mode: {0}",e.GetBaseException().Message);
                told=true;
                var there=world.PlayerByUid(uid);
                return Here(there) && there.Entity?.Alive==true && there.Entity.Pos.Dimension==dimension && there.WorldData?.CurrentGameMode==EnumGameMode.Survival ? there : null;
            }
        }

        // For somebody who is about to do something. The game lets nobody touch what they are not close to.
        internal static IPlayer Beside(Entity who,string uid)
        {
            var stand=Of(who.World,uid,who.Pos.Dimension);
            if (stand!=null && !Here(stand)) stand.Entity.Pos.SetFrom(who.Pos);
            return stand;
        }

        // Somebody who is playing, and can hear something.
        internal static bool Here(IPlayer who) => who is IServerPlayer { ConnectionState: EnumClientState.Playing };

        // The game writes down everybody it makes. Nobody should find a village in the list of players.
        static void Unlist(ICoreServerAPI api,string uid)
        {
            if (api.PlayerData.GetType().GetField("PlayerDataByUid")?.GetValue(api.PlayerData) is System.Collections.IDictionary all) all.Remove(uid);
        }

        internal static void Forget(IWorldAccessor world) { foreach (var key in known.Keys.Where(k=>ReferenceEquals(k.Item1,world))) known.TryRemove(key,out _); }

        internal static IServerPlayer Make(IWorldAccessor world,string uid,string name,int dimension)
        {
            var game=world.GetType().Assembly;
            Type Known(string type) => game.GetType(type,true);
            object data=Known("Vintagestory.Server.ServerWorldPlayerData").GetMethod("CreateNew",new[] {typeof(string),typeof(string)}).Invoke(null,new object[] {name,uid});
            // Without this the game takes them for a spectator, who may do nothing.
            data.GetType().GetField("connected",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(data,true);
            var made=(IServerPlayer)Activator.CreateInstance(Known("Vintagestory.Server.ServerPlayer"),world,data);
            // Recipes and doors ask them for the world that they are in. They are no part of it, and nobody sees them.
            (made.Entity.World,made.Entity.Api)=(world,world.Api);
            made.Entity.WatchedAttributes.SetString("playerUID",uid);
            made.Entity.Pos.Dimension=dimension;
            if (made.PlayerUID!=uid || made.Entity?.Alive!=true || made.WorldData.CurrentGameMode!=EnumGameMode.Survival || made.Role==null) 
                throw new InvalidOperationException($"that player is not complete ({made.PlayerUID==uid}, {made.Entity?.Alive}, {made.WorldData.CurrentGameMode}, {made.Role?.Code})");
            return made;
        }
    }
}
