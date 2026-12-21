using ReN4.Core.Actions;
using ReN4.Core.Runtime;

namespace ReN4.Engine.Actions;

/// <summary>One thing to run: the action in a control's slot, with everything captured when the input happened.</summary>
internal sealed record ActionRequest
{
    /// <summary>Busy key: at most one run per key at a time.</summary>
    public required string BusyKey { get; init; }

    /// <summary>The control that gets visual feedback, e.g. <c>keys/1,2</c>.</summary>
    public required string Control { get; init; }

    public required string UserId { get; init; }
    public required string ProfileId { get; init; }
    public required string Pointer { get; init; }
    public required string Trigger { get; init; }
    public required ProfileAction Action { get; init; }
    public IReadOnlyDictionary<string, string>? Variables { get; init; }

    /// <summary>Merged knob clicks.</summary>
    public int Count { get; init; } = 1;

    /// <summary>A knob turn that arrives while the previous one runs waits its turn instead of being dropped.</summary>
    public bool Coalesce { get; init; }
}

internal readonly record struct StepResult(ActionOutcome Outcome, string? Message = null)
{
    public bool IsSuccess => Outcome == ActionOutcome.Succeeded;

    public static StepResult Ok(string? message = null) => new(ActionOutcome.Succeeded, message);

    public static StepResult Fail(string message) => new(ActionOutcome.Failed, message);

    public static StepResult Blocked(string message) => new(ActionOutcome.Blocked, message);
}

internal readonly record struct RunSummary(ActionOutcome Outcome, string? Message, long DurationMs)
{
    public bool IsSuccess => Outcome == ActionOutcome.Succeeded;
}

/// <summary>What actions need from the engine itself: navigation, brightness and visual feedback.</summary>
internal interface IEngineOps
{
    Task<RuntimeCommandResult> GotoPageAsync(string pageId, CancellationToken cancellationToken);

    /// <summary>Moves by <paramref name="delta"/> pages, wrapping around at both ends when <paramref name="wrap"/> is set, and stopping at the first or last page otherwise.</summary>
    Task<RuntimeCommandResult> MovePageAsync(int delta, bool wrap, CancellationToken cancellationToken);

    Task<RuntimeCommandResult> SwitchProfileAsync(string profileId, CancellationToken cancellationToken);

    /// <summary>Activates the profile <paramref name="delta"/> places away, in id order, wrapping around.</summary>
    Task<RuntimeCommandResult> CycleProfileAsync(int delta, CancellationToken cancellationToken);

    /// <summary>The deck brightness (0-100) after the last change.</summary>
    int Brightness { get; }

    /// <summary>Shows a level (volume or brightness) on the screen of <paramref name="control"/> for a moment.</summary>
    void ShowLevel(string control, string label, int? percent, bool muted);

    Task<RuntimeCommandResult> ChangeBrightnessAsync(int? step, int? value, CancellationToken cancellationToken);

    void Flash(string control, FlashKind kind);

    void Emit(RuntimeEvent runtimeEvent);
}

internal enum FlashKind
{
    Error,
    Success,
}

/// <summary>Limits that can be tuned in <see cref="DeckEngineOptions"/>.</summary>
internal sealed record EngineLimits(
    TimeSpan DefaultActionTimeout, int MaxParallelActions, int MaxRepeat, string HomeDirectory);
