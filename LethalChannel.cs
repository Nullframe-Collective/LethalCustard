using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Managing.Client;
using Il2CppFishNet.Managing.Server;
using Il2CppFishNet.Object;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;

namespace LethalCustard;

internal static class LethalChannel
{
    internal const ushort BroadcastId = 0x4C43;
    internal const int MaxBytes = 32768;

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = false };
    private static NetworkManager _registered;
    private static readonly LethalChunks.Assembler FromHost = new();
    private static readonly Dictionary<int, LethalChunks.Assembler> FromClients = new();
    private static int _serial;

    internal static event Action<int, LethalMessage> ReceivedByHost;
    internal static event Action<LethalMessage> ReceivedByClient;

    internal static bool Active { get; set; }

    internal static void Register(NetworkManager manager)
    {
        if (!manager || _registered == manager)
        {
            return;
        }

        Unregister();
        var handlers = manager.ServerManager?._broadcastHandlers;
        if (handlers != null && !handlers.ContainsKey(BroadcastId))
        {
            handlers.Add(BroadcastId, null);
        }

        _registered = manager;
    }

    internal static void Unregister()
    {
        if (_registered && _registered.ServerManager?._broadcastHandlers is { } handlers
            && handlers.ContainsKey(BroadcastId) && handlers[BroadcastId] == null)
        {
            handlers.Remove(BroadcastId);
        }

        _registered = null;
    }

    internal static void ToHost(NetworkManager manager, LethalMessage message)
    {
        if (!manager)
        {
            return;
        }

        if (manager.ServerManager.Started)
        {
            ReceivedByHost?.Invoke(GameAccess.LocalId, message);
        }
        else if (manager.ClientManager.Started)
        {
            Send(manager, message, null, toServer: true);
        }
    }

    internal static void ToClient(NetworkManager manager, LethalMessage message, int clientId)
    {
        if (!manager || !manager.ServerManager.Started)
        {
            return;
        }

        if (clientId == GameAccess.LocalId)
        {
            ReceivedByClient?.Invoke(message);
            return;
        }

        if (manager.ServerManager.Clients.TryGetValue(clientId, out NetworkConnection target) && target != null && target.IsAuthenticated)
        {
            Send(manager, message, target, toServer: false);
        }
    }

    internal static void ToAll(NetworkManager manager, LethalMessage message)
    {
        if (!manager || !manager.ServerManager.Started)
        {
            return;
        }

        int local = GameAccess.LocalId;
        foreach (NetworkConnection client in manager.ServerManager.Clients.Values)
        {
            if (client.IsAuthenticated && client.ClientId != local)
            {
                Send(manager, message, client, toServer: false);
            }
        }

        ReceivedByClient?.Invoke(message);
    }

    private static void Send(NetworkManager manager, LethalMessage message, NetworkConnection target, bool toServer)
    {
        string json = JsonSerializer.Serialize(message, Json);
        foreach (string part in LethalChunks.Pack(json, ++_serial))
        {
            SendPart(manager, part, target, toServer);
        }
    }

    private static void SendPart(NetworkManager manager, string json, NetworkConnection target, bool toServer)
    {
        PooledWriter body = WriterPool.Retrieve();
        PooledWriter writer = WriterPool.Retrieve();
        try
        {
            body.WriteString(json);
            writer.WritePacketIdUnpacked(PacketId.Broadcast);
            writer.WriteUInt16(BroadcastId);
            writer.WriteInt32(body.Length);
            writer.WriteArraySegment(body.GetArraySegment());
            if (toServer)
            {
                manager.TransportManager.SendToServer((byte)Channel.Reliable, writer.GetArraySegment(), DataOrderType.Default);
            }
            else
            {
                manager.TransportManager.SendToClient((byte)Channel.Reliable, writer.GetArraySegment(), target, DataOrderType.Default);
            }
        }
        finally
        {
            writer.Store();
            body.Store();
        }
    }

    private static LethalMessage Assemble(LethalChunks.Assembler assembler, string payload)
    {
        if (payload == null || !assembler.Add(payload, out string json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<LethalMessage>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static bool Read(PooledReader reader, out string message)
    {
        message = null;
        var buffer = reader?._buffer;
        if (buffer == null || reader.Position < 0 || reader.Remaining < 2 || reader.Position > buffer.Length - reader.Remaining)
        {
            return false;
        }

        int position = reader.Position;
        ReadOnlySpan<byte> data = buffer.AsSpan().Slice(position, reader.Remaining);
        if (BinaryPrimitives.ReadUInt16LittleEndian(data) != BroadcastId)
        {
            return false;
        }

        int consumed = LethalFrame.Parse(data, BroadcastId, MaxBytes, out string json);
        if (consumed <= 0)
        {
            reader.Skip(Math.Max(0, reader.Remaining));
            return true;
        }

        reader.Position = position + consumed;
        message = json;
        return true;
    }

    [HarmonyPatch(typeof(ServerManager), nameof(ServerManager.ParseBroadcast))]
    private static class ServerPatch
    {
        private static bool Prefix(PooledReader reader, NetworkConnection conn, Channel channel)
        {
            if (!Read(reader, out string payload))
            {
                return true;
            }

            if (Active && payload != null && channel == Channel.Reliable && conn != null && conn.IsAuthenticated)
            {
                if (!FromClients.TryGetValue(conn.ClientId, out LethalChunks.Assembler assembler))
                {
                    FromClients[conn.ClientId] = assembler = new LethalChunks.Assembler();
                }

                if (Assemble(assembler, payload) is { } message)
                {
                    ReceivedByHost?.Invoke(conn.ClientId, message);
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ClientManager), nameof(ClientManager.ParseBroadcast))]
    private static class ClientPatch
    {
        private static bool Prefix(PooledReader reader, Channel channel)
        {
            if (!Read(reader, out string payload))
            {
                return true;
            }

            if (Active && payload != null && channel == Channel.Reliable && Assemble(FromHost, payload) is { } message)
            {
                ReceivedByClient?.Invoke(message);
            }

            return false;
        }
    }
}
