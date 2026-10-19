using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Владение реальным сопутствующим файлом в существующих закрытых журнале и хранилище артефактов. Сохранение не повторяет.</summary>
public sealed class NativeDocumentSaveRemainderPersistence : IDocumentSaveRemainderPersistence
{
    private readonly ProcessDocumentSaveJournal journal;
    private readonly ProcessDocumentSaveArtifactStore artifacts;
    private readonly int actorId;
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;
    private static readonly JsonSerializerOptions Json = ProtectedNativeCompletionCapture.Options();

    public NativeDocumentSaveRemainderPersistence(ProcessDocumentSaveJournal journal,
        ProcessDocumentSaveArtifactStore artifacts, int actorId)
    {
        this.journal = journal ?? throw new ArgumentNullException(nameof(journal));
        this.artifacts = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); this.actorId = actorId;
    }

    public Task RetainAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => RunAsync(async ct =>
    {
        Validate(capture);
        var existing = await journal.ReadRemainderAsync(capture.RetentionOperationId, ct).ConfigureAwait(false);
        if (existing is not null)
        {
            Match(existing, capture);
            if (existing.State != DocumentSaveRemainderPersistenceState.Sealed)
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            await artifacts.VerifyAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
            return true;
        }
        byte[] plain = Serialize(capture); byte[] encrypted = [];
        ProcessDocumentSaveJournal.RemainderEntry entry;
        try
        {
            encrypted = ProtectedAcquisitionCapture.Transform(plain, true);
            string envelope = Convert.ToBase64String(encrypted);
            if (envelope.Length > 12000) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            entry = new(capture.RetentionOperationId, 0, actorId, Convert.ToHexString(SHA256.HashData(plain)), envelope,
                DocumentSaveRemainderPersistenceState.Intent);
        }
        finally { CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(encrypted); }
        // Намерение устойчиво сохранено до копирования первого байта. Потеря любого подтверждения требует проверки только чтением.
        await journal.WriteRemainderAsync(entry, null, ct).ConfigureAwait(false);
        await artifacts.RetainAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
        await artifacts.VerifyAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
        await journal.WriteRemainderAsync(entry with { Revision = 1, State = DocumentSaveRemainderPersistenceState.Sealed }, 0, ct).ConfigureAwait(false);
        return true;
    }, token);

    public Task<ImmutableArray<DocumentSaveRemainderPersistenceRecord>> ReadPendingAsync(CancellationToken token) => RunAsync(async ct =>
    {
        var pending = (await journal.ReadRemaindersAsync(ct).ConfigureAwait(false)).Where(x => x.ActorId == actorId).ToArray();
        if (pending.Length > 16) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        return pending.Select(x => new DocumentSaveRemainderPersistenceRecord(Recover(x), x.State)).ToImmutableArray();
    }, token);

    public Task<DocumentSaveRemainderPersistenceRecord> VerifyAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) =>
        RunAsync(ct => VerifyOwnedAsync(capture, ct), token);

    private async Task<DocumentSaveRemainderPersistenceRecord> VerifyOwnedAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token)
    {
        Validate(capture);
        var entry = await journal.ReadRemainderAsync(capture.RetentionOperationId, token).ConfigureAwait(false) ??
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        Match(entry, capture);
        if (entry.State is DocumentSaveRemainderPersistenceState.Intent or DocumentSaveRemainderPersistenceState.Sealed)
        {
            await artifacts.VerifyAsync(capture.RetentionOperationId, capture.Remainder, token).ConfigureAwait(false);
            if (entry.State == DocumentSaveRemainderPersistenceState.Intent)
            {
                var sealedEntry = entry with { Revision = checked(entry.Revision + 1), State = DocumentSaveRemainderPersistenceState.Sealed };
                await journal.WriteRemainderAsync(sealedEntry, entry.Revision, token).ConfigureAwait(false); entry = sealedEntry;
            }
        }
        return new(capture, entry.State);
    }

    public Task<IEditingArtifactLease> OpenAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => RunAsync(async ct =>
    {
        var observed = await VerifyOwnedAsync(capture, ct).ConfigureAwait(false);
        if (observed.State != DocumentSaveRemainderPersistenceState.Sealed) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        return await artifacts.OpenCompanionAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
    }, token);

    // ADR-0007: retaining/reviewing a native remainder grants no source replacement authority.
    public Task PinSecondAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, CancellationToken token) =>
        Task.FromException(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
    public Task ObserveSecondRejectionAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second,
        DocumentSaveResult rejection, CancellationToken token) => Task.FromException(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));

    public Task ReleaseAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => RunAsync(async ct =>
    {
        Validate(capture);
        var entry = await journal.ReadRemainderAsync(capture.RetentionOperationId, ct).ConfigureAwait(false) ??
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        Match(entry, capture);
        if (entry.State == DocumentSaveRemainderPersistenceState.Released) return true;
        // Независимо обеспечиваем первый барьер, даже если вызывающий обходит владельца Application.
        var first = await journal.ReadAsync(capture.First.OperationId, ct).ConfigureAwait(false);
        if (first is null || first.ActorId != actorId || first.Backend != capture.First.Backend ||
            first.OperationId != capture.First.OperationId || first.Mode != capture.First.Mode ||
            first.ArchiveId != capture.First.ArchiveId || first.TargetDocumentId != capture.First.TargetDocumentId ||
            first.TargetImageId != capture.First.TargetImageId || first.Required != capture.First.Required ||
            first.ExpectedImage != capture.First.ExpectedImage ||
            first.Phase == DocumentSavePhase.Completed && first.Artifact != capture.First.Artifact ||
            first.Phase is not (DocumentSavePhase.Completed or DocumentSavePhase.Aborted))
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (entry.State == DocumentSaveRemainderPersistenceState.Intent)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (entry.State == DocumentSaveRemainderPersistenceState.Sealed)
        {
            var requested = entry with { Revision = checked(entry.Revision + 1), State = DocumentSaveRemainderPersistenceState.ReleaseRequested };
            await journal.WriteRemainderAsync(requested, entry.Revision, ct).ConfigureAwait(false); entry = requested;
        }
        await artifacts.ReleaseAsync(capture.RetentionOperationId, ct).ConfigureAwait(false);
        await journal.WriteRemainderAsync(entry with { Revision = checked(entry.Revision + 1), State = DocumentSaveRemainderPersistenceState.Released },
            entry.Revision, ct).ConfigureAwait(false);
        return true;
    }, token);

    private void Validate(DocumentSaveRemainderPersistenceCapture capture)
    {
        capture.Validate();
        if (capture.First.Backend != DocumentSaveBackend.NativeArchive || capture.First.ActorId != actorId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
    }
    private static byte[] Serialize(DocumentSaveRemainderPersistenceCapture capture)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(capture, Json);
        if (bytes.Length <= 8192) return bytes;
        CryptographicOperations.ZeroMemory(bytes); throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
    }
    private void Match(ProcessDocumentSaveJournal.RemainderEntry entry, DocumentSaveRemainderPersistenceCapture capture)
    {
        if (entry.ActorId != actorId || entry.OperationId != capture.RetentionOperationId) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var bytes = Serialize(capture);
        try { if (entry.CaptureHash != Convert.ToHexString(SHA256.HashData(bytes))) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    private DocumentSaveRemainderPersistenceCapture Recover(ProcessDocumentSaveJournal.RemainderEntry entry)
    {
        var encrypted = Convert.FromBase64String(entry.ProtectedCapture); byte[] plain = [];
        try
        {
            plain = ProtectedAcquisitionCapture.Transform(encrypted, false);
            if (plain.Length > 8192) throw new InvalidDataException("Unbounded remainder capture.");
            var capture = JsonSerializer.Deserialize<DocumentSaveRemainderPersistenceCapture>(plain, Json) ?? throw new InvalidDataException("Missing remainder capture.");
            Validate(capture); Match(entry, capture); return capture;
        }
        finally { CryptographicOperations.ZeroMemory(encrypted); CryptographicOperations.ZeroMemory(plain); }
    }
    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17) { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try { await gate.WaitAsync(deadline.Token).ConfigureAwait(false); entered = true; return await operation(deadline.Token).ConfigureAwait(false); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}
