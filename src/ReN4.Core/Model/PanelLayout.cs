namespace ReN4.Core.Model;

/// <summary>Physical size of the panel; used to validate coordinates.</summary>
public sealed record PanelLayout(int Rows, int Columns, int Knobs, int Zones)
{
    /// <summary>MiraBox N4: 2x5 keys, 4 knobs and 4 touch zones.</summary>
    public static PanelLayout N4 { get; } = new(2, 5, 4, 4);
}

public static class ProfileSchema
{
    public const int CurrentVersion = 1;
    public const string FileName = "profile.json";
}
