using Microsoft.Extensions.Logging;
using ReN4.Core.Runtime;

namespace ReN4.Host.Logging;

/// <summary>
/// Turns runtime events into log lines. Only what happened and where (action type and pointer): never typed
/// text, command output, arguments or anything else a user could consider private.
/// </summary>
public sealed class RuntimeEventLog(ILogger logger)
{
    private readonly Lock _gate = new();
    private DeviceConnection? _connection;
    private string? _activeProfile;

    public void Handle(RuntimeEvent runtimeEvent)
    {
        switch (runtimeEvent)
        {
            case StatusChangedEvent status:
                Status(status.Status);
                break;

            case ProfileReloadedEvent { KeptPrevious: true } reloaded:
                logger.LogWarning(
                    "Recarga con problemas: el perfil \"{Profile}\" tiene errores y sigue la última versión válida ({Errors} problema(s)).",
                    reloaded.ProfileId, reloaded.Issues.Count);
                break;

            case ProfileReloadedEvent reloaded when reloaded.Issues.Count > 0:
                logger.LogWarning("Recarga con avisos: el perfil \"{Profile}\" tiene {Issues} aviso(s) o error(es).", reloaded.ProfileId, reloaded.Issues.Count);
                break;

            case ActionRunEvent { Outcome: ActionOutcome.Blocked } run:
                logger.LogWarning("Acción bloqueada: {Type} en {Profile}{Pointer}.{Reason}", run.ActionType, run.ProfileId, run.ActionPointer, Reason(run.Message));
                break;

            case ActionRunEvent { Outcome: ActionOutcome.Failed or ActionOutcome.TimedOut } run:
                logger.LogWarning("Acción {Outcome}: {Type} en {Profile}{Pointer}.{Reason}",
                    run.Outcome == ActionOutcome.TimedOut ? "sin respuesta a tiempo" : "fallida", run.ActionType, run.ProfileId, run.ActionPointer, Reason(run.Message));
                break;
        }
    }

    private const int MaxReasonLength = 300;

    /// <summary>
    /// The engine's own Spanish message (why it failed). It never carries command output or typed text; the length cap
    /// is a second guard, and the file logger redacts secrets and flattens line breaks.
    /// </summary>
    private static string Reason(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "";
        }

        var text = message.Trim();
        return " Motivo: " + (text.Length > MaxReasonLength ? text[..MaxReasonLength] + "…" : text);
    }

    private void Status(RuntimeStatus status)
    {
        DeviceConnection? previousConnection;
        string? previousProfile;
        lock (_gate)
        {
            previousConnection = _connection;
            previousProfile = _activeProfile;
            _connection = status.Device.Connection;
            _activeProfile = status.ActiveProfileId;
        }

        if (previousConnection != status.Device.Connection)
        {
            if (status.Device.Connection == DeviceConnection.Connected)
            {
                logger.LogInformation("Equipo conectado: {Model}, firmware {Firmware}.", status.Device.ModelName ?? "N4E", status.Device.Firmware ?? "desconocido");
            }
            else if (status.Device.Connection == DeviceConnection.Disconnected && previousConnection is not null)
            {
                logger.LogInformation("Equipo desconectado.");
            }
        }

        if (previousProfile != status.ActiveProfileId && status.ActiveProfileId is not null)
        {
            logger.LogInformation("Perfil activado: \"{Profile}\".", status.ActiveProfileId);
        }
    }
}
