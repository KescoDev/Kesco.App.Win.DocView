using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Закрытое хранилище восстановления сохранения с внешне ограниченными файловыми заданиями; синхронный ввод-вывод не достигает WPF.</summary>
/// <remarks>Composition supplies the existing document worker and owns this adapter. One active operation and
/// at most32 waiting calls bound process demand; coordinator normally supplies one producer. Ten-second
/// admission/operation cancellation propagates to the process/job, whose transport observes finite teardown.
/// Conditional full-record hashes close the cross-process read/write race; phase semantics stay Application-owned.
/// Unknown/unfinished files survive restart. Native recovery metadata is current-user encrypted; it grants
/// only explicit missing-group continuation, never content dispatch replay.</remarks>
public sealed partial class ProcessDocumentSaveJournal : IDocumentSaveJournal, INativeImageDeletionJournal, INativeArchiveMutationJournal
{
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 16,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
    private readonly string root;
    private readonly EditingWorkerTransport transport;
    // Protects one journal protocol operation, including conditional read/write, not domain request admission.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Проверяет только доверенную конфигурацию; фактическая работа каталогов, ACL и файлов остаётся в собственном рабочем процессе.</summary>
    public ProcessDocumentSaveJournal(string workerExecutable, ILogger<ProcessDocumentSaveJournal> logger, string? root = null)
    {
        this.root = PrivateJournalProtocol.ValidateRoot(root ?? PrivateJournalProtocol.DefaultRoot);
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <inheritdoc />
    public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => RunAsync(async ct =>
    {
        var reply = await transport.JournalAsync(new(root, "Read", operationId), ct).ConfigureAwait(false);
        return reply.Record is null ? null : Parse(reply.Record, operationId);
    }, token);

    /// <inheritdoc />
    public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) => RunAsync(async ct =>
    {
        DocumentSaveJournalRules.Validate(entry);
        var current = await transport.JournalAsync(new(root, "Read", entry.OperationId), ct).ConfigureAwait(false);
        var before = current.Record is null ? null : Parse(current.Record, entry.OperationId);
        if (before?.Revision != expectedRevision) throw new InvalidDataException("Journal revision conflict.");
        DocumentSaveJournalRules.ValidateTransition(before, entry);
        string record = JsonSerializer.Serialize(entry, Json);
        string? expectedHash = current.Record is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(current.Record)));
        await transport.JournalAsync(new(root, "Write", entry.OperationId, record, expectedHash,
            !entry.CleanupPending && entry.Phase is DocumentSavePhase.Completed or DocumentSavePhase.Aborted), ct).ConfigureAwait(false);
        return true;
    }, token);

    /// <inheritdoc />
    public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => RunAsync(async ct =>
    {
        if (maximum is < 1 or > PrivateJournalProtocol.MaximumPending) throw new ArgumentOutOfRangeException(nameof(maximum));
        var reply = await transport.JournalAsync(new(root, "Pending", Guid.Empty, Maximum: PrivateJournalProtocol.MaximumPending), ct).ConfigureAwait(false);
        var records = reply.Records!.Where(record => !IsImageDeletion(record.Record, record.OperationId))
            .Select(record => Parse(record.Record, record.OperationId)).ToImmutableArray();
        if (records.Select(entry => entry.OperationId).Distinct().Count() != records.Length)
            throw new InvalidDataException("Repeated pending operation identity.");
        return records.Where(entry => entry.CleanupPending || entry.Phase is not (DocumentSavePhase.Completed or DocumentSavePhase.Aborted)).Take(maximum).ToImmutableArray();
    }, token);

    /// <summary>Строго проверяет ограниченные закрытые скалярные записи до предоставления сведений восстановления слою приложения.</summary>
    private static DocumentSaveJournalEntry Parse(string record, Guid? operationId)
    {
        if (Encoding.UTF8.GetByteCount(record) is < 1 or > PrivateJournalProtocol.MaximumRecordBytes)
            throw new InvalidDataException("Unbounded save journal record.");
        var entry = JsonSerializer.Deserialize<DocumentSaveJournalEntry>(record, Json) ?? throw new InvalidDataException("Empty save journal record.");
        DocumentSaveJournalRules.Validate(entry);
        if (operationId is { } expected && entry.OperationId != expected) throw new InvalidDataException("Cross-operation journal record.");
        return entry;
    }

    /// <summary>Ограничивает спрос очереди и владеет конечным сроком ожидания блокировки и вызовов протокола.</summary>
    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 33) { Interlocked.Decrement(ref waiting); throw new IOException("Private journal is busy."); }
        bool entered = false;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try { await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true; return await operation(linked.Token).ConfigureAwait(false); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}
