using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Owns one copy/read/delete process through bounded framing, exact acknowledgement and actual exit.</summary>
    /// <remarks>Copy uses two minutes, read/hash two minutes for at most1GiB, delete ten seconds; each has finite
    /// teardown through the common job transport. No decoder/GPU fallback or filesystem retry is applied.
    /// Private roots, source workspaces and fingerprints travel only over stdin and never enter diagnostics.</remarks>
    internal Task<PrivateSaveArtifactReply> SaveArtifactAsync(PrivateSaveArtifactRequest request, CancellationToken token)
    {
        PrivateSaveArtifactProtocol.Validate(request);
        return RunAsync("--private-save-artifact-v1-stdio",
            (input, ct) => WriteRequestAsync(input, request, PrivateSaveArtifactProtocol.MaximumMessageBytes, ct),
            async (output, ct) =>
            {
                var reply = await ReadAsync<PrivateSaveArtifactReply>(output, PrivateSaveArtifactProtocol.MaximumMessageBytes, ct).ConfigureAwait(false);
                if (reply.Version != 1 || reply.OperationId != request.OperationId ||
                    request.Artifact is { } expected && reply.ArtifactId != expected.ArtifactId ||
                    reply.Error is not (null or "Conflict" or "Incomplete" or "Capacity" or "AccessDenied" or "IntegrityViolation" or "ArtifactIOFailed"))
                    throw new InvalidDataException("Malformed private artifact acknowledgement.");
                if (reply.Error is not null)
                {
                    if (reply.Sealed || reply.Removed) throw new InvalidDataException("Contradictory private artifact failure.");
                    throw new PrivateSaveArtifactException(reply.Error);
                }
                if (request.Action == "Delete" ? !reply.Removed || reply.Sealed : !reply.Sealed || reply.Removed || reply.ArtifactId == Guid.Empty)
                    throw new InvalidDataException("Incomplete private artifact acknowledgement.");
                return reply;
            }, request.Action == "Delete" ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(2), token);
    }
}

/// <summary>Closed private durability failure; no filesystem path, document data or native message escapes the transport.</summary>
internal sealed class PrivateSaveArtifactException(string code) : IOException("Private save artifact operation did not complete.")
{
    /// <summary>Closed capacity/conflict/incomplete/IO reason for owned staging/recovery.</summary>
    internal string Code { get; } = code;
}
