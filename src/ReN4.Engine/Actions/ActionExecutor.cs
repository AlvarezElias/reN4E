using ReN4.Core.Actions;
using ReN4.Core.Runtime;
using ReN4.Core.Variables;
using ReN4.Platform.MacOS;

namespace ReN4.Engine.Actions;

internal sealed record ExecutorServices(
    IAppLauncher Apps,
    IProcessRunner Processes,
    ITerminalLauncher Terminal,
    IKeyboard Keyboard,
    IMediaKeys Media,
    IAudioControl Audio,
    IShortcutsRunner Shortcuts,
    IScreenBrightness? ScreenBrightness = null);

/// <summary>
/// Turns each <see cref="ProfileAction"/> into calls on the platform services. It never decides whether an action
/// is allowed (see <see cref="ActionRunner"/>) and never shows output or typed text in its messages.
/// </summary>
internal sealed class ActionExecutor(ExecutorServices services, IEngineOps ops, TimeProvider timeProvider, EngineLimits limits)
{
    private const int MaxDepth = 16;
    private const string OsascriptPath = "/usr/bin/osascript";

    /// <summary>Runs the request's action, scaling or repeating it for merged knob clicks.</summary>
    public async Task<StepResult> RunAsync(ActionRequest request, CancellationToken cancellationToken)
    {
        var context = new ExecContext(request.Variables, request.Control);
        var action = request.Action;
        var repeat = 1;
        if (request.Count > 1)
        {
            switch (action)
            {
                case AudioVolumeAction { Step: { } step } volume:
                    action = volume with { Step = Math.Clamp(step * request.Count, -100, 100) };
                    break;
                case DeviceBrightnessAction { Step: { } step } brightness:
                    action = brightness with { Step = Math.Clamp(step * request.Count, -100, 100) };
                    break;
                case ScreenBrightnessAction { Step: { } step } screen:
                    action = screen with { Step = Math.Clamp(step * request.Count, -100, 100) };
                    break;
                case DeviceBrightnessAction or ScreenBrightnessAction:
                    break;
                default:
                    repeat = Math.Min(request.Count, limits.MaxRepeat);
                    break;
            }
        }

        StepResult result = default;
        for (var i = 0; i < repeat; i++)
        {
            result = await ExecuteAsync(action, context, 1, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return result;
            }
        }

        return result;
    }

    private sealed record ExecContext(IReadOnlyDictionary<string, string>? Variables, string Control)
    {
        public string Text(string? text) => VariableExpander.Expand(text ?? "", Variables);

        public string Path(string? text, string home) => VariableExpander.ExpandPath(text ?? "", Variables, home);
    }

    private async Task<StepResult> ExecuteAsync(ProfileAction action, ExecContext context, int depth, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (depth > MaxDepth)
        {
            return StepResult.Fail("La secuencia está anidada demasiado profundo.");
        }

        var home = limits.HomeDirectory;
        switch (action)
        {
            case UnknownAction unknown:
                return StepResult.Blocked($"El tipo de acción \"{unknown.Type}\" no se reconoce en esta versión; no se ejecuta.");

            case AppOpenAction open:
            {
                var target = open.BundleId is { Length: > 0 } bundle ? context.Text(bundle) : context.Path(open.Path, home);
                return await Leaf(token => Platform(services.Apps.OpenAppAsync(target, token, toggle: open.Toggle == true, cycleWindows: open.CycleWindows == true)), ct).ConfigureAwait(false);
            }

            case UrlOpenAction url:
            {
                var text = context.Text(url.Url);
                var schemes = new HashSet<string>(AppLauncher.SafeSchemes, StringComparer.OrdinalIgnoreCase);
                // A non-web scheme only gets here after the user approved this exact URL.
                if (url.IsSensitive && Uri.TryCreate(text, UriKind.Absolute, out var uri))
                {
                    schemes.Add(uri.Scheme);
                }

                return await Leaf(token => Platform(services.Apps.OpenUrlAsync(text, schemes, token)), ct).ConfigureAwait(false);
            }

            case FileOpenAction file:
            {
                var path = context.Path(file.Path, home);
                return await Leaf(token => Platform(services.Apps.OpenFileAsync(path, token)), ct).ConfigureAwait(false);
            }

            case ProcessRunAction process:
                return await RunProcessAsync(process, context, ct).ConfigureAwait(false);

            case TerminalRunAction terminal:
            {
                var command = new TerminalCommand
                {
                    Command = context.Text(terminal.Command),
                    WorkingDirectory = terminal.WorkingDirectory is { Length: > 0 } dir ? context.Path(dir, home) : null,
                };
                return await Leaf(token => Platform(services.Terminal.RunAsync(command, token)), ct).ConfigureAwait(false);
            }

            case HotkeyAction hotkey:
                return FromPlatform(services.Keyboard.SendShortcut(hotkey.Keys ?? ""));

            case TextTypeAction text:
                return FromPlatform(services.Keyboard.TypeText(context.Text(text.Text)));

            case MediaAction media:
                return MediaKeyFor(media.Command) is { } key
                    ? FromPlatform(services.Media.Send(key))
                    : StepResult.Fail("El comando multimedia no es válido: usa playpause, next o previous.");

            case AudioVolumeAction { Feedback: "system" } volume:
                return await SystemVolumeAsync(volume, context, ct).ConfigureAwait(false);

            case AudioMuteAction { Microphone: true } mic:
                return FromPlatform(services.Audio.SetMicrophoneMuted(mic.Mode switch { "on" => true, "off" => false, _ => null }));

            case AudioMuteAction { Feedback: "system" } mute:
                return await SystemMuteAsync(mute, context, ct).ConfigureAwait(false);

            case ScreenBrightnessAction screen:
                return await ScreenBrightnessAsync(screen, context, ct).ConfigureAwait(false);

            case AudioVolumeAction volume:
                return await Leaf(async token => FromAudio(await services.Audio.ChangeVolumeAsync(volume.Step ?? 0, token).ConfigureAwait(false), context), ct).ConfigureAwait(false);

            case AudioMuteAction mute:
                return await Leaf(async token => FromAudio(mute.Mode switch
                {
                    "on" => await services.Audio.SetMutedAsync(true, token).ConfigureAwait(false),
                    "off" => await services.Audio.SetMutedAsync(false, token).ConfigureAwait(false),
                    _ => await services.Audio.ToggleMuteAsync(token).ConfigureAwait(false),
                }, context), ct).ConfigureAwait(false);

            case DeviceBrightnessAction brightness:
            {
                var changed = FromCommand(await ops.ChangeBrightnessAsync(brightness.Step, brightness.Value, ct).ConfigureAwait(false));
                if (changed.IsSuccess)
                {
                    ops.ShowLevel(context.Control, "Brillo", ops.Brightness, muted: false);
                }

                return changed;
            }

            case PageGotoAction goTo:
                return FromCommand(await ops.GotoPageAsync(goTo.Page ?? "", ct).ConfigureAwait(false));

            case PageNextAction next:
                return FromCommand(await ops.MovePageAsync(1, next.Wrap ?? true, ct).ConfigureAwait(false));

            case PagePreviousAction previous:
                return FromCommand(await ops.MovePageAsync(-1, previous.Wrap ?? true, ct).ConfigureAwait(false));

            case ProfileSwitchAction switchProfile:
                return FromCommand(await ops.SwitchProfileAsync(switchProfile.Profile ?? "", ct).ConfigureAwait(false));

            case ProfileNextAction:
                return FromCommand(await ops.CycleProfileAsync(1, ct).ConfigureAwait(false));

            case ProfilePreviousAction:
                return FromCommand(await ops.CycleProfileAsync(-1, ct).ConfigureAwait(false));

            case SequenceAction sequence:
                return await RunSequenceAsync(sequence, context, depth, ct).ConfigureAwait(false);

            case DelayAction delay:
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(delay.Milliseconds ?? 0, 0)), timeProvider, ct).ConfigureAwait(false);
                return StepResult.Ok();

            case ShortcutRunAction shortcut:
            {
                var name = context.Text(shortcut.Name);
                var timeout = limits.DefaultActionTimeout;
                return await Leaf(token => Platform(services.Shortcuts.RunAsync(name, timeout, token)), ct).ConfigureAwait(false);
            }

            case AppleScriptAction script:
            {
                var spec = new ProcessSpec
                {
                    FileName = OsascriptPath,
                    // The script is one argument of -e: it is never joined into another script or a shell line.
                    Arguments = ["-e", context.Text(script.Script)],
                    Timeout = limits.DefaultActionTimeout,
                    MaxOutputChars = 1024,
                };
                return await Leaf(async token => FromProcess(await services.Processes.RunAsync(spec, token).ConfigureAwait(false), spec.Timeout), ct).ConfigureAwait(false);
            }

            default:
                return StepResult.Fail($"La acción \"{action.Type}\" todavía no se puede ejecutar.");
        }
    }

    /// <summary>Volume with the system keys: macOS shows its indicator and decides the step; then the level is read back.</summary>
    private Task<StepResult> SystemVolumeAsync(AudioVolumeAction volume, ExecContext context, CancellationToken ct)
    {
        var step = volume.Step ?? 0;
        var key = step < 0 ? MediaKey.SoundDown : MediaKey.SoundUp;
        return Leaf(async token =>
        {
            var pressed = SystemKeySteps.Press(services.Media, key, SystemKeySteps.PressesFor(step));
            return pressed.Success
                ? FromAudio(await services.Audio.GetAsync(token).ConfigureAwait(false), context)
                : FromPlatform(pressed);
        }, ct);
    }

    private Task<StepResult> SystemMuteAsync(AudioMuteAction mute, ExecContext context, CancellationToken ct) =>
        Leaf(async token =>
        {
            // The key only toggles, so on and off first look at the current state.
            if (mute.Mode is "on" or "off")
            {
                var current = await services.Audio.GetAsync(token).ConfigureAwait(false);
                if (!current.Success || current.State?.Muted is not { } muted)
                {
                    return StepResult.Fail("No se pudo leer el estado de silencio del Mac. No se cambió el audio.");
                }

                if (muted == (mute.Mode == "on"))
                {
                    return FromAudio(current, context);
                }
            }

            var pressed = services.Media.Send(MediaKey.Mute);
            return pressed.Success
                ? FromAudio(await services.Audio.GetAsync(token).ConfigureAwait(false), context)
                : FromPlatform(pressed);
        }, ct);

    private Task<StepResult> ScreenBrightnessAsync(ScreenBrightnessAction action, ExecContext context, CancellationToken ct) =>
        Leaf(_ => Task.FromResult(ChangeScreenBrightness(action, context)), ct);

    private StepResult ChangeScreenBrightness(ScreenBrightnessAction action, ExecContext context)
    {
        var exact = services.ScreenBrightness;
        if (action.Value is { } value)
        {
            if (exact is null)
            {
                return StepResult.Fail(ScreenBrightness.UnavailableMessage);
            }

            var set = exact.Set(value);
            if (!set.Success)
            {
                return FromPlatform(set);
            }
        }
        else
        {
            var step = action.Step ?? 0;
            var pressed = SystemKeySteps.Press(
                services.Media, step < 0 ? MediaKey.BrightnessDown : MediaKey.BrightnessUp, SystemKeySteps.PressesFor(step));
            if (!pressed.Success)
            {
                return FromPlatform(pressed);
            }
        }

        // Without a readable level the zone shows nothing rather than a made-up number.
        if (exact?.Get() is { } level)
        {
            ops.ShowLevel(context.Control, "Pantalla", level, muted: false);
        }

        return StepResult.Ok();
    }

    private async Task<StepResult> RunProcessAsync(ProcessRunAction process, ExecContext context, CancellationToken ct)
    {
        var home = limits.HomeDirectory;
        var timeout = process.TimeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : limits.DefaultActionTimeout;
        Dictionary<string, string?>? environment = null;
        if (process.Env is { Count: > 0 } env)
        {
            environment = env.ToDictionary(pair => pair.Key, pair => (string?)context.Text(pair.Value));
        }

        var spec = new ProcessSpec
        {
            FileName = context.Path(process.Executable, home),
            Arguments = (process.Args ?? []).Select(context.Text).ToList(),
            WorkingDirectory = process.WorkingDirectory is { Length: > 0 } dir ? context.Path(dir, home) : null,
            Environment = environment,
            Timeout = timeout,
            MaxOutputChars = 4096,
            // Apps started from Finder or a LaunchAgent do not inherit the terminal's PATH.
            UseLoginShellPath = true,
        };

        return await LeafWithTimeout(timeout, async token => FromProcess(await services.Processes.RunAsync(spec, token).ConfigureAwait(false), timeout), ct).ConfigureAwait(false);
    }

    private async Task<StepResult> RunSequenceAsync(SequenceAction sequence, ExecContext context, int depth, CancellationToken ct)
    {
        var keepGoing = sequence.OnError == "continue";
        var steps = sequence.Steps ?? [];
        var failures = 0;
        StepResult? first = null;
        foreach (var step in steps)
        {
            var result = await ExecuteAsync(step, context, depth + 1, ct).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                continue;
            }

            if (result.Outcome == ActionOutcome.Cancelled || !keepGoing)
            {
                return result;
            }

            failures++;
            first ??= result;
        }

        return failures == 0
            ? StepResult.Ok()
            : new StepResult(first!.Value.Outcome, $"{failures} de {steps.Count} pasos fallaron. {first.Value.Message}".Trim());
    }

    private Task<StepResult> Leaf(Func<CancellationToken, Task<StepResult>> work, CancellationToken ct) =>
        LeafWithTimeout(limits.DefaultActionTimeout, work, ct);

    /// <summary>Runs one step with its own time limit. The limit is read from the injected clock.</summary>
    private async Task<StepResult> LeafWithTimeout(TimeSpan timeout, Func<CancellationToken, Task<StepResult>> work, CancellationToken ct)
    {
        using var timeoutSource = new CancellationTokenSource(timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutSource.Token);
        var timedOut = new StepResult(ActionOutcome.TimedOut, $"La acción superó el tiempo límite de {(int)timeout.TotalSeconds} s y se detuvo.");
        try
        {
            var result = await work(linked.Token).ConfigureAwait(false);
            // A runner may report the cancellation as a result instead of throwing.
            return result.Outcome == ActionOutcome.Cancelled && timeoutSource.IsCancellationRequested && !ct.IsCancellationRequested
                ? timedOut
                : result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return timedOut;
        }
    }

    private static async Task<StepResult> Platform(Task<PlatformResult> task) => FromPlatform(await task.ConfigureAwait(false));

    private static StepResult FromPlatform(PlatformResult result) =>
        result.Success ? StepResult.Ok() : StepResult.Fail(NonEmpty(result.Message, "La acción falló."));

    private StepResult FromAudio(AudioResult result, ExecContext context)
    {
        if (!result.Success)
        {
            return StepResult.Fail(NonEmpty(result.Message, "No se pudo cambiar el audio."));
        }

        if (result.State is { } state)
        {
            ops.ShowLevel(context.Control, "Volumen", state.Percent, state.Muted == true);
        }

        return StepResult.Ok();
    }

    private static StepResult FromCommand(RuntimeCommandResult result) =>
        result.Ok ? StepResult.Ok(result.Message) : StepResult.Fail(NonEmpty(result.Message, "La acción falló."));

    private static StepResult FromProcess(ProcessResult result, TimeSpan timeout)
    {
        if (result.Success)
        {
            return StepResult.Ok();
        }

        if (result.TimedOut)
        {
            return new StepResult(ActionOutcome.TimedOut, $"El proceso superó el tiempo límite de {(int)timeout.TotalSeconds} s y se detuvo.");
        }

        return result.Canceled
            ? new StepResult(ActionOutcome.Cancelled, "El proceso se canceló.")
            : StepResult.Fail(result.Describe());
    }

    private static MediaKey? MediaKeyFor(string? command) => command switch
    {
        "playpause" => MediaKey.PlayPause,
        "next" => MediaKey.Next,
        "previous" => MediaKey.Previous,
        _ => null,
    };

    private static string NonEmpty(string? text, string fallback) => string.IsNullOrWhiteSpace(text) ? fallback : text;
}
