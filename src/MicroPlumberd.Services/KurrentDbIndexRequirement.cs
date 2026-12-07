using System.Net.Http.Json;
using System.Text.Json;

namespace MicroPlumberd.Services;

/// <summary>
/// The command handler reads its commands from KurrentDB's secondary (category) index, which exists from KurrentDB 25.1. An older
/// store answers an index read with nothing and no error (results row A13), so the server's version is read from the documented
/// <c>GET /info</c> before subscribing (feature-003 design.md I3).
/// </summary>
internal static class KurrentDbIndexRequirement
{
    public const string Sentence = "Command handling requires KurrentDB 25.1 or later with KurrentDB:SecondaryIndexing:Enabled enabled.";
    private static readonly Version Minimum = new(25, 1);

    /// <summary>Throws <see cref="InvalidOperationException"/> with <see cref="Sentence"/> when the node is older than 25.1.</summary>
    public static async Task EnsureAsync(Uri node, CancellationToken token)
    {
        var version = await ReadVersionAsync(node, token);
        if (version < Minimum)
            throw new InvalidOperationException($"{Sentence} The store reports version {version}.");
    }

    /// <summary>The refusal for a 25.1+ store whose index is switched off (the index read fails with NotFound, results row A8).</summary>
    public static InvalidOperationException IndexingDisabled(Exception inner) => new(Sentence, inner);

    private static async Task<Version> ReadVersionAsync(Uri node, CancellationToken token)
    {
        using var http = new HttpClient();   // GET /info is anonymous; normal TLS verification (design.md I3)
        try
        {
            var info = await http.GetFromJsonAsync<JsonElement>(new Uri(node, "info"), token);
            var text = (info.TryGetProperty("dbVersion", out var db) ? db : info.GetProperty("esVersion")).GetString()!;
            var parts = text.Split('.');
            return new Version(int.Parse(parts[0]), int.Parse(parts[1]));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            throw new InvalidOperationException($"{Sentence} Its version could not be verified through GET /info: {ex.Message}", ex);
        }
    }
}
