using System.Globalization;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;

namespace DocView.Infrastructure;

/// <summary>Журналы по дате события и запуску, ограниченная собственная очистка при запуске и смене дня или размера.</summary>
internal sealed class DailyDirectoryFileSink : ILogEventSink, IDisposable
{
    internal const string MarkerName = ".docview-log-day";
    internal const string RunMarkerName = ".docview-log-run";
    private readonly DocViewLoggingOptions options;
    private readonly ITextFormatter formatter;
    private readonly Action<string> failure;
    private readonly TimeProvider time;
    private Logger? current;
    private DateOnly? currentDay;
    private long estimatedBytes;
    private bool repair;
    internal DailyDirectoryFileSink(DocViewLoggingOptions options, ITextFormatter formatter, Action<string> failure, TimeProvider? clock = null)
    { options.Validate(); this.options = options; this.formatter = formatter; this.failure = failure; time = clock ?? TimeProvider.System; CleanExpired(); }
    internal static string FirstPath(DocViewLoggingOptions options, DateOnly day)
        => Path.Combine(options.Directory, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), options.ApplicationInstanceId.ToString("N"), "docview.jsonl");
    internal static string PrepareDay(DocViewLoggingOptions options, DateOnly day)
    {
        if (HasLinkedAncestor(options.Directory)) throw new IOException("Linked journal root.");
        System.IO.Directory.CreateDirectory(options.Directory);
        string run = Path.GetDirectoryName(FirstPath(options, day))!;
        string date = Path.GetDirectoryName(run)!;
        Reserve(date, MarkerName); Reserve(run, RunMarkerName); return run;
    }
    private static void Reserve(string directory, string markerName)
    {
        System.IO.Directory.CreateDirectory(directory);
        if (IsReparse(directory)) throw new IOException("Linked journal directory.");
        string marker = Path.Combine(directory, markerName);
        if (File.Exists(marker)) { if (!Owned(directory, markerName)) throw new IOException("Unknown journal ownership."); return; }
        if (System.IO.Directory.EnumerateFileSystemEntries(directory).Any() && !Owned(directory, markerName)) throw new IOException("Unknown journal contents.");
        try { using var file = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.Read); }
        catch (IOException) when (Owned(directory, markerName)) { }
    }
    public void Emit(LogEvent value)
    {
        var day = DateOnly.FromDateTime(value.Timestamp.LocalDateTime);
        var oldest = DateOnly.FromDateTime(time.GetLocalNow().DateTime).AddDays(1 - options.RetentionDays);
        if (day < oldest || value.Timestamp < time.GetUtcNow().AddHours(-72)) { failure("LogExpiredQueuedEvent"); return; }
        if (currentDay != day || repair)
        {
            string directory = PrepareDay(options, day);
            var next = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Fallible(file => file.File(formatter, Path.Combine(directory, "docview.jsonl"),
                rollingInterval: RollingInterval.Infinite, fileSizeLimitBytes: options.FileSizeLimitBytes,
                rollOnFileSizeLimit: options.FileSizeLimitBytes is not null, retainedFileCountLimit: options.RetainedFileCount,
                shared: false, buffered: false), new FileFailure(code => { repair = true; failure(code); })).CreateLogger();
            current?.Dispose(); current = next; currentDay = day; repair = false; estimatedBytes = 0; CleanExpired();
        }
        current!.Write(value);
        estimatedBytes += 65536; // Консервативное ограниченное условие запуска сканирования не задерживает производителя; асинхронный потребитель единственный.
        if (options.FileSizeLimitBytes is { } limit && estimatedBytes >= limit) { estimatedBytes = 0; CleanExpired(); }
    }
    internal void CleanExpired()
    {
        var oldest = DateOnly.FromDateTime(time.GetLocalNow().DateTime).AddDays(1 - options.RetentionDays);
        var cutoff = time.GetUtcNow().AddHours(-72).UtcDateTime;
        int directories = 0, files = 0;
        try
        {
            if (HasLinkedAncestor(options.Directory)) { failure("LogRetentionLinkedRoot"); return; }
            if (!System.IO.Directory.Exists(options.Directory)) return;
            foreach (string date in System.IO.Directory.EnumerateDirectories(options.Directory))
            {
                if (++directories > 4096) { failure("LogRetentionScanLimit"); return; }
                if (IsReparse(date) || !DateOnly.TryParseExact(Path.GetFileName(date), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || !Owned(date, MarkerName)) continue;
                foreach (string run in System.IO.Directory.EnumerateDirectories(date))
                {
                    if (++directories > 4096) { failure("LogRetentionScanLimit"); return; }
                    if (IsReparse(run) || !Guid.TryParseExact(Path.GetFileName(run), "N", out _) || !Owned(run, RunMarkerName)) continue;
                    bool active = currentDay == day && Path.GetFileName(run) == options.ApplicationInstanceId.ToString("N");
                    RemoveParts(run, day < oldest); if (!active) RemoveEmpty(run, RunMarkerName);
                }
                // Очистка прежних общих суточных файлов, принадлежащих маркеру, при миграции; без неизвестных файлов и рекурсии.
                RemoveParts(date, day < oldest); RemoveEmpty(date, MarkerName);
            }
        }
        catch (Exception error) when (IsFileError(error)) { failure("LogRetentionFailure_" + error.GetType().Name); }
        void RemoveParts(string directory, bool expiredDate)
        {
            foreach (string file in System.IO.Directory.EnumerateFiles(directory))
            {
                if (++files > 65536) throw new IOException("Retention scan bound.");
                if (!IsPart(Path.GetFileName(file)) || IsReparse(file) || !expiredDate && File.GetLastWriteTimeUtc(file) >= cutoff) continue;
                try { File.Delete(file); } catch (Exception error) when (IsFileError(error)) { failure("LogRetentionFailure_" + error.GetType().Name); }
            }
        }
        static void RemoveEmpty(string directory, string marker)
        {
            if (System.IO.Directory.EnumerateFileSystemEntries(directory).All(x => Path.GetFileName(x) == marker))
            { File.Delete(Path.Combine(directory, marker)); System.IO.Directory.Delete(directory, recursive: false); }
        }
    }
    private static bool IsPart(string name) => name == "docview.jsonl" || name.StartsWith("docview_", StringComparison.Ordinal) &&
        name.EndsWith(".jsonl", StringComparison.Ordinal) && name.Length is >= 17 and <= 24 && name.AsSpan(8, name.Length - 14).ContainsAnyExceptInRange('0', '9') == false;
    private static bool IsReparse(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    private static bool HasLinkedAncestor(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            if (System.IO.Directory.Exists(current) && IsReparse(current)) return true;
        return false;
    }
    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException or System.Security.SecurityException;
    private static bool Owned(string path, string markerName)
    {
        string marker = Path.Combine(path, markerName);
        try { return File.Exists(marker) && !IsReparse(marker) && new FileInfo(marker).Length == 0; }
        catch (Exception error) when (IsFileError(error)) { return false; }
    }
    public void Dispose() { current?.Dispose(); current = null; }
    private sealed class FileFailure(Action<string> record) : ILoggingFailureListener
    {
        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
            => record(exception?.GetType().Name ?? kind.ToString());
    }
}
