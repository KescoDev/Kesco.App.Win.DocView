using Serilog.Core;
using Serilog.Events;

namespace DocView.Infrastructure;

/// <summary>Одно переключаемое назначение существующего безопасного асинхронного консольного обработчика.</summary>
/// <remarks>Never reconfigures the file logger or borrows/terminates a parent terminal.</remarks>
internal sealed class SwitchableDiagnosticConsoleSink(Action<string> failure, ILogEventSink? fixture = null) : ILogEventSink, IDisposable
{
    private readonly object gate = new();
    private ILogEventSink? sink;
    private bool stopped;
    private int enabledState;
    internal bool Enabled => Volatile.Read(ref enabledState) != 0;
    internal bool SetEnabled(bool enabled)
    {
        lock(gate)
        {
            if(stopped) return false;
            if(enabled == (sink is not null)) return true;
            if(!enabled) { Close();return true; }
            try { sink=fixture??DiagnosticConsoleSink.Open();Volatile.Write(ref enabledState,1);return true; }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
            { failure(error.GetType().Name);return false; }
        }
    }
    public void Emit(LogEvent value) { lock(gate) sink?.Emit(value); }
    private void Close() { Volatile.Write(ref enabledState,0);var previous=sink;sink=null;if(previous is IDisposable owned)owned.Dispose(); }
    public void Dispose() { lock(gate){stopped=true;Close();} }
}
