using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>How icons of the internet are asked for and drawn. It is kept while the editor is open.</summary>
public sealed class OnlineOptions
{
    public string Color { get; set; } = ApiClient.OnlineDefaultColor;

    public bool Animated { get; set; }

    /// <summary>«Relleno» or «Línea»; null shows both.</summary>
    public IconStyle? Style { get; set; }
}

/// <summary>The icons found for one idea of a search.</summary>
public sealed class IconGroup(PlannedGroup planned, IReadOnlyList<OnlineIconRef> found, IReadOnlyList<OnlineIconRef> icons)
{
    public PlannedGroup Planned => planned;

    /// <summary>Everything the collections answered, variants included.</summary>
    public IReadOnlyList<OnlineIconRef> Found => found;

    /// <summary>What can be shown: see <see cref="IconCollections.Arrange"/>.</summary>
    public IReadOnlyList<OnlineIconRef> Icons => icons;

    /// <summary>Rows of the grid on screen: two, and two more with each «Ver más».</summary>
    public int Rows { get; private set; } = 2;

    public IReadOnlyList<OnlineIconRef> Matching(IconStyle? style) =>
        style is null ? icons : [.. icons.Where(i => IconCollections.Variant(i.Prefix, i.Name).Style == style)];

    /// <summary>The icons of the rows on screen when a row holds <paramref name="columns"/>.</summary>
    public IReadOnlyList<OnlineIconRef> Visible(IconStyle? style, int columns) => [.. Matching(style).Take(Rows * columns)];

    public void More() => Rows += 2;
}

/// <summary>
/// The sources on the internet of one opening of the picker: which of them is asked, with which text, and what each one
/// answered. Nothing leaves the Mac until <see cref="SearchAsync"/>. It goes away with the picker, and its results with it.
/// </summary>
public sealed class OnlineImageSearch : IDisposable
{
    public const int IconifyMaxLength = 100;
    public const int GiphyMaxLength = 50;

    /// <summary>Icons asked for each name: enough to fill the rows once the variants are put together.</summary>
    public const int IconsPerTerm = 64;

    /// <summary>Searches of icons the host is doing at once, at most.</summary>
    public const int ParallelSearches = 3;

    private readonly ApiClient _api;
    private readonly CancellationTokenSource _closed = new();
    private readonly SemaphoreSlim _slots = new(ParallelSearches);
    /// <summary>What a search in every collection adds to; null searches the preferred ones.</summary>
    private IReadOnlyList<IconGroup>? _widened;
    private Task? _settings;
    private int _request;

    public OnlineImageSearch(ApiClient api, OnlineOptions options)
    {
        _api = api;
        Options = options;
        Iconify = new OnlineSource<IconGroup>(IconifyMaxLength, FetchIconsAsync);
        Giphy = new OnlineSource<GiphyItem>(GiphyMaxLength, FetchGifsAsync);
        Iconify.Changed += Notify;
        Giphy.Changed += Notify;
    }

    public OnlineOptions Options { get; }

    /// <summary>The results of Iconify, one group per idea.</summary>
    public OnlineSource<IconGroup> Iconify { get; }

    /// <summary>How the last text for Iconify was read.</summary>
    public IconPlan? Plan { get; private set; }

    /// <summary>Part of the last search of icons did not answer; what arrived is shown.</summary>
    public bool Partial { get; private set; }

    /// <summary>The icons on screen come from every collection.</summary>
    public bool AllCollections => _widened is not null;

    public OnlineSource<GiphyItem> Giphy { get; }

    /// <summary>Null while it is not known.</summary>
    public bool? IconifyEnabled { get; private set; }

    /// <summary>Why Iconify could not be turned on or off the last time.</summary>
    public string? IconifyError { get; private set; }

    /// <summary>GIPHY has a key. Null while it is not known.</summary>
    public bool? GiphyConnected { get; private set; }

    public IReadOnlyList<OnlineCollection> Collections { get; private set; } = [];

    public event Action? Changed;

    /// <summary>Reads both preferences from the host. It asks nothing of the internet.</summary>
    public Task LoadSettingsAsync()
    {
        // A preference that could not be read is asked again.
        if (_settings is null || _settings.IsCompleted && (IconifyEnabled is null || GiphyConnected is null)) _settings = ReadSettingsAsync();
        return _settings;
    }

    /// <summary>The names of the sources that would receive <paramref name="query"/> now.</summary>
    public IReadOnlyList<string> Receivers(string query, ImageFilter filter)
    {
        var typed = query.Trim();
        List<string> names = [];
        if (filter != ImageFilter.Gifs && IconifyEnabled == true && IconQuery.Translate(typed).Length <= IconifyMaxLength) names.Add("Iconify");
        if (filter != ImageFilter.Icons && GiphyConnected == true && typed.Length <= GiphyMaxLength) names.Add("GIPHY");
        return names;
    }

    /// <summary>What is written under the search field: who gets the text.</summary>
    public string Notice(string query, ImageFilter filter)
    {
        const string local = "Escribir busca en tu Mac.";
        if (IconifyEnabled is null && GiphyConnected is null) return local;
        var names = Receivers(query, filter);
        var notice = names.Count == 0
            ? $"{local} El botón no envía el texto a internet."
            : $"{local} El botón envía el texto a {string.Join(" y ", names)}.";
        if (filter != ImageFilter.Icons && GiphyConnected == true && query.Trim().Length > GiphyMaxLength)
        {
            notice += " GIPHY acepta hasta 50 caracteres. Acortá el texto para incluirlo.";
        }

        return notice;
    }

    /// <summary>Enter or «Buscar en internet»: asks the sources of the filter. The others keep what they had.</summary>
    public async Task SearchAsync(string query, ImageFilter filter)
    {
        var typed = query.Trim();
        if (typed.Length == 0) return;
        var request = ++_request;
        await LoadSettingsAsync();
        if (request != _request || _closed.IsCancellationRequested) return;

        var icons = filter == ImageFilter.Gifs ? Task.CompletedTask : AskIconifyAsync(IconQuery.Understand(typed));
        var gifs = filter == ImageFilter.Icons ? Task.CompletedTask : AskGiphyAsync(typed);
        await Task.WhenAll(icons, gifs);
    }

    public Task RetryIconifyAsync() => Iconify.Term is not null && Plan is { } plan ? AskAgainAsync(() => AskIconifyAsync(plan, _widened)) : Task.CompletedTask;

    /// <summary>«Buscar lo que escribí»: sends the text without reading anything into it.</summary>
    public Task SearchAsTypedAsync() =>
        Plan is { } plan ? AskAgainAsync(() => AskIconifyAsync(IconPlan.AsTyped(plan.Typed, literal: true))) : Task.CompletedTask;

    /// <summary>«Buscar en todas las colecciones»: one more search per idea, added to what is already there.</summary>
    public Task SearchAllCollectionsAsync()
    {
        if (Plan is not { } plan || !Iconify.Sent || AllCollections || Options.Animated) return Task.CompletedTask;
        var found = Iconify.Shown;
        return AskAgainAsync(() => AskIconifyAsync(plan, found));
    }

    public void SetStyle(IconStyle? style)
    {
        Options.Style = style;
        Notify();
    }

    public void More(IconGroup group)
    {
        group.More();
        Notify();
    }

    public Task RetryGiphyAsync() => Giphy.Term is { } term ? AskAgainAsync(() => AskGiphyAsync(term)) : Task.CompletedTask;

    /// <summary>The field was emptied: the results go away, also the ones still on their way.</summary>
    public void Clear()
    {
        _request++;
        Iconify.Reset();
        Giphy.Reset();
    }

    /// <summary>«Solo animados» sends Iconify again the last text it received.</summary>
    public Task SetAnimatedAsync(bool animated)
    {
        if (Options.Animated == animated) return Task.CompletedTask;
        Options.Animated = animated;
        Notify();
        return Iconify.Sent && Plan is { } plan ? AskIconifyAsync(plan) : Task.CompletedTask;
    }

    /// <summary>Redraws the icons already listed.</summary>
    public void SetColor(string? color)
    {
        Options.Color = (color ?? ApiClient.OnlineDefaultColor).ToLowerInvariant();
        Notify();
    }

    /// <summary>Returns why the preference could not be changed, or null.</summary>
    public async Task<string?> SetIconifyAsync(bool enabled)
    {
        var result = await _api.SetOnlineIconsEnabledAsync(enabled, CancellationToken.None);
        IconifyError = result.IsOk ? null : result.Message ?? "No se pudo cambiar la preferencia.";
        if (!result.IsOk)
        {
            Notify();
            return IconifyError;
        }

        IconifyEnabled = result.Value!.Enabled;
        Iconify.Reset();
        Notify();
        return null;
    }

    /// <summary>Saves the key of GIPHY, or deletes it when null. Returns why it could not, or null.</summary>
    public async Task<string?> ConfigureGiphyAsync(string? key)
    {
        var result = await _api.ConfigureGiphyAsync(key, CancellationToken.None);
        if (!result.IsOk) return result.Message ?? "No se pudo cambiar la clave de GIPHY.";
        GiphyConnected = result.Value!.Enabled;
        Giphy.Reset();
        Notify();
        return null;
    }

    public void Dispose()
    {
        _request++;
        _closed.Cancel();
        Iconify.Cancel();
        Giphy.Cancel();
    }

    private async Task ReadSettingsAsync()
    {
        try
        {
            var icons = _api.GetOnlineIconSettingsAsync(_closed.Token);
            var gifs = _api.GiphySettingsAsync(_closed.Token);
            IconifyEnabled = (await icons).Value?.Enabled;
            GiphyConnected = (await gifs).Value?.Enabled;
            Notify();
        }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested)
        {
        }
    }

    private async Task AskAgainAsync(Func<Task> ask)
    {
        var request = _request;
        await LoadSettingsAsync();
        if (request == _request && !_closed.IsCancellationRequested) await ask();
    }

    private async Task AskIconifyAsync(IconPlan plan, IReadOnlyList<IconGroup>? widened = null)
    {
        Plan = plan;
        _widened = widened;
        Partial = false;
        var term = plan.Term;
        switch (IconifyEnabled)
        {
            case true:
                await Iconify.SearchAsync(term);
                // The author and the licence of what was found.
                if (Iconify.State == OnlineState.Results && Collections.Count == 0) await ReadCollectionsAsync();
                break;
            case false:
                Iconify.Refuse(term, OnlineState.Off);
                break;
            default:
                Iconify.Refuse(term, OnlineState.Failed, "No se pudo comprobar la configuración.");
                break;
        }
    }

    private Task AskGiphyAsync(string term)
    {
        if (GiphyConnected == true) return Giphy.SearchAsync(term);
        if (GiphyConnected == false) Giphy.Refuse(term, OnlineState.Off);
        else Giphy.Refuse(term, OnlineState.Failed, "No se pudo comprobar la configuración.");
        return Task.CompletedTask;
    }

    private async Task ReadCollectionsAsync()
    {
        try
        {
            var result = await _api.GetOnlineCollectionsAsync(_closed.Token);
            if (!result.IsOk) return;
            Collections = result.Value!.Collections;
            Notify();
        }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested)
        {
        }
    }

    // The source hands over the first name; the whole plan is what gets searched, all of it under the same cancellation.
    private async Task<ApiResult<IReadOnlyList<IconGroup>>> FetchIconsAsync(string term, CancellationToken ct)
    {
        var plan = Plan!;
        var widened = _widened;
        var animated = Options.Animated;
        IReadOnlyList<PlannedGroup> asked = plan.Written is { } written ? [.. plan.Groups, written] : plan.Groups;
        var answers = await Task.WhenAll(asked.Select(group => AskGroupAsync(group, group == plan.Written, widened, animated, ct)));
        ct.ThrowIfCancellationRequested();

        var results = asked.Zip(answers, (group, answer) => (Group: group, Found: (IReadOnlyList<OnlineIconRef>)
            [.. answer.Where(r => r.IsOk).SelectMany(r => r.Value!.Icons).Where(i => !animated || i.Animated)])).ToList();
        // The word as typed goes after the ideas it might have meant, unless some icon is called exactly that.
        var exact = plan.Written is { } word && results[^1].Found.Any(i => IconCollections.IsNamed(i.Prefix, i.Name, word.Terms[0]));
        if (exact) results = [results[^1], .. results[..^1]];

        List<IconGroup> groups = [];
        var listed = new HashSet<(string, string)>();
        foreach (var (group, found) in results)
        {
            var names = group == plan.Written ? IconCollections.Spellings(group.Terms[0]) : group.Terms;
            // An icon belongs to the first idea that has it.
            var icons = IconCollections.Arrange(found, names).Where(i => listed.Add((i.Prefix, i.Name))).ToList();
            if (icons.Count > 0) groups.Add(new IconGroup(group, found, icons));
        }

        var failures = answers.SelectMany(r => r).Where(r => !r.IsOk).ToList();
        if (groups.Count == 0 && failures.Count > 0) return failures[0].Fail<IReadOnlyList<IconGroup>>();
        Partial = failures.Count > 0;
        Plan = plan with { WrittenFound = exact };
        return ApiResult<IReadOnlyList<IconGroup>>.Ok(groups);
    }

    private async Task<IReadOnlyList<ApiResult<OnlineSearchResult>>> AskGroupAsync(
        PlannedGroup group, bool asWritten, IReadOnlyList<IconGroup>? widened, bool animated, CancellationToken ct)
    {
        if (widened is not null)
        {
            var kept = widened.FirstOrDefault(g => g.Planned == group)?.Found ?? [];
            return [ApiResult<OnlineSearchResult>.Ok(new OnlineSearchResult(kept)), await AskHostAsync(group.Terms[0], null, ct)];
        }

        var collections = animated ? IconCollections.Animated : asWritten ? IconCollections.Written : IconCollections.Preferred;
        var results = await Task.WhenAll(group.Terms.Select(name => AskHostAsync(name, collections, ct)));
        // Nothing in the good collections: the first name is looked for in all of them.
        var nothing = results.Any(r => r.IsOk) && results.All(r => !r.IsOk || r.Value!.Icons.Count == 0);
        // The guess costs one search and no more.
        return nothing && !animated && !asWritten ? [.. results, await AskHostAsync(group.Terms[0], null, ct)] : results;
    }

    private async Task<ApiResult<OnlineSearchResult>> AskHostAsync(string name, IReadOnlyList<string>? prefixes, CancellationToken ct)
    {
        await _slots.WaitAsync(ct);
        try
        {
            return prefixes is null
                ? await _api.SearchOnlineIconsAsync(name, null, IconsPerTerm, ct)
                : await _api.SearchOnlineIconsInAsync(name, prefixes, IconsPerTerm, ct);
        }
        finally
        {
            _slots.Release();
        }
    }

    private async Task<ApiResult<IReadOnlyList<GiphyItem>>> FetchGifsAsync(string term, CancellationToken ct)
    {
        var result = await _api.SearchGiphyAsync(term, ct);
        return result.IsOk ? ApiResult<IReadOnlyList<GiphyItem>>.Ok(result.Value!.Items) : result.Fail<IReadOnlyList<GiphyItem>>();
    }

    private void Notify() => Changed?.Invoke();
}
