using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using ReN4.Core.Model;
using ReN4.Core.Storage;
using ReN4.Core.Variables;
using ReN4.Engine.Device;
using ReN4.Rendering;
using CoreIcon = ReN4.Core.Model.IconSpec;
using RenderBackground = ReN4.Rendering.BackgroundSpec;
using RenderIcon = ReN4.Rendering.IconSpec;

namespace ReN4.Engine.Painting;

internal abstract record SurfaceArt(string Key);

internal sealed record StaticArt(string Key, byte[] Jpeg) : SurfaceArt(Key);

internal sealed record AnimatedArt(string Key, IReadOnlyList<KeyFrame> Frames, int RepeatCount) : SurfaceArt(Key)
{
    // Consumed on the first paint only. Cached art must not report the original preparation time again.
    public GifPreparation? Preparation { get; set; }
}

internal sealed record GifPreparation(long Started, long Ready, TimeSpan Decode, TimeSpan Compose);

/// <summary>
/// Turns key and zone definitions into JPEGs (or animation frames), cached by what they look like. A broken icon
/// becomes a visible warning on the key, never an exception.
/// </summary>
internal sealed class ArtBuilder(DeckGeometry geometry, IProfileFileStore files,
    Func<string, string, CancellationToken, Task<byte[]?>>? loadGiphy = null, Action<Surface>? repaint = null, bool traceGif = false)
{
    public bool TraceGif => traceGif;
    private const int MaxCachedArts = 160;
    private const long CacheBytes = 64L * 1024 * 1024;
    private const int DefaultMaxFps = 15;
    private static readonly RgbColor WarningBackground = new(0x7F, 0x1D, 0x1D);
    private static readonly RgbColor LevelBackground = new(0x1E, 0x3A, 0x5F);

    private readonly Dictionary<string, SurfaceArt> _arts = [];
    private readonly Dictionary<(string Profile, string Path), byte[]?> _assets = [];
    private IProfileFileStore _files = files;

    /// <summary>Points at another user's profiles and forgets everything cached.</summary>
    public void Rebind(IProfileFileStore newFiles)
    {
        StopStreams();
        _files = newFiles;
        _assets.Clear();
        _arts.Clear();
    }

    /// <summary>Forgets the icon files of one profile, after it changed on disk.</summary>
    public void InvalidateAssets(string profileId)
    {
        foreach (var surface in _streams.Where(x => x.Value.Profile == profileId).Select(x => x.Key).ToArray()) Stop(surface);
        foreach (var key in _assets.Keys.Where(k => k.Profile == profileId).ToList())
        {
            _assets.Remove(key);
        }
    }

    public Task<SurfaceArt> BuildKeyAsync(ActiveView? view, KeySpec? spec, CancellationToken ct, int index = 0) =>
        BuildAsync(index, DeckSurfaceKind.Key, view, spec?.Title, spec?.Icon, spec?.Style, ct);

    /// <summary>A strip zone shows the title and icon of the knob below it: zones themselves only carry a tap action,
    /// and a zone without one does what pressing that knob does.</summary>
    public Task<SurfaceArt> BuildZoneAsync(ActiveView? view, KnobSpec? knob, KeyStyle? style, CancellationToken ct, int index = 0) =>
        BuildAsync(index, DeckSurfaceKind.Zone, view, knob?.Title, knob?.Icon, style, ct, ZoneSymbol.For(knob));

    private readonly Dictionary<ZoneSymbol, byte[]> _symbols = [];

    private byte[]? SymbolImage(ZoneSymbol symbol)
    {
        if (_symbols.TryGetValue(symbol, out var data)) return data;
        var body = $"""<path d="{symbol.Path}" fill="none" stroke="{symbol.Color}" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/>""";
        var png = SvgIconRasterizer.RenderPng(body, 112, 112, symbol.Color, 112).Value;
        if (png is not null) _symbols[symbol] = png;
        return png;
    }

    /// <summary>Keeps the cache bounded: when it grows too much, only what is on screen stays.</summary>
    public void Trim(IEnumerable<SurfaceArt> inUse)
    {
        // The editor can now reuse many large GIFs across pages and states.
        if (_assets.Values.Sum(a => (long)(a?.Length ?? 0)) > CacheBytes) _assets.Clear();
        if (_arts.Count <= MaxCachedArts && _arts.Values.Sum(a => a switch
            {
                AnimatedArt animated => animated.Frames.Sum(f => (long)f.Jpeg.Length),
                StaticArt still => still.Jpeg.Length,
                _ => 0L,
            }) <= CacheBytes)
        {
            return;
        }

        var keep = inUse.DistinctBy(a => a.Key).ToDictionary(a => a.Key);
        _arts.Clear();
        foreach (var (key, art) in keep)
        {
            _arts[key] = art;
        }
    }

    private async Task<SurfaceArt> BuildAsync(
        int index, DeckSurfaceKind kind, ActiveView? view, string? title, CoreIcon? icon, KeyStyle? style, CancellationToken ct, ZoneSymbol? symbol = null)
    {
        var started = traceGif ? Stopwatch.GetTimestamp() : 0;
        var variables = view?.Profile.Variables;
        var text = string.IsNullOrEmpty(title) ? null : VariableExpander.Expand(title, variables);
        byte[]? iconBytes = symbol is null ? null : SymbolImage(symbol);
        string? problem = null;
        if (view is not null && icon?.File is { Length: > 0 } file)
        {
            iconBytes = await ReadAssetAsync(view.ProfileId, file, ct).ConfigureAwait(false);
            if (iconBytes is null)
            {
                problem = "Falta el icono";
            }
        }

        var request = MakeRequest(kind, text, style);
        var fit = icon?.Fit == "cover" ? IconFit.Cover : IconFit.Contain;
        var maxFps = icon?.MaxFps ?? DefaultMaxFps;
        var key = KeyFor(kind, request, text, style, iconBytes, problem, fit, maxFps);
        var surface = new Surface(kind, index);
        if (view is not null && icon?.GiphyId is { } id && CoreIcon.ValidGiphyId(id))
        {
            return await StreamAsync(surface, view.UserId, view.ProfileId, id, key, request, fit, maxFps).ConfigureAwait(false);
        }
        Stop(surface);
        if (_arts.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var art = Render(key, request, iconBytes, fit, maxFps, problem, ct, started);
        _arts[key] = art;
        return art;
    }

    // Only the live surface owns its playback frames. No remote content enters the profile or art cache.
    private sealed record Playback(string Profile, string Key, CancellationTokenSource Stop, Task<SurfaceArt> Result);
    private readonly Dictionary<Surface, Playback> _streams = [];

    private void Stop(Surface surface)
    {
        if (!_streams.Remove(surface, out var stream)) return;
        stream.Stop.Cancel();
        stream.Stop.Dispose();
    }

    public void StopStreams()
    {
        foreach (var surface in _streams.Keys.ToArray()) Stop(surface);
    }

    private async Task<SurfaceArt> StreamAsync(Surface surface, string user, string profile, string id, string key, KeyRenderRequest request, IconFit fit, int fps)
    {
        key = $"giphy:{user}:{id}:{key}";
        if (!_streams.TryGetValue(surface, out var stream) || stream.Profile != profile || stream.Key != key)
        {
            Stop(surface);
            var stop = new CancellationTokenSource();
            var token = stop.Token;
            var started = traceGif ? Stopwatch.GetTimestamp() : 0;
            // Network and decoding run outside the engine lock. Completion requests a fresh read of the current view.
            var result = Task.Run(async () =>
            {
                try
                {
                    if (loadGiphy is not null && await loadGiphy(user, id, token).ConfigureAwait(false) is { } bytes)
                        return Render(key, request, bytes, fit, fps, null, token, started);
                }
                catch (Exception) when (!token.IsCancellationRequested) { }
                return Warning(key, request, "GIPHY sin acceso");
            }, token);
            _streams[surface] = stream = new Playback(profile, key, stop, result);
            _ = result.ContinueWith(_ => repaint?.Invoke(surface), token, TaskContinuationOptions.None, TaskScheduler.Default);
        }
        if (stream.Result.IsCompletedSuccessfully) return await stream.Result.ConfigureAwait(false);
        return Render(key + ":pending", request, null, fit, fps, null, CancellationToken.None);
    }

    private async Task<byte[]?> ReadAssetAsync(string profileId, string path, CancellationToken ct)
    {
        if (_assets.TryGetValue((profileId, path), out var known))
        {
            return known;
        }

        byte[]? bytes = null;
        try
        {
            bytes = await _files.ReadAsync(profileId, path, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // An unsafe path or a file we cannot read shows up as a missing icon.
        }

        _assets[(profileId, path)] = bytes;
        return bytes;
    }

    private KeyRenderRequest MakeRequest(DeckSurfaceKind kind, string? title, KeyStyle? style)
    {
        var size = kind == DeckSurfaceKind.Key ? geometry.KeySize : geometry.ZoneSize;
        var background = RenderBackground.Solid(RgbColor.Black);
        if (style?.Background is { } bg)
        {
            if (!bg.IsGradient && RgbColor.TryParse(bg.Color, out var solid))
            {
                background = RenderBackground.Solid(solid);
            }
            else if (bg.IsGradient && RgbColor.TryParse(bg.From, out var from) && RgbColor.TryParse(bg.To, out var to))
            {
                background = RenderBackground.Gradient(from, to);
            }
        }

        TitleSpec? titleSpec = null;
        if (title is not null && style?.ShowTitle != false)
        {
            var position = style?.TitlePosition switch
            {
                "top" => TitlePosition.Top,
                "middle" => TitlePosition.Middle,
                _ => TitlePosition.Bottom,
            };
            titleSpec = new TitleSpec
            {
                Text = title,
                Color = RgbColor.TryParse(style?.TitleColor, out var color) ? color : RgbColor.White,
                Size = style?.TitleSize ?? 18,
                Position = position,
            };
        }

        return new KeyRenderRequest
        {
            Width = size.Width,
            Height = size.Height,
            Rotation = geometry.Rotation,
            Background = background,
            Title = titleSpec,
        };
    }

    private static string KeyFor(
        DeckSurfaceKind kind, KeyRenderRequest request, string? title, KeyStyle? style,
        byte[]? iconBytes, string? problem, IconFit fit, int maxFps)
    {
        var background = request.Background;
        var text = new StringBuilder()
            .Append(kind).Append('|').Append(request.Width).Append('x').Append(request.Height).Append('|').Append(request.Rotation)
            .Append('|').Append(background.From).Append('>').Append(background.To?.ToString() ?? "")
            .Append('|').Append(title ?? "\0").Append('|').Append(request.Title?.Color.ToString() ?? "")
            .Append('|').Append(request.Title?.Size).Append('|').Append(request.Title?.Position)
            .Append('|').Append(style?.ShowTitle).Append('|').Append(fit).Append('|').Append(maxFps)
            .Append('|').Append(problem ?? "")
            .Append('|').Append(iconBytes is null ? "" : Convert.ToHexString(SHA256.HashData(iconBytes)));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private SurfaceArt Render(string key, KeyRenderRequest request, byte[]? iconBytes, IconFit fit, int maxFps, string? problem, CancellationToken ct, long started = 0)
    {
        if (problem is not null)
        {
            return Warning(key, request, problem);
        }

        var withIcon = iconBytes is null ? request : request with { Icon = new RenderIcon { Data = iconBytes, Fit = fit } };
        if (iconBytes is not null && LooksAnimated(iconBytes))
        {
            GifPreparation? preparation = null;
            var converted = PanelAnimation.Render(withIcon, maxFps, ct: ct, timing: traceGif
                ? (decode, compose) => preparation = new GifPreparation(started, Stopwatch.GetTimestamp(), decode, compose)
                : null);
            if (converted.Value is not { } animation) return Warning(key, request, "Icono no válido");
            return animation.Frames.Count > 1
                ? new AnimatedArt(key, animation.Frames, animation.RepeatCount) { Preparation = preparation }
                : new StaticArt(key, animation.Frames[0].Jpeg);
        }

        var rendered = KeyRenderer.Render(withIcon);
        return rendered.IsSuccess
            ? new StaticArt(key, rendered.Value!.Jpeg)
            : Warning(key, request, "Icono no válido");
    }

    /// <summary>A plain screen such as "Volumen 42 %", shown for a moment while a knob turns.</summary>
    public byte[]? BuildLevel(DeckSurfaceKind kind, string label, int? percent, bool muted)
    {
        var value = muted ? "Silencio" : percent is { } p ? $"{p} %" : "—";
        var request = MakeRequest(kind, null, null) with
        {
            Background = RenderBackground.Solid(LevelBackground),
            Title = new TitleSpec { Text = label + "\n" + value, Color = RgbColor.White, Size = 22, Position = TitlePosition.Middle },
        };
        var rendered = KeyRenderer.Render(request);
        return rendered.IsSuccess ? rendered.Value!.Jpeg : null;
    }

    /// <summary>A dark red key that says what is wrong, so a bad icon is noticed without opening the editor.</summary>
    private static SurfaceArt Warning(string key, KeyRenderRequest request, string message)
    {
        var warning = request with
        {
            Icon = null,
            Background = RenderBackground.Solid(WarningBackground),
            Title = new TitleSpec { Text = message, Color = RgbColor.White, Size = 14, Position = TitlePosition.Middle },
        };
        var rendered = KeyRenderer.Render(warning);
        if (rendered.IsSuccess)
        {
            return new StaticArt(key, rendered.Value!.Jpeg);
        }

        var plain = KeyRenderer.Render(request with { Icon = null, Title = null, Background = RenderBackground.Solid(WarningBackground) });
        return new StaticArt(key, plain.Value!.Jpeg);
    }

    private static bool LooksAnimated(ReadOnlySpan<byte> data) =>
        data.StartsWith("GIF8"u8)
        || (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8));
}
