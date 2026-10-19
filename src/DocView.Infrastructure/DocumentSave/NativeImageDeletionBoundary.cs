using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Реальное удаление точного изображения, исходный SQL и существующий закрытый журнал без очистки файлов и повтора записи.</summary>
/// <remarks>Source semantics/DIV202: current reads and the local editor reservation are not cross-client CAS.
/// Original SQL remains final authority. A normal response is followed by independent whole-facts verification;
/// only that exact receipt is retained. Unknown response/postconditions/storage remain fenced across restart.</remarks>
public sealed class NativeImageDeletionBoundary(INativeImageDeletionRepository repository, INativeImageDeletionJournal journal,
    int actorId, ILogger<NativeImageDeletionBoundary> logger) : IDocumentImageDeletionBoundary, IDocumentImageDeletionRecoveryOutcomeReader
{
    private static readonly JsonSerializerOptions Json = ProtectedNativeCompletionCapture.Options();
    private readonly SemaphoreSlim gate = new(1, 1);
    /// <inheritdoc />
    public DocumentSaveBackend Backend => DocumentSaveBackend.NativeArchive;
    /// <inheritdoc />
    public bool CanDeleteImages => true;
    /// <summary>Возвращает зашифрованную исходную цель, привязанную к исполнителю, интерфейсу только восстановления после перезапуска без чтения текущего источника и полномочий записи.</summary>
    public async Task<DocumentImageDeletionRequest?> ReadRetainedRequestAsync(Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An exact retained operation is required.");
        var entry = await journal.ReadImageDeletionAsync(operationId, token).ConfigureAwait(false); if (entry is null) return null;
        var capture = Read(entry); if (entry.ActorId != actorId) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return new(capture.OperationId, capture.Before, capture.ImageId);
    }
    /// <inheritdoc />
    public async Task<DocumentMergeFacts?> ReadDeletionFactsAsync(DocumentReadContext origin, int documentId, CancellationToken token)
    {
        var facts = await repository.ReadAsync(origin, documentId, token).ConfigureAwait(false);
        return facts?.Properties.ActorId == actorId ? facts : null;
    }
    /// <inheritdoc />
    public async Task<DocumentImageDeletionResult> DeleteImageOnceAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        request.Validate(); if (request.Original.Origin is SimulatorDocumentContext || request.Original.Properties.ActorId != actorId)
            return Result(DocumentImageDeletionOutcome.Rejected, DocumentSaveIssue.Denied);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var existing = await journal.ReadImageDeletionAsync(request.OperationId, token).ConfigureAwait(false);
            if (existing is not null)
            {
                var capture = Read(existing);
                if (!request.Original.HasSameRevision(capture.Before) || request.ImageId != existing.ImageId)
                    return Result(DocumentImageDeletionOutcome.OutcomeUnknown, DocumentSaveIssue.InvalidReceipt);
                if (existing.Phase == "Aborted") return Result(DocumentImageDeletionOutcome.Rejected,
                    capture.AbortIssue == DocumentSaveIssue.None ? DocumentSaveIssue.CapabilityUnavailable : capture.AbortIssue);
                return existing.Phase == "Confirmed" ? Result(DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, capture.Receipt)
                    : Result(DocumentImageDeletionOutcome.OutcomeUnknown, DocumentSaveIssue.ReconciliationRequired);
            }
            var issue = await repository.CheckAsync(request, token).ConfigureAwait(false);
            if (issue != DocumentSaveIssue.None) return Result(DocumentImageDeletionOutcome.Rejected, issue);
            var original = new Capture(request.OperationId, request.Original, request.ImageId, null);
            var entry = new NativeImageDeletionEntry(request.OperationId, 0, actorId, request.Original.Properties.DocumentId,
                request.ImageId, Fingerprint(request.Original), Protect(original), "Accepted");
            await journal.WriteImageDeletionAsync(entry, null, token).ConfigureAwait(false);
            issue = await repository.CheckAsync(request, token).ConfigureAwait(false);
            if (issue != DocumentSaveIssue.None)
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await journal.WriteImageDeletionAsync(entry with { Revision = 1, Phase = "Aborted",
                    ProtectedState = Protect(original with { AbortIssue = issue }) }, 0, stop.Token).ConfigureAwait(false);
                return Result(DocumentImageDeletionOutcome.Rejected, issue);
            }
            entry = entry with { Revision = 1, Phase = "DispatchIntent" };
            await journal.WriteImageDeletionAsync(entry, 0, token).ConfigureAwait(false);
            try { logger.LogInformation("Native image deletion dispatch fenced: {OperationId}/{DocumentId}/{ImageId}", entry.OperationId, entry.DocumentId, entry.ImageId); } catch { }
            try
            {
                await repository.DeleteAsync(request.ImageId, token).ConfigureAwait(false);
                // Независимое подтверждение SQL использует общий срок ожидания команды, а не отменённого вызывающего.
                var after = await repository.ReadAsync(request.Original.Origin, entry.DocumentId, CancellationToken.None).ConfigureAwait(false);
                if (after is null || after.Properties.ActorId != actorId) return Result(DocumentImageDeletionOutcome.OutcomeUnknown, DocumentSaveIssue.Denied);
                var proof = new DocumentImageDeletionReceipt(request.OperationId, request.Original, request.ImageId, after,
                    DateTime.SpecifyKind(after.Properties.ModifiedAt, DateTimeKind.Utc));
                proof.Validate();
                // Подтверждённый журнал — локальный ввод-вывод рабочего процесса; конечный таймер начинается только после проверки SQL.
                using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await journal.WriteImageDeletionAsync(entry with { Revision = 2, Phase = "Confirmed", ProtectedState = Protect(original with { Receipt = proof }) },
                    entry.Revision, observation.Token).ConfigureAwait(false);
                try { logger.LogInformation("Native image deletion receipt confirmed: {OperationId}/{DocumentId}/{ImageId}", entry.OperationId, entry.DocumentId, entry.ImageId); } catch { }
                return Result(DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, proof);
            }
            catch (Exception error)
            {
                try { logger.LogWarning("Native image deletion requires reconciliation: {OperationId}; type {ExceptionType}", request.OperationId, error.GetType().Name); } catch { }
                return Result(DocumentImageDeletionOutcome.OutcomeUnknown, error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.ReconciliationRequired);
            }
        }
        finally { gate.Release(); }
        DocumentImageDeletionResult Result(DocumentImageDeletionOutcome outcome, DocumentSaveIssue issue, DocumentImageDeletionReceipt? receipt = null)
            => new(request.OperationId, Backend, outcome, issue, receipt);
    }
    /// <inheritdoc />
    public async Task<DocumentImageDeletionReceipt?> RecoverImageDeletionAsync(DocumentReadContext origin, Guid operationId, CancellationToken token)
    {
        var entry = await journal.ReadImageDeletionAsync(operationId, token).ConfigureAwait(false);
        if (entry is null) return null;
        var capture = Read(entry);
        if (entry.ActorId != actorId || capture.Before.Origin != origin) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return entry.Phase == "Confirmed" ? capture.Receipt : null;
    }
    /// <inheritdoc />
    public async Task<DocumentImageDeletionResult?> ReadImageDeletionOutcomeAsync(DocumentReadContext origin, Guid operationId,
        int documentId, int imageId, CancellationToken token)
    {
        var entry = await journal.ReadImageDeletionAsync(operationId, token).ConfigureAwait(false);
        if (entry is null) return null;
        var capture = Read(entry);
        if (entry.ActorId != actorId || capture.Before.Origin != origin)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (entry.OperationId != operationId || entry.DocumentId != documentId || entry.ImageId != imageId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        return entry.Phase switch
        {
            "Confirmed" => new(operationId, Backend, DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, capture.Receipt),
            "Aborted" => new(operationId, Backend, DocumentImageDeletionOutcome.Rejected,
                capture.AbortIssue == DocumentSaveIssue.None ? DocumentSaveIssue.CapabilityUnavailable : capture.AbortIssue),
            _ => new(operationId, Backend, DocumentImageDeletionOutcome.OutcomeUnknown, DocumentSaveIssue.ReconciliationRequired)
        };
    }
    private static Capture Read(NativeImageDeletionEntry entry)
    {
        entry.Validate(); var encrypted = Convert.FromBase64String(entry.ProtectedState); byte[] packed = [];
        try
        {
            packed = ProtectedAcquisitionCapture.Transform(encrypted, false);
            using var bytes = new MemoryStream(packed, false); using var decoder = new BrotliStream(bytes, CompressionMode.Decompress); using var plain = new MemoryStream(); var buffer = new byte[4096];
            try
            {
                for (int count; (count = decoder.Read(buffer)) > 0;) { if (plain.Length + count > 128 * 1024) throw new InvalidDataException("Unbounded deletion capture"); plain.Write(buffer, 0, count); }
                var capture = JsonSerializer.Deserialize<Capture>(plain.GetBuffer().AsSpan(0, checked((int)plain.Length)), Json) ?? throw new InvalidDataException("Missing deletion capture");
                capture.Before.Validate(); capture.Receipt?.Validate();
                if (!Enum.IsDefined(capture.AbortIssue) || entry.Phase != "Aborted" && capture.AbortIssue != DocumentSaveIssue.None)
                    throw new InvalidDataException("Mismatched deletion refusal phase.");
                if (capture.OperationId != entry.OperationId || capture.ImageId != entry.ImageId || capture.Before.Properties.ActorId != entry.ActorId ||
                    capture.Before.Properties.DocumentId != entry.DocumentId || Fingerprint(capture.Before) != entry.BeforeFingerprint ||
                    (entry.Phase == "Confirmed") != (capture.Receipt is not null) || capture.Receipt is { } receipt &&
                    (receipt.OperationId != entry.OperationId || receipt.ImageId != entry.ImageId || !receipt.Before.HasSameRevision(capture.Before)))
                    throw new InvalidDataException("Mismatched native deletion evidence");
                return capture;
            }
            finally { CryptographicOperations.ZeroMemory(buffer); CryptographicOperations.ZeroMemory(plain.GetBuffer()); }
        }
        finally { CryptographicOperations.ZeroMemory(encrypted); CryptographicOperations.ZeroMemory(packed); }
    }
    private static string Protect(Capture capture)
    {
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(capture, Json);
        try
        {
            if (plain.Length > 128 * 1024) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            using var bytes = new MemoryStream(); using (var encoder = new BrotliStream(bytes, CompressionLevel.SmallestSize, true)) encoder.Write(plain);
            var packed = bytes.ToArray();
            try
            {
                var encrypted = ProtectedAcquisitionCapture.Transform(packed, true);
                try { var value = Convert.ToBase64String(encrypted); if (value.Length > 4096) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable); return value; }
                finally { CryptographicOperations.ZeroMemory(encrypted); }
            }
            finally { CryptographicOperations.ZeroMemory(packed); }
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    private static string Fingerprint(DocumentMergeFacts facts)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(facts, Json);
        try { return Convert.ToHexString(SHA256.HashData(bytes)); } finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    private sealed record Capture(Guid OperationId, DocumentMergeFacts Before, int ImageId, DocumentImageDeletionReceipt? Receipt,
        DocumentSaveIssue AbortIssue = DocumentSaveIssue.None);
}
