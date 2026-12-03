using System.Text.Json.Serialization;
using ReN4.Core.Validation;

namespace ReN4.Core.Runtime;

/// <summary>
/// Boundary between the engine (T05), which owns the device, and the host API and editor (T06/T08).
/// The DTOs travel over HTTP and WebSocket, so they live in Core and serialize through
/// <see cref="RuntimeJsonContext"/>.
/// </summary>
public interface IDeckRuntime
{
    RuntimeStatus GetStatus();

    /// <summary>Raised on any thread. Handlers must return quickly and never throw.</summary>
    event Action<RuntimeEvent>? EventRaised;

    Task<RuntimeCommandResult> SwitchUserAsync(string userId, CancellationToken cancellationToken = default);

    Task<RuntimeCommandResult> ActivateProfileAsync(string profileId, string? pageId = null, CancellationToken cancellationToken = default);

    /// <summary>Re-reads a profile from disk and the approvals from storage.</summary>
    Task<RuntimeCommandResult> ReloadProfileAsync(string profileId, CancellationToken cancellationToken = default);

    Task<RuntimeCommandResult> SetBrightnessAsync(int value, CancellationToken cancellationToken = default);

    /// <summary>Runs the action at a JSON Pointer inside a saved profile, e.g. <c>/pages/0/keys/1,2/onPress</c>.</summary>
    Task<RuntimeCommandResult> TestActionAsync(string profileId, string actionPointer, CancellationToken cancellationToken = default);
}

public sealed record RuntimeCommandResult(bool Ok, string? Message = null)
{
    public static RuntimeCommandResult Success { get; } = new(true);

    public static RuntimeCommandResult Fail(string message) => new(false, message);
}

public enum DeviceConnection
{
    Disconnected,
    Connecting,
    Connected,
}

public sealed record DeviceStatus
{
    public required DeviceConnection Connection { get; init; }
    public string? ModelName { get; init; }
    public string? Serial { get; init; }
    public string? Firmware { get; init; }
    public int Brightness { get; init; }
}

public sealed record ProfileSummary
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Revision { get; init; }
    public int Errors { get; init; }
    public int Warnings { get; init; }

    /// <summary>Sensitive actions that stay disabled until the user approves them.</summary>
    public int PendingApprovals { get; init; }
}

public sealed record RuntimeStatus
{
    public required string UserId { get; init; }
    public required DeviceStatus Device { get; init; }
    public string? ActiveProfileId { get; init; }
    public string? ActivePageId { get; init; }
    public string? FrontmostApp { get; init; }
    public IReadOnlyList<ProfileSummary> Profiles { get; init; } = [];
}

/// <summary>
/// Controls are named like their path inside a page: <c>keys/1,2</c>, <c>knobs/3</c>,
/// <c>strip/zones/4</c> and <c>strip</c> for swipes.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(StatusChangedEvent), "status")]
[JsonDerivedType(typeof(ControlInputEvent), "input")]
[JsonDerivedType(typeof(ActionRunEvent), "action")]
[JsonDerivedType(typeof(ProfileReloadedEvent), "profile")]
public abstract record RuntimeEvent
{
    public required DateTimeOffset At { get; init; }
}

public sealed record StatusChangedEvent : RuntimeEvent
{
    public required RuntimeStatus Status { get; init; }
}

public enum ControlInput
{
    Down,
    Up,
    Tap,
    RotateLeft,
    RotateRight,
    SwipeLeft,
    SwipeRight,
}

public sealed record ControlInputEvent : RuntimeEvent
{
    public required string Control { get; init; }
    public required ControlInput Input { get; init; }

    /// <summary>Consecutive rotation clicks merged into this event.</summary>
    public int Count { get; init; } = 1;
}

public enum ActionOutcome
{
    Succeeded,
    Failed,
    TimedOut,
    Cancelled,

    /// <summary>Sensitive action without approval, or a disabled action.</summary>
    Blocked,
}

public sealed record ActionRunEvent : RuntimeEvent
{
    public required string ProfileId { get; init; }
    public required string ActionPointer { get; init; }
    public required string ActionType { get; init; }
    public required ActionOutcome Outcome { get; init; }

    /// <summary>Spanish, for the user. Never includes command output or typed text.</summary>
    public string? Message { get; init; }

    public long DurationMs { get; init; }
}

public sealed record ProfileReloadedEvent : RuntimeEvent
{
    public required string ProfileId { get; init; }
    public string? Revision { get; init; }

    /// <summary>True when the file on disk had errors and the last valid version is still in use.</summary>
    public bool KeptPrevious { get; init; }

    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(RuntimeStatus))]
[JsonSerializable(typeof(RuntimeEvent))]
[JsonSerializable(typeof(RuntimeCommandResult))]
[JsonSerializable(typeof(ProfileSummary))]
[JsonSerializable(typeof(IReadOnlyList<ProfileSummary>))]
[JsonSerializable(typeof(ValidationIssue))]
[JsonSerializable(typeof(IReadOnlyList<ValidationIssue>))]
public sealed partial class RuntimeJsonContext : JsonSerializerContext;
