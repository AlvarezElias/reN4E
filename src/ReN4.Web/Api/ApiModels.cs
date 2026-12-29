using System.Text.Json;
using System.Text.Json.Serialization;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;
using ReN4.Web.Editing;

namespace ReN4.Web.Api;

// Mirrors of the host's DTOs (src/ReN4.Host/Api/Dtos.cs). The browser cannot reference the host, so they are
// repeated here; the API tests in ReN4.Host.Tests keep the host side honest.

public sealed record ApiError(string Error, IReadOnlyList<ValidationIssue>? Issues = null);

public sealed record SessionInfo(string UserId, string DisplayName, string CsrfToken, int Port, string Version);

public sealed record ProfileDocument(
    string Id, string Status, string? Revision, JsonElement? Profile, IReadOnlyList<ValidationIssue> Issues, string? Raw)
{
    public const string Loaded = "loaded";
    public const string UsingLastValid = "usingLastValid";
    public const string Failed = "failed";
}

public sealed record SaveResponse(
    string Id, string Revision, IReadOnlyList<ValidationIssue> Issues, IReadOnlyList<ApprovedAction>? Approved = null);

public sealed record ApprovedAction(string Path, string Summary);

public sealed record JsonImportRequest(string Text, bool Replace, bool DryRun);
public sealed record JsonImportResponse(bool Success, IReadOnlyList<JsonPreview> Profiles, string? Error, string? Backup);
public sealed record JsonPreview(
    string Id, string Name, bool Exists, JsonElement? Profile, IReadOnlyList<ValidationIssue> Issues,
    IReadOnlyList<ApprovedAction> Pending, int Keys, int Knobs, int Zones);

public sealed record DeleteResponse(string Backup);

public sealed record HistoryItem(long Id, string Revision, string Source, DateTimeOffset CreatedAt);

public sealed record ApprovalItem(
    string Path, string PageId, string Control, string Slot, string Type, string Summary, bool Approved, bool Approvable);

public sealed record ApprovalChange(string ProfileId, string Path, bool Approved);

public sealed record UserItem(string Id, string DisplayName, bool Active, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

public sealed record ImportedProfileInfo(string SourceId, string Id, string Name, bool Renamed, bool Replaced = false, ActionCounts? Actions = null);

/// <param name="Severity"><c>info</c>, <c>warning</c> or <c>error</c>.</param>
public sealed record ReportLine(string Severity, string Code, string Text, string? Location);

/// <param name="Status"><c>converted</c>, <c>convertedWithWarning</c>, <c>unsupported</c> or <c>ignored</c>.</param>
public sealed record ActionLine(string Status, string SourceType, string SourceLocation, string? TargetLocation, string Message, string? Group = null);

public sealed record ActionCounts(int Converted, int ConvertedWithWarning, int Unsupported, int Ignored);

public sealed record ImportReport(
    bool Success,
    IReadOnlyList<ImportedProfileInfo> Profiles,
    int SensitiveActions,
    IReadOnlyList<ReportLine> Messages,
    ActionCounts? Actions,
    IReadOnlyList<ActionLine>? ActionDetails,
    string Summary,
    string? Backup = null);

/// <summary>A profile found in a StreamDock folder (mirror of the host's <c>StreamDockCandidateDto</c>).</summary>
public sealed record StreamDockCandidate(
    string SourceId,
    string Name,
    string DeviceType,
    string DeviceName,
    bool IsN4Family,
    int Pages,
    int Keys,
    int Knobs,
    IReadOnlyList<string> Apps,
    bool AssignedToN4E,
    bool Connected = true);

public sealed record StreamDockAnalysis(bool Success, IReadOnlyList<StreamDockCandidate> Candidates, IReadOnlyList<ReportLine> Messages);

// Request bodies.
public sealed record ApprovalRequest(string ProfileId, string Path);

public sealed record SetActiveUserRequest(string Id);

public sealed record ActivateRequest(string? PageId);

public sealed record BrightnessRequest(int Value);

public sealed record TestActionRequest(string Pointer);

public sealed record DuplicateRequest(string Id, string Name);

public sealed record TemplateSaveRequest(string ProfileId, string Id, string Name, bool IncludeValues);

/// <param name="Installed">Null when the user has not agreed to let reN4 read the installed apps.</param>
public sealed record TemplateApp(string Path, string App, bool? Installed);

public sealed record TemplateItem(
    string Source, string Id, string Name, string? Description, JsonElement? Profile,
    IReadOnlyList<ApprovalItem> Sensitive, IReadOnlyList<TemplateApp> Apps, string? Error = null)
{
    public const string Own = "user";
}

public sealed record TemplateList(bool AppsChecked, IReadOnlyList<TemplateItem> Templates);

public sealed record StreamDockImportRequest(string Path, bool Reflow, IReadOnlyList<string>? Profiles = null, bool Replace = false);

public sealed record StreamDockAnalyzeRequest(string Path);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(AppListSettings))]
[JsonSerializable(typeof(AppListResponse))]
[JsonSerializable(typeof(SessionInfo))]
[JsonSerializable(typeof(ProfileDocument))]
[JsonSerializable(typeof(SaveResponse))]
[JsonSerializable(typeof(ApprovedAction))]
[JsonSerializable(typeof(IReadOnlyList<ApprovedAction>))]
[JsonSerializable(typeof(DeleteResponse))]
[JsonSerializable(typeof(IReadOnlyList<HistoryItem>))]
[JsonSerializable(typeof(IReadOnlyList<ApprovalItem>))]
[JsonSerializable(typeof(ApprovalChange))]
[JsonSerializable(typeof(IReadOnlyList<UserItem>))]
[JsonSerializable(typeof(ImportReport))]
[JsonSerializable(typeof(StreamDockAnalysis))]
[JsonSerializable(typeof(StreamDockAnalyzeRequest))]
[JsonSerializable(typeof(ApprovalRequest))]
[JsonSerializable(typeof(SetActiveUserRequest))]
[JsonSerializable(typeof(ActivateRequest))]
[JsonSerializable(typeof(BrightnessRequest))]
[JsonSerializable(typeof(TestActionRequest))]
[JsonSerializable(typeof(DuplicateRequest))]
[JsonSerializable(typeof(TemplateSaveRequest))]
[JsonSerializable(typeof(TemplateList))]
[JsonSerializable(typeof(StreamDockImportRequest))]
[JsonSerializable(typeof(RuntimeStatus))]
[JsonSerializable(typeof(RuntimeCommandResult))]
[JsonSerializable(typeof(IReadOnlyList<ProfileSummary>))]
[JsonSerializable(typeof(JsonImportRequest))]
[JsonSerializable(typeof(JsonImportResponse))]
[JsonSerializable(typeof(ValidationIssue))]
[JsonSerializable(typeof(DeckScene))]
[JsonSerializable(typeof(DragGhost))]
[JsonSerializable(typeof(DragHint))]
public sealed partial class WebJsonContext : JsonSerializerContext;
