using System.Net;
using Multiplayer.Common;
using Multiplayer.Common.Util;

namespace RwmpClient;

public record ColonyStatus(
    string Player, bool Online, bool Loading, string? Faction, string[] Settlements, int Caravans, double PlayedHours,
    int PendingCommands, bool Founded);

/// <summary>
/// Runs the server part of the mod without the game. It passes on what the players' games report and stores every
/// colony, so nobody has to host.
/// </summary>
public class Relay(WorldStore worlds)
{
    private readonly object sync = new();
    private MultiplayerServer? server;

    public string? World { get; private set; }
    public int Port { get; private set; }
    public bool Running => server is { running: true };

    public void Start(string world)
    {
        lock (sync)
        {
            if (Running)
                throw new UserException("Es läuft schon eine Welt.");

            var settings = worlds.LoadSettings(world);
            worlds.Backup(world);

            var persistence = worlds.PersistenceOf(world);
            persistence.CleanupTempFiles();

            var newServer = new MultiplayerServer(settings) { IsStandaloneServer = true, persistence = persistence };

            if (!persistence.TryLoadWorld(newServer, worlds.SavePathOf(world)))
                throw new UserException("Der Spielstand dieser Welt fehlt.");
            settings.gameName = world;

            if (!newServer.colonies.Enabled)
                throw new UserException("Diese Welt verwendet keine getrennten Kolonien.");

            if (settings.TryParseEndpoints(out var endpoints) != null ||
                !LiteNetManager.Create(newServer, endpoints, out var net))
                throw new UserException(
                    $"Der Port {settings.directAddress.Split(':').Last()} ist belegt. Läuft der Client oder ein Server schon?");
            newServer.netManagers.Add(net);

            // Makes the server show up in the LAN tab of the server browser
            if (settings.lan && IPAddress.TryParse(settings.lanAddress, out var lanAddress) &&
                LiteNetLanManager.Create(newServer, lanAddress) is { } lan)
                newServer.netManagers.Add(lan);

            MultiplayerServer.instance = newServer;
            newServer.running = true;
            newServer.StartServer();

            server = newServer;
            World = world;
            Port = net.netManagers[0].manager.LocalPort;
            ServerLog.Log($"„{world}“ läuft auf Port {Port}.");
        }
    }

    public void Stop()
    {
        lock (sync)
        {
            if (server == null) return;

            // Disconnects everybody and stores the colonies
            server.running = false;
            server.TryStop();
            ServerLog.Log($"„{World}“ wurde beendet und gespeichert.");

            server = null;
            World = null;
        }
    }

    public async Task<List<ColonyStatus>> Status()
    {
        if (server is not { running: true } current) return [];

        // Players and colonies belong to the server's thread
        var result = new TaskCompletionSource<List<ColonyStatus>>(TaskCreationOptions.RunContinuationsAsynchronously);
        current.Enqueue(() => result.TrySetResult(current.colonies.All.Select(c => StatusOf(current, c)).ToList()));

        var finished = await Task.WhenAny(result.Task, Task.Delay(1000));
        return finished == result.Task ? await result.Task : [];
    }

    private static ColonyStatus StatusOf(MultiplayerServer server, Colony colony)
    {
        var player = server.GetPlayer(colony.username);
        var state = colony.publicState;

        return new ColonyStatus(
            colony.username,
            player is { IsPlaying: true, status: PlayerStatus.Playing },
            player != null && player.status != PlayerStatus.Playing,
            state?.factionName,
            state?.settlements.Select(s => s.name).ToArray() ?? [],
            state?.caravans.Count ?? 0,
            colony.clock / 60d / 3600d,
            colony.cmds.Count,
            colony.factionId != server.worldData.spectatorFactionId
        );
    }
}
