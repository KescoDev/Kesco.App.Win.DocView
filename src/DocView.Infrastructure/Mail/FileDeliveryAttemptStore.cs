using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Закрытый локальный журнал намерения отправки с атомарными созданием и заменой без записи прежней БД.</summary>
/// <remarks>Composition supplies an existing private application directory. One cross-process exclusive lock
/// covers each read/transition; no waiting/retry on a busy lock. Files contain operation hashes and receipts,
/// never body, addresses, filenames or SQL. Durable Flush(true) precedes atomic move. Capacity is 4096 intents;
/// no eviction that could authorize repeat sends. Remote IDs are private business metadata, not diagnostics.
/// Local filesystem work runs on one observed task; actual kernel completion is drained before cancellation.</remarks>
public sealed class FileDeliveryAttemptStore : IDeliveryAttemptStore
{
    private readonly string directory;
    /// <summary>Создаёт владельца закрытого локального заранее созданного каталога журнала; произвольный сетевой путь не принимает.</summary>
    public FileDeliveryAttemptStore(string directory)
    {
        var full = Path.GetFullPath(directory);
        if (!Path.IsPathFullyQualified(directory) || full.StartsWith(@"\\", StringComparison.Ordinal) || !Directory.Exists(full) ||
            (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new ArgumentException("A private local journal directory is required.");
        this.directory = full;
    }
    /// <inheritdoc />
    public ValueTask<DeliveryAttempt?> ReadAsync(Guid id, CancellationToken token) => RunAsync(() => ReadCore(id), token);
    /// <inheritdoc />
    public ValueTask<bool> CreateAsync(DeliveryAttempt attempt, CancellationToken token) => RunAsync(() =>
    {
        Validate(attempt);
        if (File.Exists(Resolve(attempt.IntentId))) return false;
        if (Directory.EnumerateFiles(directory, "*.json").Take(4097).Count() >= 4096) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        WriteCore(attempt, replace: false); return true;
    }, token);
    /// <inheritdoc />
    public ValueTask<bool> ReplaceAsync(DeliveryAttempt expected, DeliveryAttempt updated, CancellationToken token) => RunAsync(() =>
    {
        Validate(expected); Validate(updated);
        if (expected.IntentId != updated.IntentId || expected.Fingerprint != updated.Fingerprint ||
            expected.Dispatched && !updated.Dispatched || expected.Receipt?.State == DeliveryState.Accepted && updated.Receipt != expected.Receipt)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (ReadCore(expected.IntentId) != expected) return false;
        WriteCore(updated, replace: true); return true;
    }, token);

    private ValueTask<T> RunAsync<T>(Func<T> action, CancellationToken token) => new(Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var lockPath = Path.Combine(directory, "delivery.lock");
        RefuseReparse(lockPath);
        using var exclusive = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        token.ThrowIfCancellationRequested();
        return action();
    }, token));

    private DeliveryAttempt? ReadCore(Guid id)
    {
        var path = Resolve(id); RefuseReparse(path);
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > 16 * 1024) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
        var attempt = JsonSerializer.Deserialize<DeliveryAttempt>(stream) ?? throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
        Validate(attempt);
        if (attempt.IntentId != id) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
        return attempt;
    }

    private void WriteCore(DeliveryAttempt attempt, bool replace)
    {
        var path = Resolve(attempt.IntentId); RefuseReparse(path);
        var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(stream, attempt); stream.Flush(flushToDisk: true); }
            File.Move(temporary, path, overwrite: replace);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private string Resolve(Guid id) => id != Guid.Empty ? Path.Combine(directory, id.ToString("N") + ".json") : throw new DeliveryRefusalException(DeliveryIssue.Invalid);
    private static void RefuseReparse(string path)
    {
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
    }
    private static void Validate(DeliveryAttempt attempt)
    {
        if (attempt.IntentId == Guid.Empty || attempt.Fingerprint is not { Length: 64 } || !attempt.Fingerprint.All(Uri.IsHexDigit) ||
            attempt.Receipt is { } receipt && (!receipt.IsValidFor(attempt.IntentId) ||
                !attempt.Dispatched && receipt.State == DeliveryState.Accepted))
            throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
    }
}
