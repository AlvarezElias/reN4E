using ReN4.Core.Runtime;
using ReN4.Engine.Actions;
using ReN4.Storage;

namespace ReN4.Engine;

// IDeckRuntime commands, and the navigation actions that profiles trigger through IEngineOps.
public sealed partial class DeckEngine
{
    public Task<RuntimeCommandResult> SwitchUserAsync(string userId, CancellationToken cancellationToken = default) =>
        CommandAsync(async () =>
        {
            var resolved = UserContext.Resolve(_db, userId);
            if (!resolved.IsSuccess)
            {
                return RuntimeCommandResult.Fail(resolved.Error!);
            }

            var user = resolved.Value!;
            if (_user?.UserId == user.UserId)
            {
                return RuntimeCommandResult.Success;
            }

            var changed = _db.AppState.SetActiveUserId(user.UserId);
            if (!changed.IsSuccess)
            {
                return RuntimeCommandResult.Fail(changed.Error!);
            }

            TryStorage(() => _db.Users.MarkUsed(user.UserId));
            await LoadUserAsync(user, _shutdown.Token).ConfigureAwait(false);
            await RepaintAsync(force: true).ConfigureAwait(false);
            if (_frontmost is not null)
            {
                await EvaluateAppRuleAsync().ConfigureAwait(false);
            }

            PublishStatus();
            return RuntimeCommandResult.Success;
        }, cancellationToken);

    public Task<RuntimeCommandResult> ActivateProfileAsync(string profileId, string? pageId = null, CancellationToken cancellationToken = default) =>
        CommandAsync(() => ActivateCoreAsync(profileId, pageId), cancellationToken);

    public Task<RuntimeCommandResult> ReloadProfileAsync(string profileId, CancellationToken cancellationToken = default) =>
        CommandAsync(async () =>
        {
            if (_store is null)
            {
                return RuntimeCommandResult.Fail("El motor todavía no arrancó.");
            }

            var result = await ReloadAsync(profileId, fromWatcher: false).ConfigureAwait(false);
            return result.Status switch
            {
                Core.Storage.LoadStatus.Loaded => RuntimeCommandResult.Success,
                Core.Storage.LoadStatus.UsingLastValid => new RuntimeCommandResult(true,
                    "El archivo tiene errores: se sigue usando la última versión válida."),
                Core.Storage.LoadStatus.NotFound => RuntimeCommandResult.Fail($"No se encontró el perfil \"{profileId}\"."),
                _ => RuntimeCommandResult.Fail($"El perfil \"{profileId}\" tiene errores y no hay una versión anterior válida."),
            };
        }, cancellationToken);

    public Task<RuntimeCommandResult> SetBrightnessAsync(int value, CancellationToken cancellationToken = default) =>
        CommandAsync(() => Task.FromResult(ApplyBrightness(value)), cancellationToken);

    public async Task<RuntimeCommandResult> TestActionAsync(string profileId, string actionPointer, CancellationToken cancellationToken = default)
    {
        try
        {
            var (profile, userId) = await WithGateAsync(async () =>
            {
                if (_store is null || _user is null)
                {
                    return (null, "");
                }

                // The saved file is what gets tested, so read it again rather than trusting the running copy.
                var loaded = await _store.LoadAsync(profileId, cancellationToken).ConfigureAwait(false);
                return (loaded.Profile, _user.UserId);
            }, cancellationToken).ConfigureAwait(false);

            if (profile is null)
            {
                return RuntimeCommandResult.Fail($"No se pudo leer el perfil \"{profileId}\".");
            }

            if (!ActionPointer.TryResolve(profile, actionPointer, out var action, out var error))
            {
                return RuntimeCommandResult.Fail(error);
            }

            var summary = await _runner.RunAndWaitAsync(new ActionRequest
            {
                BusyKey = "test:" + actionPointer,
                Control = "test",
                UserId = userId,
                ProfileId = profileId,
                Pointer = actionPointer,
                Trigger = "test",
                Action = action,
                Variables = profile.Variables,
            }, cancellationToken).ConfigureAwait(false);

            return summary.IsSuccess
                ? new RuntimeCommandResult(true, summary.Message ?? "La acción se ejecutó.")
                : RuntimeCommandResult.Fail(summary.Message ?? "La acción no se ejecutó.");
        }
        catch (OperationCanceledException)
        {
            return RuntimeCommandResult.Fail("La prueba se canceló.");
        }
    }

    // ---- Used by actions (IEngineOps) ----

    Task<RuntimeCommandResult> IEngineOps.GotoPageAsync(string pageId, CancellationToken cancellationToken) =>
        CommandAsync(async () =>
        {
            if (Volatile.Read(ref _view) is not { } view)
            {
                return RuntimeCommandResult.Fail("No hay un perfil activo.");
            }

            var index = view.Profile.Pages.ToList().FindIndex(p => p.Id == pageId);
            if (index < 0)
            {
                return RuntimeCommandResult.Fail($"La página \"{pageId}\" no existe en el perfil \"{view.ProfileId}\".");
            }

            await SetPageAsync(index).ConfigureAwait(false);
            return RuntimeCommandResult.Success;
        }, cancellationToken);

    Task<RuntimeCommandResult> IEngineOps.MovePageAsync(int delta, bool wrap, CancellationToken cancellationToken) =>
        CommandAsync(async () =>
        {
            if (Volatile.Read(ref _view) is not { } view)
            {
                return RuntimeCommandResult.Fail("No hay un perfil activo.");
            }

            var count = view.Profile.Pages.Count;
            if (count > 1)
            {
                var target = wrap ? ((view.PageIndex + delta) % count + count) % count : Math.Clamp(view.PageIndex + delta, 0, count - 1);
                if (target != view.PageIndex)
                {
                    await SetPageAsync(target).ConfigureAwait(false);
                }
            }

            return RuntimeCommandResult.Success;
        }, cancellationToken);

    Task<RuntimeCommandResult> IEngineOps.SwitchProfileAsync(string profileId, CancellationToken cancellationToken) =>
        CommandAsync(() => ActivateCoreAsync(profileId, null), cancellationToken);

    Task<RuntimeCommandResult> IEngineOps.CycleProfileAsync(int delta, CancellationToken cancellationToken) =>
        CommandAsync(() =>
        {
            var usable = _loaded.Keys.Where(IsUsable).Order(StringComparer.Ordinal).ToList();
            if (usable.Count == 0)
            {
                return Task.FromResult(RuntimeCommandResult.Fail("No hay perfiles que se puedan activar."));
            }

            var current = Volatile.Read(ref _view)?.ProfileId;
            var index = current is null ? -1 : usable.IndexOf(current);
            var next = index < 0
                ? (delta >= 0 ? 0 : usable.Count - 1)
                : ((index + delta) % usable.Count + usable.Count) % usable.Count;
            return usable[next] == current
                ? Task.FromResult(RuntimeCommandResult.Success)
                : ActivateCoreAsync(usable[next], null);
        }, cancellationToken);

    int IEngineOps.Brightness => Volatile.Read(ref _brightness);

    Task<RuntimeCommandResult> IEngineOps.ChangeBrightnessAsync(int? step, int? value, CancellationToken cancellationToken) =>
        CommandAsync(() => Task.FromResult(ApplyBrightness(value ?? Math.Clamp(_brightness + (step ?? 0), 0, 100))), cancellationToken);

    private async Task<RuntimeCommandResult> ActivateCoreAsync(string profileId, string? pageId)
    {
        if (!IsUsable(profileId))
        {
            return RuntimeCommandResult.Fail($"No se puede activar el perfil \"{profileId}\": no existe o tiene errores.");
        }

        var pages = _loaded[profileId].Profile!.Pages.ToList();
        var index = 0;
        if (pageId is not null)
        {
            index = pages.FindIndex(p => p.Id == pageId);
            if (index < 0)
            {
                return RuntimeCommandResult.Fail($"La página \"{pageId}\" no existe en el perfil \"{profileId}\".");
            }
        }

        // Another page of the profile already in use is only a page change: a profile an app brought up still leaves with it.
        if (pageId is not null && Volatile.Read(ref _view)?.ProfileId == profileId)
        {
            await SetPageAsync(index).ConfigureAwait(false);
        }
        else
        {
            await SelectAsync(profileId, index).ConfigureAwait(false);
        }

        return RuntimeCommandResult.Success;
    }

    private RuntimeCommandResult ApplyBrightness(int value)
    {
        if (value is < 0 or > 100)
        {
            return RuntimeCommandResult.Fail("El brillo debe estar entre 0 y 100.");
        }

        _brightness = value;
        _device?.SetBrightness(value);
        if (_user is not null)
        {
            var user = _user.UserId;
            TryStorage(() => _db.Preferences.SetInt32(user, BrightnessPreference, value));
        }

        PublishStatus();
        return RuntimeCommandResult.Success;
    }
}
