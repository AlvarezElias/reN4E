using ReN4.Core.Actions;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Core.Storage;
using ReN4.Platform.MacOS;
using ReN4.Storage;
using ReN4.Engine.Actions;
using ReN4.Engine.Watching;

namespace ReN4.Engine;

// Profiles, the active selection, painting and status. Every method here runs with the state gate held.
public sealed partial class DeckEngine
{
    private readonly PressCycles _cycles = new();

    private async Task LoadUserAsync(UserContext user, CancellationToken ct)
    {
        _user = user;
        _files = new DiskProfileFileStore(user.ProfilesDirectory);
        _store = new ProfileStore(_files, layout: _geometry?.Layout ?? PanelLayout.N4);
        _loaded.Clear();
        _pending.Clear();
        lock (_dirtyLock)
        {
            _dirty.Clear();
        }

        if (_changes is not null)
        {
            _changes.Changed -= OnProfileChanged;
            _changes.Dispose();
        }

        _changes = (_deps.WatcherFactory ?? (path => new FileSystemProfileWatcher(path)))(user.ProfilesDirectory);
        _changes.Changed += OnProfileChanged;

        foreach (var id in await _files.ListProfilesAsync(ct).ConfigureAwait(false))
        {
            _loaded[id] = await _store.LoadAsync(id, ct).ConfigureAwait(false);
        }

        RecomputePending();
        _brightness = _db.Preferences.GetInt32(user.UserId, BrightnessPreference) ?? _options.DefaultBrightness;
        _device?.SetBrightness(_brightness);
        _painter?.Art.Rebind(_files);

        _manual = null;
        _autoProfileId = null;
        _pageIndex = 0;
        RestoreSelection();
    }

    /// <summary>Picks what the deck shows: the stored choice for this user and device, else the first usable profile.</summary>
    private void RestoreSelection()
    {
        var record = _lastSerial is null || _user is null ? null : _db.Devices.Get(_user.UserId, _lastSerial);
        if (record?.ProfileId is { } storedId && IsUsable(storedId))
        {
            var pages = _loaded[storedId].Profile!.Pages;
            var index = record.PageId is null ? -1 : pages.ToList().FindIndex(p => p.Id == record.PageId);
            _manual = new Selection(storedId, pages[Math.Max(index, 0)].Id);
            _pageIndex = Math.Max(index, 0);
        }
        else if (FirstUsableProfile() is { } first)
        {
            _manual = new Selection(first, _loaded[first].Profile!.Pages[0].Id);
            _pageIndex = 0;
        }
        else
        {
            _manual = null;
            _pageIndex = 0;
        }

        _autoProfileId = null;
        RefreshView();
    }

    private bool IsUsable(string profileId) =>
        _loaded.TryGetValue(profileId, out var r) && r.Profile is { Pages.Count: > 0 };

    private string? FirstUsableProfile() =>
        _loaded.Keys.Order(StringComparer.Ordinal).FirstOrDefault(IsUsable);

    /// <summary>Rebuilds the snapshot the HID thread reads from the current selection.</summary>
    private void RefreshView()
    {
        var id = _autoProfileId ?? _manual?.ProfileId;
        if (_user is not null && id is not null && IsUsable(id))
        {
            var profile = _loaded[id].Profile!;
            _pageIndex = Math.Clamp(_pageIndex, 0, profile.Pages.Count - 1);
            Volatile.Write(ref _view, new ActiveView(_user.UserId, id, profile, _pageIndex, _cycles));
        }
        else
        {
            Volatile.Write(ref _view, null);
        }
    }

    private async Task RepaintAsync(bool force = false)
    {
        if (_painter is not { } painter || !_displayAwake) return;
        WatchVisibleControls(painter.Geometry);
        await painter.PaintAsync(_view, force, _shutdown.Token).ConfigureAwait(false);
    }

    /// <summary>Stores what the user chose (not what an app rule switched to) for this user and device.</summary>
    private void PersistSelection()
    {
        if (_user is null || _lastSerial is null || _manual is null)
        {
            return;
        }

        var (user, serial, manual) = (_user.UserId, _lastSerial, _manual);
        TryStorage(() => _db.Devices.Set(user, serial, manual.ProfileId, manual.PageId));
    }

    private async Task SelectAsync(string profileId, int pageIndex)
    {
        var pageId = _loaded[profileId].Profile!.Pages[pageIndex].Id;
        _manual = new Selection(profileId, pageId);
        _autoProfileId = null;
        _pageIndex = pageIndex;
        PersistSelection();
        RefreshView();
        await RepaintAsync().ConfigureAwait(false);
        PublishStatus();
    }

    private async Task SetPageAsync(int pageIndex)
    {
        _pageIndex = pageIndex;
        RefreshView();
        if (_autoProfileId is null && _manual is not null && Volatile.Read(ref _view) is { } view)
        {
            _manual = _manual with { PageId = view.Page.Id };
            PersistSelection();
        }

        await RepaintAsync().ConfigureAwait(false);
        PublishStatus();
    }

    // ---- Profile rules by app ----

    private void OnFrontmostChanged(object? sender, FrontmostAppChange change) =>
        SpawnState(async () =>
        {
            _frontmost = change.Current;
            await EvaluateAppRuleAsync().ConfigureAwait(false);
            await UpdateFrontmostStatesAsync().ConfigureAwait(false);
            PublishStatus();
        });

    /// <summary>
    /// An app that a profile lists in <c>activateWhen.apps</c> brings that profile up. When the app leaves the front,
    /// the profile the user had chosen by hand comes back. A manual choice made in between wins.
    /// </summary>
    private async Task EvaluateAppRuleAsync()
    {
        var match = _frontmost is null ? null : ProfileFor(_frontmost);
        var effective = _autoProfileId ?? _manual?.ProfileId;
        if (match is not null)
        {
            if (match == effective)
            {
                return;
            }

            _autoProfileId = match;
            _pageIndex = 0;
        }
        else if (_autoProfileId is not null)
        {
            _autoProfileId = null;
            _pageIndex = _manual is null || !IsUsable(_manual.ProfileId)
                ? 0
                : Math.Max(_loaded[_manual.ProfileId].Profile!.Pages.ToList().FindIndex(p => p.Id == _manual.PageId), 0);
        }
        else
        {
            return;
        }

        RefreshView();
        await RepaintAsync().ConfigureAwait(false);
    }

    private string? ProfileFor(string bundleId)
    {
        var candidates = _loaded
            .Where(p => p.Value.Profile is { Pages.Count: > 0 } profile
                        && profile.ActivateWhen?.Apps?.Contains(bundleId, StringComparer.OrdinalIgnoreCase) == true)
            .Select(p => p.Key)
            .Order(StringComparer.Ordinal)
            .ToList();
        var effective = _autoProfileId ?? _manual?.ProfileId;
        return effective is not null && candidates.Contains(effective) ? effective : candidates.FirstOrDefault();
    }

    // ---- Reloading ----

    private void OnProfileChanged(string profileId)
    {
        lock (_dirtyLock)
        {
            _dirty.Add(profileId);
        }

        // Each change pushes the reload back, so a burst of writes becomes one reload.
        _reloadTimer?.Change(_options.ReloadDebounce, Timeout.InfiniteTimeSpan);
    }

    private void OnReloadDue()
    {
        string[] ids;
        lock (_dirtyLock)
        {
            ids = [.. _dirty];
            _dirty.Clear();
        }

        if (ids.Length == 0)
        {
            return;
        }

        SpawnState(async () =>
        {
            // An empty id means the watcher lost track: look at everything, including profiles that just appeared.
            var targets = ids.Contains("")
                ? _loaded.Keys.Concat(await ListProfileIdsAsync().ConfigureAwait(false)).ToArray()
                : ids;
            foreach (var id in targets.Distinct())
            {
                await ReloadAsync(id, fromWatcher: true).ConfigureAwait(false);
            }
        });
    }

    private async Task<IReadOnlyList<string>> ListProfileIdsAsync() =>
        _files is null ? [] : await _files.ListProfilesAsync(_shutdown.Token).ConfigureAwait(false);

    /// <summary>
    /// Re-reads a profile. A file with errors keeps the last valid version running. When the watcher reports a change
    /// that left the profile file as it was (an icon changed), the keys are redrawn without a reload event.
    /// </summary>
    private async Task<ProfileLoadResult> ReloadAsync(string profileId, bool fromWatcher)
    {
        var previous = _loaded.GetValueOrDefault(profileId);
        var result = await _store!.LoadAsync(profileId, _shutdown.Token).ConfigureAwait(false);
        var activeId = _autoProfileId ?? _manual?.ProfileId;
        var viewBefore = Volatile.Read(ref _view);

        _painter?.Art.InvalidateAssets(profileId);
        if (result.Status == LoadStatus.NotFound)
        {
            _loaded.Remove(profileId);
            _pending.Remove(profileId);
        }
        else
        {
            _loaded[profileId] = result;
            _pending[profileId] = CountPending(result.Profile, ApprovedHashes());
        }

        var unchanged = fromWatcher && previous is not null
            && previous.Revision == result.Revision && previous.Status == result.Status;

        if (profileId == activeId)
        {
            if (!IsUsable(profileId))
            {
                await FallBackAsync().ConfigureAwait(false);
            }
            else
            {
                if (viewBefore?.Page.Id is { } pageId)
                {
                    var index = result.Profile!.Pages.ToList().FindIndex(p => p.Id == pageId);
                    _pageIndex = Math.Max(index, 0);
                }

                RefreshView();
                await RepaintAsync().ConfigureAwait(false);
            }
        }
        else if (_manual is null && IsUsable(profileId))
        {
            // The first profile to appear becomes the one on screen.
            await FallBackAsync().ConfigureAwait(false);
        }

        if (!unchanged)
        {
            Emit(new ProfileReloadedEvent
            {
                At = _time.GetUtcNow(),
                ProfileId = profileId,
                Revision = result.Revision,
                KeptPrevious = result.Status == LoadStatus.UsingLastValid,
                Issues = result.Issues,
            });
            PublishStatus();
        }

        return result;
    }

    private async Task FallBackAsync()
    {
        _autoProfileId = null;
        _pageIndex = 0;
        if (FirstUsableProfile() is { } first)
        {
            _manual = new Selection(first, _loaded[first].Profile!.Pages[0].Id);
            PersistSelection();
        }
        else
        {
            _manual = null;
        }

        RefreshView();
        await RepaintAsync().ConfigureAwait(false);
    }

    // ---- Status ----

    private HashSet<string> ApprovedHashes()
    {
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        if (_user is not null)
        {
            TryStorage(() =>
            {
                foreach (var approval in _db.Approvals.List(_user.UserId))
                {
                    hashes.Add(approval.ContentHash);
                }
            });
        }

        return hashes;
    }

    private void RecomputePending()
    {
        var approved = ApprovedHashes();
        _pending.Clear();
        foreach (var (id, result) in _loaded)
        {
            _pending[id] = CountPending(result.Profile, approved);
        }
    }

    private static int CountPending(Profile? profile, HashSet<string> approved) =>
        profile is null
            ? 0
            : TopLevelActions(profile).Count(a => a.IsSensitive && !ActionApproval.IsApproved(a, profile.Variables, approved.Contains));

    private static IEnumerable<ProfileAction> TopLevelActions(Profile profile)
    {
        foreach (var page in profile.Pages)
        {
            foreach (var key in page.Keys?.Values ?? [])
            {
                foreach (var state in key.States ?? [])
                {
                    if (state.OnPress is { } press) yield return press;
                }

                foreach (var action in new[] { key.OnPress, key.OnRelease, key.OnLongPress })
                {
                    if (action is not null) yield return action;
                }
            }

            foreach (var action in ControlActions(page.Knobs, page.Strip)) yield return action;
        }

        foreach (var action in ControlActions(profile.Knobs, profile.Strip)) yield return action;
    }

    private static IEnumerable<ProfileAction> ControlActions(IReadOnlyDictionary<string, KnobSpec>? knobs, StripSpec? strip)
    {
        foreach (var knob in knobs?.Values ?? [])
        {
            foreach (var state in knob.States ?? [])
            {
                if (state.OnPress is { } press) yield return press;
            }

            foreach (var action in new[] { knob.OnRotateLeft, knob.OnRotateRight, knob.OnPress })
            {
                if (action is not null) yield return action;
            }
        }

        if (strip is null) yield break;
        foreach (var zone in strip.Zones?.Values ?? [])
        {
            if (zone.OnTap is not null) yield return zone.OnTap;
        }

        foreach (var action in new[] { strip.OnSwipeLeft, strip.OnSwipeRight })
        {
            if (action is not null) yield return action;
        }
    }

    private void PublishStatus()
    {
        var view = Volatile.Read(ref _view);
        var device = _device;
        var summaries = _loaded
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new ProfileSummary
            {
                Id = p.Key,
                Name = string.IsNullOrWhiteSpace(p.Value.Profile?.Name) ? p.Key : p.Value.Profile!.Name,
                Revision = p.Value.Revision,
                Errors = p.Value.Issues.Count(i => i.Severity == ReN4.Core.Validation.IssueSeverity.Error),
                Warnings = p.Value.Issues.Count(i => i.Severity == ReN4.Core.Validation.IssueSeverity.Warning),
                PendingApprovals = _pending.GetValueOrDefault(p.Key),
            })
            .ToList();

        var status = new RuntimeStatus
        {
            UserId = _user?.UserId ?? _options.UserId ?? ReN4.Storage.UserId.Owner,
            Device = new DeviceStatus
            {
                Connection = _connection,
                ModelName = device?.ModelName,
                Serial = device?.Serial,
                Firmware = device?.Firmware,
                Brightness = _brightness,
            },
            ActiveProfileId = view?.ProfileId,
            ActivePageId = view?.Page.Id,
            FrontmostApp = _frontmost,
            Profiles = summaries,
        };
        Volatile.Write(ref _status, status);
        Emit(new StatusChangedEvent { At = _time.GetUtcNow(), Status = status });
    }
}
