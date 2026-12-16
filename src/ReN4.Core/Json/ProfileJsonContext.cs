using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ReN4.Core.Actions;
using ReN4.Core.Model;

namespace ReN4.Core.Json;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    Converters = [typeof(ProfileActionConverter), typeof(BackgroundConverter)])]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(ProfileAction))]
[JsonSerializable(typeof(AppOpenAction))]
[JsonSerializable(typeof(UrlOpenAction))]
[JsonSerializable(typeof(FileOpenAction))]
[JsonSerializable(typeof(ProcessRunAction))]
[JsonSerializable(typeof(TerminalRunAction))]
[JsonSerializable(typeof(HotkeyAction))]
[JsonSerializable(typeof(TextTypeAction))]
[JsonSerializable(typeof(MediaAction))]
[JsonSerializable(typeof(AudioVolumeAction))]
[JsonSerializable(typeof(AudioMuteAction))]
[JsonSerializable(typeof(DeviceBrightnessAction))]
[JsonSerializable(typeof(ScreenBrightnessAction))]
[JsonSerializable(typeof(PageGotoAction))]
[JsonSerializable(typeof(PageNextAction))]
[JsonSerializable(typeof(PagePreviousAction))]
[JsonSerializable(typeof(ProfileSwitchAction))]
[JsonSerializable(typeof(ProfileNextAction))]
[JsonSerializable(typeof(ProfilePreviousAction))]
[JsonSerializable(typeof(SequenceAction))]
[JsonSerializable(typeof(DelayAction))]
[JsonSerializable(typeof(ShortcutRunAction))]
[JsonSerializable(typeof(AppleScriptAction))]
internal sealed partial class ProfileJsonContext : JsonSerializerContext;

/// <summary>
/// Reads the <c>type</c> discriminator and dispatches to the concrete action; anything else becomes
/// <see cref="UnknownAction"/> keeping the original JSON. Uses the source-generated metadata only.
/// </summary>
internal sealed class ProfileActionConverter : JsonConverter<ProfileAction>
{
    public override ProfileAction? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var element = JsonElement.ParseValue(ref reader);
        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty("type", out var typeProp)
            && typeProp.ValueKind == JsonValueKind.String
            && ActionTypes.Known.TryGetValue(typeProp.GetString()!, out var concrete))
        {
            return (ProfileAction?)element.Deserialize(options.GetTypeInfo(concrete));
        }

        return new UnknownAction(element.Clone());
    }

    public override void Write(Utf8JsonWriter writer, ProfileAction value, JsonSerializerOptions options)
    {
        if (value is UnknownAction unknown)
        {
            unknown.Raw.WriteTo(writer);
            return;
        }

        JsonSerializer.Serialize(writer, value, options.GetTypeInfo(value.GetType()));
    }
}

/// <summary>A background is either "#RRGGBB" or an object <c>{ "from": ..., "to": ... }</c>.</summary>
internal sealed class BackgroundConverter : JsonConverter<BackgroundSpec>
{
    public override BackgroundSpec? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return new BackgroundSpec { Color = reader.GetString() };
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("El fondo debe ser un color o un degradado.");
        }

        string? from = null, to = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString();
            reader.Read();
            if (name == "from" && reader.TokenType == JsonTokenType.String) from = reader.GetString();
            else if (name == "to" && reader.TokenType == JsonTokenType.String) to = reader.GetString();
            else reader.Skip();
        }

        return new BackgroundSpec { From = from, To = to };
    }

    public override void Write(Utf8JsonWriter writer, BackgroundSpec value, JsonSerializerOptions options)
    {
        if (value.Color is not null)
        {
            writer.WriteStringValue(value.Color);
            return;
        }

        writer.WriteStartObject();
        if (value.From is not null) writer.WriteString("from", value.From);
        if (value.To is not null) writer.WriteString("to", value.To);
        writer.WriteEndObject();
    }
}
