using System.Diagnostics;
using System.Net;
using Multiplayer.Common;
using RwmpClient;

string Option(string name, string fallback)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine($"RWMP-Client {MpVersion.Version}, Protokoll {MpVersion.Protocol}");

var log = new LogBuffer();
ServerLog.info = log.Add;
ServerLog.error = s => log.Add($"Fehler: {s}");

var worlds = new WorldStore(Option("--data", WorldStore.DefaultDataDir));
var relay = new Relay(worlds);
var quit = new ManualResetEventSlim();

if (!int.TryParse(Option("--ui-port", "30580"), out var uiPort))
{
    Console.Error.WriteLine("--ui-port muss eine Zahl sein.");
    return 1;
}

WebUi CreateUi() => new(relay, worlds, log, Option("--saves", WorldStore.DefaultSavesDir), uiPort, quit.Set);
var ui = CreateUi();

try
{
    ui.Start();
}
catch (HttpListenerException e)
{
    var running = await RunningClient.Find(ui.Url);
    if (running == null)
    {
        Console.Error.WriteLine($"{ui.Url} ist belegt ({e.Message}).");
        WaitForKey();
        return 1;
    }

    if (running.Version == MpVersion.Version)
    {
        // Just show it
        Console.WriteLine("Der Client läuft schon.");
        OpenBrowser(ui.Url);
        return 1;
    }

    // Showing the old one would look as if the new one had been started
    Console.WriteLine();
    Console.WriteLine("ACHTUNG: Es läuft noch ein anderer RWMP-Client, deshalb kann dieser nicht starten.");
    Console.WriteLine($"  Läuft gerade: {running.Version ?? "ältere Version (test10 oder älter)"}");
    Console.WriteLine($"  Neu:          {MpVersion.Version}");
    Console.WriteLine();
    Console.Write("Soll der laufende beendet werden? Alle Kolonien werden dabei gespeichert, verbundene Spieler getrennt. [j/n] ");

    if (Console.ReadLine()?.Trim().ToLowerInvariant() is not ("j" or "ja" or "y"))
        return 1;

    if (!await running.Quit(() => (ui = CreateUi()).Start()))
    {
        Console.Error.WriteLine("Der andere Client ließ sich nicht beenden. Bitte schließe sein Fenster und starte diesen noch einmal.");
        WaitForKey();
        return 1;
    }
}

// Store the colonies no matter how we're closed
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    quit.Set();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => relay.Stop();

log.Add($"Bedienung im Browser: {ui.Url}");

if (Option("--start", "") is { Length: > 0 } world)
{
    try
    {
        relay.Start(world);
    }
    catch (UserException e)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (!args.Contains("--no-browser"))
    OpenBrowser(ui.Url);

quit.Wait();
relay.Stop();

// Let the page receive its answer
Thread.Sleep(200);
ui.Stop();
return 0;

// Otherwise the window would close before anybody could read it
static void WaitForKey()
{
    if (Console.IsInputRedirected) return;
    Console.WriteLine("Zum Schließen eine Taste drücken.");
    Console.ReadKey(true);
}

static void OpenBrowser(string url)
{
    try
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
    catch (Exception)
    {
        Console.WriteLine($"Bitte im Browser öffnen: {url}");
    }
}
