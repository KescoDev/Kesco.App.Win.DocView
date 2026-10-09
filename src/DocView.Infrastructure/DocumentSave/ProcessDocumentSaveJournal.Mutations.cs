using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessDocumentSaveJournal
{
    /// <inheritdoc />
    public Task<NativeArchiveMutationEntry?> ReadMutationAsync(Guid operationId, CancellationToken token) => RunAsync(async ct =>
    {
        var reply = await transport.JournalAsync(new(root, "Read", operationId), ct).ConfigureAwait(false);
        return reply.Record is null ? null : ParseMutation(reply.Record, operationId);
    }, token);
    /// <inheritdoc />
    public Task WriteMutationAsync(NativeArchiveMutationEntry next, long? expectedRevision, CancellationToken token) => RunAsync(async ct =>
    {
        next.Validate(); var current = await transport.JournalAsync(new(root, "Read", next.OperationId), ct).ConfigureAwait(false);
        var before = current.Record is null ? null : ParseMutation(current.Record, next.OperationId);
        if (before?.Revision != expectedRevision || before is null && (next.Revision != 0 || next.Phase != "Accepted") ||
            before is not null && (next.Revision != checked(before.Revision + 1) || before.ActorId != next.ActorId || before.Kind != next.Kind ||
                before.DocumentId != next.DocumentId || before.Fingerprint != next.Fingerprint ||
                (before.Phase, next.Phase) is not (("Accepted", "DispatchIntent") or ("Accepted", "Aborted") or ("DispatchIntent", "Confirmed")) ||
                next.Phase != "Confirmed" && before.ProtectedState != next.ProtectedState))
            throw new InvalidDataException("Invalid native mutation journal transition.");
        var record = JsonSerializer.Serialize(next, Json);
        if (Encoding.UTF8.GetByteCount(record) > PrivateJournalProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded native mutation receipt.");
        string? hash = current.Record is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(current.Record)));
        await transport.JournalAsync(new(root, "Write", next.OperationId, record, hash, next.Phase is "Confirmed" or "Aborted"), ct).ConfigureAwait(false);
        return true;
    }, token);
    private static NativeArchiveMutationEntry ParseMutation(string record, Guid operationId)
    {
        if (Encoding.UTF8.GetByteCount(record) is < 1 or > PrivateJournalProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded mutation record.");
        var entry = JsonSerializer.Deserialize<NativeArchiveMutationEntry>(record, Json) ?? throw new InvalidDataException("Missing mutation record.");
        entry.Validate(); if (entry.OperationId != operationId) throw new InvalidDataException("Cross-operation mutation record."); return entry;
    }
}
