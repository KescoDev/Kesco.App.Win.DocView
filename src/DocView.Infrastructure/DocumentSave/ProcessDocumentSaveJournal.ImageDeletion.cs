using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessDocumentSaveJournal
{
    /// <inheritdoc />
    public Task<NativeImageDeletionEntry?> ReadImageDeletionAsync(Guid operationId, CancellationToken token) => RunAsync(async ct =>
    {
        var reply = await transport.JournalAsync(new(root, "Read", operationId), ct).ConfigureAwait(false);
        return reply.Record is null ? null : ParseImageDeletion(reply.Record, operationId);
    }, token);
    /// <inheritdoc />
    public Task WriteImageDeletionAsync(NativeImageDeletionEntry next, long? expectedRevision, CancellationToken token) => RunAsync(async ct =>
    {
        next.Validate(); var current = await transport.JournalAsync(new(root, "Read", next.OperationId), ct).ConfigureAwait(false);
        var before = current.Record is null ? null : ParseImageDeletion(current.Record, next.OperationId);
        if (before?.Revision != expectedRevision || before is null && (next.Revision != 0 || next.Phase != "Accepted") ||
            before is not null && (next.Revision != checked(before.Revision + 1) || before.ActorId != next.ActorId ||
                before.DocumentId != next.DocumentId || before.ImageId != next.ImageId || before.BeforeFingerprint != next.BeforeFingerprint ||
                (before.Phase, next.Phase) is not (("Accepted", "DispatchIntent") or ("Accepted", "Aborted") or ("DispatchIntent", "Confirmed")) ||
                next.Phase != "Confirmed" && before.ProtectedState != next.ProtectedState))
            throw new InvalidDataException("Invalid native image deletion journal transition.");
        var record = JsonSerializer.Serialize(next, Json);
        if (Encoding.UTF8.GetByteCount(record) > PrivateJournalProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded native deletion receipt.");
        string? hash = current.Record is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(current.Record)));
        await transport.JournalAsync(new(root, "Write", next.OperationId, record, hash, next.Phase is "Confirmed" or "Aborted"), ct).ConfigureAwait(false);
        return true;
    }, token);
    private static bool IsImageDeletion(string record, Guid operationId)
    {
        using var json = JsonDocument.Parse(record);
        if (!json.RootElement.TryGetProperty("RecordKind", out var kind)) return false;
        if (kind.GetString() == "NativeRemainder.v1") { _ = ParseRemainder(record, operationId); return true; }
        if (kind.GetString() == "NativeArchiveMutation.v1") { _ = ParseMutation(record, operationId); return true; }
        if (kind.GetString() != "NativeImageDeletion.v1") throw new InvalidDataException("Unknown private operation kind.");
        _ = ParseImageDeletion(record, operationId); return true;
    }
    private static NativeImageDeletionEntry ParseImageDeletion(string record, Guid operationId)
    {
        if (Encoding.UTF8.GetByteCount(record) is < 1 or > PrivateJournalProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded deletion record.");
        var entry = JsonSerializer.Deserialize<NativeImageDeletionEntry>(record, Json) ?? throw new InvalidDataException("Missing deletion record.");
        entry.Validate(); if (entry.OperationId != operationId) throw new InvalidDataException("Cross-operation deletion record."); return entry;
    }
}
