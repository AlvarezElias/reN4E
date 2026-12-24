using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ReN4.Web.Services;

/// <summary>
/// Ctrl/Cmd+S, Ctrl/Cmd+Z, Ctrl/Cmd+Shift+Z and Escape need a document-wide listener that can cancel the browser's own
/// action (saving the page). That cannot be done from Razor, so a small module (wwwroot/js/shortcuts.js) reports
/// the key combinations back here.
/// </summary>
public sealed class ShortcutService(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;
    private DotNetObjectReference<ShortcutService>? _self;

    public event Func<Task>? SaveRequested;

    public event Action? UndoRequested;

    public event Action? RedoRequested;

    /// <summary>Escape: leave the part being edited.</summary>
    public event Action? BackRequested;

    public async Task StartAsync()
    {
        if (_module is not null) return;
        try
        {
            _module = await js.InvokeAsync<IJSObjectReference>("import", "./js/shortcuts.js");
            _self = DotNetObjectReference.Create(this);
            await _module.InvokeVoidAsync("register", _self);
        }
        catch (JSException)
        {
            // Without the module the editor still works; only the keyboard shortcuts are lost.
            _module = null;
        }
    }

    public async Task RevealAsync(ElementReference target, bool narrowOnly = false)
    {
        try
        {
            if (_module is not null) await _module.InvokeVoidAsync("reveal", target, narrowOnly);
            else if (!narrowOnly) await target.FocusAsync();
        }
        catch (JSException)
        {
            // The user may already have switched panels.
        }
    }

    /// <summary>Focuses the element of <paramref name="root"/> for the first selector that has one.</summary>
    public async Task FocusInAsync(ElementReference root, params string[] selectors)
    {
        try
        {
            if (_module is not null) await _module.InvokeVoidAsync("focusIn", root, selectors);
        }
        catch (JSException)
        {
            // The user may already have switched panels.
        }
    }

    [JSInvokable]
    public async Task OnShortcut(string name)
    {
        switch (name)
        {
            case "save" when SaveRequested is { } save:
                await save();
                break;
            case "undo":
                UndoRequested?.Invoke();
                break;
            case "back":
                BackRequested?.Invoke();
                break;
            case "redo":
                RedoRequested?.Invoke();
                break;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("unregister");
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }

        _self?.Dispose();
    }
}
