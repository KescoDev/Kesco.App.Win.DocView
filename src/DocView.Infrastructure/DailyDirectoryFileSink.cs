using System.Globalization;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;

namespace DocView.Infrastructure;

/// <summary>Routes the single file consumer to local-day directories with standard shared Serilog size rolling.</summary>
/// <remarks>Called only by the common bounded async file queue; owns one inner file logger at a time.
/// Event timestamps choose the day, including events queued across midnight. Startup/day transitions clean
/// only marker-owned dated folders and recognized log parts, without recursive deletion or junction traversal.
/// All parts within retained calendar days are kept by default. Cleanup failures are safely counted and do
/// not discard the current event. No timers, extra consumers or producer-thread file operations are introduced.</remarks>
internal sealed class DailyDirectoryFileSink(DocViewLoggingOptions options, ITextFormatter formatter, Action<string> failure, TimeProvider? clock = null) : ILogEventSink, IDisposable
{
    internal const string MarkerName = ".docview-log-day";
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private Logger? current;
    private DateOnly? currentDay;
    /// <summary>First part path for startup diagnostics; size rolling may append later numbered parts.</summary>
    internal static string FirstPath(DocViewLoggingOptions options, DateOnly day) => Path.Combine(options.Directory, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "docview.jsonl");
    /// <summary>Reserves the owned day directory before UI with an atomically created empty ownership marker.</summary>
    internal static string PrepareDay(DocViewLoggingOptions options, DateOnly day)
    {
        System.IO.Directory.CreateDirectory(options.Directory);
        if (IsReparse(options.Directory)) throw new IOException("Linked journal roots are not supported.");
        string path = Path.GetDirectoryName(FirstPath(options, day))!;
        System.IO.Directory.CreateDirectory(path); if (IsReparse(path)) throw new IOException("Linked daily directories are not supported.");
        string marker = Path.Combine(path, MarkerName);
        if (File.Exists(marker))
        {
            if (!Owned(path)) throw new IOException("Unknown daily-directory ownership.");
        }
        else
        {
            if (System.IO.Directory.EnumerateFileSystemEntries(path).Any() && !Owned(path)) throw new IOException("Daily directory is already in use.");
            // Empty marker creation is atomic: another instance never observes a partially written magic string.
            try { using var file = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); }
            catch (IOException) when (Owned(path)) {/* Another instance reserved this same DocView day. */}
        }
        return path;
    }
    /// <inheritdoc />
    public void Emit(LogEvent value)
    {
        var day = DateOnly.FromDateTime(value.Timestamp.LocalDateTime);
        if (currentDay != day)
        {
            string directory = PrepareDay(options, day);
            var next = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Fallible(file => file.File(formatter, Path.Combine(directory, "docview.jsonl"),
                rollingInterval: RollingInterval.Infinite, fileSizeLimitBytes: options.FileSizeLimitBytes,
                rollOnFileSizeLimit: options.FileSizeLimitBytes is not null, retainedFileCountLimit: options.RetainedFileCount,
                shared: true, buffered: false), new FileFailure(failure)).CreateLogger();
            current?.Dispose(); current = next; currentDay = day; CleanExpired(day);
        }
        current!.Write(value);
    }
    /// <summary>Finite cleanup on day changes; fixed reserved names and a validated marker protect unrelated user files.</summary>
    private void CleanExpired(DateOnly activeDay)
    {
        var oldest = DateOnly.FromDateTime(time.GetLocalNow().DateTime).AddDays(1 - options.RetentionDays); int directories = 0, files = 0;
        try
        {
            string root = Path.GetFullPath(options.Directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string path in System.IO.Directory.EnumerateDirectories(root))
            {
                if (++directories > 4096) { failure("LogRetentionScanLimit"); break; }
                string full = Path.GetFullPath(path); string name = Path.GetFileName(full);
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || IsReparse(full) ||
                    !DateOnly.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ||
                    day >= oldest || day == activeDay || !Owned(full)) continue;
                foreach (string file in System.IO.Directory.EnumerateFiles(full))
                {
                    if (++files > 65536) { failure("LogRetentionScanLimit"); return; }
                    if (!IsPart(Path.GetFileName(file)) || IsReparse(file)) continue;
                    try { File.Delete(file); } catch (Exception error) when (IsFileError(error)) { failure(error.GetType().Name); }
                }
                // Nonrecursive removal: unknown files/subdirectories preserve the directory and its marker.
                if (System.IO.Directory.EnumerateFileSystemEntries(full).All(x => Path.GetFileName(x) == MarkerName))
                {
                    File.Delete(Path.Combine(full, MarkerName)); System.IO.Directory.Delete(full, recursive: false);
                }
            }
        }
        catch (Exception error) when (IsFileError(error)) { failure(error.GetType().Name); }
    }
    private static bool IsPart(string name) => name == "docview.jsonl" || name.StartsWith("docview_", StringComparison.Ordinal) &&
        name.EndsWith(".jsonl", StringComparison.Ordinal) && name.Length is >= 17 and <= 24 && name.AsSpan(8, name.Length - 14).ContainsAnyExceptInRange('0', '9') == false;
    private static bool IsReparse(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException or System.Security.SecurityException;
    private static bool Owned(string path)
    {
        string marker = Path.Combine(path, MarkerName);
        try { return File.Exists(marker) && !IsReparse(marker) && new FileInfo(marker).Length == 0; }
        catch (Exception error) when (IsFileError(error)) { return false; }
    }
    /// <inheritdoc />
    public void Dispose() { current?.Dispose(); current = null; }
    /// <summary>Forwards failures swallowed by the nested standard file sink as safe counters, without SelfLog text.</summary>
    private sealed class FileFailure(Action<string> record) : ILoggingFailureListener
    {
        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
            => record(exception?.GetType().Name ?? kind.ToString());
    }
}
