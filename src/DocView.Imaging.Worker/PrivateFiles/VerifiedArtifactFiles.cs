using System.Buffers;
using System.Security.Cryptography;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Shared streaming/hash implementation for isolated private retention and stand archive staging.</summary>
/// <remarks>Callers validate and lock their ownership scopes before entering. All handles and pooled bytes
/// are owned here and closed before return. This neither decodes native content nor grants cleanup authority.</remarks>
internal static class VerifiedArtifactFiles
{
    /// <summary>Exclusively creates a target and records creation before streaming; uncertainty retains partial evidence.</summary>
    internal static void Copy(string source, string target, PrivateSaveArtifactDescriptor expected, Action recordCreation)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
        if (input.Length != expected.Bytes) throw new InvalidDataException("Source bytes differ from prepared evidence.");
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024,
            FileOptions.SequentialScan | FileOptions.WriteThrough);
        recordCreation();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); byte[] buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            long copied = 0; int count;
            while ((count = input.Read(buffer, 0, 128 * 1024)) != 0)
            {
                copied = checked(copied + count);
                if (copied > expected.Bytes) throw new InvalidDataException("Source grew during owned copy.");
                hash.AppendData(buffer, 0, count); output.Write(buffer, 0, count);
            }
            if (copied != expected.Bytes || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), expected.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Source fingerprint differs from prepared evidence.");
            output.Flush(flushToDisk: true);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    /// <summary>Independently rereads physical content; no suffix, timestamp or successful copy alone proves readiness.</summary>
    internal static void Verify(string path, PrivateSaveArtifactDescriptor expected)
    {
        PrivateOwnedFileScope.RejectReparse(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
        if (input.Length != expected.Bytes) throw new InvalidDataException("Owned artifact length differs from evidence.");
        string actual = Convert.ToHexString(SHA256.HashData(input));
        if (input.Length != expected.Bytes || !string.Equals(actual, expected.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Owned artifact fingerprint differs from evidence.");
    }
}
