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
    // The village window owns the reader. Server observations have their own lifetime.
    public sealed class Chronicle : ModSystem
    {
        ICoreServerAPI server;
        long listener;
        GuildCommissionHost guildHost;
        public override bool ShouldLoad(ICoreAPI api) => !OldId.Twice(api);

        public override void StartServerSide(ICoreServerAPI api)
        {
            server=api;
            guildHost=new GuildCommissionHost(api);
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
            guildHost?.Dispose();
            guildHost=null;
            if (server!=null)
            {
                server.Event.OnEntityDeath-=Death;
                server.Event.PlayerNowPlaying-=Attach;
                server.Event.UnregisterGameTickListener(listener);
            }
            base.Dispose();
        }
    }

    // Like MapChannel, use a replaceable player behavior so reloading the mod while
    // the world runs needs no new channel negotiation. Clients never choose a village ID.
    internal sealed class ChronicleChannel : EntityBehavior
    {
        const int Packet=52517, MaxBytes=192*1024;
        long next, expires;
        Action onRead;
        Guid sent;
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
        internal void Read(ICoreClientAPI api) => api.Network.SendEntityPacket(entity.EntityId,Packet+1,pending.ToByteArray());
        internal void Cancel() => receive=null;

        public override void OnReceivedClientPacket(IServerPlayer player,int packetid,byte[] data,ref EnumHandling handled)
        {
            if (packetid==Packet+1)
            {
                handled=EnumHandling.PreventSubsequent;
                if (player.Entity==entity && data?.Length==16 && new Guid(data)==sent && entity.Api.World.ElapsedMilliseconds<=expires)
                {
                    var action=onRead;
                    onRead=null;
                    try { action?.Invoke(); }
                    catch (Exception e) { entity.Api.Logger.Warning("Chronicle bookmark unavailable ({0}).",e.GetType().Name); }
                }
                return;
            }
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
                sent=request;
                expires=now+15000;
                onRead=null;
                var village=Villages.Of(api)?.Library(player);
                var view=village?.Chronicle(player,out onRead);
                bytes=Encode(view,view==null ? "Found a village or ask its founder to make you a helper." : null);
                if (bytes.Length>MaxBytes && view!=null)
                {
                    view=view with {Limited=true,Sites=view.Sites.Select(s=>s with {Cells=Array.Empty<int[]>()}).ToArray()};
                    bytes=Encode(view,null);
                    while (bytes.Length>MaxBytes && view.Lines.Length>0)
                    {
                        view=view with {Lines=view.Lines.Take(view.Lines.Length/2).ToArray()};
                        bytes=Encode(view,null);
                    }
                    if (bytes.Length>MaxBytes) { onRead=null; bytes=Encode(null,"This record is too large to read safely."); }
                }
            }
            catch (Exception e)
            {
                onRead=null;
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
