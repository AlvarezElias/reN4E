using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Storage;

namespace ReN4.Core.Tests;

public sealed class ReadableJsonTests : IDisposable
{
    private const string Text = "Página ñandú 🎛️";
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static string Json() =>
        TestSupport.ProfileJson($$"""  "name": "{{Text}}", "keys": { "1,1": { "title": "Año <b> & más", "onPress": { "type": "text.type", "text": "ñ" } } } """);

    [Fact]
    public void Serialize_writes_accents_and_emoji_as_they_are()
    {
        var text = ProfileJson.Serialize(TestSupport.Parse(Json()));
        Assert.Contains(Text, text);
        Assert.Contains("Año", text);
        Assert.DoesNotContain("\\u", text);
    }

    [Fact]
    public void Serialize_keeps_html_characters_literal_inside_strings()
    {
        var text = ProfileJson.Serialize(TestSupport.Parse(Json()));
        Assert.Contains("Año <b> & más", text);
    }

    [Fact]
    public void Round_trip_is_unchanged()
    {
        var first = TestSupport.Parse(Json());
        var again = TestSupport.Parse(ProfileJson.Serialize(first));
        Assert.True(TestSupport.SameJson(ProfileJson.Serialize(first), ProfileJson.Serialize(again)));
        Assert.Equal(Text, again.Pages[0].Name);
    }

    [Fact]
    public void File_bytes_are_utf8_without_bom_and_read_back()
    {
        var bytes = ProfileJson.ToFileBytes(TestSupport.Parse(Json()));
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Contains(Text, System.Text.Encoding.UTF8.GetString(bytes));
        Assert.True(ProfileJson.TryParseNode(bytes, out var node, out _));
        Assert.NotNull(ProfileJson.Deserialize(node!));
    }

    [Fact]
    public async Task Saved_profile_file_contains_the_literal_text_and_loads_again()
    {
        var store = new ProfileStore(new DiskProfileFileStore(_folder.Path));
        var saved = await store.SaveAsync(TestSupport.Parse(Json()), expectedRevision: null);
        Assert.Equal(SaveStatus.Saved, saved.Status);

        var onDisk = File.ReadAllText(Path.Combine(_folder.Path, "demo", "profile.json"));
        Assert.Contains(Text, onDisk);
        Assert.DoesNotContain("\\u00", onDisk);

        var loaded = await store.LoadAsync("demo");
        Assert.Equal(Text, loaded.Profile!.Pages[0].Name);
    }

    [Fact]
    public void RestoreEmoji_only_joins_real_surrogate_pairs()
    {
        Assert.Equal("a🎛b", ReadableJson.RestoreEmoji("a\\uD83C\\uDF9Bb"));
        // An escaped backslash followed by text that looks like an escape stays as it is.
        Assert.Equal("\"\\\\uD83C\\\\uDF9B\"", ReadableJson.RestoreEmoji("\"\\\\uD83C\\\\uDF9B\""));
        // A lone surrogate is not a pair and stays escaped; so does a newline escape.
        Assert.Equal("\\uD83C x\\n", ReadableJson.RestoreEmoji("\\uD83C x\\n"));
    }

    [Fact]
    public void RestoreEmoji_works_on_utf8_bytes()
    {
        var result = ReadableJson.RestoreEmoji("{\"a\":\"\\uD83C\\uDF9B\"}"u8);
        Assert.Equal("{\"a\":\"🎛\"}", System.Text.Encoding.UTF8.GetString(result));
    }

    [Fact]
    public void Unknown_actions_keep_their_text_too()
    {
        var json = TestSupport.ProfileJson("""  "keys": { "1,1": { "onPress": { "type": "obs.escena", "nombre": "Cámara 🎥" } } } """);
        Assert.Contains("Cámara 🎥", ProfileJson.Serialize(TestSupport.Parse(json)));
    }
}
