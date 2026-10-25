using System.Collections.Immutable;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Native companion ownership in the existing private journal and artifact store. Never replays a save.</summary>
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
        // Intent is durable before the first byte copy. Any lost acknowledgment requires readonly verification.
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
        return pending.Select(x => new DocumentSaveRemainderPersistenceRecord(Recover(x), x.State, RecoverSecond(x))).ToImmutableArray();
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
        return new(capture, entry.State, RecoverSecond(entry));
    }

    public Task<IEditingArtifactLease> OpenAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => RunAsync(async ct =>
    {
        var observed = await VerifyOwnedAsync(capture, ct).ConfigureAwait(false);
        if (observed.State != DocumentSaveRemainderPersistenceState.Sealed) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        return await artifacts.OpenCompanionAsync(capture.RetentionOperationId, capture.Remainder, ct).ConfigureAwait(false);
    }, token);

    public Task PinSecondAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, CancellationToken token) => RunAsync(async ct =>
    {
        Validate(capture); second.Validate(capture);
        if (second.PreAdmissionRejection is not null) throw new ArgumentException("A pin cannot create a rejection.");
        var observed = await VerifyOwnedAsync(capture, ct).ConfigureAwait(false);
        if (observed.State != DocumentSaveRemainderPersistenceState.Sealed) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var entry = (await journal.ReadRemainderAsync(capture.RetentionOperationId, ct).ConfigureAwait(false))!;
        if (RecoverSecond(entry) is { } existing)
        {
            if (!SameSecond(existing, second)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return true;
        }
        var first = await journal.ReadAsync(capture.First.OperationId, ct).ConfigureAwait(false);
        if (first is not { Phase: DocumentSavePhase.Completed } || first.Artifact != capture.First.Artifact ||
            first.ActorId != actorId || first.Backend != DocumentSaveBackend.NativeArchive || first.Completed != first.Required ||
            first.Mode != capture.First.Mode || first.ArchiveId != capture.First.ArchiveId || first.TargetDocumentId != capture.First.TargetDocumentId ||
            first.TargetImageId != capture.First.TargetImageId || first.Required != capture.First.Required || first.ExpectedImage != capture.First.ExpectedImage ||
            !first.ReplacedPrintedImageIds.SequenceEqual(capture.First.ReplacedPrintedImageIds))
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(second, Json); byte[] encrypted = [];
        try
        {
            if (plain.Length > 8192) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            using var compressed = new MemoryStream();
            using (var encode = new BrotliStream(compressed, CompressionLevel.SmallestSize, true)) encode.Write(plain);
            byte[] bytes = compressed.ToArray();
            try { encrypted = ProtectedAcquisitionCapture.Transform(bytes, true); }
            finally { CryptographicOperations.ZeroMemory(bytes); CryptographicOperations.ZeroMemory(compressed.GetBuffer()); }
            await journal.WriteRemainderAsync(entry with { Revision = checked(entry.Revision + 1),
                SecondCaptureHash = Convert.ToHexString(SHA256.HashData(plain)), ProtectedSecondCapture = Convert.ToBase64String(encrypted) }, entry.Revision, ct).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(encrypted); }
        return true;
    }, token);
    public Task ObserveSecondRejectionAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second,
        DocumentSaveResult rejection, CancellationToken token) => RunAsync(async ct =>
    {
        Validate(capture); second.Validate(capture); second.ValidateRejection(rejection);
        var entry = await journal.ReadRemainderAsync(capture.RetentionOperationId, ct).ConfigureAwait(false) ??
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        Match(entry, capture);
        if (entry.State != DocumentSaveRemainderPersistenceState.Sealed || RecoverSecond(entry) is not { } pinned || !SameSecond(pinned, second))
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        // Actual observed rejection plus conditional journal allocation creates a durable no-dispatch tombstone.
        // A racing accepted operation wins the same identity and forces reconciliation; absence alone never suffices.
        var closed = new DocumentSaveJournalEntry(second.OperationId, 0, actorId, DocumentSaveMode.ReplaceImage,
            capture.First.ArchiveId, second.Baseline.Image.DocumentId, second.Baseline.Image.ImageId, DocumentSavePhase.Accepted,
            null, null, null, DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.None)
        { Backend = DocumentSaveBackend.NativeArchive, NoDispatchRejection = true,
            ExpectedImage = new(second.Baseline.Image.PrintedFormId, second.Baseline.Image.OriginalStorageId, second.NativeParameters?.IsMain == true) };
        var current = await journal.ReadAsync(second.OperationId, ct).ConfigureAwait(false);
        if (current is null) { await journal.WriteAsync(closed, null, ct).ConfigureAwait(false); current = closed; }
        if (!current.NoDispatchRejection || current.Backend != closed.Backend || current.ActorId != closed.ActorId ||
            current.Mode != closed.Mode || current.ArchiveId != closed.ArchiveId || current.TargetDocumentId != closed.TargetDocumentId ||
            current.TargetImageId != closed.TargetImageId || current.Required != closed.Required || current.ExpectedImage != closed.ExpectedImage)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (current.Phase == DocumentSavePhase.Accepted)
        {
            current = closed with { Revision = 1, Phase = DocumentSavePhase.Aborted, AbortIssue = rejection.Issue };
            await journal.WriteAsync(current, 0, ct).ConfigureAwait(false);
        }
        if (current.Phase != DocumentSavePhase.Aborted || current.AbortIssue != rejection.Issue || current.Artifact is not null ||
            current.ActorId != actorId || current.TargetImageId != second.Baseline.Image.ImageId || current.TargetDocumentId != second.Baseline.Image.DocumentId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (entry.SecondRejection is not null)
        {
            if (JsonSerializer.Serialize(entry.SecondRejection, Json) != JsonSerializer.Serialize(rejection, Json))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            return true;
        }
        await journal.WriteRemainderAsync(entry with { Revision = checked(entry.Revision + 1), SecondRejection = rejection }, entry.Revision, ct).ConfigureAwait(false);
        return true;
    }, token);

    public Task ReleaseAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => RunAsync(async ct =>
    {
        Validate(capture);
        var entry = await journal.ReadRemainderAsync(capture.RetentionOperationId, ct).ConfigureAwait(false) ??
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        Match(entry, capture);
        if (entry.State == DocumentSaveRemainderPersistenceState.Released) return true;
        // Independently enforce the first fence even if a caller bypasses the Application owner.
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
        // Enforced independently of Application: a pinned unknown second operation always retains its companion.
        if (RecoverSecond(entry) is { } second)
        {
            var terminal = await journal.ReadAsync(second.OperationId, ct).ConfigureAwait(false);
            if (terminal is null || terminal.ActorId != actorId || terminal.Backend != DocumentSaveBackend.NativeArchive ||
                terminal.Mode != DocumentSaveMode.ReplaceImage || terminal.ArchiveId != capture.First.ArchiveId ||
                terminal.TargetDocumentId != second.Baseline.Image.DocumentId || terminal.TargetImageId != second.Baseline.Image.ImageId ||
                terminal.Required != DocumentSaveRequiredSteps.PropertiesAndPersons ||
                terminal.ExpectedImage != new DocumentSaveExpectedImage(second.Baseline.Image.PrintedFormId, second.Baseline.Image.OriginalStorageId, second.NativeParameters?.IsMain == true) ||
                terminal.Phase is not (DocumentSavePhase.Completed or DocumentSavePhase.Aborted) ||
                terminal.Phase == DocumentSavePhase.Completed && (terminal.Artifact != second.Artifact || terminal.Completed != terminal.Required ||
                    terminal.Identities?.DocumentId != terminal.TargetDocumentId || terminal.Identities?.ImageId != terminal.TargetImageId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        }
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
    private static bool SameSecond(DocumentSaveRemainderSecondCapture x, DocumentSaveRemainderSecondCapture y) =>
        x.OperationId == y.OperationId && x.Artifact == y.Artifact && x.Baseline.Origin == y.Baseline.Origin &&
        x.Baseline.Image == y.Baseline.Image && x.Baseline.Properties.HasSameRevision(y.Baseline.Properties) && x.NativeParameters == y.NativeParameters;
    private DocumentSaveRemainderSecondCapture? RecoverSecond(ProcessDocumentSaveJournal.RemainderEntry entry)
    {
        if (entry.ProtectedSecondCapture is null) return null;
        byte[] encrypted = Convert.FromBase64String(entry.ProtectedSecondCapture); byte[] plain = []; byte[] compressed = [];
        try
        {
            compressed = ProtectedAcquisitionCapture.Transform(encrypted, false);
            using var source = new MemoryStream(compressed, false);
            using var decode = new BrotliStream(source, CompressionMode.Decompress);
            using var output = new MemoryStream();
            byte[] buffer = new byte[1024];
            try
            {
                for (int read; (read = decode.Read(buffer)) > 0;)
                {
                    if (output.Length + read > 8192) throw new InvalidDataException("Unbounded second capture.");
                    output.Write(buffer, 0, read);
                }
                plain = output.ToArray();
            }
            finally { CryptographicOperations.ZeroMemory(buffer); CryptographicOperations.ZeroMemory(output.GetBuffer()); }
            if (plain.Length > 8192 || Convert.ToHexString(SHA256.HashData(plain)) != entry.SecondCaptureHash)
                throw new InvalidDataException("Invalid second capture integrity.");
            var second = JsonSerializer.Deserialize<DocumentSaveRemainderSecondCapture>(plain, Json) ?? throw new InvalidDataException("Missing second capture.");
            second = second with { PreAdmissionRejection = entry.SecondRejection };
            second.Validate(Recover(entry)); return second;
        }
        finally { CryptographicOperations.ZeroMemory(encrypted); CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(compressed); }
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
        // Compare recovered facts, not a reserialized hash: additive schema defaults must preserve historical v1 captures.
        var actual = Recover(entry);
        if (actual.RetentionOperationId != capture.RetentionOperationId || actual.Remainder != capture.Remainder ||
            actual.Source.DraftId != capture.Source.DraftId || actual.Source.GraphRevision != capture.Source.GraphRevision ||
            actual.Source.Baseline.Origin != capture.Source.Baseline.Origin || actual.Source.Baseline.Image != capture.Source.Baseline.Image ||
            !actual.Source.Baseline.Properties.HasSameRevision(capture.Source.Baseline.Properties) ||
            JsonSerializer.Serialize(actual.First, Json) != JsonSerializer.Serialize(capture.First, Json))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
    }
    private DocumentSaveRemainderPersistenceCapture Recover(ProcessDocumentSaveJournal.RemainderEntry entry)
    {
        var encrypted = Convert.FromBase64String(entry.ProtectedCapture); byte[] plain = [];
        try
        {
            plain = ProtectedAcquisitionCapture.Transform(encrypted, false);
            if (plain.Length > 8192 || entry.CaptureHash != Convert.ToHexString(SHA256.HashData(plain))) throw new InvalidDataException("Invalid remainder capture integrity.");
            var capture = JsonSerializer.Deserialize<DocumentSaveRemainderPersistenceCapture>(plain, Json) ?? throw new InvalidDataException("Missing remainder capture.");
            Validate(capture);
            if (capture.RetentionOperationId != entry.OperationId || capture.First.ActorId != entry.ActorId)
                throw new InvalidDataException("Cross-owner remainder capture.");
            return capture;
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
