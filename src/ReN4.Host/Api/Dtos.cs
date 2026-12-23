using System.Text.Json;
using System.Text.Json.Serialization;
using ReN4.Core.Runtime;
using ReN4.Core.Validation;

namespace ReN4.Host.Api;

/// <summary>Every error the API returns: a Spanish message and, for profiles, the problems found.</summary>
public sealed record ErrorResponse(string Error, IReadOnlyList<ValidationIssue>? Issues = null);

public sealed record SessionResponse(string UserId, string DisplayName, string CsrfToken, int Port, string Version);

public sealed record AuthCodeRequest(string? Secret);

public sealed record AuthCodeResponse(string Code, int ExpiresInSeconds);

/// <param name="Status"><c>loaded</c>, <c>usingLastValid</c> (the file on disk has errors) or <c>failed</c>.</param>
/// <param name="Raw">The file's text, only when it is not <c>loaded</c>, so the editor can show what is wrong.</param>
public sealed record ProfileResponse(
    string Id, string Status, string? Revision, JsonElement? Profile, IReadOnlyList<ValidationIssue> Issues, string? Raw);

/// <param name="Approved">Sensitive actions approved by this save (only with <c>?approveEdited=true</c>); empty otherwise.</param>
public sealed record SaveResponse(
    string Id, string Revision, IReadOnlyList<ValidationIssue> Issues, IReadOnlyList<ApprovedAction>? Approved = null);

/// <summary>A sensitive action approved while saving: its JSON Pointer and the same summary the approval list shows.</summary>
public sealed record ApprovedAction(string Path, string Summary);

public sealed record ValidateResponse(bool Valid, IReadOnlyList<ValidationIssue> Issues);

public sealed record DeleteResponse(string Backup);

public sealed record HistoryItem(long Id, string Revision, string Source, DateTimeOffset CreatedAt);

public sealed record ApprovalItem(
    string Path, string PageId, string Control, string Slot, string Type, string Summary, bool Approved, bool Approvable);

public sealed record ApprovalRequest(string? ProfileId, string? Path);

public sealed record ApprovalChangeResponse(string ProfileId, string Path, bool Approved);

public sealed record UserItem(string Id, string DisplayName, bool Active, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

public sealed record SetActiveUserRequest(string? Id);

public sealed record ActivateRequest(string? PageId);

public sealed record BrightnessRequest(int? Value);

public sealed record TestActionRequest(string? Pointer);

public sealed record DuplicateRequest(string? Id, string? Name);

/// <param name="IncludeValues">Keep the values of variables and command environments, which are emptied by default.</param>
public sealed record TemplateSaveRequest(string? ProfileId, string? Id, string? Name, bool? IncludeValues = null);

/// <param name="Path">JSON Pointer to the first action that opens it.</param>
/// <param name="App">Bundle id or path, as the action has it.</param>
/// <param name="Installed">Null when the user has not agreed to let reN4 read the installed apps.</param>
public sealed record TemplateApp(string Path, string App, bool? Installed);

/// <param name="Source"><c>builtin</c> or <c>user</c>.</param>
/// <param name="Error">Why the template cannot be read; then <paramref name="Profile"/> is null.</param>
public sealed record TemplateItem(
    string Source, string Id, string Name, string? Description, JsonElement? Profile,
    IReadOnlyList<ApprovalItem> Sensitive, IReadOnlyList<TemplateApp> Apps, string? Error = null);

public sealed record TemplateListResponse(bool AppsChecked, IReadOnlyList<TemplateItem> Templates);

/// <param name="Profiles">Source ids (from the analysis) to import; without it only the N4 family is imported.</param>
/// <param name="Replace">Replace existing profiles with the same id (after saving a backup) instead of renaming the new ones.</param>
public sealed record StreamDockImportRequest(string? Path, bool? Reflow, IReadOnlyList<string>? Profiles = null, bool? Replace = null);

public sealed record ImportedProfileDto(string SourceId, string Id, string Name, bool Renamed, bool Replaced = false, ActionCountsDto? Actions = null);

/// <param name="Severity"><c>info</c>, <c>warning</c> or <c>error</c>.</param>
public sealed record ReportLineDto(string Severity, string Code, string Text, string? Location);

/// <param name="Status"><c>converted</c>, <c>convertedWithWarning</c>, <c>unsupported</c> or <c>ignored</c>.</param>
/// <param name="Group">What unsupported actions are grouped by when it is not the type, for example "Integración no soportada: OBS".</param>
public sealed record ActionLineDto(string Status, string SourceType, string SourceLocation, string? TargetLocation, string Message, string? Group = null);

public sealed record ActionCountsDto(int Converted, int ConvertedWithWarning, int Unsupported, int Ignored);

/// <summary>Result of importing a <c>.ren4</c> package or StreamDock profiles. Actions only come with StreamDock.</summary>
/// <param name="Backup">Where the profiles that were replaced were saved (relative to the data folder), when any were.</param>
public sealed record ImportResponse(
    bool Success,
    IReadOnlyList<ImportedProfileDto> Profiles,
    int SensitiveActions,
    IReadOnlyList<ReportLineDto> Messages,
    ActionCountsDto? Actions,
    IReadOnlyList<ActionLineDto>? ActionDetails,
    string Summary,
    string? Backup = null);

public sealed record StreamDockAnalyzeRequest(string? Path);

/// <summary>A profile found in a StreamDock folder; <c>SourceId</c> is what the import takes in <c>profiles</c>.</summary>
public sealed record StreamDockCandidateDto(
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
    bool Connected);

public sealed record StreamDockAnalyzeResponse(
    bool Success,
    IReadOnlyList<StreamDockCandidateDto> Candidates,
    IReadOnlyList<ReportLineDto> Messages);

/// <summary>Contents of <c>run/host.json</c>: how other local processes find the running host.</summary>
public sealed record RunInfo(int Port, int Pid, string Secret, DateTimeOffset StartedAt);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ErrorResponse))]
[JsonSerializable(typeof(AppListSettings))]
[JsonSerializable(typeof(AppListResponse))]
[JsonSerializable(typeof(SessionResponse))]
[JsonSerializable(typeof(AuthCodeRequest))]
[JsonSerializable(typeof(AuthCodeResponse))]
[JsonSerializable(typeof(ProfileResponse))]
[JsonSerializable(typeof(SaveResponse))]
[JsonSerializable(typeof(ApprovedAction))]
[JsonSerializable(typeof(IReadOnlyList<ApprovedAction>))]
[JsonSerializable(typeof(ValidateResponse))]
[JsonSerializable(typeof(DeleteResponse))]
[JsonSerializable(typeof(IReadOnlyList<HistoryItem>))]
[JsonSerializable(typeof(IReadOnlyList<ApprovalItem>))]
[JsonSerializable(typeof(ApprovalRequest))]
[JsonSerializable(typeof(ApprovalChangeResponse))]
[JsonSerializable(typeof(IReadOnlyList<UserItem>))]
[JsonSerializable(typeof(SetActiveUserRequest))]
[JsonSerializable(typeof(ActivateRequest))]
[JsonSerializable(typeof(BrightnessRequest))]
[JsonSerializable(typeof(TestActionRequest))]
[JsonSerializable(typeof(DuplicateRequest))]
[JsonSerializable(typeof(TemplateSaveRequest))]
[JsonSerializable(typeof(TemplateListResponse))]
[JsonSerializable(typeof(JsonImportRequest))]
[JsonSerializable(typeof(JsonImportResponse))]
[JsonSerializable(typeof(StreamDockImportRequest))]
[JsonSerializable(typeof(ImportResponse))]
[JsonSerializable(typeof(StreamDockAnalyzeRequest))]
[JsonSerializable(typeof(StreamDockAnalyzeResponse))]
[JsonSerializable(typeof(RunInfo))]
[JsonSerializable(typeof(RuntimeStatus))]
[JsonSerializable(typeof(RuntimeCommandResult))]
[JsonSerializable(typeof(IReadOnlyList<ProfileSummary>))]
public sealed partial class HostJsonContext : JsonSerializerContext;
