using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Владеет одной ограниченной проверкой реального окончательного файла только чтением до закрытого пакета, конца потока и фактического нулевого выхода.</summary>
    /// <remarks>Returns scalar content facts only, never paths, rights or native SQL identities. Parent owns the
    /// returned task and two-minute process deadline; timeout/partial replies cannot trigger publication replay.</remarks>
    internal Task<StoredDocumentInspection> ArchiveProbeAsync(PrivateArchiveCommitRequest request, CancellationToken token)
    {
        PrivateArchiveCommitProtocol.Validate(request);
        if (request.Action != "Read") throw new ArgumentException("A native probe only observes canonical content.");
        return RunAsync("--private-archive-probe-v1-stdio",
            (input, ct) => WriteRequestAsync(input, request, PrivateArchiveCommitProtocol.MaximumMessageBytes, ct),
            async (output, ct) =>
            {
                var reply = await ReadAsync<PrivateArchiveProbeReply>(output, PrivateArchiveCommitProtocol.MaximumMessageBytes, ct).ConfigureAwait(false);
                if (reply.Version != 1 || reply.OperationId != request.OperationId ||
                    reply.Error is not (null or "Conflict" or "Incomplete" or "AccessDenied" or "IntegrityViolation" or "Unsupported" or "ProbeFailed"))
                    throw new InvalidDataException("Malformed canonical native probe acknowledgement.");
                if (reply.Error is not null)
                {
                    if (reply.Inspection is not null) throw new InvalidDataException("Contradictory canonical native probe failure.");
                    throw new PrivateArchiveProbeException(reply.Error);
                }
                var actual = reply.Inspection; var expected = request.Artifact;
                if (actual is null || actual.Format != expected.Format || actual.Pages != expected.Pages || actual.Bytes != expected.Bytes ||
                    actual.Sha256 is null || actual.Sha256.Length != 64 || actual.Sha256.Any(c => !char.IsAsciiHexDigit(c)) ||
                    !string.Equals(actual.Sha256, expected.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Canonical native inspection differs from captured content.");
                return actual;
            }, TimeSpan.FromMinutes(2), token);
    }
}

/// <summary>Замкнутая ошибка повторного открытия средствами формата без путей, закрытых отпечатков и исходных сообщений исключений.</summary>
internal sealed class PrivateArchiveProbeException(string code) : IOException("Canonical native inspection did not complete.")
{
    /// <summary>Постоянная классификация, преобразуемая владельцем отдельного сохранения.</summary>
    internal string Code { get; } = code;
}
