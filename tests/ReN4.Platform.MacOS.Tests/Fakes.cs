using ReN4.Platform.MacOS;

namespace ReN4.Platform.MacOS.Tests;

/// <summary>Records what would have been run and answers with a canned result. Nothing is ever started.</summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Func<ProcessSpec, ProcessResult> _answer;

    public FakeProcessRunner(Func<ProcessSpec, ProcessResult>? answer = null) =>
        _answer = answer ?? (_ => Exit(0));

    public List<ProcessSpec> Calls { get; } = [];

    public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default)
    {
        lock (Calls)
            Calls.Add(spec);
        return Task.FromResult(_answer(spec));
    }

    public static ProcessResult Exit(int code, string output = "", string error = "") =>
        new(code, false, false, output, error, false, null, TimeSpan.Zero);

    public static ProcessResult TimedOut() => new(null, true, false, "", "", false, null, TimeSpan.Zero);
}

internal sealed class FakeAccessibility(bool trusted) : IAccessibilityPermission
{
    public bool IsTrusted() => trusted;

    public bool RequestWithPrompt() => throw new InvalidOperationException("Tests must never show the system dialog.");
}

internal sealed class FakeAutomation(PermissionStatus status) : IAutomationPermission
{
    public PermissionStatus Check(string targetBundleId) => status;
}

/// <summary>Collects key events instead of posting them.</summary>
internal sealed class RecordingPoster : IKeyEventPoster
{
    public List<string> Events { get; } = [];

    /// <summary>Throw when this many events have been posted, to simulate a failure halfway.</summary>
    public int? FailAfter { get; init; }

    public void PostKey(ushort keyCode, bool down, ulong flags)
    {
        MaybeFail();
        Events.Add($"{(down ? "down" : "up")} {keyCode} 0x{flags:x}");
    }

    public void PostUnicode(string text, bool down)
    {
        MaybeFail();
        Events.Add($"{(down ? "type" : "typeup")} {text}");
    }

    private void MaybeFail()
    {
        if (FailAfter is { } limit && Events.Count >= limit)
            throw new InvalidOperationException("simulated failure");
    }
}

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ren4-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}
