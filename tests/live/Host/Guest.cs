using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Common;
using Vintagestory.Server;

namespace VillageTestHost
{
    // #257. Somebody who plays, without a window. They join, talk, click and leave with the messages of the real game, through
    // the queue in which the server puts what comes from the net. What the server answers is read here and thrown away.
    sealed class Guest : NetConnection
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        readonly ServerMain server;
        readonly ConcurrentQueue<ReceivedClientPacket> inbox;
        readonly string name;
        // Where a word of theirs or an answer to a click ends up.
        internal readonly ConcurrentQueue<object> Heard = new();
        internal string Left;
        internal IServerPlayer Player => client.Player;
        internal bool Playing => client.State == EnumClientState.Playing;

        internal Guest(ICoreServerAPI api, string name)
        {
            this.name = name;
            server = (ServerMain)api.World;
            inbox = (ConcurrentQueue<ReceivedClientPacket>)typeof(ServerMain).GetField("ClientPackets", All).GetValue(server);
            client = new ConnectedClient(server.GenerateClientId()) { Socket = this, FallBackToTcp = true, LoginToken = Guid.NewGuid().ToString() };
            client.Ping.SetTimeoutThreshold(600);
            inbox.Enqueue(new ReceivedClientPacket(client));
            Send(new Packet_Client { Id = 1, Identification = new Packet_ClientIdentification { Playername = name, PlayerUID = "trial-" + name.ToLowerInvariant(),
                ViewDistance = 320, NetworkVersion = GameVersion.NetworkVersion, ShortGameVersion = GameVersion.ShortGameVersion, MpToken = "", ServerPassword = "" } });
        }

        void Send(Packet_Client packet) => inbox.Enqueue(new ReceivedClientPacket(client, packet));
        internal void Say(string line) => Send(new Packet_Client { Id = 4, Chatline = new Packet_ChatLine { Message = line, Groupid = GlobalConstants.GeneralChatGroup } });
        internal void Click(long entity, int packet, byte[] data) =>
            Send(new Packet_Client { Id = 31, EntityPacket = new Packet_EntityPacket { EntityId = entity, Packetid = packet, Data = data } });
        // #850. The right mouse button on a block, a block put down or broken, a message to a block, and one about a slot of something that is open.
        static readonly long Middle = CollectibleNet.SerializeDoublePrecise(.5), Half = CollectibleNet.SerializeDouble(.5);
        internal void Use(BlockPos at) => Send(new Packet_Client { Id = 25, HandInteraction = new Packet_ClientHandInteraction { UseType = (int)EnumHandInteract.BlockInteract, MouseButton = 2, X = at.X, Y = at.Y, Z = at.Z,
            OnBlockFace = 0, HitX = Middle, HitY = Middle, HitZ = Middle, EnumHandInteract = (int)EnumHandInteractNw.StartBlockUse } });
        internal void Build(BlockPos at, bool breaks) => Send(new Packet_Client { Id = 3, BlockPlaceOrBreak = new Packet_ClientBlockPlaceOrBreak { Mode = breaks ? 0 : 1, X = at.X, Y = at.Y, Z = at.Z,
            OnBlockFace = 4, DidOffset = 1, HitX = Half, HitY = Half, HitZ = Half, BlockType = breaks ? 0 : Player.InventoryManager.ActiveHotbarSlot?.Itemstack?.Block?.BlockId ?? 0 } });
        internal void Tell(BlockPos at, int packet, byte[] data) => Send(new Packet_Client { Id = 22, BlockEntityPacket = new Packet_BlockEntityPacket { X = at.X, Y = at.Y, Z = at.Z, Packetid = packet, Data = data } });
        internal static Packet_Client Grab(InventoryBase from, int slot) => new() { Id = 7, ActivateInventorySlot = new Packet_ActivateInventorySlot { MouseButton = (int)EnumMouseButton.Left, TargetInventoryId = from.InventoryID,
            TargetSlot = slot, TargetLastChanged = 0 } };
        internal static byte[] Bytes(Packet_Client packet) => Packet_ClientSerializer.SerializeToBytes(packet);
        internal void Do(Packet_Client packet) => Send(packet);
        internal void Leave() => inbox.Enqueue(new ReceivedClientPacket(client, ""));

        bool ready, loaded;
        void Hear(byte[] data)
        {
            if (data.Length > 60000) return; // Land, and what the game itself brings.
            var told = new Packet_Server();
            try { Packet_ServerSerializer.DeserializeBuffer(data, data.Length, told); }
            catch (Exception) { return; }
            if (told.Id == 2) Send(new Packet_Client { Id = 2, PingReply = new Packet_ClientPingReply() });
            if (told.Id == 73 && !ready) { ready = true; Send(new Packet_Client { Id = 11, RequestJoin = new Packet_ClientRequestJoin { Language = "en" } }); }
            if (told.Id == 6 && !loaded) { loaded = true; Send(new Packet_Client { Id = 26 }); Send(new Packet_Client { Id = 29 }); }
            if (told.DisconnectPlayer is { } why) Left = why.DisconnectReason ?? "";
            if (told.Chatline is { } line) Heard.Enqueue(new { Say = line.Message, Type = ((EnumChatType)line.ChatType).ToString() });
            if (told.EntityPacket is { Packetid: 52491 or 52514 or 52515 or 52516 } click) Heard.Enqueue(new { Click = click.Packetid, From = click.EntityId.ToString(), Data = Encoding.UTF8.GetString(click.Data) });
        }

        public override IPEndPoint RemoteEndPoint() => new(IPAddress.Loopback, 0);
        public override EnumSendResult Send(byte[] data, bool compressed = false) { if (!compressed) Hear(data); return EnumSendResult.Ok; }
        public override EnumSendResult HiPerformanceSend(BoxedPacket box, ILogger logger, bool compressionAllowed) => Send(PreparePacketForSending(box, false, out _));
        public override byte[] PreparePacketForSending(BoxedPacket box, bool compressionAllowed, out bool compressed)
        {
            compressed = false;
            box.LengthSent = box.Length;
            return box.buffer.AsSpan(0, box.Length).ToArray();
        }
        public override EnumSendResult SendPreparedPacket(byte[] packet, bool compressed, ILogger logger) => Send(packet, compressed);
        public override bool EqualsConnection(NetConnection connection) => ReferenceEquals(this, connection);
        public override void Shutdown() { }
        public override void Close() => Left ??= "";
    }
}
