using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RwmpClient;

/// <summary>
/// Another client which already uses the port of the user interface. Its version is null if it's too old to tell.
/// </summary>
public class RunningClient
{
    private readonly HttpClient http;
    public string? Version { get; private init; }

    private RunningClient(HttpClient http) => this.http = http;

    /// Null if the port is used by something else
    public static async Task<RunningClient?> Find(string url)
    {
        var http = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            var page = await http.GetStringAsync("");
            if (!page.Contains("RWMP-Client") || Regex.Match(page, "\"([0-9A-F]{32})\"") is not { Success: true } token)
                return null;

            http.DefaultRequestHeaders.Add("X-Rwmp-Token", token.Groups[1].Value);
            var state = await http.GetFromJsonAsync<JsonElement>("api/state");
            return new RunningClient(http)
            {
                Version = state.TryGetProperty("version", out var version) ? version.GetString() : null
            };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    /// Tries to start until the other one is gone, storing the colonies can take a moment
    public async Task<bool> Quit(Action start)
    {
        try
        {
            (await http.PostAsync("api/quit", new StringContent("{}", Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return false;
        }

        for (int i = 0; i < 60; i++)
        {
            await Task.Delay(500);
            try
            {
                start();
                return true;
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
            {
                // Still there
            }
        }

        return false;
    }
}
