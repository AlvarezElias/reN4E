namespace ReN4.Interchange.StreamDock;

/// <summary>
/// Reads <c>config/StreamDockConfig.plist</c>. Despite the extension it is INI-like text with one section per device:
/// <c>[...DeviceConfig]</c>, <c>DeviceUUID=&lt;type&gt;</c> and <c>sdProfileName=&lt;folder.sdProfile&gt;</c>.
/// Serial numbers are never read into anything.
/// </summary>
internal static class StreamDockConfig
{
    private const long MaxBytes = 1024 * 1024;

    /// <summary>What the plist says.</summary>
    /// <param name="ConnectedTypes">
    /// <c>DeviceUUID</c> of every device the user has connected to StreamDock (normalized, see <see cref="Key"/>);
    /// null when the plist is missing or unreadable or lists none.
    /// </param>
    /// <param name="Assigned">Source ids of the profiles assigned to a device of the N4 family.</param>
    public sealed record Info(IReadOnlySet<string>? ConnectedTypes, IReadOnlySet<string> Assigned)
    {
        /// <summary>Without a plist, the user is assumed to have an N4E.</summary>
        public bool IsConnected(string? deviceType) => ConnectedTypes?.Contains(Key(deviceType)) ?? Key(deviceType) == Key("MBox-N4E");
    }

    /// <summary>
    /// Device types compared trimmed and ignoring case, and <c>MBox-N4</c> counts as <c>MBox-N4E</c>: the root of a
    /// profile says <c>MBox-N4E</c> but its pages say <c>MBox-N4</c>.
    /// </summary>
    public static string Key(string? deviceType)
    {
        var key = (deviceType ?? "").Trim().ToLowerInvariant();
        return key == "mbox-n4" ? "mbox-n4e" : key;
    }

    public static Info Read(string? dataPath)
    {
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        var connected = new HashSet<string>(StringComparer.Ordinal);
        if (dataPath is null) return new Info(null, assigned);

        try
        {
            var file = Path.Combine(dataPath, "config", "StreamDockConfig.plist");
            if (!File.Exists(file) || StreamDockFiles.HasLinkBelow(dataPath, file)) return new Info(null, assigned);
            if (StreamDockFiles.ReadRegular(file, MaxBytes).Data is not { } data) return new Info(null, assigned);

            string? section = null;
            string? deviceType = null;
            string? profile = null;
            void Flush()
            {
                if (section is not null && section.EndsWith("DeviceConfig", StringComparison.OrdinalIgnoreCase) && deviceType is { Length: > 0 })
                {
                    connected.Add(Key(deviceType));
                }

                if (profile is { Length: > 0 } && StreamDockMapping.IsN4Family(deviceType)) assigned.Add(Strip(profile));
                section = deviceType = profile = null;
            }

            foreach (var raw in System.Text.Encoding.UTF8.GetString(data).Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    Flush();
                    section = line[1..^1];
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
        catch (IOException)
        {
            // Not being able to tell which devices are connected is not an error.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return new Info(connected.Count == 0 ? null : connected, assigned);
    }

    private static string Strip(string name)
    {
        name = name.Trim().Trim('"');
        return name.EndsWith(StreamDockFiles.ProfileExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^StreamDockFiles.ProfileExtension.Length]
            : name;
    }
}
