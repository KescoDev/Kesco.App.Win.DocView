using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    // This JSON is framed private stdio, never HTML or a diagnostic sink; preserve bounded ASCII base64 encoding.
    private static readonly JsonSerializerOptions CatalogWireJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Владеет одним ограниченным закрытым процессом метаданных до точной структуры, конца потока и фактического нулевого выхода.</summary>
    /// <remarks>Digest validates an opaque CAS observation, not a native identity/permission or document content receipt.</remarks>
    internal Task<PrivateStandCatalogReply> StandCatalogAsync(PrivateStandCatalogRequest request, CancellationToken token)
    {
        PrivateStandCatalogProtocol.Validate(request);
        return RunAsync("--private-stand-catalog-v1-stdio",
            (input, ct) => WriteRequestBytesAsync(input, JsonSerializer.SerializeToUtf8Bytes(request, CatalogWireJson), PrivateStandCatalogProtocol.MaximumMessageBytes, ct),
            async (output, ct) =>
            {
                var reply = await ReadAsync<PrivateStandCatalogReply>(output, PrivateStandCatalogProtocol.MaximumMessageBytes, ct).ConfigureAwait(false);
                if (reply.Version != 1 || reply.RequestId != request.RequestId ||
                    reply.Error is not (null or "Conflict" or "Capacity" or "AccessDenied" or "IntegrityViolation" or "CatalogIOFailed"))
                    throw new InvalidDataException("Malformed private catalog acknowledgement.");
                if (reply.Error is not null)
                {
                    if (reply.Written || reply.PayloadBase64 is not null || reply.Sha256 is not null) throw new InvalidDataException("Contradictory private catalog failure.");
                    throw new PrivateStandCatalogException(reply.Error);
                }
                if (request.Action == "Write")
                {
                    if (!reply.Written || reply.PayloadBase64 is not null || !PrivateStandCatalogProtocol.IsDigest(reply.Sha256) ||
                        !string.Equals(reply.Sha256, Convert.ToHexString(SHA256.HashData(PrivateStandCatalogProtocol.DecodePayload(request.PayloadBase64!))), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Incomplete private catalog publication.");
                }
                else
                {
                    if (reply.Written || (reply.PayloadBase64 is null) != (reply.Sha256 is null)) throw new InvalidDataException("Inconsistent private catalog observation.");
                    if (reply.PayloadBase64 is not null && (!PrivateStandCatalogProtocol.IsDigest(reply.Sha256) ||
                        !string.Equals(reply.Sha256, Convert.ToHexString(SHA256.HashData(PrivateStandCatalogProtocol.DecodePayload(reply.PayloadBase64))), StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("Private catalog observation changed.");
                }
                return reply;
            }, TimeSpan.FromSeconds(10), token);
    }
}

/// <summary>Замкнутая техническая ошибка метаданных; вызывающая сторона независимо сверяет неизвестную публикацию без повторения.</summary>
internal sealed class PrivateStandCatalogException(string code) : IOException("Private simulator catalog operation did not complete.")
{
    /// <summary>Постоянная классификация без закрытых данных, корня, хеша и исходного файлового исключения.</summary>
    internal string Code { get; } = code;
}
