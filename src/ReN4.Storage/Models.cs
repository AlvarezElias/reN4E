namespace ReN4.Storage;

public sealed record UserRecord(string Id, string DisplayName, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

public sealed record DeviceStateRecord(
    string UserId, string SerialNumber, string? ProfileId, string? PageId, DateTimeOffset UpdatedAt);

public sealed record ApprovalRecord(string UserId, string ContentHash, string Summary, DateTimeOffset ApprovedAt);

public enum HistorySource
{
    Editor,
    File,
    Import,
}

public sealed record ProfileHistoryEntry(
    long Id,
    string UserId,
    string ProfileId,
    string Revision,
    string ContentHash,
    string Json,
    HistorySource Source,
    DateTimeOffset CreatedAt);

/// <summary>A finished action execution. Never holds command output or typed text.</summary>
public sealed record ActionRunRecord(
    long Id,
    string UserId,
    string? ProfileId,
    string ActionType,
    string Trigger,
    string Result,
    long DurationMs,
    string? Error,
    DateTimeOffset StartedAt);
