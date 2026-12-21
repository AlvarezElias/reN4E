using ReN4.Core.Actions;

namespace ReN4.Core.Model;

/// <summary>Shared 112px paths leave room below the symbol for the knob title.</summary>
public sealed record ZoneSymbol(string Path, string Color, string Name)
{
    private static readonly ZoneSymbol Volume = new(
        "M22 32H36L54 17V65L36 50H22Z M66 30Q77 41 66 52 M76 20Q96 41 76 62", "#60DDF0", "Volumen");
    private static readonly ZoneSymbol Brightness = new(
        "M72 41A16 16 0 1 1 40 41A16 16 0 1 1 72 41 M56 10V16 M56 66V72 M25 41H31 M81 41H87 M34 19L39 24 M73 58L78 63 M34 63L39 58 M73 24L78 19", "#FFD166", "Brillo");
    private static readonly ZoneSymbol Pages = new(
        "M30 30L19 41L30 52 M82 30L93 41L82 52 M41 18H61L71 28V64H41Z M60 19V30H70 M50 41H62 M50 51H60", "#B7A4FF", "Página");

    public static ZoneSymbol? For(KnobSpec? knob)
    {
        if (knob is null || knob.Icon is not null || knob.States is { Count: > 0 }) return null;
        var left = Symbol(knob.OnRotateLeft);
        var right = Symbol(knob.OnRotateRight);
        if (knob.OnRotateLeft is not null && knob.OnRotateRight is not null && left != right) return null;
        return left ?? right;
    }

    private static ZoneSymbol? Symbol(ProfileAction? action) => action switch
    {
        AudioVolumeAction => Volume,
        ScreenBrightnessAction or DeviceBrightnessAction => Brightness,
        PageNextAction or PagePreviousAction or PageGotoAction => Pages,
        _ => null,
    };
}
