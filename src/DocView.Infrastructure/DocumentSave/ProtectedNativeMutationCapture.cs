using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace DocView.Infrastructure;

/// <summary>Ограниченная защита метаданных текущего пользователя для типизированных записей реальных изменений в существующем журнале.</summary>
internal static class ProtectedNativeMutationCapture
{
    private static readonly JsonSerializerOptions Json = ProtectedNativeCompletionCapture.Options();
    internal static string Fingerprint<T>(T capture)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(capture, Json);
        try { return Convert.ToHexString(SHA256.HashData(bytes)); } finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    internal static string Protect<T>(T capture)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(capture, Json);
        try
        {
            if (plain.Length > 128 * 1024) throw new InvalidDataException("Unbounded mutation capture.");
            using var stream = new MemoryStream(); using (var encoder = new BrotliStream(stream, CompressionLevel.SmallestSize, true)) encoder.Write(plain);
            var packed = stream.ToArray();
            try
            {
                var encrypted = ProtectedAcquisitionCapture.Transform(packed, true);
                try { var envelope = Convert.ToBase64String(encrypted); if (envelope.Length > 4096) throw new InvalidDataException("Mutation capture exceeds journal bound."); return envelope; }
                finally { CryptographicOperations.ZeroMemory(encrypted); }
            }
            finally { CryptographicOperations.ZeroMemory(packed); CryptographicOperations.ZeroMemory(stream.GetBuffer()); }
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    internal static T Recover<T>(string envelope)
    {
        var encrypted = Convert.FromBase64String(envelope); byte[] packed = [];
        try
        {
            packed = ProtectedAcquisitionCapture.Transform(encrypted, false);
            using var input = new MemoryStream(packed, false); using var decoder = new BrotliStream(input, CompressionMode.Decompress); using var plain = new MemoryStream();
            var buffer = new byte[4096];
            try
            {
                for (int count; (count = decoder.Read(buffer)) > 0;) { if (plain.Length + count > 128 * 1024) throw new InvalidDataException("Unbounded mutation capture."); plain.Write(buffer, 0, count); }
                return JsonSerializer.Deserialize<T>(plain.GetBuffer().AsSpan(0, checked((int)plain.Length)), Json) ?? throw new InvalidDataException("Missing mutation capture.");
            }
            finally { CryptographicOperations.ZeroMemory(buffer); CryptographicOperations.ZeroMemory(plain.GetBuffer()); }
        }
        finally { CryptographicOperations.ZeroMemory(encrypted); CryptographicOperations.ZeroMemory(packed); }
    }
}
