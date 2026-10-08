using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Portable consumer of the isolated WIA STA helper; only explicit capture touches a selected device.</summary>
/// <remarks>Composition enables acquisition only after the scanner replacement decision. The batch owns local
/// TIFFs until the ordinary incoming/B13 consumer finishes; no partial/error result is imported automatically.</remarks>
public sealed class IsolatedWiaScanner(NativePrintProcess worker, bool acquisitionEnabled = false) : IScannerDeviceAdapter, IAsyncDisposable
{
    private readonly SemaphoreSlim captureGate = new(1, 1);
    private string? pendingCleanup;
    private bool closed;

    /// <summary>Enumerates connected scanner identities without connecting or transferring from a device.</summary>
    public async ValueTask<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken token)
    {
        var result = await worker.ExecuteAsync(new("wia-list"), token).ConfigureAwait(false);
        if (result.Issue != DeliveryIssue.None || result.Scanners is not { Length: <= 128 } devices
            || devices.Any(device => device.Id is not { Length: > 0 and <= 1024 } || device.Name.Length > 1024))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return devices;
    }

    /// <summary>Reads actual transfer items/default DPI for the explicitly selected connected device.</summary>
    public async ValueTask<IReadOnlyList<ScannerItem>> ReadItemsAsync(string deviceId, CancellationToken token)
    {
        var request = new ScannerCapture(deviceId, "discovery", 1);
        if (!request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var result = await worker.ExecuteAsync(new("wia-items", Scanner: request), token).ConfigureAwait(false);
        if (result.Issue != DeliveryIssue.None || result.ScannerItems is not { Length: <= 128 } items
            || items.Any(item => item.Id is not { Length: > 0 and <= 1024 } || item.Name is not { Length: <= 1024 }))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return items;
    }

    /// <summary>Returns only a completed ordered batch; caller must dispose it after all source borrows drain.</summary>
    public async ValueTask<IScannerCaptureBatch> CaptureAsync(ScannerCapture request, CancellationToken token)
    {
        if (!acquisitionEnabled) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (!request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (!await captureGate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        string? scope = null;
        try
        {
            if (closed) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            RetryCleanup();
            string temporary = Path.GetFullPath(Path.GetTempPath());
            var drive = new DriveInfo(Path.GetPathRoot(temporary)!);
            if (temporary.StartsWith("\\\\", StringComparison.Ordinal) || drive.DriveType != DriveType.Fixed
                || drive.AvailableFreeSpace < 1024L * 1024 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            scope = Path.Combine(temporary, "docview-scan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scope);
            var result = await worker.ExecuteAsync(new("wia-scan", Directory: scope, Scanner: request), token).ConfigureAwait(false);
            if (result.Issue != DeliveryIssue.None || result.ScannedFiles is not { Length: > 0 and <= 100 } files)
                throw new DeliveryRefusalException(result.Issue == DeliveryIssue.None ? DeliveryIssue.PreparationFailed : result.Issue);
            int next = 1; long total = 0;
            for (int index = 0; index < files.Length; index++)
            {
                var file = files[index];
                string expected = index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + ".tif";
                if (file.Name != expected || file.FirstPage != next || file.PageCount <= 0
                    || file.Bytes <= 0 || new FileInfo(Path.Combine(scope, expected)).Length != file.Bytes)
                    throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed);
                next += file.PageCount; total += file.Bytes;
                if (next - 1 > request.MaximumPages || total > 512L * 1024 * 1024)
                    throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            }
            var batch = new WiaScanBatch(scope, files);
            scope = null; return batch;
        }
        finally
        {
            try { if (scope is not null) { pendingCleanup = scope; RetryCleanup(); } }
            finally { captureGate.Release(); }
        }
    }

    /// <summary>After the caller cancels/drains device operations, retries retained incomplete-transfer cleanup.
    /// A failure retains its exact directory and can be retried by the window close owner.</summary>
    public async ValueTask DisposeAsync()
    {
        await captureGate.WaitAsync().ConfigureAwait(false);
        try { closed = true; RetryCleanup(); }
        finally { captureGate.Release(); }
    }

    private void RetryCleanup()
    {
        if (pendingCleanup is null) return;
        try { WiaScanBatch.Cleanup(pendingCleanup); pendingCleanup = null; }
        catch { throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); }
    }
}

/// <summary>Owns completed device output and the ordinary incoming source; B13 receives existing held streams.</summary>
public sealed class WiaScanBatch : IScannerCaptureBatch
{
    private readonly string scope;
    private readonly SemaphoreSlim closeGate = new(1, 1);
    private bool closed;
    /// <summary>Captured transfer order and frame counts, before the directory's display sorting.</summary>
    public IReadOnlyList<ScannerTransferFile> Files { get; }
    /// <summary>Existing incoming adapter over the batch's private local output.</summary>
    public IIncomingFileSource Source { get; }
    internal WiaScanBatch(string scope, ScannerTransferFile[] files)
    {
        this.scope = scope; Files = Array.AsReadOnly(files);
        Source = new DirectoryIncomingFileSource(scope, IncomingFolderKind.Scanner, Guid.NewGuid());
    }
    /// <summary>Drains the source, then removes only its private TIFFs. Outstanding consumers cause retryable cleanup failure.</summary>
    public async ValueTask DisposeAsync()
    {
        await closeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (closed) return;
            await Source.DisposeAsync().ConfigureAwait(false);
            Cleanup(scope); closed = true;
        }
        finally { closeGate.Release(); }
    }
    internal static void Cleanup(string directory)
    {
        var scope = new DirectoryInfo(directory);
        if (!scope.Exists) return;
        if (!scope.Name.StartsWith("docview-scan-", StringComparison.Ordinal)
            || (scope.Attributes & FileAttributes.ReparsePoint) != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
        foreach (var file in scope.EnumerateFiles())
        {
            if (file.Name.Length != 7 || file.Name[3..] != ".tif" || !file.Name[..3].All(char.IsAsciiDigit)
                || (file.Attributes & FileAttributes.ReparsePoint) != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            file.Delete();
        }
        scope.Delete(false);
    }
}
