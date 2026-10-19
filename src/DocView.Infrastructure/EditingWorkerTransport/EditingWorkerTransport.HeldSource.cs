using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Дублирует заимствованный дескриптор чтения только в собственный рабочий процесс задания; завершение ребёнка закрывает дубликат при любом пути.</summary>
    internal Task<PreparedEditingSource> PrepareHeldAsync(FileStream source, string preparedPath, string format, long bytes, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        HeldSourcePreparationRequest? request = null;
        return RunAsync("--prepare-held-stdio", (input, ct) => WriteRequestAsync(input,
            request ?? throw new InvalidOperationException("Held source was not transferred."), SourcePreparationProtocol.MaximumRequestBytes, ct),
            ReadPreparationAsync, TimeSpan.FromMinutes(2), token, process =>
            {
                // Маршалинг SafeHandle удерживает оба дескриптора в течение DuplicateHandle. Поиска пути интерфейса или источника нет.
                if (!DuplicateHandle(new IntPtr(-1), source.SafeFileHandle, process.SafeHandle,
                    out var duplicate, 0, false, 2)) throw new IOException("Held source transfer failed.");
                request = new(duplicate.ToInt64(), preparedPath, format, bytes, source.IsAsync);
                request.Validate();
            });
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, SafeFileHandle source,
        SafeProcessHandle targetProcess, out IntPtr target, uint access,
        [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);
}
