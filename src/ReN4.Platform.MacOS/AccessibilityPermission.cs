using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

public interface IAccessibilityPermission
{
    /// <summary>True when the process may post keyboard events. Never shows a dialog.</summary>
    bool IsTrusted();

    /// <summary>
    /// Same check, but when access is missing macOS shows its own dialog that leads to System Settings.
    /// The permission can only be granted by the user there.
    /// </summary>
    bool RequestWithPrompt();
}

/// <summary>
/// The Accessibility permission. Without it <c>CGEventPost</c> silently does nothing. macOS attributes it to the app
/// that started the process (Terminal, or the ren4 app), not to <c>dotnet</c> itself.
/// </summary>
public sealed unsafe class AccessibilityPermission : IAccessibilityPermission
{
    public bool IsTrusted() => ApplicationServices.AXIsProcessTrusted();

    public bool RequestWithPrompt()
    {
        var options = CoreFoundation.CFDictionaryCreateMutable(
            0, 1, CoreFoundation.TypeDictionaryKeyCallBacks, CoreFoundation.TypeDictionaryValueCallBacks);
        try
        {
            CoreFoundation.CFDictionarySetValue(options, ApplicationServices.TrustedCheckOptionPrompt, CoreFoundation.BooleanTrue);
            return ApplicationServices.AXIsProcessTrustedWithOptions(options);
        }
        finally
        {
            CoreFoundation.CFRelease(options);
        }
    }
}
