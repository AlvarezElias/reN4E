using ReN4.Web.Api;

namespace ReN4.Web.Editing;

/// <summary>How icons of the internet are asked for and drawn. It is kept while the editor is open.</summary>
public sealed class OnlineOptions
{
    public string Color { get; set; } = ApiClient.OnlineDefaultColor;

    public bool Animated { get; set; }
}

/// <summary>
/// The sources on the internet of one opening of the picker: which of them is asked, with which text, and what each one
/// answered. Nothing leaves the Mac until <see cref="SearchAsync"/>. It goes away with the picker, and its results with it.
/// </summary>
public sealed class OnlineImageSearch : IDisposable
{
    public const int IconifyMaxLength = 100;
    public const int GiphyMaxLength = 50;

    private readonly ApiClient _api;
    private readonly CancellationTokenSource _closed = new();
    private Task? _settings;
    private int _request;

    public OnlineImageSearch(ApiClient api, OnlineOptions options)
    {
        _api = api;
        Options = options;
        Iconify = new OnlineSource<OnlineIconRef>(IconifyMaxLength, FetchIconsAsync);
        Giphy = new OnlineSource<GiphyItem>(GiphyMaxLength, FetchGifsAsync);
        Iconify.Changed += Notify;
        Giphy.Changed += Notify;
    }

    public OnlineOptions Options { get; }

    public OnlineSource<OnlineIconRef> Iconify { get; }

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

        var icons = filter == ImageFilter.Gifs ? Task.CompletedTask : AskIconifyAsync(IconQuery.Translate(typed));
        var gifs = filter == ImageFilter.Icons ? Task.CompletedTask : AskGiphyAsync(typed);
        await Task.WhenAll(icons, gifs);
    }

    public Task RetryIconifyAsync() => Iconify.Term is { } term ? AskAgainAsync(() => AskIconifyAsync(term)) : Task.CompletedTask;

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
        return Iconify is { Sent: true, Term: { } term } ? Iconify.SearchAsync(term) : Task.CompletedTask;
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

    private async Task AskIconifyAsync(string term)
    {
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

    private async Task<ApiResult<IReadOnlyList<OnlineIconRef>>> FetchIconsAsync(string term, CancellationToken ct)
    {
        var animated = Options.Animated;
        string?[] prefixes = animated ? ["svg-spinners", "line-md"] : [null];
        var results = await Task.WhenAll(prefixes.Select(prefix => _api.SearchOnlineIconsAsync(term, prefix, ct: ct)));
        if (results.All(r => !r.IsOk)) return results[0].Fail<IReadOnlyList<OnlineIconRef>>();
        return ApiResult<IReadOnlyList<OnlineIconRef>>.Ok(
            [.. results.Where(r => r.IsOk).SelectMany(r => r.Value!.Icons).Where(i => !animated || i.Animated)]);
    }

    private async Task<ApiResult<IReadOnlyList<GiphyItem>>> FetchGifsAsync(string term, CancellationToken ct)
    {
        var result = await _api.SearchGiphyAsync(term, ct);
        return result.IsOk ? ApiResult<IReadOnlyList<GiphyItem>>.Ok(result.Value!.Items) : result.Fail<IReadOnlyList<GiphyItem>>();
    }

    private void Notify() => Changed?.Invoke();
}
