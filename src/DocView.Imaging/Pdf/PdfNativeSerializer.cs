using System.Runtime.ExceptionServices;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Worker-only streaming PDFium serialization without a whole-document managed output buffer.</summary>
/// <remarks>Called by native output preparation inside its process/job/deadline, never by WPF or business code.
/// The caller exclusively owns the borrowed document and empty private destination stream, their disposal,
/// failed-output cleanup and independent reopen. This primitive changes no source/archive file or database
/// state and does not issue a prepared-artifact/server save receipt. One synchronous native call; cancellation
/// is checked between bounded writes, while an external supervisor can terminate a stalled native encoder.</remarks>
public static class PdfNativeSerializer
{
    /// <summary>Writes a complete nonincremental PDF subject to the explicit byte budget and observed cancellation.</summary>
    /// <returns>Actual bytes written only after a successful native return; a failure leaves an owned partial stream.</returns>
    /// <exception cref="OperationCanceledException">Cancellation is observed before/during/after native serialization.</exception>
    /// <exception cref="UnsupportedDocumentFeaturesException">The output exceeds its explicit budget.</exception>
    /// <exception cref="IOException">Native serialization fails or the destination write fails.</exception>
    public static long Write(FpdfDocumentT document, Stream destination, long maximumBytes, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite || !destination.CanSeek || destination.Length != 0 || destination.Position != 0 ||
            maximumBytes is < 1 or > 4L * 1024 * 1024 * 1024) throw new ArgumentException("Invalid private PDF output destination/budget.");
        token.ThrowIfCancellationRequested();
        var receiver = new Receiver(destination, maximumBytes, token);
        using var writer = new FPDF_FILEWRITE_();
        writer.Version = 1;
        var callback = writer.WriteBlock = receiver.WriteBlock;
        int result;
        // The ABI stores a function pointer only; keep the managed delegate rooted until native serialization returns.
        try { result = fpdf_save.FPDF_SaveAsCopy(document, writer, 2); }
        finally { GC.KeepAlive(callback); }
        receiver.ThrowIfFailed(); token.ThrowIfCancellationRequested();
        if (result == 0 || receiver.Bytes == 0) throw new IOException("Native PDF output failed.");
        return receiver.Bytes;
    }

    /// <summary>Owns callback failure/count only; borrows the destination and each short-lived native data span.</summary>
    private sealed class Receiver(Stream destination, long maximumBytes, CancellationToken token)
    {
        private ExceptionDispatchInfo? failure;
        /// <summary>Actual successful writes; updated only within the serialized native save callback.</summary>
        internal long Bytes { get; private set; }

        /// <summary>Contains managed faults at the ABI boundary and performs bounded zero-copy borrowed-memory writes.</summary>
        /// <remarks>The native data is valid only during this callback; no pointer/span enters a queue or survives
        /// its return. A failure returns false immediately and preserves the first original managed exception.</remarks>
        internal unsafe int WriteBlock(IntPtr self, IntPtr data, ulong size)
        {
            if (failure is not null) return 0;
            try
            {
                token.ThrowIfCancellationRequested();
                if (size > (ulong)(maximumBytes - Bytes)) throw new UnsupportedDocumentFeaturesException();
                if (size > int.MaxValue || size != 0 && data == IntPtr.Zero) throw new IOException("Invalid native PDF write block.");
                var remaining = new ReadOnlySpan<byte>((void*)data, (int)size);
                while (!remaining.IsEmpty)
                {
                    token.ThrowIfCancellationRequested(); int length = Math.Min(remaining.Length, 128 * 1024);
                    destination.Write(remaining[..length]); Bytes += length; remaining = remaining[length..];
                }
                return 1;
            }
            catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); return 0; }
        }

        /// <summary>Re-throws the first original managed write/cancel failure after native code has unwound.</summary>
        internal void ThrowIfFailed() => failure?.Throw();
    }
}
