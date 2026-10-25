using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessDocumentSaveJournal
{
    internal sealed record RemainderEntry(Guid OperationId, long Revision, int ActorId,
        string CaptureHash, string ProtectedCapture, DocumentSaveRemainderPersistenceState State,
        string RecordKind = "NativeRemainder.v1")
    {
        public string? SecondCaptureHash { get; init; }
        public string? ProtectedSecondCapture { get; init; }
        public DocumentSaveResult? SecondRejection { get; init; }
    }

    internal Task<RemainderEntry?> ReadRemainderAsync(Guid id, CancellationToken token) => RunAsync(async ct =>
    {
        var reply = await transport.JournalAsync(new(root, "Read", id), ct).ConfigureAwait(false);
        return reply.Record is null ? null : ParseRemainder(reply.Record, id);
    }, token);

    internal Task<ImmutableArray<RemainderEntry>> ReadRemaindersAsync(CancellationToken token) => RunAsync(async ct =>
    {
        var reply = await transport.JournalAsync(new(root, "Pending", Guid.Empty, Maximum: PrivateJournalProtocol.MaximumPending), ct).ConfigureAwait(false);
        var result = ImmutableArray.CreateBuilder<RemainderEntry>();
        foreach (var item in reply.Records!)
        {
            using var document = JsonDocument.Parse(item.Record);
            if (document.RootElement.TryGetProperty("RecordKind", out var kind) && kind.GetString() == "NativeRemainder.v1")
                result.Add(ParseRemainder(item.Record, item.OperationId));
        }
        return result.ToImmutable();
    }, token);

    internal Task WriteRemainderAsync(RemainderEntry next, long? expectedRevision, CancellationToken token) => RunAsync(async ct =>
    {
        ValidateRemainder(next, next.OperationId);
        var current = await transport.JournalAsync(new(root, "Read", next.OperationId), ct).ConfigureAwait(false);
        var before = current.Record is null ? null : ParseRemainder(current.Record, next.OperationId);
        if (before?.Revision != expectedRevision ||
            before is null && (next.Revision != 0 || next.State != DocumentSaveRemainderPersistenceState.Intent || next.SecondCaptureHash is not null) ||
            before is not null && (next.Revision != checked(before.Revision + 1) || before.ActorId != next.ActorId ||
                before.CaptureHash != next.CaptureHash || before.ProtectedCapture != next.ProtectedCapture ||
                before.SecondCaptureHash is not null && (before.SecondCaptureHash != next.SecondCaptureHash || before.ProtectedSecondCapture != next.ProtectedSecondCapture) ||
                before.SecondRejection is not null && JsonSerializer.Serialize(before.SecondRejection, Json) != JsonSerializer.Serialize(next.SecondRejection, Json) ||
                before.SecondCaptureHash is null && next.SecondCaptureHash is not null &&
                    (before.State != DocumentSaveRemainderPersistenceState.Sealed || next.State != DocumentSaveRemainderPersistenceState.Sealed) ||
                before.SecondRejection is null && next.SecondRejection is not null &&
                    (before.SecondCaptureHash is null || before.State != DocumentSaveRemainderPersistenceState.Sealed || next.State != DocumentSaveRemainderPersistenceState.Sealed) ||
                before.State == next.State && before.SecondCaptureHash == next.SecondCaptureHash && before.SecondRejection == next.SecondRejection ||
                (before.State, next.State) is not (
                    (DocumentSaveRemainderPersistenceState.Sealed, DocumentSaveRemainderPersistenceState.Sealed) or
                    (DocumentSaveRemainderPersistenceState.Intent, DocumentSaveRemainderPersistenceState.Sealed) or
                    (DocumentSaveRemainderPersistenceState.Sealed, DocumentSaveRemainderPersistenceState.ReleaseRequested) or
                    (DocumentSaveRemainderPersistenceState.ReleaseRequested, DocumentSaveRemainderPersistenceState.Released))))
            throw new InvalidDataException("Invalid native remainder transition.");
        string record = JsonSerializer.Serialize(next, Json);
        if (Encoding.UTF8.GetByteCount(record) > PrivateJournalProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded remainder record.");
        string? hash = current.Record is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(current.Record)));
        await transport.JournalAsync(new(root, "Write", next.OperationId, record, hash,
            next.State == DocumentSaveRemainderPersistenceState.Released), ct).ConfigureAwait(false);
        return true;
    }, token);

    private static RemainderEntry ParseRemainder(string record, Guid id)
    {
        if (Encoding.UTF8.GetByteCount(record) is < 1 or > PrivateJournalProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded remainder record.");
        var entry = JsonSerializer.Deserialize<RemainderEntry>(record, Json) ?? throw new InvalidDataException("Missing remainder record.");
        ValidateRemainder(entry, id); return entry;
    }

    private static void ValidateRemainder(RemainderEntry entry, Guid id)
    {
        if (id == Guid.Empty || entry.OperationId != id || entry.RecordKind != "NativeRemainder.v1" || entry.Revision < 0 ||
            entry.ActorId <= 0 || !Enum.IsDefined(entry.State) || entry.CaptureHash.Length != 64 ||
            entry.CaptureHash.Any(c => !Uri.IsHexDigit(c)) || entry.ProtectedCapture.Length is < 1 or > 12000 ||
            (entry.SecondCaptureHash is null) != (entry.ProtectedSecondCapture is null) ||
            entry.SecondCaptureHash is { } secondHash && (secondHash.Length != 64 || secondHash.Any(c => !Uri.IsHexDigit(c))) ||
            entry.ProtectedSecondCapture is { Length: < 1 or > 12000 } ||
            entry.SecondRejection is not null && entry.SecondCaptureHash is null)
            throw new InvalidDataException("Invalid native remainder record.");
    }
}
