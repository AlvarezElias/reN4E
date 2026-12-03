namespace ReN4.Platform.MacOS;

/// <summary>Outcome of a system action. <see cref="Message"/> is meant for the user, in Spanish.</summary>
public sealed record PlatformResult(bool Success, string Message)
{
    public static PlatformResult Ok(string message = "") => new(true, message);

    public static PlatformResult Fail(string message) => new(false, message);
}
