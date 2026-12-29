using ReN4.Core.Model;

namespace ReN4.Web.Editing;

/// <summary>A key or a dial of one page. A dial is the knob with its screen and its touch, so a zone stands for its knob.</summary>
public readonly record struct Spot
{
    public Spot(int page, ControlRef control)
    {
        Page = page;
        Control = control.Kind == ControlKind.Zone ? new ControlRef(ControlKind.Knob, control.Id) : control;
    }

    public int Page { get; init; }

    public ControlRef Control { get; init; }

    public bool IsKey => Control.Kind == ControlKind.Key;

    /// <summary>For messages: «la tecla 1,3».</summary>
    public string Where => "la " + ShortWhere;

    public string ShortWhere => IsKey ? $"tecla {Control.Id}" : $"perilla {Control.Id}";
}

/// <summary>What is in a key or a dial: what gets dragged, copied and pasted.</summary>
public sealed record ControlContent(KeySpec? Key, KnobSpec? Knob, ZoneSpec? Zone)
{
    public bool IsKey => Key is not null;

    public string Name =>
        Key is { } key
            ? key.Title?.ReplaceLineEndings(" ") ?? (key.OnPress is { } press ? ActionKinds.LabelOf(press) : "Tecla sin texto")
            : Knob?.Title?.ReplaceLineEndings(" ") ?? ZoneSymbol.For(Knob)?.Name
              ?? (Knob?.OnPress ?? Zone?.OnTap ?? Knob?.OnRotateRight ?? Knob?.OnRotateLeft) switch
              {
                  { } action => ActionKinds.LabelOf(action),
                  _ => "Perilla sin texto",
              };
}
