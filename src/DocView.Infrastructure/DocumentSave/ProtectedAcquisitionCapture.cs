using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Защита Windows текущего пользователя для ограниченных исходных метаданных получения в существующем журнале сохранения.</summary>
/// <remarks>No document bytes, pathname reopening or save authority. The original journal still binds actor,
/// backend, operation and fingerprint. DPAPI UI is forbidden; native allocations are always released.</remarks>
public static class ProtectedAcquisitionCapture
{
    private const int MaximumPlaintext = 128 * 1024;

    /// <summary>Защищает неизменные проверенные исходные данные; чрезмерные метаданные отклоняются до допуска сохранения.</summary>
    public static string Protect(AcquisitionRequest capture)
    {
        _ = DocumentSaveAcquisitionCorrelation.Fingerprint(capture);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(capture);
        try
        {
            if (json.Length > MaximumPlaintext) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            using var compressed = new MemoryStream();
            using (var encoder = new BrotliStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true)) encoder.Write(json);
            byte[] packed = compressed.ToArray();
            try
            {
                byte[] protectedBytes = Transform(packed, protect: true);
                try
                {
                    string value = Convert.ToBase64String(protectedBytes);
                    if (value.Length > 4096) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
                    return value;
                }
                finally { CryptographicOperations.ZeroMemory(protectedBytes); }
            }
            finally { CryptographicOperations.ZeroMemory(packed); }
        }
        finally { CryptographicOperations.ZeroMemory(json); }
    }

    /// <summary>Восстанавливает только защищённые данные, совпадающие с независимо проверенной исходной идентичностью журнала.</summary>
    public static AcquisitionRequest Recover(DocumentSaveJournalEntry entry)
    {
        DocumentSaveJournalRules.Validate(entry);
        if (entry.AcquisitionRecoveryEnvelope is null) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        byte[] ciphertext = Convert.FromBase64String(entry.AcquisitionRecoveryEnvelope);
        byte[] packed = Array.Empty<byte>();
        try
        {
            packed = Transform(ciphertext, protect: false);
            using var source = new MemoryStream(packed, writable: false);
            using var decoder = new BrotliStream(source, CompressionMode.Decompress);
            using var plain = new MemoryStream();
            byte[] buffer = new byte[4096];
            try
            {
                for (int read; (read = decoder.Read(buffer)) != 0;)
                {
                    if (plain.Length + read > MaximumPlaintext) throw new InvalidDataException("Recovery metadata exceeds its budget.");
                    plain.Write(buffer, 0, read);
                }
                var capture = JsonSerializer.Deserialize<AcquisitionRequest>(plain.GetBuffer().AsSpan(0, checked((int)plain.Length))) ??
                    throw new InvalidDataException("Recovery capture unavailable.");
                if (capture.ActorId != entry.ActorId || capture.IntentId != entry.OperationId ||
                    DocumentSaveAcquisitionCorrelation.Fingerprint(capture) != entry.AcquisitionFingerprint)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
                return capture;
            }
            finally { CryptographicOperations.ZeroMemory(buffer); CryptographicOperations.ZeroMemory(plain.GetBuffer()); }
        }
        finally { CryptographicOperations.ZeroMemory(ciphertext); CryptographicOperations.ZeroMemory(packed); }
    }

    /// <summary>DPAPI текущего пользователя без интерфейса для ограниченных закрытых метаданных восстановления; не защищает байты артефактов и не даёт полномочий.</summary>
    internal static byte[] Transform(byte[] bytes, bool protect)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        IntPtr input = Marshal.AllocHGlobal(bytes.Length);
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input, bytes.Length);
            var blob = new Blob { Length = bytes.Length, Data = input };
            bool success = protect ? CryptProtectData(ref blob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output) :
                CryptUnprotectData(ref blob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!success || output.Length is <= 0 or > MaximumPlaintext || output.Data == IntPtr.Zero)
                throw new CryptographicException("Protected recovery metadata unavailable.");
            var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
            for (int index = 0; index < bytes.Length; index++) Marshal.WriteByte(input, index, 0);
            Marshal.FreeHGlobal(input);
            if (output.Data != IntPtr.Zero)
            {
                if (output.Length is > 0 and <= MaximumPlaintext)
                    for (int index = 0; index < output.Length; index++) Marshal.WriteByte(output.Data, index, 0);
                _ = LocalFree(output.Data);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
}
