using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;

namespace RwmpClient.Tests;

/// <summary>What a player's game receives when it loads its colony.</summary>
public record LoadedColony(int FactionId, int Clock, int SentCmds, int Slot, bool Fresh, byte[] World, List<ScheduledCommand> Cmds, List<int> Maps, bool DebugMode);

/// <summary>
/// Stands in for a player's game. Goes through the real joining process over the network, but doesn't simulate anything.
/// </summary>
public class FakeGame : INetEventListener, IDisposable
{
    private readonly NetManager net;
    private readonly Thread thread;
    private readonly string username;
    private readonly string? password;
    private volatile bool stopped;

    public LiteNetConnection? Conn { get; private set; }
    public volatile LoadedColony? Loaded;
    public volatile int PlayerId = -1;
    public volatile int TickUntil;
    public volatile int ReceivedCmds;
    public volatile bool Disconnected;
    public MpDisconnectReason? Reason;
    public readonly List<ScheduledCommand> Cmds = [];
    public readonly List<string> Notifications = [];
    public readonly List<ServerColonyWatchPacket> Watches = [];
    public readonly List<ServerColonyViewPacket> Views = [];

    static FakeGame()
    {
        MpConnectionState.SetImplementation(ConnectionStateEnum.ClientJoining, typeof(JoiningState));
        MpConnectionState.SetImplementation(ConnectionStateEnum.ClientPlaying, typeof(PlayingState));
    }

    public FakeGame(string username, int port, string? password = null)
    {
        this.username = username;
        this.password = password;

        net = new NetManager(this);
        net.Start();
        net.Connect("127.0.0.1", port, "");

        thread = new Thread(() =>
        {
            while (!stopped)
            {
                net.PollEvents();
                Thread.Sleep(5);
            }
        }) { IsBackground = true };
        thread.Start();
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> actions = new();

    // Connections aren't thread safe
    public void Do(Action<LiteNetConnection> action) => actions.Enqueue(() => action(Conn!));

    public List<ScheduledCommand> Received(CommandType type)
    {
        lock (Cmds)
            return Cmds.Where(c => c.type == type).ToList();
    }

    public void OnPeerConnected(NetPeer peer)
    {
        Conn = new GameConnection(peer, this) { username = username };
        Conn.ChangeState(ConnectionStateEnum.ClientJoining);
    }

    public void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        while (actions.TryDequeue(out var action)) action();
        Conn!.HandleReceiveRaw(new ByteReader(reader.GetRemainingBytes()), method == DeliveryMethod.ReliableOrdered);
    }

    public void OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
    {
        if (info.AdditionalData.AvailableBytes > 0)
            Reason = (MpDisconnectReason)info.AdditionalData.GetByte();
        Disconnected = true;
    }

    public void OnNetworkError(IPEndPoint endPoint, SocketError error) { }
    public void OnNetworkReceiveUnconnected(IPEndPoint endPoint, NetPacketReader reader, UnconnectedMessageType type) { }
    public void OnNetworkLatencyUpdate(NetPeer peer, int latency) { }
    public void OnConnectionRequest(ConnectionRequest request) => request.Reject();

    public void Dispose()
    {
        stopped = true;
        thread.Join();
        net.Stop();
    }

    private class GameConnection(NetPeer peer, FakeGame game) : LiteNetConnection(peer)
    {
        public readonly FakeGame game = game;
    }

    private class JoiningState(ConnectionBase connection) : AsyncConnectionState(connection)
    {
        private FakeGame Game => ((GameConnection)connection).game;

        [TypedPacketHandler]
        public void HandleKeepAlive(ServerKeepAlivePacket packet) =>
            connection.Send(new ClientKeepAlivePacket(packet.id, 0, true, 0), false);

        // Not sent reliably, so it can overtake the world
        [TypedPacketHandler]
        public void HandleTimeControl(ServerTimeControlPacket packet) { }

        [TypedPacketHandler]
        public void HandleInitDataRequest(ServerInitDataRequestPacket _) => connection.SendFragmented(new ClientInitDataPacket
        {
            rwVersion = "1.7", debugOnlySyncCmds = [], hostOnlySyncCmds = [],
            modCtorRoundMode = RoundModeEnum.ToNearest, staticCtorRoundMode = RoundModeEnum.ToNearest,
            defInfos = [], rawMods = []
        }.Serialize());

        protected override async Task RunState()
        {
            connection.Send(ClientProtocolPacket.Current());
            await TypedPacket<ServerProtocolOkPacket>();
            connection.Send(new ClientUsernamePacket(connection.username!, Game.password));

            Skip(await Packet(Packets.Server_UsernameOk));
            connection.Send(new ClientJoinDataPacket
            {
                modCtorRoundMode = RoundModeEnum.ToNearest, staticCtorRoundMode = RoundModeEnum.ToNearest, defInfos = []
            });
            Game.PlayerId = (await TypedPacket<ServerJoinDataPacket>()).playerId;

            connection.Send(Packets.Client_WorldRequest);
            Skip(await Packet(Packets.Server_WorldDataStart));
            var data = await Packet(Packets.Server_WorldData).Fragmented();

            var (faction, clock, sent) = (data.ReadInt32(), data.ReadInt32(), data.ReadInt32());
            data.ReadBool();
            if (!data.ReadBool()) throw new Exception("Colonies aren't separate");
            var debugMode = data.ReadBool();
            var (slot, fresh, world) = (data.ReadInt32(), data.ReadBool(), data.ReadPrefixedBytes()!);
            data.ReadPrefixedBytes();

            var cmds = new List<ScheduledCommand>();
            for (int queues = data.ReadInt32(); queues > 0; queues--)
            {
                data.ReadInt32();
                for (int count = data.ReadInt32(); count > 0; count--)
                    cmds.Add(ScheduledCommand.Deserialize(new ByteReader(data.ReadPrefixedBytes()!)));
            }

            var maps = new List<int>();
            for (int count = data.ReadInt32(); count > 0; count--)
            {
                maps.Add(data.ReadInt32());
                data.ReadPrefixedBytes();
            }
            data.ReadInt32();

            Game.ReceivedCmds = sent;
            Game.TickUntil = clock;
            Game.Loaded = new LoadedColony(faction, clock, sent, slot, fresh, world, cmds, maps, debugMode);

            connection.ChangeState(ConnectionStateEnum.ClientPlaying);
            connection.Send(Packets.Client_WorldReady);
        }

        private static void Skip(ByteReader data) => data.Seek(data.Length);
    }

    private class PlayingState(ConnectionBase connection) : MpConnectionState(connection)
    {
        private FakeGame Game => ((GameConnection)connection).game;

        [TypedPacketHandler]
        public void HandleKeepAlive(ServerKeepAlivePacket packet) =>
            connection.Send(new ClientKeepAlivePacket(packet.id, 0, false, 0), false);

        [TypedPacketHandler]
        public void HandleTimeControl(ServerTimeControlPacket packet) => Game.TickUntil = Math.Max(Game.TickUntil, packet.tickUntil);

        [TypedPacketHandler]
        public void HandleCommand(ServerCommandPacket packet)
        {
            lock (Game.Cmds)
                Game.Cmds.Add(packet.ToCommand());
            Game.ReceivedCmds++;
        }

        [TypedPacketHandler]
        public void HandleNotification(ServerNotificationPacket packet)
        {
            lock (Game.Notifications)
                Game.Notifications.Add($"{packet.key}:{string.Join(",", packet.args)}");
        }

        [TypedPacketHandler]
        public void HandleWatch(ServerColonyWatchPacket packet)
        {
            lock (Game.Watches)
                Game.Watches.Add(packet);
        }

        [TypedPacketHandler]
        public void HandleView(ServerColonyViewPacket packet)
        {
            lock (Game.Views)
                Game.Views.Add(packet);
        }

        [TypedPacketHandler]
        public void HandlePlayerList(ServerPlayerListPacket packet) { }

        [TypedPacketHandler]
        public void HandleChat(ServerChatPacket packet) { }

        [TypedPacketHandler]
        public void HandleSetFaction(ServerSetFactionPacket packet) { }
    }
}
