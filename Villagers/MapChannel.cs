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
        const int PacketId=52514, BoardId=52515, MostAsked=1024, Often=1000;
        internal MapReply Reply {get; private set;}
        internal BoardReply Board {get; private set;} // #286. What the hiring board says that was read last.
        internal bool Waiting {get; private set;}
        long asked, answered; // When the window asked last, and when the server looked into it last.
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
            api.Network.SendEntityPacket(entity.EntityId,PacketId,JsonSerializer.SerializeToUtf8Bytes(new MapRequest(Reply?.Revision ?? 0,id,what,value,Reply?.Id)));
        }

        internal void Read(ICoreClientAPI api,BoardAsk ask,bool anew=false)
        {
            if (anew) Board=null; // It is another board.
            api.Network.SendEntityPacket(entity.EntityId,BoardId,JsonSerializer.SerializeToUtf8Bytes(ask));
        }
        void Read(IServerPlayer player,byte[] data)
        {
            if (data==null || data.Length>MostAsked || player.Entity!=entity || entity.Api is not ICoreServerAPI api || Villages.Of(api) is not { } villages) return;
            try { if (JsonSerializer.Deserialize<BoardAsk>(data) is { At: not null } ask) api.Network.SendEntityPacket(player,entity.EntityId,BoardId,JsonSerializer.SerializeToUtf8Bytes(villages.Board(player,ask))); }
            catch (JsonException) { }
        }

        public override void OnReceivedClientPacket(IServerPlayer player,int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid==BoardId) { handled=EnumHandling.PreventSubsequent; Read(player,data); }
            if (packetid!=PacketId) return;
            handled=EnumHandling.PreventSubsequent;
            if (data==null || data.Length>MostAsked || player.Entity!=entity || entity.Api is not ICoreServerAPI api || Villages.Of(api)?.For(player) is not { } village) return;
            MapRequest ask;
            try { ask=JsonSerializer.Deserialize<MapRequest>(data); }
            catch (JsonException) { return; }
            if (ask==null) return;
            // Somebody who types a name and walks into another village still means the one that they saw.
            if (ask.What!=null && Villages.Of(api).With(ask.Of) is { } seen) village=seen;
            // #270. An answer looks into every known chest. Whoever asks more often hears that nothing is new, and asks again.
            long now=api.World.ElapsedMilliseconds;
            bool soon=answered>0 && now-answered<Often && (ask.What==null || !village.Manages(player));
            if (!soon) answered=now;
            api.Network.SendEntityPacket(player,entity.EntityId,PacketId,JsonSerializer.SerializeToUtf8Bytes(soon ? new(ask.Revision,null,null,null,MapReply.Same) : village.Answer(player,ask)));
        }

        public override void OnReceivedServerPacket(int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid is not (PacketId or BoardId)) return;
            handled=EnumHandling.PreventSubsequent;
            if (packetid==BoardId)
            {
                try { Board=JsonSerializer.Deserialize<BoardReply>(data); }
                catch (JsonException) { }
                return;
            }
            Waiting=false;
            try { if (JsonSerializer.Deserialize<MapReply>(data) is { } reply && reply.Problem!=MapReply.Same) Reply=reply; }
            catch (JsonException) { }
        }
    }
}
