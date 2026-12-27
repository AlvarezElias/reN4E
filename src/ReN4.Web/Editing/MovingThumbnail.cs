namespace ReN4.Web.Editing;

/// <summary>Thumbnails of animations stay still; only the one the user pointed at or focused last moves.</summary>
public sealed class MovingThumbnail
{
    private string? _focused;

    public string? Current { get; private set; }

    public void Point(string key) => Current = key;

    public void Leave(string key)
    {
        if (Current == key) Current = _focused;
    }

    public void Focus(string key) => _focused = Current = key;

    public void Blur(string key)
    {
        if (_focused == key) _focused = null;
        if (Current == key) Current = null;
    }
}
