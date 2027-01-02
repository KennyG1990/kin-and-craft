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
        const int PacketId=52514, BoardId=52515, AffairsId=52516, LandId=52521, MostAsked=1024, Often=1000;
        internal MapReply Reply {get; private set;}
        internal BoardReply Board {get; private set;} // #286. What the hiring board says that was read last.
        internal AffairsReply Affairs {get; private set;} // #467
        internal LandView Land {get;}=new(); // The map of the land, and which part of it lies on the paper.
        internal bool Waiting {get; private set;}
        long asked, answered; // When the window asked last, and when the server looked into it last.
        MapChannel(Entity e) : base(e) { }
        public override string PropertyName() => "kinandcraft:map";

        internal static MapChannel On(Entity player)
        {
            if (player.GetBehavior<MapChannel>() is { } here) return here;
            var made=new MapChannel(player);
            Behaviours.Add(player,made,"kinandcraft:map"); // An old one can be there from before the mod was built again.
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
        // Why something was refused stays there until they do something else, or open the page anew.
        internal void Decide(ICoreClientAPI api,AffairsAsk ask,bool anew=false)
        {
            if ((anew || ask.What!=null) && Affairs!=null) Affairs=Affairs with {Problem=null};
            api.Network.SendEntityPacket(entity.EntityId,AffairsId,JsonSerializer.SerializeToUtf8Bytes(ask));
        }
        internal void Survey(ICoreClientAPI api,string what=null,string kind=null,int[] box=null,int id=0,string text=null)
        {
            if (what is not (null or "goods")) Land.Problem=null; // Why something was refused stays there until they do something else.
            api.Network.SendEntityPacket(entity.EntityId,LandId,JsonSerializer.SerializeToUtf8Bytes(Land.Next(what,kind,box,id,text)));
        }
        long looked, drew; // When the server showed the land last, and when it changed a zone for them.
        void Survey(IServerPlayer player,byte[] data)
        {
            if (data==null || data.Length>MostAsked || player.Entity!=entity || entity.Api is not ICoreServerAPI api || Villages.Of(api) is not { } villages) return;
            try
            {
                if (JsonSerializer.Deserialize<LandAsk>(data) is not { } ask) return;
                long now=api.World.ElapsedMilliseconds;
                if (ask.What==null ? looked>0 && now-looked<Often/5 : drew>0 && now-drew<Often/10) return; // They ask again.
                if (looked==0) api.Logger.VerboseDebug("Village: {0} looks at the map of the land.",player.PlayerName);
                if (ask.What==null) looked=now; else drew=now;
                // Somebody who draws and walks into another village still means the one that they saw.
                var village=(ask.What==null ? null : villages.With(ask.Of)) ?? villages.For(player);
                api.Network.SendEntityPacket(player,entity.EntityId,LandId,JsonSerializer.SerializeToUtf8Bytes(village?.Survey(player,ask) ?? new(null,null,0,0,0,null,null,false,null,0,Problem:"village")));
            }
            catch (JsonException) { }
            catch (Exception e) { api.Logger.Warning("Village: the map of the land cannot be shown. {0}",e.ToString()); }
        }
        long told, acted; // When the server answered last what the village decides, and when it did what they asked.
        void Decide(IServerPlayer player,byte[] data)
        {
            if (data==null || data.Length>MostAsked || player.Entity!=entity || entity.Api is not ICoreServerAPI api || Villages.Of(api) is not { } villages) return;
            try
            {
                if (JsonSerializer.Deserialize<AffairsAsk>(data) is not { } ask) return;
                long now=api.World.ElapsedMilliseconds;
                // They ask again. Whoever has no village has nothing to press often either.
                if (ask.What==null ? told>0 && now-told<Often/2 : acted>0 && now-acted<(villages.Helps(player) ? 50 : Often/2)) return;
                if (ask.What==null) told=now; else acted=now;
                api.Network.SendEntityPacket(player,entity.EntityId,AffairsId,JsonSerializer.SerializeToUtf8Bytes(villages.Affairs(player,ask)));
            }
            catch (JsonException) { }
            catch (Exception e) { api.Logger.Warning("Village: the page of the village cannot be answered. {0}",e.ToString()); }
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
            if (packetid==AffairsId) { handled=EnumHandling.PreventSubsequent; Decide(player,data); }
            if (packetid==LandId) { handled=EnumHandling.PreventSubsequent; Survey(player,data); }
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
            bool soon=answered>0 && now-answered<Often && (ask.What==null || !village.May(player,Right.Names));
            if (!soon) answered=now;
            api.Network.SendEntityPacket(player,entity.EntityId,PacketId,JsonSerializer.SerializeToUtf8Bytes(soon ? new(ask.Revision,null,null,null,MapReply.Same) : village.Answer(player,ask)));
        }

        public override void OnReceivedServerPacket(int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid is not (PacketId or BoardId or AffairsId or LandId)) return;
            handled=EnumHandling.PreventSubsequent;
            if (packetid==LandId)
            {
                try { Land.Take(JsonSerializer.Deserialize<LandReply>(data)); }
                catch (Exception e) when (e is JsonException or System.IO.InvalidDataException) { entity.Api.Logger.Warning("Village: the map of the land came in pieces. {0}",e.Message); }
                return;
            }
            if (packetid==AffairsId)
            {
                try
                {
                    var now=JsonSerializer.Deserialize<AffairsReply>(data);
                    Affairs=now is { Problem: null, Asked: null } && Affairs?.Problem is { } said ? now with {Problem=said} : now;
                }
                catch (JsonException) { }
                return;
            }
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
