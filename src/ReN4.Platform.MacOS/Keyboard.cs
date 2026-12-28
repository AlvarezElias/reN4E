using System.Runtime.InteropServices;
using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

/// <summary>Posts keyboard events to the system. Tests replace it so no key is ever sent.</summary>
public interface IKeyEventPoster
{
    /// <summary>Posts a key press or release carrying these <c>CGEventFlags</c>.</summary>
    void PostKey(ushort keyCode, bool down, ulong flags);

    /// <summary>Posts a press or release that types <paramref name="text"/> (at most 20 UTF-16 units).</summary>
    void PostUnicode(string text, bool down);
}

public interface IKeyboard
{
    /// <summary>Presses a shortcut such as <c>cmd+shift+4</c>.</summary>
    PlatformResult SendShortcut(string shortcut);

    PlatformResult SendShortcut(KeyShortcut shortcut);

    /// <summary>Types text, including emoji and accents, as if it were typed.</summary>
    PlatformResult TypeText(string text);
}

/// <summary>Sends shortcuts and text through Quartz events. Needs the Accessibility permission.</summary>
public sealed class Keyboard : IKeyboard
{
    public const int MaxTextLength = 10_000;

    private readonly IKeyEventPoster _poster;
    private readonly IAccessibilityPermission _permission;

    public Keyboard(IKeyEventPoster? poster = null, IAccessibilityPermission? permission = null)
    {
        _poster = poster ?? new QuartzKeyEventPoster();
        _permission = permission ?? new AccessibilityPermission();
    }

    public PlatformResult SendShortcut(string shortcut) =>
        KeyShortcut.TryParse(shortcut, out var parsed, out var error)
            ? SendShortcut(parsed)
            : PlatformResult.Fail(error);

    public PlatformResult SendShortcut(KeyShortcut shortcut)
    {
        ArgumentNullException.ThrowIfNull(shortcut);
        if (!_permission.IsTrusted())
            return PlatformResult.Fail(AccessibilityMessage);

        var pressed = new List<KeyModifiers>();
        ulong flags = 0;
        try
        {
            // Pressing the modifiers one by one, like a person does, makes apps and the system see the real sequence.
            foreach (var modifier in KeyShortcut.ModifierOrder.Where(m => shortcut.Modifiers.HasFlag(m)))
            {
                flags |= KeyCodes.FlagMask(modifier);
                _poster.PostKey(KeyCodes.ModifierKey(modifier), true, flags);
                pressed.Add(modifier);
            }

            _poster.PostKey(shortcut.KeyCode, true, flags);
            _poster.PostKey(shortcut.KeyCode, false, flags);
            return PlatformResult.Ok();
        }
        catch (Exception e) when (e is InvalidOperationException or ExternalException)
        {
            return PlatformResult.Fail($"No se pudo enviar el atajo: {e.Message}");
        }
        finally
        {
            // Never leave a modifier held down, even after a failure.
            for (var i = pressed.Count - 1; i >= 0; i--)
            {
                flags &= ~KeyCodes.FlagMask(pressed[i]);
                try
                {
                    _poster.PostKey(KeyCodes.ModifierKey(pressed[i]), false, flags);
                }
                catch (Exception e) when (e is InvalidOperationException or ExternalException)
                {
                    // Nothing else can be done.
                }
            }
        }
    }

    public PlatformResult TypeText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxTextLength)
            return PlatformResult.Fail($"El texto es demasiado largo ({text.Length} caracteres; el máximo es {MaxTextLength}).");
        if (text.Length == 0)
            return PlatformResult.Ok();
        if (!_permission.IsTrusted())
            return PlatformResult.Fail(AccessibilityMessage);

        try
        {
            foreach (var segment in TextChunker.Split(text))
            {
                switch (segment.Kind)
                {
                    case TextSegmentKind.Text:
                        _poster.PostUnicode(segment.Text, true);
                        _poster.PostUnicode(segment.Text, false);
                        break;
                    case TextSegmentKind.Return:
                        PressKey(KeyCodes.Return);
                        break;
                    case TextSegmentKind.Tab:
                        PressKey(KeyCodes.Tab);
                        break;
                }
            }

            return PlatformResult.Ok();
        }
        catch (Exception e) when (e is InvalidOperationException or ExternalException)
        {
            return PlatformResult.Fail($"No se pudo escribir el texto: {e.Message}");
        }
    }

    internal const string AccessibilityMessage =
        "Falta el permiso de Accesibilidad de macOS. En Ajustes del Sistema > Privacidad y seguridad > " +
        "\"Device Control and Data Access\" (\"Accesibilidad\" en macOS anteriores), activa la app desde la que ejecutas ren4 " +
        "y después vuelve a arrancar ren4.";

    private void PressKey(ushort keyCode)
    {
        _poster.PostKey(keyCode, true, 0);
        _poster.PostKey(keyCode, false, 0);
    }
}

/// <summary>The real poster: <c>CGEventCreateKeyboardEvent</c> and <c>CGEventPost</c> at the HID level.</summary>
public sealed unsafe class QuartzKeyEventPoster : IKeyEventPoster
{
    // Created once. HID system state means held physical modifiers do not leak into the events.
    private readonly Lazy<nint> _source = new(() => CoreGraphics.CGEventSourceCreate(CoreGraphics.EventSourceStateHidSystem));

    public void PostKey(ushort keyCode, bool down, ulong flags)
    {
        var cgEvent = CoreGraphics.CGEventCreateKeyboardEvent(_source.Value, keyCode, down);
        if (cgEvent == 0)
            throw new InvalidOperationException("macOS no creó el evento de teclado.");
        try
        {
            CoreGraphics.CGEventSetFlags(cgEvent, KeyCodes.EventFlags(keyCode, flags));
            CoreGraphics.CGEventPost(CoreGraphics.HidEventTap, cgEvent);
        }
        finally
        {
            CoreFoundation.CFRelease(cgEvent);
        }
    }

    public void PostUnicode(string text, bool down)
    {
        var cgEvent = CoreGraphics.CGEventCreateKeyboardEvent(_source.Value, 0, down);
        if (cgEvent == 0)
            throw new InvalidOperationException("macOS no creó el evento de teclado.");
        try
        {
            fixed (char* chars = text)
                CoreGraphics.CGEventKeyboardSetUnicodeString(cgEvent, text.Length, (ushort*)chars);
            CoreGraphics.CGEventPost(CoreGraphics.HidEventTap, cgEvent);
        }
        finally
        {
            CoreFoundation.CFRelease(cgEvent);
        }
    }
}
