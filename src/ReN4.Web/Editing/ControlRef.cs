using ReN4.Core.Model;

namespace ReN4.Web.Editing;

public enum ControlKind
{
    Key,
    Knob,
    Zone,

    /// <summary>The whole touch strip: only swipes live here.</summary>
    Strip,
}

/// <summary>One action a control can run, named like its JSON property.</summary>
public sealed record SlotInfo(string Name, string Label);

/// <summary>
/// A control of the N4E inside a page. Its <see cref="Path"/> is also how the runtime events name it
/// (<c>keys/1,2</c>, <c>knobs/3</c>, <c>strip/zones/4</c>, <c>strip</c>).
/// </summary>
public readonly record struct ControlRef(ControlKind Kind, string Id)
{
    public static ControlRef Key(int row, int column) => new(ControlKind.Key, $"{row},{column}");

    public static ControlRef Knob(int number) => new(ControlKind.Knob, number.ToString());

    public static ControlRef Zone(int number) => new(ControlKind.Zone, number.ToString());

    public static ControlRef Strip { get; } = new(ControlKind.Strip, "");

    public string Path => Kind switch
    {
        ControlKind.Key => "keys/" + Id,
        ControlKind.Knob => "knobs/" + Id,
        ControlKind.Zone => "strip/zones/" + Id,
        _ => "strip",
    };

    public string Label => Kind switch
    {
        ControlKind.Key => $"Tecla {Id}",
        ControlKind.Knob => $"Perilla {Id}",
        ControlKind.Zone => $"Zona {Id}",
        _ => "Franja táctil",
    };

    /// <summary>Where the control is, in words.</summary>
    public string Place => Kind switch
    {
        ControlKind.Key when Id.Split(',') is [var row, var column] => $"Fila {row}, tecla {column}",
        ControlKind.Knob or ControlKind.Zone => $"Perilla {Id} y su pantalla",
        ControlKind.Strip => "Deslizar el dedo por la pantalla táctil",
        _ => Label,
    };

    public IReadOnlyList<SlotInfo> Slots => Kind switch
    {
        ControlKind.Key => KeySlots,
        ControlKind.Knob => KnobSlots,
        ControlKind.Zone => ZoneSlots,
        _ => StripSlots,
    };

    private static readonly SlotInfo[] KeySlots =
    [
        new("onPress", "Al presionar"),
        new("onLongPress", "Al mantener presionada"),
        new("onRelease", "Al soltar"),
    ];

    private static readonly SlotInfo[] KnobSlots =
    [
        new("onRotateLeft", "Al girar a la izquierda"),
        new("onRotateRight", "Al girar a la derecha"),
        new("onPress", "Al presionar"),
    ];

    private static readonly SlotInfo[] ZoneSlots = [new("onTap", "Al tocar")];

    private static readonly SlotInfo[] StripSlots =
    [
        new("onSwipeLeft", "Al deslizar a la izquierda"),
        new("onSwipeRight", "Al deslizar a la derecha"),
    ];

    public static string SlotLabel(string slot) => slot switch
    {
        "onPress" => "Al presionar",
        "onLongPress" => "Al mantener presionada",
        "onRelease" => "Al soltar",
        "onRotateLeft" => "Al girar a la izquierda",
        "onRotateRight" => "Al girar a la derecha",
        "onTap" => "Al tocar",
        "onSwipeLeft" => "Al deslizar a la izquierda",
        "onSwipeRight" => "Al deslizar a la derecha",
        _ => slot,
    };

    /// <summary>Parses the runtime's control names: <c>keys/1,2</c>, <c>knobs/3</c>, <c>strip/zones/4</c>, <c>strip</c>.</summary>
    public static bool TryParse(string? path, out ControlRef control)
    {
        control = default;
        if (string.IsNullOrEmpty(path)) return false;
        if (path == "strip")
        {
            control = Strip;
            return true;
        }

        if (path.StartsWith("keys/", StringComparison.Ordinal) && IsKeyCoordinate(path[5..]))
        {
            control = new ControlRef(ControlKind.Key, path[5..]);
            return true;
        }

        if (path.StartsWith("knobs/", StringComparison.Ordinal) && IsNumber(path[6..]))
        {
            control = new ControlRef(ControlKind.Knob, path[6..]);
            return true;
        }

        if (path.StartsWith("strip/zones/", StringComparison.Ordinal) && IsNumber(path[12..]))
        {
            control = new ControlRef(ControlKind.Zone, path[12..]);
            return true;
        }

        return false;
    }

    private static bool IsNumber(string text) => text.Length is > 0 and < 4 && text.All(char.IsAsciiDigit);

    private static bool IsKeyCoordinate(string text)
    {
        var parts = text.Split(',');
        return parts.Length == 2 && parts.All(IsNumber);
    }

    /// <summary>The keys of the N4E in reading order.</summary>
    public static IEnumerable<ControlRef> AllKeys(PanelLayout? layout = null)
    {
        layout ??= PanelLayout.N4;
        for (var row = 1; row <= layout.Rows; row++)
        {
            for (var column = 1; column <= layout.Columns; column++)
            {
                yield return Key(row, column);
            }
        }
    }
}
