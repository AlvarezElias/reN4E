using System.Text.Json.Nodes;
using ReN4.Core.Json;

namespace ReN4.Interchange.StreamDock;

/// <summary>An action a plugin declares in its <c>manifest.json</c>, with the folder its relative image paths hang from.</summary>
internal sealed record PluginAction(string PluginDir, JsonObject Action)
{
    /// <summary>The default image of the action: <c>States[state].Image</c>, or the first state's.</summary>
    public string? DefaultImage(int state)
    {
        if (Action["States"] is not JsonArray { Count: > 0 } states) return null;
        var chosen = states[Math.Clamp(state, 0, states.Count - 1)] as JsonObject;
        var image = J.Str(chosen?["Image"]);
        if (string.IsNullOrWhiteSpace(image) && states[0] is JsonObject first) image = J.Str(first["Image"]);
        return string.IsNullOrWhiteSpace(image) ? null : image.Trim();
    }
}

/// <summary>
/// The plugins (<c>*.sdPlugin</c>) of StreamDock.app and of the data folder, indexed by the action UUIDs they declare.
/// Built on first use and only reads: manifests only, never code.
/// </summary>
internal sealed class StreamDockPlugins
{
    private readonly string?[] _roots;
    private readonly Lazy<Dictionary<string, List<PluginAction>>> _index;

    public StreamDockPlugins(string? appResourcesPath, string? dataPath)
    {
        _roots =
        [
            appResourcesPath is null ? null : Path.Combine(appResourcesPath, "plugins"),
            dataPath is null ? null : Path.Combine(dataPath, "plugins"),
        ];
        _index = new Lazy<Dictionary<string, List<PluginAction>>>(Build);
    }

    /// <summary>False when neither plugin folder exists (StreamDock.app is not installed, say).</summary>
    public bool HasAny => _index.Value.Count > 0;

    public IReadOnlyList<PluginAction> Find(string uuid) =>
        _index.Value.TryGetValue(uuid, out var found) ? found : [];

    private Dictionary<string, List<PluginAction>> Build()
    {
        var index = new Dictionary<string, List<PluginAction>>(StringComparer.Ordinal);
        foreach (var root in _roots.OfType<string>())
        {
            try
            {
                if (!Directory.Exists(root) || StreamDockFiles.IsLink(root)) continue;

                foreach (var dir in Directory.EnumerateDirectories(root, "*.sdPlugin").Order(StringComparer.Ordinal))
                {
                    if (StreamDockFiles.IsLink(dir) || StreamDockFiles.ReadManifest(dir, out var manifest) is not null) continue;
                    if (manifest!["Actions"] is not JsonArray actions) continue;

                    foreach (var action in actions.OfType<JsonObject>())
                    {
                        if (J.Str(action["UUID"]) is not { Length: > 0 } uuid) continue;
                        if (!index.TryGetValue(uuid, out var list)) index[uuid] = list = [];
                        list.Add(new PluginAction(dir, action));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // An unreadable plugin folder only means its images are not found.
            }
        }

        return index;
    }
}
