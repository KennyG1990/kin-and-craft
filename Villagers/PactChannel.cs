using System;
using System.Text.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace VillageSample
{
    internal sealed record PactRequest(string Request, string Person, string Action, string Ticket);
    // Said is the same as Message, in the words of the villager. Spot is the bed they mean.
    internal sealed record PactReply(string Request, string Person, string State, string Message, string Ticket = "",
        string Said = "", string Spot = "");

    // Entity packets go to the server and back to the requesting player only.
    // No transcript text, AI response or client-supplied owner is part of the protocol.
    internal sealed class PactChannel : EntityBehavior
    {
        const int PacketId = 52491;
        readonly Resident resident;
        internal PactReply Reply;
        string awaiting;
        public PactChannel(Resident r) : base(r) { resident = r; }
        public override string PropertyName() => "villagersample:pact";

        internal string Send(ICoreClientAPI api, string action, string ticket)
        {
            if (!api.IsSinglePlayer || api.OpenedToLan || !resident.Alive ||
                !ReferenceEquals(api.World.GetEntityById(resident.EntityId),resident)) return null;
            Reply = null;
            awaiting = Guid.NewGuid().ToString("N");
            var request = new PactRequest(awaiting, resident.Read("identity"), action, ticket);
            api.Network.SendEntityPacket(resident.EntityId,PacketId,JsonSerializer.SerializeToUtf8Bytes(request));
            return awaiting;
        }

        public override void OnReceivedClientPacket(IServerPlayer player, int packetid, byte[] data, ref EnumHandling handled)
        {
            if (packetid != PacketId) return;
            handled = EnumHandling.PreventSubsequent;
            if (data == null || data.Length > 512 || resident.Api is not ICoreServerAPI api ||
                !resident.InTestWorld() || !player.HasPrivilege(Privilege.controlserver)) return;
            PactRequest request;
            try { request = JsonSerializer.Deserialize<PactRequest>(data); }
            catch (JsonException) { return; }
            if (request == null || request.Person != resident.Read("identity") ||
                !Guid.TryParseExact(request.Request,"N",out _)) return;
            if (request.Action == "bye") { resident.TalkEnds(); return; }
            var service = Membership.For(api);
            if (service == null) return;
            var reply = service.Discuss(player,resident,request);
            api.Network.SendEntityPacket(player,resident.EntityId,PacketId,JsonSerializer.SerializeToUtf8Bytes(reply));
        }

        public override void OnReceivedServerPacket(int packetid, byte[] data, ref EnumHandling handled)
        {
            if (packetid != PacketId) return;
            handled = EnumHandling.PreventSubsequent;
            if (awaiting == null || data == null || data.Length > 2048) return;
            PactReply response;
            try { response = JsonSerializer.Deserialize<PactReply>(data); }
            catch (JsonException) { return; }
            if (response == null || response.Request != awaiting || response.Person != resident.Read("identity")) return;
            Reply = response;
            awaiting = null;
        }
    }
}
