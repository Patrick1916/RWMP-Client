using System.Net;
using Multiplayer.Common;
using Multiplayer.Common.Util;

namespace RwmpClient;

public record ColonyStatus(
    string Player, bool Online, bool Loading, string? Faction, string[] Settlements, int Caravans, double PlayedHours,
    int PendingCommands, bool Founded, int Slot, bool Missing);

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

        var result = RunOnServer(current, () =>
        {
            var colonies = current.colonies.All.Select(c => StatusOf(current, c)).ToList();

            // The colony of the initial save as long as its owner hasn't joined
            if (current.colonies.UnclaimedBaseOwner is { } owner)
                colonies.Insert(0, new ColonyStatus(
                    owner == ColonyManager.NoOwner ? "" : owner, false, false, null, [], 0, 0, 0, true,
                    current.colonies.BaseSlot, current.settings.waitForEveryone && owner.Length > 0 && owner != ColonyManager.NoOwner));

            return colonies;
        });

        var finished = await Task.WhenAny(result, Task.Delay(1000));
        return finished == result ? await result : [];
    }

    /// Players and colonies belong to the server's thread
    private static Task<T> RunOnServer<T>(MultiplayerServer server, Func<T> func)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Enqueue(() =>
        {
            try { result.TrySetResult(func()); }
            catch (Exception e) { result.TrySetException(e); }
        });
        return result.Task;
    }

    /// Gives the colony to another player, or swaps if they have one
    public Task Assign(int slot, string username)
    {
        username = username.Trim();
        WorldStore.CheckUsername(username);
        return ChangeColonies(server => server.colonies.Assign(slot, username));
    }

    public Task Remove(int slot) => ChangeColonies(server => server.colonies.Remove(slot));

    private async Task ChangeColonies(Func<MultiplayerServer, bool> change)
    {
        if (server is not { running: true } current || World is not { } world)
            throw new UserException("Dafür muss die Welt laufen.");

        var result = RunOnServer(current, () =>
        {
            var found = change(current);
            worlds.SaveColonyOwner(world, current.settings.colonyOwner);
            return found;
        });

        if (await Task.WhenAny(result, Task.Delay(15000)) != result)
            throw new UserException("Der Server antwortet nicht. Bitte sieh nach, ob die Änderung angekommen ist.");
        if (!await result)
            throw new UserException("Diese Kolonie gibt es nicht mehr.");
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
            server.colonies.IsFounded(colony),
            colony.slot,
            server.settings.waitForEveryone && server.colonies.IsMissing(colony)
        );
    }
}
