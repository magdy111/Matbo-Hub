using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MatboHub.Models;

namespace MatboHub.Services;

public static class CatalogClient
{
    private static readonly HttpClient Http = CreateClient();

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MatboHub-Windows/0.1");
        return client;
    }

    public static async Task<Catalog?> FetchAsync(string url, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        try
        {
            var json = await Http.GetStringAsync(url, token).ConfigureAwait(false);
            var catalog = JsonSerializer.Deserialize<Catalog>(json, Options);
            Log.Info($"Catalog read from {url} ({catalog?.Apps.Count ?? 0} apps)");
            return catalog;
        }
        catch (Exception ex)
        {
            Log.Warn($"Catalog fetch failed for {url}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
