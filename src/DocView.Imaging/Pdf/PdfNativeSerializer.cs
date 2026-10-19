using System.Runtime.ExceptionServices;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Потоковая сериализация PDFium только рабочего процесса без управляемого выходного буфера всего документа.</summary>
/// <remarks>Called by native output preparation inside its process/job/deadline, never by WPF or business code.
/// The caller exclusively owns the borrowed document and empty private destination stream, their disposal,
/// failed-output cleanup and independent reopen. This primitive changes no source/archive file or database
/// state and does not issue a prepared-artifact/server save receipt. One synchronous native call; cancellation
/// is checked between bounded writes, while an external supervisor can terminate a stalled native encoder.</remarks>
public static class PdfNativeSerializer
{
    /// <summary>Записывает полный PDF без добавочного сохранения с явным пределом байтов и наблюдаемой отменой.</summary>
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

    /// <summary>Владеет только ошибкой и счётчиком обратного вызова; заимствует назначение и каждую краткоживущую область системных данных.</summary>
    private sealed class Receiver(Stream destination, long maximumBytes, CancellationToken token)
    {
        private ExceptionDispatchInfo? failure;
        /// <summary>Фактические успешные записи; обновляется только внутри последовательного обратного вызова сохранения библиотеки.</summary>
        internal long Bytes { get; private set; }

        /// <summary>Сдерживает управляемые ошибки на границе ABI и ограниченно записывает заимствованную память без копирования.</summary>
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

        /// <summary>Повторно выдаёт первую исходную управляемую ошибку записи или отмены после выхода из неуправляемого кода.</summary>
        internal void ThrowIfFailed() => failure?.Throw();
    }
}
