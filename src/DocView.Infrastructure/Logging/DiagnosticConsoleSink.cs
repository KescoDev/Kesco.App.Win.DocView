using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;

namespace DocView.Infrastructure;

/// <summary>Явный диагностический терминал Windows во владении отдельного асинхронного обработчика общего журнала.</summary>
/// <remarks>Created before WPF only for --debug-console. Emit runs on the bounded Serilog queue, never on UI.
/// It receives already sanitized events. A newly allocated console disables QuickEdit selection suspension;
/// an existing attached console's mode/lifetime is untouched. Dispose follows sink drain, including a late
/// drain after the application's deadline. Borrowed OS standard handles are never closed. No parent-console
/// attach, keyboard automation, console polling or static logger is involved.</remarks>
internal sealed class DiagnosticConsoleSink : ILogEventSink, IDisposable
{
    private readonly TextWriter writer;
    private readonly bool ownsConsole;
    private readonly MessageTemplateTextFormatter formatter = new("{Timestamp:HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj} {Properties:j}{NewLine}",
        System.Globalization.CultureInfo.InvariantCulture);
    private DiagnosticConsoleSink(TextWriter writer, bool ownsConsole) { this.writer = writer; this.ownsConsole = ownsConsole; }
    /// <summary>Создаёт явную интерактивную консоль либо заимствует существующую; вызывающая сторона передаёт владение Serilog.</summary>
    internal static DiagnosticConsoleSink Open()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        bool allocated = false;
        try
        {
            if (GetConsoleWindow() == IntPtr.Zero)
            {
                if (!AllocConsole()) throw new Win32Exception(); allocated = true;
                _ = SetConsoleTitle($"DocView diagnostics - {Environment.ProcessId}");
                _ = SetConsoleOutputCP(65001);
                IntPtr input = GetStdHandle(-10);
                if (GetConsoleMode(input, out uint mode)) _ = SetConsoleMode(input, (mode | 0x80u) & ~0x40u);
            }
            IntPtr output = GetStdHandle(-11);
            if (output == IntPtr.Zero || output == new IntPtr(-1)) throw new Win32Exception();
            // ownsHandle:false сохраняет стандартный дескриптор Windows; освобождение средства записи затрагивает только оболочку потока.
            var stream = new FileStream(new SafeFileHandle(output, ownsHandle: false), FileAccess.Write, 4096, isAsync: false);
            return new(new StreamWriter(stream, allocated ? new UTF8Encoding(false) : Console.OutputEncoding, 4096) { AutoFlush = true }, allocated);
        }
        catch { if (allocated) _ = FreeConsole(); throw; }
    }
    /// <inheritdoc />
    public void Emit(LogEvent value)
    {
        using var buffer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture); formatter.Format(value, buffer);
        string line = buffer.ToString(); if (Encoding.UTF8.GetByteCount(line) > 64 * 1024) throw new InvalidDataException("Diagnostic console event exceeded its limit.");
        writer.Write(line);
    }
    /// <inheritdoc />
    public void Dispose() { try { writer.Dispose(); } finally { if (ownsConsole) _ = FreeConsole(); } }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AllocConsole();
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GetStdHandle(int value);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetConsoleMode(IntPtr handle, out uint mode);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetConsoleMode(IntPtr handle, uint mode);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool SetConsoleTitle(string title);
    [DllImport("kernel32.dll")] private static extern bool SetConsoleOutputCP(uint codePage);
}
