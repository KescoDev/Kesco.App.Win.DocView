using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Private metadata filesystem command, sharing the existing owned job/stdio transport without decoding images.</summary>
internal sealed partial class EditingWorkerTransport
{
    /// <summary>Accepts only a complete bounded reply and actual zero process exit; no filesystem retry.</summary>
    /// <remarks>Root/record remain private stdin. Ten seconds plus finite teardown covers even blocked native flush.
    /// Error/cancellation after a write requires exact read/CAS; this method never infers whether rename happened.</remarks>
    internal Task<PrivateJournalReply> JournalAsync(PrivateJournalRequest request, CancellationToken token)
    {
        PrivateJournalProtocol.Validate(request);
        return RunAsync("--private-journal-v1-stdio",
            (input, ct) => WriteRequestAsync(input, request, PrivateJournalProtocol.MaximumRequestBytes, ct),
            async (output, ct) =>
            {
                var reply = await ReadAsync<PrivateJournalReply>(output, PrivateJournalProtocol.MaximumReplyBytes, ct).ConfigureAwait(false);
                if (reply.Version != 1 || reply.OperationId != request.OperationId ||
                    reply.Error is not (null or "Conflict" or "Capacity" or "AccessDenied" or "InvalidRecord" or "JournalIOFailed"))
                    throw new InvalidDataException("Malformed private journal reply.");
                if (reply.Error is not null) throw new PrivateJournalException(reply.Error);
                bool valid = request.Action switch
                {
                    "Write" => reply.Written && reply.Record is null && reply.Records is null,
                    "Read" => !reply.Written && reply.Records is null,
                    "Pending" => !reply.Written && reply.Record is null && reply.Records is not null && reply.Records.Length <= request.Maximum,
                    _ => false
                };
                if (!valid)
                    throw new InvalidDataException("Inconsistent private journal reply.");
                return reply;
            }, TimeSpan.FromSeconds(10), token);
    }
}

/// <summary>Safe private worker reason, without storage paths/content or native exception text.</summary>
internal sealed class PrivateJournalException(string code) : IOException("Private recovery journal operation failed.")
{
    /// <summary>Closed protocol reason for conditional conflict/capacity/IO handling, never provider text.</summary>
    internal string Code { get; } = code;
}
