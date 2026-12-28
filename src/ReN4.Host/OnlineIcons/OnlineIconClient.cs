using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReN4.Host.OnlineIcons;

public enum OnlineFailure
{
    None,

    /// <summary>Could not reach the service, it timed out, or it answered something unusable.</summary>
    Network,
    NotFound,

    /// <summary>The target already exists and is not ours to change (a pack with the same id that did not come from Iconify).</summary>
    Conflict,

    /// <summary>Writing to the local disk failed.</summary>
    Storage,

    /// <summary>The icon (or collection) exists but reN4 cannot draw it safely, or its licence is not accepted.</summary>
    Unsupported,

    /// <summary>The request itself is wrong (a name that is not a valid icon name, a colour...).</summary>
    Invalid,
}

/// <summary>Expected failure with a Spanish message; the API turns it into a status code, never into an exception.</summary>
public readonly record struct OnlineResult<T>(T? Value, string? Error, OnlineFailure Failure)
{
    public bool IsSuccess => Error is null;

    public static OnlineResult<T> Ok(T value) => new(value, null, OnlineFailure.None);

    public static OnlineResult<T> Fail(OnlineFailure failure, string error) => new(default, error, failure);
}

/// <param name="Palette">True for collections with their own colours; null when the service did not say.</param>
public sealed record RemoteCollection(
    string Prefix, string Name, string? AuthorName, string? AuthorUrl, string? LicenseTitle, string? LicenseSpdx, string? LicenseUrl, int Total, bool? Palette);

/// <summary>The body of one icon (an SVG fragment) and the size of its drawing area.</summary>
public sealed record RemoteIcon(string Body, double Width, double Height, bool Unsupported);

public sealed record IconRef(string Prefix, string Name);

/// <summary>
/// The only place that talks to the network (<c>https://api.iconify.design</c>). The host is fixed in code, redirects are
/// refused, every request has a time limit and every response a size limit. The handler is injected so tests never go online.
/// </summary>
public sealed partial class OnlineIconClient
{
    public const string ServiceHost = "api.iconify.design";
    public const int MaxResponseBytes = 2 * 1024 * 1024;
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    public const string UserAgent = "reN4";

    private readonly HttpClient _http;
    private readonly Uri _baseAddress;
    private readonly TimeSpan _timeout;

    /// <param name="handler">Not disposed by the client.</param>
    /// <param name="baseAddress">Only for tests: anything other than https://api.iconify.design is refused on every call.</param>
    public OnlineIconClient(HttpMessageHandler handler, Uri? baseAddress = null, TimeSpan? timeout = null)
    {
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        _baseAddress = baseAddress ?? new Uri($"https://{ServiceHost}/");
        _timeout = timeout ?? DefaultTimeout;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex NamePattern();

    /// <summary>Prefixes and icon names: lower case, digits and single dashes. Anything else never reaches the address.</summary>
    public static bool IsValidName(string? value) => value is { Length: > 0 and <= 60 } && NamePattern().IsMatch(value);

    public static bool IsAllowed(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, ServiceHost, StringComparison.Ordinal)
        && uri.IsDefaultPort && uri.UserInfo.Length == 0;

    public async Task<OnlineResult<IReadOnlyList<RemoteCollection>>> GetCollectionsAsync(CancellationToken ct)
    {
        var json = await GetJsonAsync("collections", ct).ConfigureAwait(false);
        if (json.Value is not { } document)
        {
            return OnlineResult<IReadOnlyList<RemoteCollection>>.Fail(json.Failure, json.Error!);
        }

        using (document)
        {
            var collections = new List<RemoteCollection>();
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Unexpected<IReadOnlyList<RemoteCollection>>();
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!IsValidName(property.Name) || property.Value.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var item = property.Value;
                var author = Object(item, "author");
                var license = Object(item, "license");
                collections.Add(new RemoteCollection(
                    property.Name,
                    Text(item, "name", 120) ?? property.Name,
                    Text(author, "name", 120),
                    Link(author, "url"),
                    Text(license, "title", 120),
                    Text(license, "spdx", 60),
                    Link(license, "url"),
                    item.TryGetProperty("total", out var total) && total.ValueKind == JsonValueKind.Number && total.TryGetInt32(out var count) ? Math.Max(count, 0) : 0,
                    item.TryGetProperty("palette", out var palette) && palette.ValueKind is JsonValueKind.True or JsonValueKind.False ? palette.GetBoolean() : null));
            }

            return OnlineResult<IReadOnlyList<RemoteCollection>>.Ok(collections);
        }
    }

    /// <summary>Icons that match <paramref name="query"/>, optionally inside some collections.</summary>
    /// <param name="prefixes">One collection, or several separated by commas.</param>
    public async Task<OnlineResult<IReadOnlyList<IconRef>>> SearchAsync(string query, string? prefixes, int limit, CancellationToken ct)
    {
        if (prefixes is not null && !prefixes.Split(',').All(IsValidName))
        {
            return OnlineResult<IReadOnlyList<IconRef>>.Fail(OnlineFailure.Invalid, "El prefijo de la colección no es válido.");
        }

        var address = $"search?query={Uri.EscapeDataString(query)}&limit={Math.Clamp(limit, 1, 999)}" + (prefixes is null ? "" : $"&prefixes={prefixes}");
        var json = await GetJsonAsync(address, ct).ConfigureAwait(false);
        if (json.Value is not { } document)
        {
            return OnlineResult<IReadOnlyList<IconRef>>.Fail(json.Failure, json.Error!);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("icons", out var icons) || icons.ValueKind != JsonValueKind.Array)
            {
                return Unexpected<IReadOnlyList<IconRef>>();
            }

            var result = new List<IconRef>();
            foreach (var entry in icons.EnumerateArray())
            {
                var parts = entry.ValueKind == JsonValueKind.String ? entry.GetString()!.Split(':') : [];
                if (parts.Length == 2 && IsValidName(parts[0]) && IsValidName(parts[1]))
                {
                    result.Add(new IconRef(parts[0], parts[1]));
                }
            }

            return OnlineResult<IReadOnlyList<IconRef>>.Ok(result);
        }
    }

    /// <summary>The requested icons of one collection. A name the service does not know is simply missing from the result.</summary>
    public async Task<OnlineResult<IReadOnlyDictionary<string, RemoteIcon>>> GetIconsAsync(string prefix, IReadOnlyList<string> names, CancellationToken ct)
    {
        if (!IsValidName(prefix) || names.Count == 0 || names.Any(n => !IsValidName(n)))
        {
            return OnlineResult<IReadOnlyDictionary<string, RemoteIcon>>.Fail(OnlineFailure.Invalid, "El nombre del icono no es válido.");
        }

        var json = await GetJsonAsync($"{prefix}.json?icons={string.Join(',', names)}", ct).ConfigureAwait(false);
        if (json.Value is not { } document)
        {
            return OnlineResult<IReadOnlyDictionary<string, RemoteIcon>>.Fail(json.Failure, json.Error!);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Unexpected<IReadOnlyDictionary<string, RemoteIcon>>();
            }

            var rootWidth = Dimension(root, "width");
            var rootHeight = Dimension(root, "height");
            var icons = Object(root, "icons");
            var aliases = Object(root, "aliases");
            var result = new Dictionary<string, RemoteIcon>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                var (source, alias) = Resolve(name, icons, aliases);
                if (source is not { } icon || icon.ValueKind != JsonValueKind.Object || RawText(icon, "body") is not { } body)
                {
                    continue;
                }

                var transformed = alias is { } a && (a.TryGetProperty("rotate", out _) || a.TryGetProperty("hFlip", out _) || a.TryGetProperty("vFlip", out _));
                var width = Dimension(alias, "width") ?? Dimension(icon, "width") ?? rootWidth ?? 16;
                var height = Dimension(alias, "height") ?? Dimension(icon, "height") ?? rootHeight ?? 16;
                result[name] = new RemoteIcon(body, width, height, transformed);
            }

            return OnlineResult<IReadOnlyDictionary<string, RemoteIcon>>.Ok(result);
        }
    }

    private static (JsonElement? Icon, JsonElement? Alias) Resolve(string name, JsonElement? icons, JsonElement? aliases)
    {
        JsonElement? alias = null;
        var current = name;
        for (var hops = 0; hops < 4; hops++)
        {
            if (icons is { } set && set.TryGetProperty(current, out var icon))
            {
                return (icon, alias);
            }

            if (aliases is not { } known || !known.TryGetProperty(current, out var next) || next.ValueKind != JsonValueKind.Object
                || Text(next, "parent", 60) is not { } parent)
            {
                return (null, null);
            }

            alias ??= next;
            current = parent;
        }

        return (null, null);
    }

    private async Task<OnlineResult<JsonDocument>> GetJsonAsync(string relative, CancellationToken ct)
    {
        var uri = new Uri(_baseAddress, relative);
        if (!IsAllowed(uri))
        {
            return OnlineResult<JsonDocument>.Fail(OnlineFailure.Network, "Dirección no permitida: solo se admite https://" + ServiceHost + ".");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue(UserAgent, null));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);

            if ((int)response.StatusCode is >= 300 and < 400)
            {
                return Failed("Iconify respondió con una redirección y no se sigue.");
            }

            if (response.RequestMessage?.RequestUri is { } final && !IsAllowed(final))
            {
                return Failed("La respuesta vino de una dirección no permitida.");
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return OnlineResult<JsonDocument>.Fail(OnlineFailure.NotFound, "Iconify no tiene lo que se pidió.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return Failed($"Iconify respondió con un error ({(int)response.StatusCode}). Inténtalo de nuevo más tarde.");
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
            {
                return Failed("La respuesta de Iconify es demasiado grande (más de 2 MB).");
            }

            using var buffer = new MemoryStream();
            await using (var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
            {
                var chunk = new byte[16 * 1024];
                int read;
                while ((read = await stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
                {
                    if (buffer.Length + read > MaxResponseBytes)
                    {
                        return Failed("La respuesta de Iconify es demasiado grande (más de 2 MB).");
                    }

                    buffer.Write(chunk, 0, read);
                }
            }

            try
            {
                return OnlineResult<JsonDocument>.Ok(JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 16 }));
            }
            catch (JsonException)
            {
                return Failed("Iconify respondió algo que no se entiende.");
            }
        }
        // A connection cut while the body is being read comes as an IOException (HttpIOException), not as HttpRequestException.
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            return Failed("No se pudo conectar con Iconify. Revisa tu conexión a internet e inténtalo de nuevo.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Failed($"Iconify tardó demasiado en responder (más de {_timeout.TotalSeconds:0} s).");
        }
    }

    private static OnlineResult<JsonDocument> Failed(string message) => OnlineResult<JsonDocument>.Fail(OnlineFailure.Network, message);

    private static OnlineResult<T> Unexpected<T>() => OnlineResult<T>.Fail(OnlineFailure.Network, "Iconify respondió algo que no se entiende.");

    private static JsonElement? Object(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static string? Text(JsonElement? parent, string name, int max)
    {
        if (parent is not { ValueKind: JsonValueKind.Object } p || !p.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        // One line only: these strings end up in files and in the editor. Line breaks become spaces; other control and
        // format characters (like the right-to-left override) are dropped.
        var text = string.Concat(value.GetString()!.Select(c => c is '\n' or '\r' or '\t' ? " " : IsInvisible(c) ? "" : c.ToString())).Trim();
        text = System.Text.RegularExpressions.Regex.Replace(text, " {2,}", " ");
        return text.Length == 0 ? null : text.Length > max ? text[..max] : text;
    }

    private static bool IsInvisible(char c) =>
        char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format
            or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator;

    // An icon body is kept exactly as served (a tab between two numbers matters); the rasterizer enforces its own size limit.
    private static string? RawText(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } body ? body : null;

    private static string? Link(JsonElement? parent, string name) =>
        Text(parent, name, 500) is { } url && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ? url : null;

    private static double? Dimension(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var number) && number is > 0 and <= 10_000 ? number : null;
}
