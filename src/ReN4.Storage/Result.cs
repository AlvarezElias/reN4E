namespace ReN4.Storage;

/// <summary>Outcome of an operation whose failure is expected (invalid input, duplicates).</summary>
public sealed record StorageResult<T>
{
    public T? Value { get; private init; }

    /// <summary>User-facing message in Spanish; null when the operation succeeded.</summary>
    public string? Error { get; private init; }

    public bool IsSuccess => Error is null;

    public static StorageResult<T> Ok(T value) => new() { Value = value };

    public static StorageResult<T> Fail(string error) => new() { Error = error };
}
