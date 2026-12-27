using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using ReN4.Core.Json;
using ReN4.Core.Model;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;

namespace ReN4.Web.Api;

public enum ApiStatus
{
    Ok,

    /// <summary>401: there is no session. The editor tells the user to run <c>ren4 open</c>.</summary>
    Unauthorized,
    Forbidden,
    NotFound,

    /// <summary>409: the file changed on disk, the profile already exists or the device cannot run the command.</summary>
    Conflict,

    /// <summary>422 (and 400): the content was rejected; <see cref="ApiResult{T}.Issues"/> may say why.</summary>
    Invalid,
    TooLarge,

    /// <summary>The host did not answer: it is not running any more.</summary>
    Unreachable,
    Failed,
}

public readonly record struct Empty;

/// <summary>What came back from the host. <see cref="Message"/> is already in Spanish.</summary>
public sealed record ApiResult<T>(
    ApiStatus Status, T? Value = default, string? Message = null, IReadOnlyList<ValidationIssue>? Issues = null)
{
    public bool IsOk => Status == ApiStatus.Ok;

    public static ApiResult<T> Ok(T value) => new(ApiStatus.Ok, value);

    /// <summary>Same failure, different payload type.</summary>
    public ApiResult<TOther> Fail<TOther>() => new(Status, default, Message, Issues);
}

/// <summary>
/// Talks to the local API. Writes carry the CSRF token from <c>/api/session</c>; the session cookie travels by itself
/// because the browser sends it to the same origin. No call throws: failures come back as a status and a message.
/// </summary>
public sealed partial class ApiClient(HttpClient http)
{
    public const string CsrfHeader = "X-ReN4-CSRF";

    private string? _csrfToken;

    /// <summary>Raised when the host answers 401 to anything: the session is gone (ren4 restarted or was never opened).</summary>
    public event Action? SessionLost;

    public static JsonSerializerOptions JsonOptions => WebJsonContext.Default.Options;

    // ---- session and status ----

    public async Task<ApiResult<SessionInfo>> GetSessionAsync(CancellationToken ct = default)
    {
        var result = await GetAsync("/api/session", WebJsonContext.Default.SessionInfo, ct).ConfigureAwait(false);
        if (result.IsOk) _csrfToken = result.Value!.CsrfToken;
        return result;
    }

    public Task<ApiResult<RuntimeStatus>> GetStatusAsync(CancellationToken ct = default) =>
        GetAsync("/api/status", WebJsonContext.Default.RuntimeStatus, ct);

    public Task<ApiResult<IReadOnlyList<ProfileSummary>>> GetProfilesAsync(CancellationToken ct = default) =>
        GetAsync("/api/profiles", WebJsonContext.Default.IReadOnlyListProfileSummary, ct);

    // ---- profiles ----

    public Task<ApiResult<ProfileDocument>> GetProfileAsync(string id, CancellationToken ct = default) =>
        GetAsync($"/api/profiles/{Uri.EscapeDataString(id)}", WebJsonContext.Default.ProfileDocument, ct);

    public Task<ApiResult<SaveResponse>> CreateProfileAsync(Profile profile, CancellationToken ct = default) =>
        SendAsync("/api/profiles", HttpMethod.Post, JsonContent(profile), WebJsonContext.Default.SaveResponse, ct);

    /// <summary>
    /// Saves with <c>If-Match</c>. A 409 means the file changed on disk since <paramref name="revision"/>.
    /// <paramref name="approveEdited"/> approves the sensitive actions the user wrote in this editor; only the editor sets it.
    /// </summary>
    public Task<ApiResult<SaveResponse>> SaveProfileAsync(
        string id, Profile profile, string revision, bool approveEdited = false, CancellationToken ct = default) =>
        SendAsync(
            $"/api/profiles/{Uri.EscapeDataString(id)}" + (approveEdited ? "?approveEdited=true" : ""),
            HttpMethod.Put,
            JsonContent(profile),
            WebJsonContext.Default.SaveResponse,
            ct,
            request => request.Headers.IfMatch.Add(new EntityTagHeaderValue("\"" + revision.Trim('"') + "\"")));

    public Task<ApiResult<DeleteResponse>> DeleteProfileAsync(string id, CancellationToken ct = default) =>
        SendAsync($"/api/profiles/{Uri.EscapeDataString(id)}", HttpMethod.Delete, null, WebJsonContext.Default.DeleteResponse, ct);

    public Task<ApiResult<SaveResponse>> DuplicateProfileAsync(string id, string newId, string newName, CancellationToken ct = default) =>
        SendAsync(
            $"/api/profiles/{Uri.EscapeDataString(id)}/duplicate",
            HttpMethod.Post,
            JsonContent(new DuplicateRequest(newId, newName), WebJsonContext.Default.DuplicateRequest),
            WebJsonContext.Default.SaveResponse,
            ct);

    public Task<ApiResult<IReadOnlyList<HistoryItem>>> GetHistoryAsync(string id, CancellationToken ct = default) =>
        GetAsync($"/api/profiles/{Uri.EscapeDataString(id)}/history", WebJsonContext.Default.IReadOnlyListHistoryItem, ct);

    public Task<ApiResult<SaveResponse>> RestoreHistoryAsync(string id, long entry, CancellationToken ct = default) =>
        SendAsync($"/api/profiles/{Uri.EscapeDataString(id)}/history/{entry}/restore", HttpMethod.Post, null, WebJsonContext.Default.SaveResponse, ct);

    // ---- images ----

    /// <summary>The address the browser can load an icon from.</summary>
    public static string AssetUrl(string profileId, string path) =>
        $"/api/profiles/{Uri.EscapeDataString(profileId)}/assets/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";

    /// <summary>The first frame of the image, small.</summary>
    public static string AssetStillUrl(string profileId, string path) => AssetUrl(profileId, path) + "?still=true";

    /// <summary>Whether the image moves, as the host says with its still thumbnail.</summary>
    public async Task<ApiResult<bool>> IsAssetAnimatedAsync(string profileId, string path, CancellationToken ct = default)
    {
        var (response, failure) = await SendCoreAsync(AssetStillUrl(profileId, path), HttpMethod.Get, null, ct, null).ConfigureAwait(false);
        if (response is null) return failure!.Fail<bool>();
        using (response)
        {
            return response.IsSuccessStatusCode
                ? ApiResult<bool>.Ok(response.Headers.TryGetValues("X-ReN4-Animated", out var values) && values.FirstOrDefault() == "true")
                : Notify(await FailureAsync<bool>(response, ct).ConfigureAwait(false));
        }
    }

    public Task<ApiResult<Empty>> UploadAssetAsync(string profileId, string path, byte[] data, CancellationToken ct = default) =>
        SendNoContentAsync(
            AssetUrl(profileId, path),
            HttpMethod.Put,
            new ByteArrayContent(data) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } },
            ct);

    // ---- approvals ----

    public Task<ApiResult<IReadOnlyList<ApprovalItem>>> GetApprovalsAsync(string id, CancellationToken ct = default) =>
        GetAsync($"/api/profiles/{Uri.EscapeDataString(id)}/approvals", WebJsonContext.Default.IReadOnlyListApprovalItem, ct);

    public Task<ApiResult<ApprovalChange>> ApproveAsync(string profileId, string path, CancellationToken ct = default) =>
        SendAsync("/api/approvals", HttpMethod.Post, JsonContent(new ApprovalRequest(profileId, path), WebJsonContext.Default.ApprovalRequest), WebJsonContext.Default.ApprovalChange, ct);

    public Task<ApiResult<ApprovalChange>> RevokeAsync(string profileId, string path, CancellationToken ct = default) =>
        SendAsync("/api/approvals", HttpMethod.Delete, JsonContent(new ApprovalRequest(profileId, path), WebJsonContext.Default.ApprovalRequest), WebJsonContext.Default.ApprovalChange, ct);

    // ---- users and device ----

    public Task<ApiResult<IReadOnlyList<UserItem>>> GetUsersAsync(CancellationToken ct = default) =>
        GetAsync("/api/users", WebJsonContext.Default.IReadOnlyListUserItem, ct);

    public Task<ApiResult<RuntimeCommandResult>> SetActiveUserAsync(string id, CancellationToken ct = default) =>
        SendAsync("/api/users/active", HttpMethod.Put, JsonContent(new SetActiveUserRequest(id), WebJsonContext.Default.SetActiveUserRequest), WebJsonContext.Default.RuntimeCommandResult, ct);

    public Task<ApiResult<RuntimeCommandResult>> ActivateProfileAsync(string id, string? pageId = null, CancellationToken ct = default) =>
        SendAsync(
            $"/api/profiles/{Uri.EscapeDataString(id)}/activate",
            HttpMethod.Post,
            JsonContent(new ActivateRequest(pageId), WebJsonContext.Default.ActivateRequest),
            WebJsonContext.Default.RuntimeCommandResult,
            ct);

    public Task<ApiResult<RuntimeCommandResult>> SetBrightnessAsync(int value, CancellationToken ct = default) =>
        SendAsync("/api/device/brightness", HttpMethod.Put, JsonContent(new BrightnessRequest(value), WebJsonContext.Default.BrightnessRequest), WebJsonContext.Default.RuntimeCommandResult, ct);

    /// <summary>Runs the saved action at <paramref name="pointer"/> on the Mac, under the same rules as a key press.</summary>
    public Task<ApiResult<RuntimeCommandResult>> TestActionAsync(string profileId, string pointer, CancellationToken ct = default) =>
        SendAsync(
            $"/api/profiles/{Uri.EscapeDataString(profileId)}/test-action",
            HttpMethod.Post,
            JsonContent(new TestActionRequest(pointer), WebJsonContext.Default.TestActionRequest),
            WebJsonContext.Default.RuntimeCommandResult,
            ct);

    // ---- import and export ----

    public static string ExportUrl(string profileId) => $"/api/profiles/{Uri.EscapeDataString(profileId)}/export";

    public const string ExportAllUrl = "/api/export";

    public Task<ApiResult<AppListResponse>> AppsAsync() =>
        GetAsync("/api/apps", WebJsonContext.Default.AppListResponse, default);

    /// <summary>The app's own icon, as the image for a key with a title.</summary>
    public Task<ApiResult<byte[]>> AppIconAsync(string bundleId, CancellationToken ct = default) =>
        DownloadBytesAsync(AppIconUrl(bundleId), ct);

    public static string AppIconUrl(string bundleId) => $"/api/apps/{Uri.EscapeDataString(bundleId)}/icon";

    public Task<ApiResult<AppListSettings>> SetAppListAsync(bool enabled) =>
        SendAsync("/api/apps/settings", HttpMethod.Put,
            JsonContent(new AppListSettings(enabled), WebJsonContext.Default.AppListSettings),
            WebJsonContext.Default.AppListSettings, default);

    public Task<ApiResult<JsonImportResponse>> ImportJsonAsync(JsonImportRequest request, CancellationToken ct = default) =>
        SendAsync("/api/import/json", HttpMethod.Post,
            JsonContent(request, WebJsonContext.Default.JsonImportRequest), WebJsonContext.Default.JsonImportResponse, ct);

    public Task<ApiResult<ImportReport>> ImportRen4Async(Stream package, CancellationToken ct = default)
    {
        var content = new StreamContent(package);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        return SendAsync("/api/import/ren4", HttpMethod.Post, content, WebJsonContext.Default.ImportReport, ct);
    }

    /// <summary>Lists the profiles in a StreamDock folder with their device type. Writes nothing.</summary>
    public Task<ApiResult<StreamDockAnalysis>> AnalyzeStreamDockAsync(string path, CancellationToken ct = default) =>
        SendAsync(
            "/api/import/streamdock/analyze",
            HttpMethod.Post,
            JsonContent(new StreamDockAnalyzeRequest(path), WebJsonContext.Default.StreamDockAnalyzeRequest),
            WebJsonContext.Default.StreamDockAnalysis,
            ct);

    /// <param name="profiles">Source ids from the analysis; without them the host imports only the N4 family.</param>
    /// <param name="replace">Replace profiles with the same id (the host saves a backup first).</param>
    public Task<ApiResult<ImportReport>> ImportStreamDockAsync(
        string path, bool reflow, IReadOnlyList<string>? profiles = null, bool replace = false, CancellationToken ct = default) =>
        SendAsync(
            "/api/import/streamdock",
            HttpMethod.Post,
            JsonContent(new StreamDockImportRequest(path, reflow, profiles, replace), WebJsonContext.Default.StreamDockImportRequest),
            WebJsonContext.Default.ImportReport,
            ct);

    // ---- plumbing ----

    private static ByteArrayContent JsonContent(Profile profile)
    {
        var content = new ByteArrayContent(ProfileJson.ToFileBytes(profile));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        return content;
    }

    private static ByteArrayContent JsonContent<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, typeInfo));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        return content;
    }

    private Task<ApiResult<T>> GetAsync<T>(string url, JsonTypeInfo<T> typeInfo, CancellationToken ct) =>
        SendAsync(url, HttpMethod.Get, null, typeInfo, ct);

    private async Task<ApiResult<T>> SendAsync<T>(
        string url,
        HttpMethod method,
        HttpContent? content,
        JsonTypeInfo<T> typeInfo,
        CancellationToken ct,
        Action<HttpRequestMessage>? configure = null)
    {
        var (response, failure) = await SendCoreAsync(url, method, content, ct, configure).ConfigureAwait(false);
        if (response is null) return failure!.Fail<T>();
        using (response)
        {
            if (!response.IsSuccessStatusCode) return Notify(await FailureAsync<T>(response, ct).ConfigureAwait(false));
            try
            {
                var value = await response.Content.ReadFromJsonAsync(typeInfo, ct).ConfigureAwait(false);
                return value is null
                    ? new ApiResult<T>(ApiStatus.Failed, default, "La respuesta de ren4 estaba vacía.")
                    : ApiResult<T>.Ok(value);
            }
            catch (JsonException)
            {
                return new ApiResult<T>(ApiStatus.Failed, default, "La respuesta de ren4 no se pudo leer.");
            }
        }
    }

    private async Task<ApiResult<Empty>> SendNoContentAsync(string url, HttpMethod method, HttpContent? content, CancellationToken ct)
    {
        var (response, failure) = await SendCoreAsync(url, method, content, ct, null).ConfigureAwait(false);
        if (response is null) return failure!;
        using (response)
        {
            return response.IsSuccessStatusCode ? ApiResult<Empty>.Ok(default) : Notify(await FailureAsync<Empty>(response, ct).ConfigureAwait(false));
        }
    }

    private async Task<(HttpResponseMessage? Response, ApiResult<Empty>? Failure)> SendCoreAsync(
        string url, HttpMethod method, HttpContent? content, CancellationToken ct, Action<HttpRequestMessage>? configure)
    {
        var changesData = method != HttpMethod.Get && method != HttpMethod.Head;
        if (changesData && _csrfToken is null)
        {
            var session = await GetSessionAsync(ct).ConfigureAwait(false);
            if (!session.IsOk) return (null, session.Fail<Empty>());
        }

        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (changesData) request.Headers.TryAddWithoutValidation(CsrfHeader, _csrfToken);
        configure?.Invoke(request);
        try
        {
            // The request goes out with the response already buffered: bodies are small and this keeps WASM simple.
            return (await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false), null);
        }
        catch (HttpRequestException)
        {
            return (null, new ApiResult<Empty>(ApiStatus.Unreachable, default, "No se pudo conectar con ren4. ¿Sigue en ejecución?"));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, new ApiResult<Empty>(ApiStatus.Unreachable, default, "ren4 tardó demasiado en responder."));
        }
    }

    private ApiResult<T> Notify<T>(ApiResult<T> result)
    {
        if (result.Status == ApiStatus.Unauthorized) SessionLost?.Invoke();
        return result;
    }

    private static async Task<ApiResult<T>> FailureAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        ApiError? error = null;
        try
        {
            if (response.Content.Headers.ContentType?.MediaType == "application/json")
            {
                error = await response.Content.ReadFromJsonAsync(WebJsonContext.Default.ApiError, ct).ConfigureAwait(false);
            }
        }
        catch (JsonException)
        {
        }

        var status = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => ApiStatus.Unauthorized,
            HttpStatusCode.Forbidden => ApiStatus.Forbidden,
            HttpStatusCode.NotFound => ApiStatus.NotFound,
            HttpStatusCode.Conflict => ApiStatus.Conflict,
            HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest or HttpStatusCode.PreconditionRequired => ApiStatus.Invalid,
            HttpStatusCode.RequestEntityTooLarge => ApiStatus.TooLarge,
            _ => ApiStatus.Failed,
        };
        var message = error?.Error ?? status switch
        {
            ApiStatus.Unauthorized => "No hay una sesión iniciada. Ejecuta \"ren4 open\" para abrir el editor.",
            ApiStatus.TooLarge => "El archivo es demasiado grande.",
            ApiStatus.NotFound => "No se encontró lo que se pidió.",
            _ => $"ren4 respondió con un error ({(int)response.StatusCode}).",
        };
        return new ApiResult<T>(status, default, message, error?.Issues);
    }
}
