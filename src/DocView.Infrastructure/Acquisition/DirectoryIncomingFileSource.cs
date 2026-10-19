using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Входящая папка ограниченной области без рекурсии, с ограниченными страницами по ключу, исключительным удержанием готовности и собственным наблюдателем.</summary>
/// <remarks>Created for a private/authorized folder, never an arbitrary UI-selected path. No original deletion.
/// Metadata enumeration is bounded at 50000 files and retains only the best 101 page rows. Created/changed is
/// invalidation, not readiness. A caller must first observe a stable nonzero version over the readiness interval;
/// an open read handle then denies writers/deleters through save consumption. Producer completion or format
/// validation is still required by B13: stable size alone is not proof of a complete TIFF/PDF. Explicit overflow
/// requests bounded rescan. This adapter accepts local fixed-volume folders only: native remote FaxPath/scan
/// shares require an independently supervised network-file adapter. One filesystem operation at a time with
/// observed completion; no abandoned OS calls.</remarks>
public sealed partial class DirectoryIncomingFileSource : IIncomingFileSource, IIncomingFolderBrowser, IIncomingFileSortedSource
{
    private readonly string directory;
    private readonly IncomingFolderKind kind;
    private readonly Guid sourceId;
    private readonly ILogger<DirectoryIncomingFileSource> logger;
    private readonly FileSystemWatcher watcher;
    private readonly SemaphoreSlim io = new(1, 1); // Bounds observed directory/probe pool work to one operation.
    private readonly Channel<IncomingFileChange> changes = Channel.CreateBounded<IncomingFileChange>(new BoundedChannelOptions(256)
    { FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false });
    private readonly Dictionary<string, (string Version, long Observed)> probes = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan stability;
    private readonly object changesGate = new(); // Enqueue, overflow and empty observation share one wake-up boundary.
    private int rescan, closed;

    /// <summary>Регистрирует фактическую папку и наблюдателя; общие каталоги стенда не создаются и не меняются.</summary>
    public DirectoryIncomingFileSource(string directory, IncomingFolderKind kind, Guid sourceId, TimeSpan? stability = null,
        ILogger<DirectoryIncomingFileSource>? logger = null, bool recursiveWatch = false)
        : this(directory, kind, sourceId, stability, false, logger, recursiveWatch) { }

    // Remote OS calls are admitted only by the separately supervised incoming-file worker in this assembly.
    internal DirectoryIncomingFileSource(string directory, IncomingFolderKind kind, Guid sourceId, TimeSpan? stability, bool isolatedNetwork,
        ILogger<DirectoryIncomingFileSource>? logger = null, bool recursiveWatch = false)
    {
        if (!Enum.IsDefined(kind) || sourceId == Guid.Empty) throw new ArgumentException("An incoming source identity is required.");
        this.directory = Path.GetFullPath(directory); this.kind = kind; this.sourceId = sourceId;
        this.logger = logger ?? NullLogger<DirectoryIncomingFileSource>.Instance;
        if (!isolatedNetwork && (this.directory.StartsWith(@"\\", StringComparison.Ordinal) ||
            OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(this.directory)!).DriveType != DriveType.Fixed))
            throw new ArgumentException("A local fixed-volume incoming directory is required.");
        this.stability = stability ?? TimeSpan.FromMilliseconds(500);
        if (this.stability <= TimeSpan.Zero || this.stability > TimeSpan.FromSeconds(5) || !Directory.Exists(this.directory) ||
            (File.GetAttributes(this.directory) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("An accessible incoming directory is required.");
        watcher = new FileSystemWatcher(this.directory)
        { IncludeSubdirectories = recursiveWatch, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 8192 };
        watcher.Created += Changed; watcher.Changed += Changed; watcher.Deleted += Removed; watcher.Renamed += Renamed; watcher.Error += Overflow;
        watcher.EnableRaisingEvents = true;
    }

    /// <inheritdoc />
    public ValueTask<IncomingFile?> FindAsync(string relativeName, CancellationToken token) => RunAsync<IncomingFile?>(() =>
    {
        if (!Directory.Exists(directory)) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var path = Resolve(relativeName); var info = new FileInfo(path);
        return info.Exists ? Describe(info) : null;
    }, token);

    /// <inheritdoc />
    public ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token) => ListSortedAsync(IncomingFileSort.Default, continuation, token);
    public ValueTask<IncomingFilePage> ListSortedAsync(IncomingFileSort sort, string? continuation, CancellationToken token) => RunAsync(() =>
    {
        sort.Validate();
        Cursor? cursor = ParseCursor(continuation);
        if (cursor is not null && (cursor.Field != sort.Field || cursor.Ascending != sort.Ascending)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var page = new List<IncomingFile>(101); int examined = 0;
        foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
        {
            token.ThrowIfCancellationRequested();
            if (++examined > 50000) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            if (!ScanFileMetadata.Supports(path, kind)) continue;
            IncomingFile row;
            try { row = Describe(new FileInfo(path)); }
            catch (FileNotFoundException) { continue; }
            if (cursor is not null && Compare(row, cursor) <= 0) continue;
            int position = page.BinarySearch(row, Comparer<IncomingFile>.Create((left, right) => Compare(left, SortCursor(right, sort))));
            page.Insert(position < 0 ? ~position : position, row);
            if (page.Count > 101) page.RemoveAt(101);
        }
        bool more = page.Count > 100;
        if (more) page.RemoveAt(100);
        string? next = more ? JsonSerializer.Serialize(SortCursor(page[^1], sort)) : null;
        return new IncomingFilePage(page.ToImmutableArray(), next);
    }, token);

    /// <inheritdoc />
    public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token) => RunAsync<IIncomingFileRead>(() =>
    {
        if (file.SourceId != sourceId) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        var path = Resolve(file.RelativeName);
        var current = Describe(new FileInfo(path));
        if (current != file || current.Length <= 0) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!probes.TryGetValue(file.RelativeName, out var before) || before.Version != current.Version)
        {
            if (probes.Count >= 512 && !probes.ContainsKey(file.RelativeName)) probes.Remove(probes.Keys.First());
            probes[file.RelativeName] = (current.Version, now);
            throw new DeliveryRefusalException(DeliveryIssue.Busy);
        }
        if (System.Diagnostics.Stopwatch.GetElapsedTime(before.Observed, now) < stability) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        FileStream? stream = null;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            token.ThrowIfCancellationRequested();
            if (stream.Length != file.Length || Describe(new FileInfo(path)) != file) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            var owner = new ReadHold(file, stream); stream = null; return owner;
        }
        catch (IOException error) { Failure(error, "OpenReady", "Busy"); throw new DeliveryRefusalException(DeliveryIssue.Busy); }
        finally { stream?.Dispose(); }
    }, token);

    /// <inheritdoc />
    public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
    {
        while (await changes.Reader.WaitToReadAsync(token).ConfigureAwait(false))
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                IncomingFileChange? item;
                lock (changesGate)
                {
                    // Переполнение при активном опустошении должно быть обработано до возврата к ожиданию пустого канала.
                    // После обнаружения пустоты под этой блокировкой производитель должен успешно поставить элемент в очередь и разбудить читателя.
                    if (rescan != 0) { rescan = 0; item = new(IncomingChangeKind.RescanRequired, null); }
                    else if (!changes.Reader.TryRead(out item)) break;
                }
                yield return item;
            }
        }
    }

    private ValueTask<T> RunAsync<T>(Func<T> action, CancellationToken token) => new(RunCoreAsync(action, token));
    private async Task<T> RunCoreAsync<T>(Func<T> action, CancellationToken token)
    {
        if (Volatile.Read(ref closed) != 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (!await io.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try
        {
            return await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                if (Volatile.Read(ref closed) != 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                try { return action(); }
                catch (DeliveryRefusalException) { throw; }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) { Failure(error, "Filesystem", "Unavailable"); throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
            }, token).ConfigureAwait(false);
        }
        finally { io.Release(); }
    }

    private void Failure(Exception error, string step, string outcome)
    {
        try
        {
            logger.Log(error is IOException or UnauthorizedAccessException ? LogLevel.Warning : LogLevel.Error,
            new EventId(2444, "IncomingSourceFileFailure"), error,
            "Incoming source {ItemId} {Step} ended with {Outcome}", sourceId, step, outcome);
        }
        catch { }
    }

    private IncomingFile Describe(FileInfo file)
    {
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var date = kind == IncomingFolderKind.Scanner ? file.CreationTime : file.CreationTimeUtc;
        string description = Path.GetFileNameWithoutExtension(file.Name);
        if (kind == IncomingFolderKind.Scanner && ScanFileMetadata.Parse(file.Name, file.CreationTimeUtc.Year) is { } metadata)
        { date = metadata.Date; description = metadata.Description; }
        var identity = WindowsIncomingFileIdentity.TryRead(file.FullName);
        var version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{identity}:{file.Length}:{file.CreationTimeUtc.Ticks}:{file.LastWriteTimeUtc.Ticks}")));
        return new(sourceId, file.Name, file.Length, file.CreationTimeUtc, file.LastWriteTimeUtc, date, description, version);
    }
    private Cursor? ParseCursor(string? value)
    {
        if (value is null) return null;
        if (value.Length > 4096) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        Cursor cursor;
        try { cursor = JsonSerializer.Deserialize<Cursor>(value) ?? throw new InvalidDataException(); }
        catch { throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
        if (cursor.SourceId != sourceId) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        _ = Resolve(cursor.Name); return cursor;
    }
    private string Resolve(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name is "." or ".." || name.IndexOfAny(['/', '\\', ':', '\0']) >= 0 || !ScanFileMetadata.Supports(name, kind))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        return Path.Combine(directory, name);
    }
    private static int Compare(IncomingFile left, IncomingFile right) => Compare(left, new Cursor(left.SourceId, right.DisplayDate, right.RelativeName));
    private static int Compare(IncomingFile left, Cursor right)
    {
        int value = right.Field switch
        {
            IncomingFileSortField.Name => StringComparer.OrdinalIgnoreCase.Compare(left.RelativeName, right.Name),
            IncomingFileSortField.Description => StringComparer.OrdinalIgnoreCase.Compare(left.Description, right.Text),
            IncomingFileSortField.ChangedDate => left.LastWriteUtc.CompareTo(right.Date),
            _ => left.DisplayDate.CompareTo(right.Date)
        };
        if (!right.Ascending) value = -value;
        return value == 0 ? StringComparer.Ordinal.Compare(left.RelativeName, right.Name) : value;
    }
    private static Cursor SortCursor(IncomingFile row, IncomingFileSort sort) => new(row.SourceId,
        sort.Field == IncomingFileSortField.ChangedDate ? row.LastWriteUtc : row.DisplayDate, row.RelativeName, sort.Field, sort.Ascending, row.Description);
    private void Changed(object sender, FileSystemEventArgs e) => Publish(new(IncomingChangeKind.Changed, e.Name));
    private void Removed(object sender, FileSystemEventArgs e) => Publish(new(IncomingChangeKind.Removed, e.Name));
    private void Renamed(object sender, RenamedEventArgs e)
    { Publish(new(IncomingChangeKind.Removed, e.OldName)); Publish(new(IncomingChangeKind.Renamed, e.Name)); }
    private void Overflow(object sender, ErrorEventArgs e)
    { Publish(new(IncomingChangeKind.RescanRequired, null)); }
    private void Publish(IncomingFileChange item)
    {
        lock (changesGate)
        {
            if (Volatile.Read(ref closed) != 0) return;
            if (!changes.Writer.TryWrite(item)) rescan = 1;
        }
    }
    /// <summary>Останавливает обработчики, дожидается собственной файловой работы и завершает единственный поток изменений; заимствованные чтения не закрывает.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        watcher.EnableRaisingEvents = false; watcher.Dispose(); changes.Writer.TryComplete();
        await io.WaitAsync().ConfigureAwait(false); io.Release();
    }
    private sealed record Cursor(Guid SourceId, DateTime Date, string Name, IncomingFileSortField Field = IncomingFileSortField.Date, bool Ascending = false, string? Text = null);
    private sealed class ReadHold(IncomingFile file, FileStream stream) : IIncomingFileRead
    {
        public IncomingFile File => file;
        public Stream Content => stream;
        public ValueTask DisposeAsync() => stream.DisposeAsync();
    }
}
