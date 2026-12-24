namespace ReN4.Web.Editing;

/// <summary>
/// Keeps the page of the editor and the page of the device together. It never takes the user away from what they are
/// editing: then it only remembers where the device went, so the editor can offer to go there.
/// </summary>
public sealed class PageFollower(TimeProvider? clock = null)
{
    /// <summary>How long the pages the device passes through are ignored while it goes where the editor asked.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private string? _seen;
    private string? _asked;
    private DateTimeOffset _askedUntil;

    public bool Enabled { get; set; } = true;

    /// <summary>The page the device moved to while something was being edited.</summary>
    public string? Waiting { get; private set; }

    /// <param name="devicePage">The page the device shows, or null when it shows another profile or is not connected.</param>
    /// <param name="busy">Something is being edited or dragged.</param>
    public void Observe(EditorState state, string? devicePage, bool busy)
    {
        if (_asked is not null)
        {
            if (devicePage != _asked && _clock.GetUtcNow() < _askedUntil) return;
            _asked = null;
        }

        if (state.CurrentPage?.Id == Waiting) Waiting = null;
        if (devicePage == _seen) return;
        _seen = devicePage;
        Waiting = null;
        if (!Enabled || devicePage is null || state.CurrentPage?.Id == devicePage || state.PageIndexOf(devicePage) < 0) return;
        if (busy) Waiting = devicePage;
        else state.SelectPage(state.PageIndexOf(devicePage));
    }

    /// <summary>The editor asked the device for this page. The last request wins over the pages in between.</summary>
    public void Asked(string page)
    {
        Waiting = null;
        _asked = page;
        _askedUntil = _clock.GetUtcNow() + Patience;
    }

    public void AskFailed() => _asked = null;

    public void Dismiss() => Waiting = null;
}
