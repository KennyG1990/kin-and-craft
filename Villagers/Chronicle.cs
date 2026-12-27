using System;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace VillageSample
{
    // Separate system so the reader does not own the village window or its network protocol.
    public sealed class Chronicle : ModSystem
    {
        ICoreServerAPI server;
        long listener;
        ChronicleBook book;
        public override bool ShouldLoad(ICoreAPI api) => !OldId.Twice(api);

        public override void StartClientSide(ICoreClientAPI api) => book=new ChronicleBook(api);
        public override void StartServerSide(ICoreServerAPI api)
        {
            server=api;
            server.Event.OnEntityDeath+=Death;
            server.Event.PlayerNowPlaying+=Attach;
            // A hot compilation can start after the player joined.
            listener=server.Event.RegisterGameTickListener(_=>{
                foreach (var player in server.World.AllOnlinePlayers.OfType<IServerPlayer>()) Attach(player);
            },1000);
        }

        void Attach(IServerPlayer player)
        {
            if (player.Entity is { } entity && player.ConnectionState==EnumClientState.Playing)
                ChronicleChannel.On(entity);
        }

        void Death(Entity entity, DamageSource source)
        {
            if (entity is not Resident person || person.Api!=server) return;
            try { person.OurVillage?.ObserveDeath(person); }
            catch (Exception e) { server.Logger.Warning("Could not attest a resident death ({0}).",e.GetType().Name); }
        }

        public override void Dispose()
        {
            if (server!=null)
            {
                server.Event.OnEntityDeath-=Death;
                server.Event.PlayerNowPlaying-=Attach;
                server.Event.UnregisterGameTickListener(listener);
            }
            if (book!=null) { book.TryClose(); book.Dispose(); }
            base.Dispose();
        }
    }

    // Like MapChannel, use a replaceable player behavior so reloading the mod while
    // the world runs needs no new channel negotiation. Clients never choose a village ID.
    internal sealed class ChronicleChannel : EntityBehavior
    {
        const int Packet=52517, MaxBytes=192*1024;
        long next;
        Guid pending;
        Action<ChronicleView,string> receive;
        sealed record Reply(Guid Request,ChronicleView View,string Notice);
        ChronicleChannel(Entity e) : base(e) {}
        public override string PropertyName() => "kinandcraft:chronicle";

        internal static ChronicleChannel On(Entity player)
        {
            if (player.GetBehavior<ChronicleChannel>() is { } found) return found;
            var made=new ChronicleChannel(player);
            Behaviours.Add(player,made,made.PropertyName());
            return made;
        }

        internal void Ask(ICoreClientAPI api,Action<ChronicleView,string> answer)
        {
            pending=Guid.NewGuid();
            receive=answer;
            api.Network.SendEntityPacket(entity.EntityId,Packet,pending.ToByteArray());
        }
        internal void Cancel() => receive=null;

        public override void OnReceivedClientPacket(IServerPlayer player,int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid!=Packet) return;
            handled=EnumHandling.PreventSubsequent;
            if (player.Entity!=entity || data?.Length!=16 || entity.Api is not ICoreServerAPI api) return;
            long now=api.World.ElapsedMilliseconds;
            if (now<next) return;
            next=now+400;
            var request=new Guid(data);
            byte[] Encode(ChronicleView view,string notice) =>
                JsonSerializer.SerializeToUtf8Bytes(new Reply(request,view,notice));
            byte[] bytes;
            try
            {
                var village=Villages.Of(api)?.For(player);
                var view=village?.Chronicle(player);
                bytes=Encode(view,view==null ? "Found a village or ask its founder to make you a helper." : null);
                if (bytes.Length>MaxBytes) bytes=Encode(null,"This record is too large to read safely.");
            }
            catch (Exception e)
            {
                api.Logger.Warning("Village Chronicle unavailable ({0}).",e.GetType().Name);
                bytes=Encode(null,"The village records could not be read.");
            }
            api.Network.SendEntityPacket(player,entity.EntityId,Packet,bytes);
        }

        public override void OnReceivedServerPacket(int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid!=Packet) return;
            handled=EnumHandling.PreventSubsequent;
            if (receive==null || data==null || data.Length>MaxBytes || entity.Api is not ICoreClientAPI api) return;
            Reply reply;
            try { reply=JsonSerializer.Deserialize<Reply>(data); }
            catch (JsonException) { return; }
            if (reply==null || reply.Request!=pending) return;
            api.Event.EnqueueMainThreadTask(()=>{
                if (reply.Request!=pending || api.World.Player?.Entity!=entity) return;
                var callback=receive;
                receive=null;
                callback?.Invoke(reply.View,reply.Notice);
            },"chronicle-read");
        }
    }
}
