using System;
using System.Text.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace VillageSample
{
    // Carries the map between the server and the window of the owner. It hangs on the player, because packets of entities
    // also work after the editor has built the mod again while the world stays open.
    internal sealed class MapChannel : EntityBehavior
    {
        const int PacketId=52514, MostAsked=1024;
        internal MapReply Reply {get; private set;}
        internal bool Waiting {get; private set;}
        long asked;
        MapChannel(Entity e) : base(e) { }
        public override string PropertyName() => "villagersample:map";

        internal static MapChannel On(Entity player)
        {
            if (player.GetBehavior<MapChannel>() is { } here) return here;
            foreach (var old in player.SidedProperties.Behaviors.ToArray()) if (old.PropertyName()=="villagersample:map") player.RemoveBehavior(old);
            var made=new MapChannel(player);
            player.AddBehavior(made);
            return made;
        }

        internal void Ask(ICoreClientAPI api,int id=0,string what=null,string value=null)
        {
            if (what==null && Waiting && api.ElapsedMilliseconds-asked<5000) return;
            Waiting=true; asked=api.ElapsedMilliseconds;
            api.Network.SendEntityPacket(entity.EntityId,PacketId,JsonSerializer.SerializeToUtf8Bytes(new MapRequest(Reply?.Revision ?? 0,id,what,value)));
        }

        public override void OnReceivedClientPacket(IServerPlayer player,int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid!=PacketId) return;
            handled=EnumHandling.PreventSubsequent;
            if (data==null || data.Length>MostAsked || player.Entity!=entity || entity.Api is not ICoreServerAPI api || !player.HasPrivilege(Privilege.controlserver) || Membership.For(api) is not { } village) return;
            MapRequest ask;
            try { ask=JsonSerializer.Deserialize<MapRequest>(data); }
            catch (JsonException) { return; }
            if (ask==null) return;
            api.Network.SendEntityPacket(player,entity.EntityId,PacketId,JsonSerializer.SerializeToUtf8Bytes(village.Answer(player,ask)));
        }

        public override void OnReceivedServerPacket(int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid!=PacketId) return;
            handled=EnumHandling.PreventSubsequent;
            Waiting=false;
            try { if (JsonSerializer.Deserialize<MapReply>(data) is { } reply && reply.Problem!=MapReply.Same) Reply=reply; }
            catch (JsonException) { }
        }
    }
}
