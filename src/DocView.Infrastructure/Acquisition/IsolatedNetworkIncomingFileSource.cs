using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Фактический отменяемый источник UNC с одним помощником в ограниченном задании, ограниченными уведомлениями и неизменными локальными источниками чтения.</summary>
/// <remarks>Composition supplies an authorized UNC scope. Remote enumeration/open/watch/copy never runs in the UI
/// process. Original handles stay open in the helper while consumers borrow the copied read-only FileStream. A killed
/// helper cannot change the already captured local bytes. No failure/cancellation deletes or modifies an original.</remarks>
public sealed class IsolatedNetworkIncomingFileSource : IIncomingFileSource, IIncomingFolderBrowser, IIncomingFileSortedSource
{
    private static readonly SemaphoreSlim workers = new(4, 4);
    // Persistent recursive watchers must not consume the read/copy slots needed to refresh their trees.
    private static readonly SemaphoreSlim watcherWorkers = new(32, 32);
    private SemaphoreSlim WorkerSlots => recursiveWatch ? watcherWorkers : workers;
    private readonly string executable, directory;
    private readonly IncomingFolderKind kind;
    private readonly Guid sourceId;
    private readonly SemaphoreSlim commands = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<IncomingFileChange> notifications = Channel.CreateBounded<IncomingFileChange>(256);
    private readonly bool recursiveWatch;
    private int watchOverflow;
    private readonly Dictionary<Guid, ReadHold> holds = [];
    private Process? process;
    private DecoderJob? job;
    private NamedPipeServerStream? control, events;
    private Task? eventReader;
    private string? staging;
    private bool reserved, closed, failed;

    /// <summary>Фиксирует только область; сетевые вызовы, вызовы ОС и фоновый процесс не запускаются до явного чтения или наблюдения.</summary>
    public IsolatedNetworkIncomingFileSource(string executable, string directory, IncomingFolderKind kind, Guid sourceId, bool recursiveWatch = false)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.StartsWith("\\\\", StringComparison.Ordinal) ||
            !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase) || !directory.StartsWith("\\\\", StringComparison.Ordinal) ||
            directory.StartsWith("\\\\?", StringComparison.Ordinal) || directory.StartsWith("\\\\.", StringComparison.Ordinal) ||
            directory.Length > 1024 || directory.Any(char.IsControl) || !Enum.IsDefined(kind) || sourceId == Guid.Empty)
            throw new ArgumentException("A configured network source is required.");
        this.executable = executable; this.directory = directory; this.kind = kind; this.sourceId = sourceId;
        this.recursiveWatch = recursiveWatch;
    }

    /// <inheritdoc />
    public ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token) => ListSortedAsync(IncomingFileSort.Default, continuation, token);
    public async ValueTask<IncomingFilePage> ListSortedAsync(IncomingFileSort sort, string? continuation, CancellationToken token)
    {
        sort.Validate();
        var result = await RequestAsync(new("list", Continuation: continuation, Sort: sort), token).ConfigureAwait(false);
        var page = result.Page ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (page.Items.IsDefault || page.Items.Length > 100 || page.Items.Any(x => x.SourceId != sourceId))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return page;
    }

    /// <inheritdoc />
    public async ValueTask<IncomingDirectoryPage> ReadDirectoriesAsync(string? continuation, CancellationToken token)
    {
        var result = await RequestAsync(new("folders", Continuation: continuation), token).ConfigureAwait(false);
        var page = result.Directories ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (page.Items.IsDefault || page.Items.Length > 100 || page.Items.Any(row => !DirectoryIncomingFileSource.ValidDirectoryName(row.Name)))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return page;
    }

    /// <inheritdoc />
    public async ValueTask<IncomingFile?> FindAsync(string relativeName, CancellationToken token)
    {
        var result = await RequestAsync(new("find", Name: relativeName), token).ConfigureAwait(false);
        if (result.File is { } file && (file.SourceId != sourceId || file.RelativeName != relativeName))
            throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        return result.File;
    }

    /// <inheritdoc />
    public async ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token)
    {
        if (file is null || file.SourceId != sourceId || file.Length is <= 0 or > 1024L * 1024 * 1024)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        await commands.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            var result = await ExchangeAsync(new("open", File: file), deadline.Token).ConfigureAwait(false);
            if (result.File != file || result.Key == Guid.Empty || holds.ContainsKey(result.Key))
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            var content = new FileStream(Path.Combine(staging!, result.Key.ToString("N") + ".blob"),
                FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (content.Length != file.Length) { content.Dispose(); throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
            var held = new ReadHold(this, result.Key, file, content); holds.Add(result.Key, held);
            return held;
        }
        catch (DeliveryRefusalException refusal) when (refusal.Issue is DeliveryIssue.Busy or DeliveryIssue.SourceChanged) { throw; }
        catch { await TerminateAsync().ConfigureAwait(false); throw; }
        finally { commands.Release(); }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
    {
        // Явно инициализирует наблюдатель только этой настроенной области; без вымышленного поиска файла.
        _ = await RequestAsync(new("watch"), token).ConfigureAwait(false);
        await foreach (var item in notifications.Reader.ReadAllAsync(token).ConfigureAwait(false))
        {
            if (Interlocked.Exchange(ref watchOverflow, 0) != 0) yield return new(IncomingChangeKind.RescanRequired, null);
            yield return item;
        }
    }

    private async ValueTask<IncomingWorkerResponse> RequestAsync(IncomingWorkerCommand command, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        await commands.WaitAsync(deadline.Token).ConfigureAwait(false);
        try { return await ExchangeAsync(command, deadline.Token).ConfigureAwait(false); }
        finally { commands.Release(); }
    }

    private async ValueTask<IncomingWorkerResponse> ExchangeAsync(IncomingWorkerCommand command, CancellationToken token)
    {
        if (closed || failed) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (process is null) await StartAsync(token).ConfigureAwait(false);
        IncomingWorkerResponse result;
        try
        {
            await NativePrintProtocol.WriteAsync(control!, command, token).ConfigureAwait(false);
            result = await NativePrintProtocol.ReadAsync<IncomingWorkerResponse>(control!, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { await TerminateAsync().ConfigureAwait(false); throw; }
        catch { await TerminateAsync().ConfigureAwait(false); throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
        if (result.Issue != DeliveryIssue.None) throw new DeliveryRefusalException(result.Issue);
        return result;
    }

    private async Task StartAsync(CancellationToken token)
    {
        if (!OperatingSystem.IsWindows() || new DriveInfo(Path.GetPathRoot(executable)!).DriveType != DriveType.Fixed)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (!await WorkerSlots.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        reserved = true;
        try
        {
            string root = Path.GetFullPath(Path.GetTempPath());
            var drive = new DriveInfo(Path.GetPathRoot(root)!);
            if (root.StartsWith("\\\\", StringComparison.Ordinal) || drive.DriveType != DriveType.Fixed || drive.AvailableFreeSpace < 2L * 1024 * 1024 * 1024)
                throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            staging = Path.Combine(root, "docview-incoming-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            string controlName = "docview-network-incoming-" + Guid.NewGuid().ToString("N"), eventName = "docview-network-incoming-" + Guid.NewGuid().ToString("N");
            control = Pipe(controlName, PipeDirection.InOut); events = Pipe(eventName, PipeDirection.In);
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--native-incoming-worker"); start.ArgumentList.Add(controlName); start.ArgumentList.Add(eventName);
            process = await Task.Run(() => Process.Start(start), token).ConfigureAwait(false)
                ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            job = new DecoderJob(process);
            await Task.WhenAll(control.WaitForConnectionAsync(token), events.WaitForConnectionAsync(token)).ConfigureAwait(false);
            await NativePrintProtocol.WriteAsync(control, new IncomingWorkerCommand("init", directory, kind, sourceId, staging, RecursiveWatch: recursiveWatch), token).ConfigureAwait(false);
            var ready = await NativePrintProtocol.ReadAsync<IncomingWorkerResponse>(control, token).ConfigureAwait(false);
            if (ready.Issue != DeliveryIssue.None) throw new DeliveryRefusalException(ready.Issue);
            eventReader = ReadEventsAsync();
        }
        catch { await TerminateAsync().ConfigureAwait(false); throw; }
    }

    private async Task ReadEventsAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                var change = await NativePrintProtocol.ReadAsync<IncomingFileChange>(events!, lifetime.Token).ConfigureAwait(false);
                if (!notifications.Writer.TryWrite(recursiveWatch ? change : new(IncomingChangeKind.RescanRequired, null)))
                    Interlocked.Exchange(ref watchOverflow, 1);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch { notifications.Writer.TryComplete(new DeliveryRefusalException(DeliveryIssue.Unavailable)); }
    }

    private async ValueTask ReleaseAsync(ReadHold held)
    {
        await commands.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!holds.ContainsKey(held.Key)) return;
            held.Stream.Dispose();
            if (!failed && process is { HasExited: false })
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    await NativePrintProtocol.WriteAsync(control!, new IncomingWorkerCommand("release", Key: held.Key), deadline.Token).ConfigureAwait(false);
                    var result = await NativePrintProtocol.ReadAsync<IncomingWorkerResponse>(control!, deadline.Token).ConfigureAwait(false);
                    if (result.Issue != DeliveryIssue.None) throw new DeliveryRefusalException(result.Issue);
                }
                catch { await TerminateAsync().ConfigureAwait(false); }
            }
            File.Delete(Path.Combine(staging!, held.Key.ToString("N") + ".blob")); holds.Remove(held.Key);
        }
        finally { commands.Release(); }
    }

    private async Task TerminateAsync()
    {
        failed = true;
        job?.Dispose(); job = null;
        if (process is { HasExited: false })
        {
            process.Kill(true);
            using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await process.WaitForExitAsync(drain.Token).ConfigureAwait(false); }
            catch { throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); }
        }
    }

    /// <summary>Закрывает допуск, дожидается наблюдателя и собственного дочернего процесса, затем удаляет только закрытые копии; неосвобождённые заимствования нужно сначала вернуть.</summary>
    public async ValueTask DisposeAsync()
    {
        closed = true; await lifetime.CancelAsync().ConfigureAwait(false);
        await commands.WaitAsync().ConfigureAwait(false);
        try
        {
            if (holds.Count != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            if (!failed && process is { HasExited: false })
            {
                using var closeDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    await NativePrintProtocol.WriteAsync(control!, new IncomingWorkerCommand("close"), closeDeadline.Token).ConfigureAwait(false);
                    var result = await NativePrintProtocol.ReadAsync<IncomingWorkerResponse>(control!, closeDeadline.Token).ConfigureAwait(false);
                    if (result.Issue != DeliveryIssue.None) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
                    await process.WaitForExitAsync(closeDeadline.Token).ConfigureAwait(false);
                    if (process.ExitCode != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
                }
                catch
                {
                    await TerminateAsync().ConfigureAwait(false);
                    throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
                }
            }
            await TerminateAsync().ConfigureAwait(false);
            if (eventReader is not null) await eventReader.ConfigureAwait(false);
            notifications.Writer.TryComplete(); control?.Dispose(); events?.Dispose(); process?.Dispose(); process = null;
            if (staging is not null)
            {
                foreach (string path in Directory.EnumerateFiles(staging))
                {
                    if (Path.GetExtension(path) != ".blob" || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _))
                        throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
                    File.Delete(path);
                }
                Directory.Delete(staging, false); staging = null;
            }
            if (reserved) { WorkerSlots.Release(); reserved = false; }
        }
        finally { commands.Release(); }
    }

    private static NamedPipeServerStream Pipe(string name, PipeDirection direction) => new(name, direction, 1, PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    private sealed class ReadHold(IsolatedNetworkIncomingFileSource owner, Guid key, IncomingFile file, FileStream stream) : IIncomingFileRead
    {
        public Guid Key => key;
        public FileStream Stream => stream;
        public IncomingFile File => file;
        public Stream Content => stream;
        public ValueTask DisposeAsync() => owner.ReleaseAsync(this);
    }
}
