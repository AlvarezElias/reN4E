using System.Text;
using ReN4.Platform.MacOS.Native;

namespace ReN4.Platform.MacOS;

public enum PermissionStatus
{
    Granted,
    Denied,

    /// <summary>macOS has not asked yet. It will ask the first time the action runs.</summary>
    NotDetermined,

    /// <summary>It cannot be checked without side effects, such as opening the target app.</summary>
    Unknown,
}

public interface IAutomationPermission
{
    /// <summary>Whether this process may send Apple events to the app. Never shows a dialog and never launches the app.</summary>
    PermissionStatus Check(string targetBundleId);
}

/// <summary>Automation permission through <c>AEDeterminePermissionToAutomateTarget</c>, asking the system not to prompt.</summary>
public sealed unsafe class AutomationPermission : IAutomationPermission
{
    private const uint TypeApplicationBundleId = 0x62756E64; // 'bund'
    private const uint TypeWildCard = 0x2A2A2A2A; // '****'

    public PermissionStatus Check(string targetBundleId)
    {
        var bytes = Encoding.UTF8.GetBytes(targetBundleId);
        ApplicationServices.AEDesc target = default;
        fixed (byte* p = bytes)
        {
            if (ApplicationServices.AECreateDesc(TypeApplicationBundleId, p, bytes.Length, &target) != 0)
                return PermissionStatus.Unknown;
        }

        try
        {
            var status = ApplicationServices.AEDeterminePermissionToAutomateTarget(&target, TypeWildCard, TypeWildCard, askUserIfNeeded: false);
            return Map(status);
        }
        finally
        {
            ApplicationServices.AEDisposeDesc(&target);
        }
    }

    internal static PermissionStatus Map(int status) => status switch
    {
        0 => PermissionStatus.Granted,
        ApplicationServices.ErrAEEventNotPermitted => PermissionStatus.Denied,
        ApplicationServices.ErrAEEventWouldRequireUserConsent => PermissionStatus.NotDetermined,
        _ => PermissionStatus.Unknown,
    };
}

/// <summary>One permission, what it is for, and what to do when it is missing.</summary>
public sealed record PermissionCheck(string Id, string Name, PermissionStatus Status, string Explanation, string? Remedy);

public sealed record ToolCheck(string Path, bool Exists, string UsedFor);

public sealed record PermissionsReportResult(IReadOnlyList<PermissionCheck> Permissions, IReadOnlyList<ToolCheck> Tools)
{
    /// <summary>True when nothing is known to be missing. Permissions macOS has not asked about yet do not count against it.</summary>
    public bool Healthy =>
        Permissions.All(p => p.Status is not PermissionStatus.Denied) && Tools.All(t => t.Exists);

    /// <summary>Plain text for <c>ren4 doctor</c>.</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        foreach (var permission in Permissions)
        {
            text.AppendLine($"{Symbol(permission.Status)} {permission.Name}: {Label(permission.Status)}");
            text.AppendLine($"    {permission.Explanation}");
            if (permission.Remedy is not null && permission.Status is not PermissionStatus.Granted)
                text.AppendLine($"    Qué hacer: {permission.Remedy}");
        }

        foreach (var tool in Tools)
            text.AppendLine($"{(tool.Exists ? "[ok]" : "[falta]")} {tool.Path} ({tool.UsedFor})");
        return text.ToString();
    }

    private static string Symbol(PermissionStatus status) => status switch
    {
        PermissionStatus.Granted => "[ok]",
        PermissionStatus.Denied => "[falta]",
        _ => "[?]",
    };

    private static string Label(PermissionStatus status) => status switch
    {
        PermissionStatus.Granted => "concedido",
        PermissionStatus.Denied => "denegado",
        PermissionStatus.NotDetermined => "macOS lo pedirá la primera vez",
        _ => "no se puede comprobar ahora",
    };
}

/// <summary>
/// What <c>ren4 doctor</c> shows about macOS permissions. It only reads state: it never requests access, because only
/// the user can grant it, in System Settings.
/// </summary>
public sealed class PermissionsReport
{
    public const string TerminalBundleId = "com.apple.Terminal";

    private const string PrivacyPath = "Ajustes del Sistema > Privacidad y seguridad";

    private readonly IAccessibilityPermission _accessibility;
    private readonly IAutomationPermission _automation;
    private readonly Func<string, bool> _fileExists;

    public PermissionsReport(
        IAccessibilityPermission? accessibility = null,
        IAutomationPermission? automation = null,
        Func<string, bool>? fileExists = null)
    {
        _accessibility = accessibility ?? new AccessibilityPermission();
        _automation = automation ?? new AutomationPermission();
        _fileExists = fileExists ?? File.Exists;
    }

    public PermissionsReportResult Create()
    {
        var accessibility = _accessibility.IsTrusted() ? PermissionStatus.Granted : PermissionStatus.Denied;
        var terminal = _automation.Check(TerminalBundleId);

        PermissionCheck[] permissions =
        [
            new("accessibility", "Accesibilidad", accessibility,
                "Hace falta para enviar atajos de teclado, escribir texto y usar las teclas multimedia. Sin ella esas acciones no hacen nada.",
                $"Abre {PrivacyPath} > \"Device Control and Data Access\" (\"Accesibilidad\" en macOS anteriores) y activa la app " +
                "desde la que ejecutas ren4 (Terminal, o ren4 si usas la app); si no está, agrégala con +. Después vuelve a arrancar ren4. " +
                "Si ya estaba activada y falla, quítala de la lista y vuelve a agregarla."),
            new("automation-terminal", "Automatización de Terminal", terminal,
                "Hace falta para la acción \"comando en Terminal\", que controla Terminal.app con AppleScript.",
                terminal switch
                {
                    PermissionStatus.Denied => $"Abre {PrivacyPath} > Automatización y activa Terminal bajo la app que ejecuta ren4.",
                    PermissionStatus.NotDetermined => "Acepta el aviso de macOS la primera vez que uses la acción.",
                    _ => "Abre Terminal y vuelve a ejecutar doctor, o acepta el aviso de macOS la primera vez que uses la acción.",
                }),
        ];

        ToolCheck[] tools =
        [
            Tool(AppLauncher.OpenPath, "abrir apps, URL y archivos"),
            Tool(TerminalLauncher.OsascriptPath, "comando en Terminal y volumen"),
            Tool(ShortcutsRunner.ShortcutsPath, "atajos de Apple"),
            Tool(LsAppInfoSource.LsAppInfoPath, "detectar la app activa"),
        ];

        return new PermissionsReportResult(permissions, tools);
    }

    private ToolCheck Tool(string path, string usedFor) => new(path, _fileExists(path), usedFor);
}
