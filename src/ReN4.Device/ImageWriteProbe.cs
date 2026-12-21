using System.Diagnostics;

namespace ReN4.Device;

/// <summary>Optional timing for one queued image. Completion runs off the HID writer thread.</summary>
public sealed class ImageWriteProbe
{
    private readonly TaskCompletionSource<ImageWriteResult?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _queued;
    private long _started;

    /// <summary>Null if replaced, cleared or disconnected before the batch flush.</summary>
    public Task<ImageWriteResult?> Completion => _completion.Task;

    internal void Enqueue() => _queued = Stopwatch.GetTimestamp();

    internal void Start() => _started = Stopwatch.GetTimestamp();

    internal void Finish(long flushed) => _completion.TrySetResult(new ImageWriteResult(
        _queued, Stopwatch.GetElapsedTime(_queued, _started), Stopwatch.GetElapsedTime(_started, flushed)));

    internal void Drop() => _completion.TrySetResult(null);
}

public sealed record ImageWriteResult(long QueuedAt, TimeSpan Queue, TimeSpan WriteThroughFlush);
