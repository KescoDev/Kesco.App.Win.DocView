using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Owns one finite stand copy/read/delete process, including closed framing and actual zero exit.</summary>
    /// <remarks>Private roots/hash travel only over stdin. No codec/GPU fallback, filesystem replay or SQL
    /// command occurs. Missing ownership can acknowledge cleanup but cannot return a successful stage.</remarks>
    internal Task<PrivateArchiveStageReply> ArchiveStageAsync(PrivateArchiveStageRequest request, CancellationToken token)
    {
        PrivateArchiveStageProtocol.Validate(request);
        return RunArchiveStageAsync(request, token, native: false);
    }

    /// <summary>Uses the same supervised stage ledger/worker with explicit native catalog scope; never invokes simulator commit.</summary>
    internal Task<PrivateArchiveStageReply> NativeArchiveStageAsync(PrivateArchiveStageRequest request, CancellationToken token)
    {
        PrivateArchiveStageProtocol.ValidateNative(request);
        return RunArchiveStageAsync(request, token, native: true);
    }

    private Task<PrivateArchiveStageReply> RunArchiveStageAsync(PrivateArchiveStageRequest request, CancellationToken token, bool native)
    {
        return RunAsync(native ? "--native-archive-stage-v1-stdio" : "--private-archive-stage-v1-stdio",
            (input, ct) => WriteRequestAsync(input, request, PrivateArchiveStageProtocol.MaximumMessageBytes, ct),
            async (output, ct) =>
            {
                var reply = await ReadAsync<PrivateArchiveStageReply>(output, PrivateArchiveStageProtocol.MaximumMessageBytes, ct).ConfigureAwait(false);
                if (reply.Version != 1 || reply.OperationId != request.OperationId || !WorkerFileFailure.IsValid(reply.FileFailureHResult) ||
                    reply.Error is null && reply.FileFailureHResult is not null ||
                    reply.Error is not (null or "Conflict" or "Incomplete" or "Capacity" or "AccessDenied" or "IntegrityViolation" or "StageIOFailed"))
                    throw new InvalidDataException("Malformed stand staging acknowledgement.");
                if (reply.Error is not null)
                {
                    if (reply.Sealed || reply.Removed || reply.StageToken != Guid.Empty)
                        throw new InvalidDataException("Contradictory stand staging failure.");
                    throw new PrivateArchiveStageException(reply.Error, reply.FileFailureHResult);
                }
                if (request.Action == "Delete" ? !reply.Removed || reply.Sealed : !reply.Sealed || reply.Removed || reply.StageToken == Guid.Empty)
                    throw new InvalidDataException("Incomplete stand staging acknowledgement.");
                return reply;
            }, request.Action == "Delete" ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(2), token);
    }
}

/// <summary>Closed stand filesystem failure with no paths, content, hashes or native exception messages.</summary>
internal sealed class PrivateArchiveStageException : IOException
{
    /// <summary>Fixed technical outcome mapped by the stand adapter to a safe Application issue.</summary>
    internal string Code { get; }
    internal PrivateArchiveStageException(string code, int? fileFailureHResult = null) : base("Archive staging did not complete.")
    { Code = code; if (fileFailureHResult is { } observed) HResult = observed; }
}
