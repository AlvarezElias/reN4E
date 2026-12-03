using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ReN4.Core.Model;
using ReN4.Core.Storage;

namespace ReN4.Interchange.Tests;

/// <summary>A temporary folder that deletes itself.</summary>
internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ren4-interchange-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

internal static class Samples
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4];

    /// <summary>A valid profile with an icon, a safe action and a sensitive one.</summary>
    public static string ProfileText(string id, string name = "Demo", string extraAction = "") =>
        $$"""
        {
          "schemaVersion": 1,
          "id": "{{id}}",
          "name": "{{name}}",
          "pages": [
            { "id": "main", "keys": {
                "1,1": { "title": "Web", "icon": { "file": "assets/web.png" },
                         "onPress": { "type": "url.open", "url": "https://example.org" } },
                "1,2": { "title": "Atajo", "onPress": { "type": "hotkey", "keys": "cmd+shift+4" } }
                {{extraAction}}
            } }
          ]
        }
        """;

    public static void WriteProfile(string root, string id, string? json = null, bool withIcon = true)
    {
        var dir = System.IO.Path.Combine(root, id);
        Directory.CreateDirectory(Path.Combine(dir, "assets"));
        File.WriteAllText(Path.Combine(dir, "profile.json"), json ?? ProfileText(id));
        if (withIcon) File.WriteAllBytes(Path.Combine(dir, "assets", "web.png"), Png);
    }

    public static byte[] Manifest(int format, params string[] ids) =>
        Encoding.UTF8.GetBytes(
            $$"""{ "format": {{format}}, "createdAt": "2026-01-01T00:00:00Z", "appVersion": "0.0.0", "profiles": [{{string.Join(",", ids.Select(i => $$"""{ "id": "{{i}}", "name": "{{i}}" }"""))}}] }""");

    /// <summary>Builds a zip from entries; the callback may tweak each entry (for example its attributes).</summary>
    public static byte[] Zip(IEnumerable<(string Name, byte[] Content)> entries, Action<ZipArchiveEntry>? tweak = null,
        CompressionLevel level = CompressionLevel.Optimal)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = zip.CreateEntry(name, level);
                using (var s = entry.Open()) s.Write(content);
                tweak?.Invoke(entry);
            }
        }

        return ms.ToArray();
    }

    /// <summary>A valid single-profile package built by hand.</summary>
    public static List<(string, byte[])> ValidEntries(string id = "demo") =>
    [
        ("manifest.json", Manifest(1, id)),
        ($"profiles/{id}/profile.json", Encoding.UTF8.GetBytes(ProfileText(id))),
        ($"profiles/{id}/assets/web.png", Png),
    ];

    /// <summary>Rewrites the sizes in the central directory so a tiny zip claims to be huge.</summary>
    public static void PatchCentralDirectory(byte[] zip, Func<string, (uint Compressed, uint Uncompressed)?> sizes)
    {
        for (var i = 0; i < zip.Length - 46; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) != 0x02014B50) continue;
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(i + 28));
            var name = Encoding.UTF8.GetString(zip, i + 46, nameLength);
            if (sizes(name) is not { } s) continue;
            BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(i + 20), s.Compressed);
            BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(i + 24), s.Uncompressed);
        }
    }

    public static Profile Load(string root, string id) =>
        ReN4.Core.Json.ProfileJson.Deserialize(File.ReadAllText(System.IO.Path.Combine(root, id, "profile.json")))!;
}

/// <summary>Store that fails when an asset is written, to check that nothing half-written stays visible.</summary>
internal sealed class FailingStore(IProfileFileStore inner, Func<string, string, bool> shouldFail) : IProfileFileStore
{
    public Task<byte[]?> ReadAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
        inner.ReadAsync(profileId, relativePath, cancellationToken);

    public Task<bool> ExistsAsync(string profileId, string relativePath, CancellationToken cancellationToken = default) =>
        inner.ExistsAsync(profileId, relativePath, cancellationToken);

    public Task<IReadOnlyList<string>> ListProfilesAsync(CancellationToken cancellationToken = default) =>
        inner.ListProfilesAsync(cancellationToken);

    public Task WriteAtomicAsync(string profileId, string relativePath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default) =>
        shouldFail(profileId, relativePath)
            ? throw new IOException("Disco lleno (simulado).")
            : inner.WriteAtomicAsync(profileId, relativePath, content, cancellationToken);
}
