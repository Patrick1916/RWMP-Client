using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Multiplayer.Common;

namespace RwmpClient;

/// <summary>
/// The user interface, a page which is only served to this computer.
/// </summary>
public class WebUi
{
    private const string TokenHeader = "X-Rwmp-Token";
    private const int MaxBodyLength = 64 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpListener listener = new();
    private readonly Relay relay;
    private readonly WorldStore worlds;
    private readonly LogBuffer log;
    private readonly string savesDir;
    private readonly Action quit;

    // Other websites could send requests to us through the user's browser. They can't read this from our page.
    private readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public string Url { get; }

    public WebUi(Relay relay, WorldStore worlds, LogBuffer log, string savesDir, int port, Action quit)
    {
        this.relay = relay;
        this.worlds = worlds;
        this.log = log;
        this.savesDir = savesDir;
        this.quit = quit;
        Url = $"http://localhost:{port}/";
        listener.Prefixes.Add(Url);
    }

    public void Start()
    {
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception) when (!listener.IsListening)
                {
                    return;
                }

                _ = Task.Run(() => Handle(context));
            }
        });
    }

    public void Stop() => listener.Close();

    private async Task Handle(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["X-Frame-Options"] = "DENY";

            var route = $"{request.HttpMethod} {request.Url?.AbsolutePath}";

            // A foreign host name means that some other website resolves to this computer
            if (request.UserHostName != new Uri(Url).Authority)
            {
                response.StatusCode = 403;
            }
            else if (route == "GET /")
            {
                await Respond(response, "text/html; charset=utf-8", Page().Replace("{{token}}", token));
            }
            else if (request.Headers[TokenHeader] != token)
            {
                response.StatusCode = 403;
            }
            else
            {
                var body = await ReadBody(request);
                object? result = route switch
                {
                    "GET /api/state" => await State(),
                    "POST /api/create" => Do(() => worlds.Create(Text(body, "name").Trim(), Text(body, "save"), Text(body, "owner"))),
                    "POST /api/settings" => Do(() => worlds.SaveSettings(
                        Text(body, "world"), Number(body, "port"), Text(body, "password"), Number(body, "maxPlayers"), Flag(body, "debugMode"),
                        Flag(body, "waitForEveryone"))),
                    "POST /api/start" => Do(() => relay.Start(Text(body, "world"))),
                    "POST /api/assign" => await Do(relay.Assign(Number(body, "slot"), Text(body, "player"))),
                    "POST /api/remove" => await Do(relay.Remove(Number(body, "slot"))),
                    "POST /api/stop" => Do(relay.Stop),
                    "POST /api/quit" => Do(quit),
                    _ => null
                };

                if (result == null)
                    response.StatusCode = 404;
                else
                    await Respond(response, "application/json", JsonSerializer.Serialize(result, Json));
            }
        }
        catch (UserException e)
        {
            response.StatusCode = 400;
            await Respond(response, "application/json", JsonSerializer.Serialize(new { error = e.Message }, Json));
        }
        catch (Exception e)
        {
            log.Add($"Fehler: {e}");
            try
            {
                response.StatusCode = 500;
                await Respond(response, "application/json", JsonSerializer.Serialize(new { error = e.Message }, Json));
            }
            catch (Exception)
            {
                // The browser is already gone
            }
        }
        finally
        {
            try { response.Close(); }
            catch (Exception) { /* The browser is already gone */ }
        }
    }

    private static object Do(Action action)
    {
        action();
        return new { ok = true };
    }

    private static async Task<object> Do(Task task)
    {
        await task;
        return new { ok = true };
    }

    private async Task<object> State() => new
    {
        version = MpVersion.Version,
        protocol = MpVersion.Protocol,
        running = relay.Running,
        world = relay.World,
        port = relay.Port,
        worlds = worlds.List().Select(name =>
        {
            var settings = worlds.LoadSettings(name);
            return new
            {
                name,
                port = int.TryParse(settings.directAddress.Split(':').Last(), out var port) ? port : 0,
                settings.password,
                settings.maxPlayers,
                settings.debugMode,
                settings.waitForEveryone,
                owner = settings.colonyOwner
            };
        }),
        saves = Saves(),
        savesDir,
        addresses = LocalAddresses(),
        colonies = await relay.Status(),
        log = log.Lines
    };

    private object[] Saves() =>
        !Directory.Exists(savesDir)
            ? []
            : new DirectoryInfo(savesDir).GetFiles("*.zip")
                .Where(f => !f.Name.EndsWith(".tmp.zip"))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(50)
                .Select(object (f) => new
                {
                    name = Path.GetFileNameWithoutExtension(f.Name), path = f.FullName, changed = f.LastWriteTimeUtc
                })
                .ToArray();

    private static string[] LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(i => i.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address.ToString())
            .Distinct()
            .ToArray();

    private static string Page()
    {
        using var reader = new StreamReader(typeof(WebUi).Assembly.GetManifestResourceStream("index.html")!);
        return reader.ReadToEnd();
    }

    private static async Task Respond(HttpListenerResponse response, string type, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        response.ContentType = type;
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
    }

    private static async Task<JsonElement> ReadBody(HttpListenerRequest request)
    {
        if (!request.HasEntityBody) return default;
        if (request.ContentLength64 is < 0 or > MaxBodyLength)
            throw new UserException("Ungültige Anfrage.");

        try
        {
            using var document = await JsonDocument.ParseAsync(request.InputStream);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new UserException("Ungültige Anfrage.");
        }
    }

    private static string Text(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new UserException($"Die Angabe „{name}“ fehlt.");

    private static bool Flag(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var value) &&
        value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.ValueKind == JsonValueKind.True
            : throw new UserException($"Die Angabe „{name}“ muss ja oder nein sein.");

    private static int Number(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : throw new UserException($"Die Angabe „{name}“ muss eine ganze Zahl sein.");
}
