using ReN4.Core.Actions;
using ReN4.Core.Runtime;
using ReN4.Engine.Infrastructure;
using ReN4.Storage;

namespace ReN4.Engine.Actions;

/// <summary>
/// Runs actions in the background: one at a time per control, a few in parallel overall, each under its own time
/// limit. Sensitive actions only run when their approval is in storage. Every run is reported as an event and logged
/// without output or typed text.
/// </summary>
internal sealed class ActionRunner
{
    private readonly ActionExecutor _executor;
    private readonly Ren4Database _db;
    private readonly IEngineOps _ops;
    private readonly TimeProvider _time;
    private readonly TaskTracker _tracker;
    private readonly Action<string> _log;
    private readonly CancellationToken _shutdown;
    private readonly SemaphoreSlim _slots;
    private readonly Lock _lock = new();
    private readonly HashSet<string> _busy = [];
    private readonly Dictionary<string, List<ActionRequest>> _waiting = [];

    public ActionRunner(
        ActionExecutor executor, Ren4Database db, IEngineOps ops, TimeProvider time, TaskTracker tracker,
        EngineLimits limits, Action<string> log, CancellationToken shutdown)
    {
        _executor = executor;
        _db = db;
        _ops = ops;
        _time = time;
        _tracker = tracker;
        _log = log;
        _shutdown = shutdown;
        _slots = new SemaphoreSlim(limits.MaxParallelActions, limits.MaxParallelActions);
    }

    /// <summary>
    /// Starts the request in the background and returns at once. A request for a control that is still running is
    /// ignored and reported, except knob turns, which wait their turn so no click is lost.
    /// </summary>
    public bool Submit(ActionRequest request)
    {
        lock (_lock)
        {
            if (!_busy.Add(request.BusyKey))
            {
                if (request.Coalesce)
                {
                    Enqueue(request);
                    return true;
                }

                IgnoreBusy(request);
                return false;
            }
        }

        _tracker.Run(() => DrainAsync(request), e => _log($"Falló una ejecución: {e.GetType().Name}."));
        return true;
    }

    /// <summary>Runs a request and waits for it; used by <c>TestActionAsync</c>.</summary>
    public async Task<RunSummary> RunAndWaitAsync(ActionRequest request, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (!_busy.Add(request.BusyKey))
            {
                return new RunSummary(ActionOutcome.Cancelled, "Esa acción ya se está ejecutando.", 0);
            }
        }

        _tracker.Begin();
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(_shutdown, cancellationToken);
            return await ExecuteAsync(request, linked.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                _busy.Remove(request.BusyKey);
            }

            _tracker.End();
        }
    }

    private void IgnoreBusy(ActionRequest request) =>
        _ops.Emit(new ActionRunEvent
        {
            At = _time.GetUtcNow(),
            ProfileId = request.ProfileId,
            ActionPointer = request.Pointer,
            ActionType = request.Action.Type,
            Outcome = ActionOutcome.Cancelled,
            Message = "Se ignoró la pulsación porque la acción anterior sigue en ejecución.",
        });

    private void Enqueue(ActionRequest request)
    {
        if (!_waiting.TryGetValue(request.BusyKey, out var list))
        {
            _waiting[request.BusyKey] = list = [];
        }

        if (list.Count > 0 && list[^1].Trigger == request.Trigger && list[^1].Pointer == request.Pointer)
        {
            list[^1] = list[^1] with { Count = list[^1].Count + request.Count };
        }
        else if (list.Count < 4)
        {
            list.Add(request);
        }
    }

    private async Task DrainAsync(ActionRequest first)
    {
        var next = first;
        while (next is not null)
        {
            try
            {
                await ExecuteAsync(next, _shutdown).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                // A failure here must not leave the control marked busy for good.
                _log($"Falló una ejecución: {e.GetType().Name}.");
            }

            lock (_lock)
            {
                next = null;
                if (_waiting.TryGetValue(first.BusyKey, out var list) && list.Count > 0)
                {
                    next = list[0];
                    list.RemoveAt(0);
                }

                if (next is null)
                {
                    _busy.Remove(first.BusyKey);
                }
            }
        }
    }

    private async Task<RunSummary> ExecuteAsync(ActionRequest request, CancellationToken cancellationToken)
    {
        var startedAt = _time.GetUtcNow();
        var startTimestamp = _time.GetTimestamp();
        StepResult result;

        if (request.Action is UnknownAction unknown)
        {
            result = StepResult.Blocked($"El tipo de acción \"{unknown.Type}\" no se reconoce en esta versión; no se ejecuta.");
        }
        else if (!ActionApproval.IsApproved(request.Action, request.Variables, key => _db.Approvals.IsApproved(request.UserId, key)))
        {
            result = StepResult.Blocked("Esta acción es sensible y todavía no está aprobada. Apruébala con \"ren4 approve\" o desde el editor.");
        }
        else
        {
            result = await RunUnderLimitsAsync(request, cancellationToken).ConfigureAwait(false);
        }

        var duration = (long)_time.GetElapsedTime(startTimestamp).TotalMilliseconds;
        var summary = new RunSummary(result.Outcome, result.Message, duration);
        Report(request, summary, startedAt);
        return summary;
    }

    private async Task<StepResult> RunUnderLimitsAsync(ActionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new StepResult(ActionOutcome.Cancelled, "La acción se canceló antes de empezar.");
        }

        try
        {
            return await _executor.RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new StepResult(ActionOutcome.Cancelled, "La acción se canceló.");
        }
        catch (Exception e)
        {
            // Only the type goes to the log: exception messages can carry paths or arguments.
            _log($"Error inesperado al ejecutar {request.Action.Type}: {e.GetType().Name}.");
            return StepResult.Fail("La acción falló por un error inesperado.");
        }
        finally
        {
            _slots.Release();
        }
    }

    private void Report(ActionRequest request, RunSummary summary, DateTimeOffset startedAt)
    {
        _ops.Emit(new ActionRunEvent
        {
            At = _time.GetUtcNow(),
            ProfileId = request.ProfileId,
            ActionPointer = request.Pointer,
            ActionType = request.Action.Type,
            Outcome = summary.Outcome,
            Message = summary.Message,
            DurationMs = summary.DurationMs,
        });

        try
        {
            _db.ActionRuns.Record(
                request.UserId, request.ProfileId, request.Action.Type, request.Trigger, ResultName(summary.Outcome),
                summary.DurationMs, summary.IsSuccess ? null : summary.Message, startedAt);
        }
        catch (Exception e)
        {
            _log($"No se pudo registrar la ejecución: {e.GetType().Name}.");
        }

        switch (summary.Outcome)
        {
            case ActionOutcome.Blocked or ActionOutcome.Failed or ActionOutcome.TimedOut:
                _ops.Flash(request.Control, FlashKind.Error);
                break;
            case ActionOutcome.Succeeded when request.Action is ProcessRunAction { ShowResult: true }:
                _ops.Flash(request.Control, FlashKind.Success);
                break;
        }
    }

    private static string ResultName(ActionOutcome outcome) => outcome switch
    {
        ActionOutcome.Succeeded => "succeeded",
        ActionOutcome.Failed => "failed",
        ActionOutcome.TimedOut => "timedOut",
        ActionOutcome.Cancelled => "cancelled",
        _ => "blocked",
    };
}

/// <summary>Whether a sensitive action may run. The rule lives here so the engine and its summaries agree.</summary>
internal static class ActionApproval
{
    /// <summary>
    /// A sensitive action is approved when its <see cref="ApprovalKey"/> is. A sequence is also approved when every
    /// sensitive step in it is, so approving the individual steps covers the sequence made of them.
    /// </summary>
    public static bool IsApproved(ProfileAction action, IReadOnlyDictionary<string, string>? variables, Func<string, bool> isKeyApproved)
    {
        if (!action.IsSensitive)
        {
            return true;
        }

        if (isKeyApproved(ApprovalKey.Compute(action, variables)))
        {
            return true;
        }

        return action is SequenceAction { Steps: { } steps }
            && steps.Where(step => step.IsSensitive).All(step => IsApproved(step, variables, isKeyApproved));
    }
}
