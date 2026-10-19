using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Владеет одним ограниченным процессом окончательного файла стенда до полного ограниченного пакета, конца потока и фактического нулевого выхода.</summary>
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

/// <summary>Замкнутый результат отдельного файла без путей, отпечатков, метаданных документа и исходных исключений.</summary>
internal sealed class PrivateArchiveCommitException(string code) : IOException("Stand canonical file operation did not complete.")
{
    /// <summary>Постоянная техническая классификация, преобразуемая владельцем стенда в безопасную проблему приложения.</summary>
    internal string Code { get; } = code;
}
