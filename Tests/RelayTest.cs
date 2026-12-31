using System.Diagnostics;
using System.IO.Compression;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;
using Multiplayer.Common.Util;

namespace RwmpClient.Tests;

[NonParallelizable]
public class RelayTest
{
    private const int OwnerFaction = 10;
    private const int Spectator = 11;
    private const int FriendFaction = ColonyManager.IdsPerSlot + 12;

    private string dir = null!;
    private WorldStore worlds = null!;
    private Relay relay = null!;
    private readonly List<FakeGame> games = [];
    private readonly List<string> errors = [];

    [SetUp]
    public void SetUp()
    {
        dir = Directory.CreateTempSubdirectory().FullName;
        worlds = new WorldStore(dir);
        relay = new Relay(worlds);
        errors.Clear();
        ServerLog.error = s => { lock (errors) errors.Add(s); };
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var game in games) game.Dispose();
        games.Clear();
        relay.Stop();
        Directory.Delete(dir, true);
    }

    private string MakeSave(bool separate = true, int protocol = MpVersion.Protocol)
    {
        var path = Path.Combine(dir, $"{Guid.NewGuid()}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        zip.AddEntry("world/000_save", new byte[] { 1 });
        zip.AddEntry("maps/000_0_save", new byte[] { 2 });
        zip.AddEntry("info", ReplayInfo.Write(new ReplayInfo
        {
            name = "Save", protocol = protocol, playerFaction = OwnerFaction, spectatorFaction = Spectator,
            multifaction = true, separateColonies = separate, asyncTime = true, sections = [new ReplaySection(0, 1000)]
        }));
        return path;
    }

    private void CreateAndStart(string password = "", bool debugMode = false, bool waitForEveryone = true)
    {
        worlds.Create("Welt", MakeSave(), "Patrick");
        worlds.SaveSettings("Welt", FreePort(), password, 4, debugMode, waitForEveryone);
        relay.Start("Welt");
    }

    private static int FreePort()
    {
        using var socket = new System.Net.Sockets.UdpClient(0);
        return ((System.Net.IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }

    private FakeGame Play(string username, string? password = null)
    {
        var game = new FakeGame(username, relay.Port, password);
        games.Add(game);
        WaitFor(() => game.Loaded != null || game.Disconnected, $"{username} joins");
        return game;
    }

    private void Leave(FakeGame game)
    {
        games.Remove(game);
        game.Dispose();
    }

    private static void WaitFor(Func<bool> condition, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(8)) Assert.Fail($"Timeout: {what}");
            Thread.Sleep(10);
        }
    }

    private static ClientColonySnapshotPacket SnapshotOf(FakeGame game, byte[] world, int map) => new()
    {
        tick = game.Loaded!.Clock, executedCmds = game.ReceivedCmds, savedGame = world, sessionData = [],
        mapData = new() { [map] = [5] }
    };

    private static ColonyState StateOf(int faction, string name) => new()
    {
        factionId = faction, factionName = name, settlements = [new ColonyWorldObject(1, 42, 0, "Heimat")], caravans = []
    };

    [Test]
    public async Task TwoPlayersKeepTheirOwnColonies()
    {
        CreateAndStart();

        // The friend is first, but the colony in the save belongs to Patrick
        var friend = Play("Freund");
        var patrick = Play("Patrick");

        Assert.That((patrick.Loaded!.Slot, patrick.Loaded.FactionId, patrick.Loaded.Fresh), Is.EqualTo((0, OwnerFaction, false)));
        Assert.That(patrick.Loaded.Maps, Is.EqualTo(new[] { 0 }));
        Assert.That((friend.Loaded!.Slot, friend.Loaded.FactionId, friend.Loaded.Fresh), Is.EqualTo((1, Spectator, true)));
        Assert.That(friend.Loaded.Maps, Is.Empty);

        // Founding a colony. Commands have to come back to their sender, and only there.
        friend.Do(c => c.Send(new ClientCommandPacket(CommandType.Sync, ScheduledCommand.Global, [1, 0, 0, 0])));
        friend.Do(c => c.Send(new ClientSetFactionPacket(friend.PlayerId, FriendFaction)));
        friend.Do(c => c.SendFragmented(new ClientColonyStatePacket(StateOf(FriendFaction, "Freunde")).Serialize()));
        WaitFor(() => friend.Received(CommandType.Sync).Count == 1, "own command returns");
        WaitFor(() => patrick.Received(CommandType.ColonyState).Count == 1, "Patrick sees the friend's colony");
        Assert.That(patrick.Received(CommandType.Sync), Is.Empty);

        // Both clocks run
        var (patrickClock, friendClock) = (patrick.TickUntil, friend.TickUntil);
        WaitFor(() => patrick.TickUntil > patrickClock + 30 && friend.TickUntil > friendClock + 30, "time passes");

        patrick.Do(c => c.Send(new ClientColonyNoticePacket("Überfall")));
        WaitFor(() => { lock (friend.Notifications) return friend.Notifications.Contains("MpColonyNotice:Patrick,Überfall"); }, "notice");

        var status = await relay.Status();
        Assert.That(status.Select(s => (s.Player, s.Online, s.Faction, s.Founded)), Is.EqualTo(new[]
            { ("Patrick", true, null, true), ("Freund", true, "Freunde", true) }));
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public void PlayersCanJoinAtTheSameTime()
    {
        CreateAndStart();
        games.AddRange(new[] { "Patrick", "Freund", "Dritter" }.Select(name => new FakeGame(name, relay.Port)));
        WaitFor(() => games.All(g => g.Loaded != null || g.Disconnected), "everybody joins");

        Assert.That(games.Select(g => g.Loaded?.FactionId), Is.EqualTo(new[] { OwnerFaction, Spectator, Spectator }));
        Assert.That(games.Select(g => g.Loaded!.Slot), Is.Unique);
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public void ProgressAndGiftsSurviveRestart()
    {
        CreateAndStart();
        var patrick = Play("Patrick");
        var friend = Play("Freund");

        friend.Do(c => c.Send(new ClientSetFactionPacket(friend.PlayerId, FriendFaction)));
        WaitFor(() => relay.Status().Result.Single(s => s.Player == "Freund").Founded, "faction");

        // Bigger than one network packet
        var world = new byte[300_000];
        new Random(1).NextBytes(world);
        friend.Do(c => c.SendFragmented(SnapshotOf(friend, world, ColonyManager.IdsPerSlot).Serialize()));
        WaitFor(() => relay.Status().Result.Single(s => s.Player == "Freund").PendingCommands == 0, "snapshot");
        Leave(friend);
        WaitFor(() => !relay.Status().Result.Single(s => s.Player == "Freund").Online, "leaving");

        // The friend is offline when the goods are sent, and the server restarts in between
        patrick.Do(c => c.SendFragmented(new ClientColonyTransferPacket
            { transferId = "1", targetFactionId = FriendFaction, data = [7, 7] }.Serialize()));
        WaitFor(() => relay.Status().Result.Single(s => s.Player == "Freund").PendingCommands == 1, "transfer");
        relay.Stop();
        WaitFor(() => patrick.Disconnected, "server closes");
        relay.Start("Welt");

        var again = Play("Freund");
        Assert.That((again.Loaded!.Slot, again.Loaded.FactionId, again.Loaded.Fresh), Is.EqualTo((1, FriendFaction, false)));
        Assert.That(again.Loaded.World, Is.EqualTo(world));
        Assert.That(again.Loaded.Maps, Is.EqualTo(new[] { ColonyManager.IdsPerSlot }));
        Assert.That(again.Loaded.Cmds.Count(c => c.type == CommandType.ColonyTransfer), Is.EqualTo(1));
        Assert.That(Directory.GetFiles(dir, "*.zip", SearchOption.AllDirectories).Any(f => f.Contains("Backups")), Is.True);
        Assert.That(errors, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DebugMenuDependsOnSetting(bool allowed)
    {
        CreateAndStart(debugMode: allowed);
        var patrick = Play("Patrick");
        Assert.That(patrick.Loaded!.DebugMode, Is.EqualTo(allowed));

        patrick.Do(c => c.Send(new ClientCommandPacket(CommandType.DebugTools, ScheduledCommand.Global, [1, 0, 0, 0])));
        patrick.Do(c => c.Send(new ClientCommandPacket(CommandType.Sync, ScheduledCommand.Global, [1, 0, 0, 0])));
        WaitFor(() => patrick.Received(CommandType.Sync).Count == 1, "commands arrived");
        Assert.That(patrick.Received(CommandType.DebugTools), Has.Count.EqualTo(allowed ? 1 : 0));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TimeStopsWhileSomebodyIsMissing(bool waitForEveryone)
    {
        CreateAndStart(waitForEveryone: waitForEveryone);
        var patrick = Play("Patrick");
        List<string> Pauses() => patrick.Received(CommandType.ColonyPause)
            .Select(c => new ByteReader(c.data).ReadString()).ToList();
        WaitFor(() => Pauses().Count == 1, "Patrick knows that nobody is missing");

        var friend = Play("Freund");
        friend.Do(c => c.Send(new ClientSetFactionPacket(friend.PlayerId, FriendFaction)));
        Thread.Sleep(300);
        friend.Dispose();
        if (waitForEveryone)
            WaitFor(() => Pauses().Last() == "Freund", "Patrick waits");
        else
            Thread.Sleep(300);
        Assert.That(Pauses().Last(), Is.EqualTo(waitForEveryone ? "Freund" : ""));

        Play("Freund");
        WaitFor(() => Pauses().Last() == "", "Patrick goes on");
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public async Task ColoniesCanBeReassignedAndRemoved()
    {
        CreateAndStart();
        var typo = Play("Patrik"); // Not the owner's name
        WaitFor(() => typo.Received(CommandType.ColonyPause).Count > 0 || relay.Status().Result.Any(s => s.Missing), "waiting");
        var status = await relay.Status();
        Assert.That(status.Select(s => (s.Player, s.Slot, s.Missing)), Is.EqualTo(new[] { ("Patrick", 0, true), ("Patrik", 1, true) }));

        await relay.Assign(0, "Patrik");
        WaitFor(() => typo.Disconnected, "has to join again");
        Assert.That(Play("Patrik").Loaded!.FactionId, Is.EqualTo(OwnerFaction));

        Assert.That((await relay.Status()).Select(s => (s.Player, s.Slot)), Is.EqualTo(new[] { ("Patrik", 0), ("Patrick", 1) }));
        await relay.Remove(1);

        // Still the same after a restart
        relay.Stop();
        relay.Start("Welt");
        Assert.That((await relay.Status()).Select(s => (s.Player, s.Slot)), Is.EqualTo(new[] { ("Patrik", 0) }));
        Assert.That(Play("Patrik").Loaded!.FactionId, Is.EqualTo(OwnerFaction));
        Assert.That(Directory.GetFiles(dir, "1_Patrick.dat", SearchOption.AllDirectories).Single(), Does.Contain("removed_colonies"));

        Assert.ThrowsAsync<UserException>(() => relay.Remove(1));
        Assert.ThrowsAsync<UserException>(() => relay.Assign(0, "a b"));
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public void VisitorsWatchAndCommandOnTheOwnersMap()
    {
        const int settlement = 100_000_001, map = 100_000_002;

        CreateAndStart();
        var patrick = Play("Patrick");
        var friend = Play("Freund");
        friend.Do(c => c.Send(new ClientSetFactionPacket(friend.PlayerId, FriendFaction)));
        friend.Do(c => c.SendFragmented(new ClientColonyStatePacket(StateOf(FriendFaction, "Freunde") with
        {
            settlements = [new ColonyWorldObject(settlement, 42, 0, "Heimat")]
        }).Serialize()));
        WaitFor(() => patrick.Received(CommandType.ColonyState).Count == 1, "Patrick sees the friend's colony");

        patrick.Do(c => c.Send(new ClientColonyWatchPacket(settlement, true)));
        WaitFor(() => { lock (friend.Watches) return friend.Watches.Contains(new(settlement, true)); }, "friend is watched");

        // Bigger than a single packet
        var data = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();
        friend.Do(c => c.SendFragmented(new ClientColonyViewPacket(settlement, ColonyViewKind.Map, data).Serialize()));
        WaitFor(() => { lock (patrick.Views) return patrick.Views.Count == 1; }, "map arrives");
        Assert.That(patrick.Views[0].data, Is.EqualTo(data));

        patrick.Do(c => c.Send(new ClientCommandPacket(CommandType.Sync, map, [1, 0, 0, 0])));
        WaitFor(() => friend.Received(CommandType.Sync).Count == 1, "order arrives");
        Assert.That(friend.Received(CommandType.Sync)[0].factionId, Is.EqualTo(OwnerFaction));
        Assert.That(patrick.Received(CommandType.Sync), Is.Empty);

        Leave(friend);
        WaitFor(() => { lock (patrick.Views) return patrick.Views.Last().kind == ColonyViewKind.OwnerLeft; }, "owner left");
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public void PasswordIsChecked()
    {
        CreateAndStart("geheim");
        Assert.That(Play("Patrick", "falsch").Loaded, Is.Null);
        Assert.That(Play("Patrick", "geheim").Loaded, Is.Not.Null);
    }

    [Test]
    public void UnusableSavesAreRefused()
    {
        var broken = Path.Combine(dir, "broken.zip");
        File.WriteAllText(broken, "no zip");

        Assert.Throws<UserException>(() => worlds.Create("Welt", broken, "Patrick"));
        Assert.Throws<UserException>(() => worlds.Create("Welt", Path.Combine(dir, "missing.zip"), "Patrick"));
        Assert.Throws<UserException>(() => worlds.Create("Welt", MakeSave(separate: false), "Patrick"));
        Assert.Throws<UserException>(() => worlds.Create("Welt", MakeSave(protocol: 57), "Patrick"));
        Assert.Throws<UserException>(() => worlds.Create("../Welt", MakeSave(), "Patrick"));
        Assert.Throws<UserException>(() => worlds.Create("Welt", MakeSave(), "Patrick S."));
        Assert.That(worlds.List(), Is.Empty);

        worlds.Create("Welt", MakeSave(), "Patrick");
        Assert.Throws<UserException>(() => worlds.Create("Welt", MakeSave(), "Patrick"));
        Assert.That(worlds.List(), Is.EqualTo(new[] { "Welt" }));
    }

    [Test]
    public async Task UiOnlyAnswersItsOwnPage()
    {
        var port = FreePort();
        var ui = new WebUi(relay, worlds, new LogBuffer(), dir, port, () => { });
        ui.Start();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(ui.Url) };
            var page = await http.GetStringAsync("/");
            var token = System.Text.RegularExpressions.Regex.Match(page, "const token = \"([0-9A-F]+)\"").Groups[1].Value;

            Assert.That((int)(await http.GetAsync("/api/state")).StatusCode, Is.EqualTo(403));

            var foreign = new HttpRequestMessage(HttpMethod.Get, "/") { Headers = { Host = "evil.example" } };
            Assert.That((await http.SendAsync(foreign)).IsSuccessStatusCode, Is.False);

            http.DefaultRequestHeaders.Add("X-Rwmp-Token", token);
            Assert.That(await http.GetStringAsync("/api/state"), Does.Contain("\"running\":false"));

            var start = await http.PostAsync("/api/start", new StringContent("{\"world\":\"fehlt\"}"));
            Assert.That((int)start.StatusCode, Is.EqualTo(400));
        }
        finally
        {
            ui.Stop();
        }
    }
}
