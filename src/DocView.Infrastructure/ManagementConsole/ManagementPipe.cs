using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Чтение диагностики либо явная правка окружения резидентного процесса; предметные команды не поддерживаются.</summary>
public sealed record ManagementRequest(int Version, long AfterSequence = 0,
    string? EnvironmentKey = null, ManagementEnvironmentEdit? EnvironmentEdit = null);
/// <summary>Ограниченный отделённый ответ; пропуск относится к вытеснению истории наблюдателя, а не потере файлового события.</summary>
public sealed record ManagementResponse(int Version, ResidentSnapshot Snapshot, ManagementEvent[] Events, long Latest, long Gap,
    ManagementEnvironmentResult? Environment = null);

internal static class ManagementFrames
{
    internal static async Task WriteAsync<T>(Stream stream, T value, CancellationToken token)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(value);
        if (data.Length > ManagementProtocol.MaximumFrameBytes) throw new InvalidDataException("Frame limit.");
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, data.Length);
        await stream.WriteAsync(header, token); await stream.WriteAsync(data, token); await stream.FlushAsync(token);
    }
    internal static async Task<T> ReadAsync<T>(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[4]; await stream.ReadExactlyAsync(header, token);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > ManagementProtocol.MaximumFrameBytes) throw new InvalidDataException("Frame limit.");
        byte[] data = new byte[length]; await stream.ReadExactlyAsync(data, token);
        return JsonSerializer.Deserialize<T>(data, new JsonSerializerOptions { MaxDepth = 12 }) ?? throw new InvalidDataException("Empty frame.");
    }
}

/// <summary>Идентичность локального сеанса, привязанная к SID и общая для консоли и выбранного резидентного процесса.</summary>
[SupportedOSPlatform("windows")]
public static class ManagementPipeIdentity
{
    /// <summary>Постоянная идентичность продукта; тестовое пространство задаётся явно и контролируется испытательной средой.</summary>
    public static string Name(string? isolatedTestNamespace = null)
    {
        string sid = WindowsIdentity.GetCurrent().User?.Value ?? throw new UnauthorizedAccessException();
        int session = Process.GetCurrentProcess().SessionId;
        string suffix = isolatedTestNamespace is null ? "" : ".test." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(isolatedTestNamespace)))[..16];
        return "DocView.Management.v1." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sid)))[..24] + "." + session + suffix;
    }
    internal static void VerifyPeer(int processId)
    {
        using var peer = Process.GetProcessById(processId); using var own = Process.GetCurrentProcess();
        if (peer.SessionId != own.SessionId) throw new UnauthorizedAccessException("Peer session mismatch.");
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint processId);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint processId);
}

/// <summary>Ограниченный узел подтверждённой диагностики и явного окружения процесса с собственным временем жизни, независимым от действий интерфейса.</summary>
[SupportedOSPlatform("windows")]
public sealed class ManagementDiagnosticHost : IManagementHost
{
    private readonly JsonFileLoggerProvider provider;
    private readonly ManagementDiagnostics diagnostics;
    private readonly string pipeName;
    private readonly CancellationTokenSource lifetime = new();
    private readonly ConcurrentDictionary<long, Task> clients = new();
    private readonly SemaphoreSlim slots = new(ManagementProtocol.MaximumObservers);
    private Task? listener;
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long counter;
    private readonly IManagementSessionEnvironment environment;
    private readonly object environmentGate = new();
    /// <summary>Заимствованные общий журнал и приёмник; тестовое пространство автоматически не создаётся.</summary>
    public ManagementDiagnosticHost(JsonFileLoggerProvider provider, ILogger logger, string? isolatedTestNamespace = null,
        IManagementSessionEnvironment? sessionEnvironment = null)
    { this.provider = provider; diagnostics = new(provider, logger); pipeName = ManagementPipeIdentity.Name(isolatedTestNamespace);
        environment = sessionEnvironment ?? new ManagementSessionEnvironment(); }
    /// <inheritdoc />
    public Task StartAsync(CancellationToken token = default)
    { token.ThrowIfCancellationRequested(); listener ??= Task.Run(ListenAsync); return ready.Task.WaitAsync(token); }
    private async Task ListenAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                // Резервируем и слушающий экземпляр: Windows учитывает его в том же ограничении восьми экземпляров.
                await slots.WaitAsync(lifetime.Token);
                NamedPipeServerStream pipe;
                try { pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, ManagementProtocol.MaximumObservers,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly); }
                catch { slots.Release(); throw; }
                ready.TrySetResult();
                try { await pipe.WaitForConnectionAsync(lifetime.Token); }
                catch { pipe.Dispose(); slots.Release(); throw; }
                long id = Interlocked.Increment(ref counter);
                var task = ServeOwnedAsync(pipe); clients[id] = task;
                _ = task.ContinueWith(_ => clients.TryRemove(id, out var ignored),
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { ready.TrySetException(error); throw; }
    }
    private async Task ServeOwnedAsync(NamedPipeServerStream pipe)
    { try { await ServeAsync(pipe); } finally { slots.Release(); } }
    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        await using (pipe)
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
        {
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                if (!ManagementPipeIdentity.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint pid)) throw new UnauthorizedAccessException();
                ManagementPipeIdentity.VerifyPeer(checked((int)pid));
                string? peerSid = null;
                pipe.RunAsClient(() => { using var identity = WindowsIdentity.GetCurrent(); peerSid = identity.User?.Value; });
                using var own = WindowsIdentity.GetCurrent();
                if (peerSid != own.User?.Value) throw new UnauthorizedAccessException("Peer SID mismatch.");
                var request = await ManagementFrames.ReadAsync<ManagementRequest>(pipe, deadline.Token);
                if (request.Version != ManagementProtocol.Version || request.AfterSequence < 0) throw new InvalidDataException("Protocol mismatch.");
                var page = provider.RawDiagnostics.Read(request.AfterSequence, 1);
                var setting = ApplyEnvironmentRequest(request);
                await ManagementFrames.WriteAsync(pipe, new ManagementResponse(ManagementProtocol.Version, Snapshot(), page.Events, page.Latest, page.Gap, setting), deadline.Token);
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException) { }
        }
    }
    private ManagementEnvironmentResult? ApplyEnvironmentRequest(ManagementRequest request)
    {
        string? key = request.EnvironmentEdit?.Key ?? request.EnvironmentKey;
        if (key is null) return null;
        if (key.Length is < 1 or > 128 || key.Any(x => x == '=' || char.IsControl(x)) ||
            request.EnvironmentEdit?.NewValue?.Length > 8192 || request.EnvironmentEdit?.ExpectedValue?.Length > 8192 ||
            request.EnvironmentEdit?.NewValue?.Contains('\0') == true)
            return new("", null, "EnvironmentInputInvalid");
        lock (environmentGate)
        {
            string? current = environment.Read(key);
            if (current?.Length > 8192) return new(key, null, "EnvironmentValueTooLong");
            if (request.EnvironmentEdit is not { } edit) return new(key, current, "Read");
            if (!string.Equals(current, edit.ExpectedValue, StringComparison.Ordinal)) return new(key, current, "ConflictReloadRequired");
            if (!string.Equals(current, edit.NewValue, StringComparison.Ordinal)) environment.Write(key, edit.NewValue);
            return new(key, environment.Read(key), "SavedResidentProcessOnly");
        }
    }
    /// <inheritdoc />
    public void PublishSql(SqlCommandObservation command) => diagnostics.PublishSql(command);
    /// <inheritdoc />
    public void PublishOperation(OperationObservation operation) => diagnostics.PublishOperation(operation);
    /// <inheritdoc />
    public void UiHeartbeat() => diagnostics.UiHeartbeat();
    /// <inheritdoc />
    public void SetWorkload(int workers, int queuedWork) => diagnostics.SetWorkload(workers, queuedWork);
    /// <inheritdoc />
    public ResidentSnapshot Snapshot() => diagnostics.Snapshot();
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        try { if (listener is not null) await listener; }
        finally { await Task.WhenAll(clients.Values.ToArray()); }
    }
}

/// <summary>Одно ограниченное соединение на обновление. Отключение не отправляет команду завершения резидентного процесса.</summary>
[SupportedOSPlatform("windows")]
public sealed class ManagementDiagnosticClient(string? isolatedTestNamespace = null)
{
    /// <summary>Подтверждает канал того же пользователя и фактический сеанс сервера до чтения отделённой диагностики.</summary>
    public async Task<ManagementResponse> ReadAsync(long afterSequence, CancellationToken token = default)
        => await RequestAsync(new ManagementRequest(ManagementProtocol.Version, afterSequence), token);
    /// <summary>Читает только явно выбранную переменную подтверждённого резидентного процесса.</summary>
    public Task<ManagementResponse> ReadEnvironmentAsync(string key, CancellationToken token = default)
        => RequestAsync(new ManagementRequest(ManagementProtocol.Version, EnvironmentKey: key), token);
    /// <summary>Меняет только подтверждённую переменную с оптимистичной проверкой конфликта в резидентном процессе.</summary>
    public Task<ManagementResponse> EditEnvironmentAsync(ManagementEnvironmentEdit edit, CancellationToken token = default)
        => RequestAsync(new ManagementRequest(ManagementProtocol.Version, EnvironmentEdit: edit), token);
    private async Task<ManagementResponse> RequestAsync(ManagementRequest request, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(3));
        await using var pipe = new NamedPipeClientStream(".", ManagementPipeIdentity.Name(isolatedTestNamespace), PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Impersonation);
        await pipe.ConnectAsync(deadline.Token);
        if (!ManagementPipeIdentity.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint pid)) throw new UnauthorizedAccessException();
        ManagementPipeIdentity.VerifyPeer(checked((int)pid));
        await ManagementFrames.WriteAsync(pipe, request, deadline.Token);
        var response = await ManagementFrames.ReadAsync<ManagementResponse>(pipe, deadline.Token);
        if (response.Version != ManagementProtocol.Version || response.Snapshot.ProcessId != pid) throw new InvalidDataException("Protocol identity mismatch.");
        return response;
    }
}
