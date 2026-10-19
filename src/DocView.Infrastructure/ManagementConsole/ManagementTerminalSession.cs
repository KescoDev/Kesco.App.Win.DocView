using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Прикрепляет только вспомогательный процесс к консоли родителя либо создаёт собственный терминал.</summary>
[SupportedOSPlatform("windows")]
public sealed class ManagementTerminalSession : IDisposable
{
    private bool attached;
    private SafeFileHandle? ownedInput, ownedOutput;
    /// <summary>Перенаправленные стандартные потоки остаются доступны; окно WPF и резидентное окно не создаются.</summary>
    public ManagementTerminalSession(bool dedicatedWindow = false)
    {
        if (dedicatedWindow)
        {
            // Наблюдатель владеет терминалом, даже если его графический интерфейс унаследовал перенаправленные дескрипторы.
            // Отсоединение дочернего процесса не отсоединяет и не отменяет постоянно работающий процесс.
            // Консоль CREATE_NO_WINDOW может оставаться подключённой при нулевом HWND.
            // FreeConsole и в этом случае отсоединяет только этот процесс.
            FreeConsole();
            attached = AllocConsole();
            if (!attached) throw new IOException("ManagementTerminalAllocationFailed");
            // STARTF_USESTDHANDLES может сохранить унаследованные каналы или неверные дескрипторы даже
            // после AllocConsole. Привязываем наблюдатель к фактическому принадлежащему ему терминалу.
            ownedInput = CreateFile("CONIN$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            ownedOutput = CreateFile("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (ownedInput.IsInvalid || ownedOutput.IsInvalid || !SetStdHandle(-10, ownedInput.DangerousGetHandle())
                || !SetStdHandle(-11, ownedOutput.DangerousGetHandle()) || !SetStdHandle(-12, ownedOutput.DangerousGetHandle()))
            { Dispose(); throw new IOException("ManagementTerminalHandlesUnavailable"); }
            Console.SetIn(new StreamReader(Console.OpenStandardInput()));
            var writer = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            Console.SetOut(writer); Console.SetError(writer);
            return;
        }
        if (GetConsoleWindow() != IntPtr.Zero) return;
        var output = GetStdHandle(-11);
        if (output != IntPtr.Zero && output != new IntPtr(-1) && GetFileType(output) is 1 or 3) return;
        attached = dedicatedWindow ? AllocConsole() : AttachConsole(unchecked((uint)-1)) || AllocConsole();
    }
    /// <inheritdoc />
    public void Dispose()
    { if (attached) { FreeConsole(); attached = false; } ownedInput?.Dispose(); ownedOutput?.Dispose(); ownedInput = ownedOutput = null; }
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int id);
    [DllImport("kernel32.dll")] private static extern uint GetFileType(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint processId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AllocConsole();
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetStdHandle(int id, IntPtr handle);
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
}
