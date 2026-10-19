using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Read-only native reopen of exact sealed standalone content, separate from filesystem-only commit commands.</summary>
/// <remarks>Parent owns finite cancellation/deadline; root/marker/read-share leases span hash and native page
/// inspection. No prepared copy, raster, catalog mutation, SQL access, replay or cleanup. Closed private replies.</remarks>
internal static class PrivateArchiveProbeHost
{
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };
    /// <summary>Consumes one bounded scalar request and EOF; success requires complete native reopen before actual exit.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4]; Guid operation = Guid.Empty;
        PrivateArchiveProbeReply reply;
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > PrivateArchiveCommitProtocol.MaximumMessageBytes) return 3;
            byte[] bytes = new byte[length]; input.ReadExactly(bytes);
            var request = JsonSerializer.Deserialize<PrivateArchiveCommitRequest>(bytes, Json) ?? throw new InvalidDataException();
            PrivateArchiveCommitProtocol.Validate(request); operation = request.OperationId;
            if (request.Action != "Read" || input.ReadByte() != -1) throw new InvalidDataException("Invalid native probe action.");
            using var owned = PrivateArchiveCommitHost.OpenForProbe(request);
            using var inspector = new SourcePreparationDecoder();
            var artifact = request.Artifact;
            var actual = inspector.InspectStored(owned.Path, artifact.Bytes, artifact.Format, artifact.Pages, artifact.Sha256);
            reply = new(operation, actual);
        }
        catch (OwnedCanonicalReadException error) { reply = new(operation, Error: error.Code); }
        catch (UnauthorizedAccessException) { reply = new(operation, Error: "AccessDenied"); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or JsonException or FileMetadataMismatchException)
        { reply = new(operation, Error: "IntegrityViolation"); }
        catch (NotSupportedException) { reply = new(operation, Error: "Unsupported"); }
        catch { reply = new(operation, Error: "ProbeFailed"); }
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(reply);
            if (bytes.Length > PrivateArchiveCommitProtocol.MaximumMessageBytes) return 4;
            BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes); output.Flush(); return 0;
        }
        catch { return 4; }
    }
}
