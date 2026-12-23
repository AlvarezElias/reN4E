namespace ReN4.Web.Api;

public sealed partial class ApiClient
{
    public Task<ApiResult<TemplateList>> GetTemplatesAsync(CancellationToken ct = default) =>
        GetAsync("/api/templates", WebJsonContext.Default.TemplateList, ct);

    public static string TemplateAssetUrl(string source, string id, string path) =>
        $"{TemplateUrl(source, id)}/assets/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";

    /// <summary>Creates a profile from a template. A 409 means there already is one with that id.</summary>
    public Task<ApiResult<SaveResponse>> UseTemplateAsync(string source, string id, string newId, string name, CancellationToken ct = default) =>
        SendAsync(TemplateUrl(source, id) + "/use", HttpMethod.Post,
            JsonContent(new DuplicateRequest(newId, name), WebJsonContext.Default.DuplicateRequest), WebJsonContext.Default.SaveResponse, ct);

    public Task<ApiResult<SaveResponse>> SaveTemplateAsync(TemplateSaveRequest request, CancellationToken ct = default) =>
        SendAsync("/api/templates", HttpMethod.Post,
            JsonContent(request, WebJsonContext.Default.TemplateSaveRequest), WebJsonContext.Default.SaveResponse, ct);

    public Task<ApiResult<DeleteResponse>> DeleteTemplateAsync(string id, CancellationToken ct = default) =>
        SendAsync(TemplateUrl(TemplateItem.Own, id), HttpMethod.Delete, null, WebJsonContext.Default.DeleteResponse, ct);

    private static string TemplateUrl(string source, string id) =>
        $"/api/templates/{Uri.EscapeDataString(source)}/{Uri.EscapeDataString(id)}";
}
