using System.Diagnostics;
using System.Net;
using Multiplayer.Common;
using RwmpClient;

string Option(string name, string fallback)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
}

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

var ui = new WebUi(relay, worlds, log, Option("--saves", WorldStore.DefaultSavesDir), uiPort, quit.Set);

try
{
    ui.Start();
}
catch (HttpListenerException e)
{
    // Most likely it's already running, so just show it
    Console.Error.WriteLine($"{ui.Url} ist belegt ({e.Message}).");
    OpenBrowser(ui.Url);
    return 1;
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
