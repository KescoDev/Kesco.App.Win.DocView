using System.Buffers.Binary;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Однократный закрытый процесс стандартных потоков для подготовки неизменной рабочей копии и ограниченных наборов метаданных.</summary>
/// <remarks>Owned by the parent artifact provider; no DB/UI access. Stdout contains framed JSON only.
/// Parent deadline/cancellation terminates this process and owns any resulting partial file cleanup.</remarks>
internal static class SourcePreparationHost
{
    /// <summary>Читает ограниченный запрос и завершается после Ready или Error; обычные ошибки исключают системные сообщения и пути.</summary>
    internal static int Run(bool heldSource = false)
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4];
        using var measurement = TiffDiagnostics.BeginRequest();
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > SourcePreparationProtocol.MaximumRequestBytes) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            using var decoder = new SourcePreparationDecoder(new SkiaRasterPageDecoder());
            if (heldSource)
            {
                if (!OperatingSystem.IsWindows()) throw new NotSupportedException();
                var held = JsonSerializer.Deserialize<HeldSourcePreparationRequest>(json) ?? throw new InvalidDataException();
                held.Validate();
                using var handle = new SafeFileHandle(new IntPtr(held.SourceHandle), ownsHandle: true);
                // Дескриптор перекрытого ввода-вывода принадлежит порту завершения родителя. Получаем синхронный
                // дескриптор чтения из закреплённого файлового объекта, а не из его возможно заменённого имени.
                using var synchronous = held.AsynchronousSource ? ReOpenFile(handle, 0x80000000, 7, 0x08000000) : null;
                if (synchronous?.IsInvalid == true) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                using var original = new FileStream(synchronous ?? handle, FileAccess.Read);
                decoder.PrepareHeld(held, original, reply => Write(output, prefix, reply.Kind == "Ready" ? reply with { TiffDiagnostics = measurement.Snapshot() } : reply));
            }
            else
            {
                var request = JsonSerializer.Deserialize<SourcePreparationRequest>(json) ?? throw new InvalidDataException();
                decoder.Prepare(request, reply => Write(output, prefix, reply.Kind == "Ready" ? reply with { TiffDiagnostics = measurement.Snapshot() } : reply));
            }
            return 0;
        }
        catch (Exception error)
        {
            string code = error switch
            {
                FileNotFoundException or DirectoryNotFoundException => "MissingFile",
                UnauthorizedAccessException => "AccessDenied",
                FileMetadataMismatchException => "IntegrityViolation",
                NotSupportedException => "Unsupported",
                _ => "PreparationFailed"
            };
            try { Write(output, prefix, new("Error", 0, 0, "", [], Error: code) { FileFailureHResult = WorkerFileFailure.Capture(error) }); } catch { /* Канал владельца мог уже закрыться. */ }
            return 4;
        }
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle ReOpenFile(SafeFileHandle original, uint access, uint share, uint flags);
    /// <summary>Формирует только ограниченные пакеты метаданных; буфер всего документа и растра не пересекает канал.</summary>
    private static void Write(Stream output, byte[] prefix, SourcePreparationReply reply)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (json.Length is < 1 or > SourcePreparationProtocol.MaximumReplyBytes) throw new InvalidDataException("Metadata reply too large.");
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Flush();
    }
}
