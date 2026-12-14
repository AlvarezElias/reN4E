namespace ReN4.Interchange.StreamDock;

/// <summary>
/// Reads <c>config/StreamDockConfig.plist</c>. Despite the extension it is INI-like text with one section per device:
/// <c>[...DeviceConfig]</c>, <c>DeviceUUID=&lt;type&gt;</c> and <c>sdProfileName=&lt;folder.sdProfile&gt;</c>.
/// Serial numbers are never read into anything.
/// </summary>
internal static class StreamDockConfig
{
    private const long MaxBytes = 1024 * 1024;

    /// <summary>Source ids of the profiles StreamDock has assigned to a device of the N4 family. Empty when unknown.</summary>
    public static IReadOnlySet<string> AssignedToN4(string? dataPath)
    {
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        if (dataPath is null) return assigned;

        try
        {
            var file = Path.Combine(dataPath, "config", "StreamDockConfig.plist");
            if (!File.Exists(file) || StreamDockFiles.HasLinkBelow(dataPath, file)) return assigned;
            if (StreamDockFiles.ReadRegular(file, MaxBytes).Data is not { } data) return assigned;

            string? deviceType = null;
            string? profile = null;
            void Flush()
            {
                if (profile is { Length: > 0 } && StreamDockMapping.IsN4Family(deviceType)) assigned.Add(Strip(profile));
                deviceType = profile = null;
            }

            foreach (var raw in System.Text.Encoding.UTF8.GetString(data).Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    Flush();
                    continue;
                }

                var equals = line.IndexOf('=');
                if (equals <= 0) continue;

                var key = line[..equals].Trim();
                var value = line[(equals + 1)..].Trim();
                if (key.Equals("DeviceUUID", StringComparison.Ordinal)) deviceType = value;
                else if (key.Equals("sdProfileName", StringComparison.Ordinal)) profile = value;
            }

            Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to tell which profile is assigned is not an error.
        }

        return assigned;
    }

    private static string Strip(string name)
    {
        name = name.Trim().Trim('"');
        return name.EndsWith(StreamDockFiles.ProfileExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^StreamDockFiles.ProfileExtension.Length]
            : name;
    }
}
