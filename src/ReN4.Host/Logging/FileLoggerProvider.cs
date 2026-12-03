using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ReN4.Host.Logging;

/// <summary>
/// Writes log lines to <c>ren4.log</c>, rotating at <c>maxBytes</c> and keeping at most <c>maxFiles</c>
/// files (<c>ren4.log</c>, <c>ren4.1.log</c> ...). The file is mode 0600.
/// Callers only enqueue: a background thread does the disk work, and when the queue is full the line is dropped.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public const string FileName = "ren4.log";
    public const long DefaultMaxBytes = 5 * 1024 * 1024;
    public const int DefaultMaxFiles = 5;
    private const int QueueCapacity = 4096;

    private readonly string _directory;
    private readonly TimeProvider _clock;
    private readonly long _maxBytes;
    private readonly int _maxFiles;
    private readonly BlockingCollection<string> _queue = new(QueueCapacity);
    private readonly Thread _writer;
    private bool _disposed;

    public FileLoggerProvider(
        string directory, TimeProvider clock, LogRedactor? redactor = null, long maxBytes = DefaultMaxBytes, int maxFiles = DefaultMaxFiles)
    {
        _directory = directory;
        _clock = clock;
        _maxBytes = maxBytes;
        _maxFiles = Math.Max(1, maxFiles);
        Redactor = redactor ?? new LogRedactor();
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "ren4-log" };
        _writer.Start();
    }

    public LogRedactor Redactor { get; }

    public static string PathFor(string directory) => Path.Combine(directory, FileName);

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    /// <summary>Stops accepting lines, writes what is queued and closes the file.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _queue.CompleteAdding();
        // A stuck disk must not hang the shutdown; the thread is a background one and ends with the process.
        if (_writer.Join(TimeSpan.FromSeconds(2)))
        {
            _queue.Dispose();
        }
    }

    private void Enqueue(LogLevel level, string category, string message, Exception? exception)
    {
        if (_disposed)
        {
            return;
        }

        var text = new StringBuilder()
            .Append(_clock.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture))
            .Append(' ').Append(Tag(level)).Append(' ').Append(category).Append(": ")
            // One event, one line: a message cannot forge another entry.
            .Append(message.ReplaceLineEndings(" "));
        if (exception is not null)
        {
            text.Append(" | ").Append(exception.GetType().Name).Append(": ").Append(exception.Message.ReplaceLineEndings(" "));
        }

        try
        {
            _queue.TryAdd(Redactor.Redact(text.ToString()));
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            // Closed while this line was on its way in.
        }
    }

    private static string Tag(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        _ => "CRT",
    };

    private void WriteLoop()
    {
        FileStream? stream = null;
        try
        {
            foreach (var line in _queue.GetConsumingEnumerable())
            {
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                try
                {
                    stream = Prepare(stream, bytes.Length);
                    stream.Write(bytes);
                    if (_queue.Count == 0)
                    {
                        stream.Flush();
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // The log must never take the program down; drop the line and try again with the next.
                    stream?.Dispose();
                    stream = null;
                }
            }
        }
        finally
        {
            stream?.Dispose();
        }
    }

    private FileStream Prepare(FileStream? current, int incoming)
    {
        if (current is not null && current.Length > 0 && current.Length + incoming > _maxBytes)
        {
            current.Dispose();
            Rotate();
            current = null;
        }

        return current ?? Open();
    }

    private FileStream Open()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.Append,
            Access = FileAccess.Write,
            Share = FileShare.ReadWrite | FileShare.Delete,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var stream = new FileStream(PathFor(_directory), options);
        if (!OperatingSystem.IsWindows())
        {
            // A file left by an older version may have looser permissions.
            File.SetUnixFileMode(PathFor(_directory), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return stream;
    }

    private void Rotate()
    {
        if (_maxFiles == 1)
        {
            File.Delete(PathFor(_directory));
            return;
        }

        File.Delete(Numbered(_maxFiles - 1));
        for (var i = _maxFiles - 2; i >= 1; i--)
        {
            if (File.Exists(Numbered(i)))
            {
                File.Move(Numbered(i), Numbered(i + 1), overwrite: true);
            }
        }

        File.Move(PathFor(_directory), Numbered(1), overwrite: true);
    }

    private string Numbered(int index) => Path.Combine(_directory, $"ren4.{index}.log");

    private sealed class FileLogger(FileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                owner.Enqueue(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
