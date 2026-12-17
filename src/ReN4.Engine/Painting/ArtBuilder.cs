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

internal sealed record AnimatedArt(string Key, IReadOnlyList<KeyFrame> Frames, int RepeatCount) : SurfaceArt(Key);

/// <summary>
/// Turns key and zone definitions into JPEGs (or animation frames), cached by what they look like. A broken icon
/// becomes a visible warning on the key, never an exception.
/// </summary>
internal sealed class ArtBuilder(DeckGeometry geometry, IProfileFileStore files)
{
    private const int MaxCachedArts = 160;
    private const int DefaultMaxFps = 15;
    private static readonly RgbColor WarningBackground = new(0x7F, 0x1D, 0x1D);
    private static readonly RgbColor LevelBackground = new(0x1E, 0x3A, 0x5F);

    private readonly Dictionary<string, SurfaceArt> _arts = [];
    private readonly Dictionary<(string Profile, string Path), byte[]?> _assets = [];
    private IProfileFileStore _files = files;

    /// <summary>Points at another user's profiles and forgets everything cached.</summary>
    public void Rebind(IProfileFileStore newFiles)
    {
        _files = newFiles;
        _assets.Clear();
        _arts.Clear();
    }

    /// <summary>Forgets the icon files of one profile, after it changed on disk.</summary>
    public void InvalidateAssets(string profileId)
    {
        foreach (var key in _assets.Keys.Where(k => k.Profile == profileId).ToList())
        {
            _assets.Remove(key);
        }
    }

    public Task<SurfaceArt> BuildKeyAsync(ActiveView? view, KeySpec? spec, CancellationToken ct) =>
        BuildAsync(DeckSurfaceKind.Key, view, spec?.Title, spec?.Icon, spec?.Style, ct);

    /// <summary>A strip zone shows the title and icon of the knob below it: zones themselves only carry a tap action,
    /// and a zone without one does what pressing that knob does.</summary>
    public Task<SurfaceArt> BuildZoneAsync(ActiveView? view, KnobSpec? knob, KeyStyle? style, CancellationToken ct) =>
        BuildAsync(DeckSurfaceKind.Zone, view, knob?.Title, knob?.Icon, style, ct);

    /// <summary>Keeps the cache bounded: when it grows too much, only what is on screen stays.</summary>
    public void Trim(IEnumerable<SurfaceArt> inUse)
    {
        if (_arts.Count <= MaxCachedArts)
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
        DeckSurfaceKind kind, ActiveView? view, string? title, CoreIcon? icon, KeyStyle? style, CancellationToken ct)
    {
        var variables = view?.Profile.Variables;
        var text = string.IsNullOrEmpty(title) ? null : VariableExpander.Expand(title, variables);
        byte[]? iconBytes = null;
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
        if (_arts.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var art = Render(key, request, iconBytes, fit, maxFps, problem);
        _arts[key] = art;
        return art;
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

    private SurfaceArt Render(string key, KeyRenderRequest request, byte[]? iconBytes, IconFit fit, int maxFps, string? problem)
    {
        if (problem is not null)
        {
            return Warning(key, request, problem);
        }

        if (iconBytes is not null && LooksAnimated(iconBytes))
        {
            var decoded = AnimatedImage.Decode(iconBytes);
            if (!decoded.IsSuccess)
            {
                return Warning(key, request, "Icono no válido");
            }

            using var animation = decoded.Value!;
            if (animation.IsAnimated)
            {
                // The renderer only draws a frame when the template carries an icon spec (its bytes are not re-read).
                var frames = animation.ToKeyFrames(request with { Icon = new RenderIcon { Data = iconBytes, Fit = fit } }, maxFps);
                if (!frames.IsSuccess)
                {
                    return Warning(key, request, "Icono no válido");
                }

                return frames.Value!.Count > 1
                    ? new AnimatedArt(key, frames.Value.Select(f => f with
                    {
                        // The last group may be short. Respect the cap across loop boundaries too.
                        DurationMs = Math.Max(f.DurationMs, (int)Math.Ceiling(1000d / maxFps)),
                    }).ToArray(), animation.RepeatCount)
                    : new StaticArt(key, frames.Value[0].Jpeg);
            }
        }

        var withIcon = iconBytes is null ? request : request with { Icon = new RenderIcon { Data = iconBytes, Fit = fit } };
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
