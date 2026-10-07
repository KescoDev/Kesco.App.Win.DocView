using System.Security.Cryptography;
using System.Text.Json;

namespace DocView.Application;

/// <summary>Private deterministic correlation between an immutable acquisition and the original B13 journal.</summary>
/// <remarks>Includes the random intent ID; stores no plaintext source names. A matching digest is not permission:
/// the save admission and recovery probe still enforce their original actor/target/source authority.</remarks>
public static class DocumentSaveAcquisitionCorrelation
{
    /// <summary>Validates bounded capture shape and hashes exact ordered metadata, never file bytes or UI state.</summary>
    public static string Fingerprint(AcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.IntentId == Guid.Empty || request.ActorId <= 0 || !Enum.IsDefined(request.Mode) ||
            request.Files.IsDefaultOrEmpty || request.Files.Length > 100 || request.Files.Any(file => file is null ||
                file.SourceId == Guid.Empty || file.Length <= 0 || string.IsNullOrEmpty(file.RelativeName) || file.RelativeName.Length > 512 ||
                string.IsNullOrEmpty(file.Version) || file.Version.Length > 256 || file.Description is null || file.Description.Length > 4096) ||
            request.Files.Select(file => (file.SourceId, file.RelativeName)).Distinct().Count() != request.Files.Length ||
            request.Mode == AcquisitionMode.NewDocument && request.Target is not null ||
            request.Mode == AcquisitionMode.AddToCurrent && (request.Target is not { DocumentId: > 0, ImageId: > 0, Signed: false } || request.Target.ContextId == Guid.Empty))
            throw new ArgumentException("Invalid acquisition recovery capture.");
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
    }

    internal static bool Valid(string? value) => value is null || value.Length == 64 && value.All(char.IsAsciiHexDigit);
    internal static bool ValidEnvelope(string? value) => value is null || value.Length is > 0 and <= 4096 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '+' or '/' or '=');
}
