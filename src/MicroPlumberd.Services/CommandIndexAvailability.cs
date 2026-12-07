using System.Net.Http.Json;
using System.Text.Json;

namespace MicroPlumberd.Services;

/// <summary>Checks the public node information endpoint before trying a category index subscription.</summary>
internal static class CommandIndexAvailability
{
    private static readonly HttpClient Http = new();
    private static readonly Version MinimumVersion = new(25, 1);

    /// <summary>Refuses versions where an index filter would silently act as an ordinary stream prefix.</summary>
    public static async Task RequireSupportedVersionAsync(Uri node, CancellationToken token)
    {
        // GET /info allows anonymous access even on secured EventStoreDB and KurrentDB nodes.
        var info = await Http.GetFromJsonAsync<JsonElement>(new UriBuilder(node.Scheme, node.Host, node.Port, "info").Uri, token);
        var text = (info.TryGetProperty("dbVersion", out var current) ? current : info.GetProperty("esVersion")).GetString();
        var components = text?.Split('.');
        if (components is not { Length: >= 2 } || !int.TryParse(components[0], out var major)
            || !int.TryParse(components[1], out var minor))
            throw new InvalidOperationException("GET /info did not report a recognizable store version.");

        if (new Version(major, minor) < MinimumVersion)
            throw new InvalidOperationException($"GET /info reports store version {text}.");
    }
}
