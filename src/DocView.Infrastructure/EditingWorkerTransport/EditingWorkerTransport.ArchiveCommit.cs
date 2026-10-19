using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Owns one finite stand canonical-file process through bounded framing, EOF and actual zero exit.</summary>
    /// <remarks>Filesystem acknowledgements carry no native SQL identities. Timeout/partial output is never
    /// retried as a copy; recovery must independently observe exact durable ownership and content.</remarks>
    internal Task<PrivateArchiveCommitReply> ArchiveCommitAsync(PrivateArchiveCommitRequest request, CancellationToken token)
    {
        PrivateArchiveCommitProtocol.Validate(request);
        return RunAsync("--private-archive-commit-v1-stdio",
            (input, ct) => WriteRequestAsync(input, request, PrivateArchiveCommitProtocol.MaximumMessageBytes, ct),
            async (output, ct) =>
            {
                var reply = await ReadAsync<PrivateArchiveCommitReply>(output, PrivateArchiveCommitProtocol.MaximumMessageBytes, ct).ConfigureAwait(false);
                if (reply.Version != 1 || reply.OperationId != request.OperationId ||
                    reply.Error is not (null or "Conflict" or "Incomplete" or "Capacity" or "AccessDenied" or "IntegrityViolation" or "CommitIOFailed"))
                    throw new InvalidDataException("Malformed stand canonical acknowledgement.");
                if (reply.Error is not null)
                {
                    if (reply.Sealed || reply.Removed) throw new InvalidDataException("Contradictory stand canonical failure.");
                    throw new PrivateArchiveCommitException(reply.Error);
                }
                if (request.Action == "Delete" ? !reply.Removed || reply.Sealed : !reply.Sealed || reply.Removed)
                    throw new InvalidDataException("Incomplete stand canonical acknowledgement.");
                return reply;
            }, request.Action == "Delete" ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(2), token);
    }
}

/// <summary>Closed standalone file outcome, without paths, fingerprints, document metadata or raw exceptions.</summary>
internal sealed class PrivateArchiveCommitException(string code) : IOException("Stand canonical file operation did not complete.")
{
    /// <summary>Fixed technical classification mapped to a safe Application issue by the stand-only owner.</summary>
    internal string Code { get; } = code;
}
