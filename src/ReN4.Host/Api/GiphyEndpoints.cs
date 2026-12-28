using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReN4.Core.Model;

namespace ReN4.Host.Api;

public sealed record GiphyKey([property: JsonRequired] string? Key);
public sealed record GiphyItem(string Id, string Preview, string Still, string Credit, string Title);
public sealed record GiphyResults(List<GiphyItem> Items);
[JsonSerializable(typeof(GiphyKey))]
[JsonSerializable(typeof(GiphyResults))]
public sealed partial class HostJsonContext;

internal static class GiphyEndpoints
{
    private const string Enabled = "giphy.enabled";
    private const string Approval = "giphy.selected.";
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 8 * 1024 * 1024 };

    private static string? Field(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal static string? Media(JsonElement item, params string[] sizes)
    {
        if (!item.TryGetProperty("images", out var images)) return null;
        foreach (var size in sizes)
        {
            if (images.TryGetProperty(size, out var image) && Field(image, "url") is { } url
                && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.IsDefaultPort
                && uri.UserInfo.Length == 0 && uri.Host is "media.giphy.com" or "media0.giphy.com" or "media1.giphy.com"
                    or "media2.giphy.com" or "media3.giphy.com" or "media4.giphy.com")
                return url;
        }
        return null;
    }

    private static async Task<JsonDocument> Get(HostServices services, string user, string path, CancellationToken ct)
    {
        var key = services.Options.GiphyKeys.Read(user) ?? throw new InvalidOperationException();
        var url = $"https://api.giphy.com/v1/gifs/{path}&api_key={Uri.EscapeDataString(key)}";
        var bytes = await (services.Options.GiphyClient ?? Client).GetByteArrayAsync(url, ct);
        return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
    }

    internal static async Task<byte[]?> Play(HostServices services, string user, string id, CancellationToken ct)
    {
        var prefs = services.Database.Preferences;
        bool Allowed() => prefs.GetBoolean(user, Enabled) == true && prefs.GetBoolean(user, Approval + id) == true;
        if (!IconSpec.ValidGiphyId(id) || !Allowed()) return null;
        var start = Stopwatch.GetTimestamp();
        using var doc = await Get(services, user, id + "?rating=g", ct);
        var item = doc.RootElement.GetProperty("data");
        if (!Allowed() || Field(item, "id") != id || Media(item, "fixed_width", "fixed_height", "downsized") is not { } url) return null;
        var metadata = Stopwatch.GetTimestamp();
        var gif = await (services.Options.GiphyClient ?? Client).GetByteArrayAsync(url, ct);
        if (services.Options.TraceGif)
            services.Log(FormattableString.Invariant($"gif metadata_ms={Stopwatch.GetElapsedTime(start, metadata).TotalMilliseconds:F1} download_ms={Stopwatch.GetElapsedTime(metadata).TotalMilliseconds:F1} bytes={gif.Length}"));
        return Allowed() && gif.AsSpan().StartsWith("GIF8"u8) ? gif : null;
    }

    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        var prefs = services.Database.Preferences;
        string User() => services.Workspace.Current.UserId;
        Task Status(HttpContext ctx, string user) => ApiHelpers.WriteJsonAsync(ctx, 200,
            new OnlineSettings(prefs.GetBoolean(user, Enabled) == true), HostJsonContext.Default.OnlineSettings);

        app.MapGet("/api/giphy/settings", (HttpContext ctx) => Status(ctx, User()));
        app.MapPut("/api/giphy/settings", async ctx =>
        {
            var user = User();
            if (await ApiHelpers.ReadJsonAsync(ctx, HostJsonContext.Default.GiphyKey) is not { } request) return;
            var key = request.Key?.Trim();
            if (key is not null && (key.Length is < 8 or > 128 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            {
                await ApiHelpers.ErrorAsync(ctx, 400, "Revisa la clave de GIPHY.");
                return;
            }
            if (!services.Options.GiphyKeys.Save(user, key))
            {
                await ApiHelpers.ErrorAsync(ctx, 503, "No se pudo actualizar el Llavero de macOS.");
                return;
            }
            prefs.SetBoolean(user, Enabled, key is not null);
            if (services.Runtime is Runtime.EngineRuntime runtime) runtime.RefreshGiphy();
            await Status(ctx, user);
        });
        app.MapPost("/api/giphy/select/{id}", async ctx =>
        {
            var user = User();
            var id = ApiHelpers.RouteValue(ctx, "id")!;
            if (!IconSpec.ValidGiphyId(id) || prefs.GetBoolean(user, Enabled) != true)
            {
                await ApiHelpers.ErrorAsync(ctx, 403, "Activa GIPHY y elige un GIF válido.");
                return;
            }
            prefs.SetBoolean(user, Approval + id, true);
            await Status(ctx, user);
        });
        app.MapGet("/api/giphy/download/{id}", async ctx =>
        {
            var user = User();
            var id = ApiHelpers.RouteValue(ctx, "id")!;
            if (!IconSpec.ValidGiphyId(id) || prefs.GetBoolean(user, Enabled) != true
                || prefs.GetBoolean(user, Approval + id) != true)
            {
                await ApiHelpers.ErrorAsync(ctx, 403, "Activá GIPHY y elegí el GIF para descargarlo.");
                return;
            }
            byte[]? gif;
            try
            {
                gif = await Play(services, user, id, ctx.RequestAborted);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException or KeyNotFoundException)
            {
                gif = null;
            }
            if (ctx.RequestAborted.IsCancellationRequested) return;
            if (gif is null || !(gif.AsSpan().StartsWith("GIF89a"u8) || gif.AsSpan().StartsWith("GIF87a"u8)))
            {
                await ApiHelpers.ErrorAsync(ctx, 502, "No se pudo descargar el GIF. Volvé a intentarlo.");
                return;
            }
            ctx.Response.ContentType = "image/gif";
            await ctx.Response.Body.WriteAsync(gif, ctx.RequestAborted);
        });
        app.MapGet("/api/giphy/search", async ctx =>
        {
            var user = User();
            if (prefs.GetBoolean(user, Enabled) != true)
            {
                await ApiHelpers.ErrorAsync(ctx, 403, "GIPHY está desactivado.");
                return;
            }
            var query = ctx.Request.Query["q"].ToString().Trim();
            if (query.Length is 0 or > 50)
            {
                await ApiHelpers.ErrorAsync(ctx, 400, "Escribe hasta 50 caracteres.");
                return;
            }
            var items = new List<GiphyItem>();
            try
            {
                using var doc = await Get(services, user, $"search?q={Uri.EscapeDataString(query)}&lang=es&rating=g&limit=24", ctx.RequestAborted);
                foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray().Take(24))
                {
                    // Without its still image a result could not be shown without moving.
                    if (Field(item, "id") is not { } id || !IconSpec.ValidGiphyId(id)
                        || Media(item, "fixed_width_small", "fixed_width") is not { } preview
                        || Media(item, "fixed_width_small_still", "fixed_width_still") is not { } still) continue;
                    var credit = Field(item, "username") is { Length: > 0 } author ? "@" + author
                        : Field(item, "source") is { Length: > 0 } source ? source : "GIPHY";
                    items.Add(new(id, preview, still, credit, Field(item, "title") ?? id));
                }
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException or KeyNotFoundException)
            {
                await ApiHelpers.ErrorAsync(ctx, 502, "No se pudo consultar GIPHY. Revisa la conexión, la clave y el límite de consultas.");
                return;
            }
            await ApiHelpers.WriteJsonAsync(ctx, 200, new GiphyResults(items), HostJsonContext.Default.GiphyResults);
        });
    }
}
