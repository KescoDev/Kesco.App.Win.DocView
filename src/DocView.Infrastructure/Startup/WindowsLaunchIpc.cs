using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Подтверждённая маршрутизация запуска Windows в области SID владельца, сеанса и постоянного продукта.</summary>
/// <remarks>No shared mutex and no foreign-process cleanup. First pipe instance owns the route. Admission
/// receipts distinguish queued work from execution. A failed/lost acknowledgment never triggers resubmission.</remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsLaunchIpc : IAsyncDisposable
{
    private const int MaximumPacketBytes = 262144;
    private static readonly JsonSerializerOptions json = new() { MaxDepth = 64, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly NamedPipeServerStream server;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<LegacyLaunchRequest, LegacyLaunchReceipt> accept;
    private readonly ILogger logger;
    private readonly int session;
    private readonly string sid;
    private readonly Task listener;
    private int stopping, disposed;

    private WindowsLaunchIpc(NamedPipeServerStream server, Func<LegacyLaunchRequest, LegacyLaunchReceipt> accept, ILogger logger)
    {
        this.server = server; this.accept = accept; this.logger = logger;
        using var process = Process.GetCurrentProcess(); session = process.SessionId;
        using var identity = WindowsIdentity.GetCurrent(); sid = identity.User?.Value ?? throw new LegacyLaunchException("LaunchOwnerIdentityUnavailable");
        listener = ListenAsync();
    }

    /// <summary>Создаёт собственный маршрут либо сообщает существующий или недоступный; к другому владельцу не переходит.</summary>
    public static WindowsLaunchIpc? TryStart(string deploymentRoot, Func<LegacyLaunchRequest, LegacyLaunchReceipt> accept, ILogger logger, Guid? syntheticInvocation = null)
    {
        ArgumentNullException.ThrowIfNull(accept); ArgumentNullException.ThrowIfNull(logger);
        string route = RouteName(deploymentRoot, syntheticInvocation);
        NamedPipeServerStream? pipe = null;
        try
        {
            pipe = new(route, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance, 16384, 16384);
            return new(pipe, accept, logger);
        }
        catch (IOException) { pipe?.Dispose(); return null; }
        catch (UnauthorizedAccessException) { pipe?.Dispose(); return null; }
        catch { pipe?.Dispose(); throw; }
    }

    /// <summary>Постоянный маршрут продукта, независимый от поставки; явные искусственные вызовы изолированы.</summary>
    public static string RouteName(string deploymentRoot, Guid? syntheticInvocation = null)
    {
        using var process = Process.GetCurrentProcess(); using var identity = WindowsIdentity.GetCurrent();
        string owner = identity.User?.Value ?? throw new LegacyLaunchException("LaunchOwnerIdentityUnavailable");
        // deploymentRoot сохраняется для совместимости исходного кода, но не для выбора основного рабочего процесса.
        return LaunchRouteIdentity.Create(owner, process.SessionId, syntheticInvocation);
    }

    /// <summary>Передаёт ровно один раз подтверждённому существующему владельцу. Unknown не разрешает повтор.</summary>
    public static async Task<LegacyLaunchReceipt> ForwardAsync(string deploymentRoot, LegacyLaunchRequest request,
        CancellationToken token, TimeSpan? timeout = null, Guid? syntheticInvocation = null)
    {
        request.Validate(); bool sent = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(10));
        try
        {
            using var client = new NamedPipeClientStream(".", RouteName(deploymentRoot, syntheticInvocation), PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
            await client.ConnectAsync(deadline.Token).ConfigureAwait(false);
            using var current = Process.GetCurrentProcess(); using var identity = WindowsIdentity.GetCurrent();
            VerifyPeer(client.SafePipeHandle, isServer: false, current.SessionId, identity.User?.Value ?? "");
            // Вторичный процесс обычно владеет пользовательским разрешением переднего плана. Передаём его только
            // проверенному участнику, никогда ASFW_ANY или идентификатору процесса из пакета.
            if (GetNamedPipeServerProcessId(client.SafePipeHandle, out uint ownerProcess))
                _ = AllowSetForegroundWindow(ownerProcess);
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(request, json);
            if (bytes.Length > MaximumPacketBytes) throw new LegacyLaunchException("LaunchPacketLimit");
            // С этого момента прерванная запись могла достичь получателя; неопределённость никогда не допускает повтора.
            sent = true; await WritePacketAsync(client, bytes, deadline.Token).ConfigureAwait(false);
            var result = JsonSerializer.Deserialize<LegacyLaunchReceipt>(await ReadPacketAsync(client, deadline.Token).ConfigureAwait(false), json);
            if (result is null || result.RequestId != request.RequestId || !Enum.IsDefined(result.Outcome) || !SafeCode(result.IssueCode))
                throw new LegacyLaunchException("LaunchReceiptInvalid");
            return result;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { return new(request.RequestId, sent ? LegacyLaunchOutcome.Unknown : LegacyLaunchOutcome.Refused, sent ? "LaunchAcknowledgmentUnknown" : "LaunchOwnerUnavailable"); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or Win32Exception or JsonException or LegacyLaunchException)
        { return new(request.RequestId, sent ? LegacyLaunchOutcome.Unknown : LegacyLaunchOutcome.Refused, sent ? "LaunchAcknowledgmentUnknown" : "LaunchPeerRefused"); }
    }

    private async Task ListenAsync()
    {
        while (!lifetime.IsCancellationRequested)
        {
            bool resetFailed = false;
            try
            {
                await server.WaitForConnectionAsync(lifetime.Token).ConfigureAwait(false);
                using var requestDeadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); requestDeadline.CancelAfter(TimeSpan.FromSeconds(10));
                VerifyPeer(server.SafePipeHandle, isServer: true, session, sid);
                var request = JsonSerializer.Deserialize<LegacyLaunchRequest>(await ReadPacketAsync(server, requestDeadline.Token).ConfigureAwait(false), json)
                    ?? throw new LegacyLaunchException("LaunchPacketInvalid");
                request.Validate();
                var receipt = accept(request);
                await WritePacketAsync(server, JsonSerializer.SerializeToUtf8Bytes(receipt, json), requestDeadline.Token).ConfigureAwait(false);
                // Disconnect отбрасывает непрочитанные байты канала. Сохраняем соединение, пока получатель
                // не прочитает подтверждение и не закроется; конечный срок запроса также ограничивает зависшего участника.
                // Соединение несёт ровно один пакет, без второго изменения или неявного повтора.
                byte[] end = new byte[1];
                if (await server.ReadAsync(end, requestDeadline.Token).ConfigureAwait(false) != 0)
                    throw new LegacyLaunchException("LaunchExtraPacketRefused");
                logger.LogInformation(new EventId(1060, "LaunchPacketAccepted"), "Authenticated launch packet {OperationId}: {Outcome}", request.RequestId, receipt.Outcome);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { break; }
            catch (ObjectDisposedException) when (lifetime.IsCancellationRequested) { break; }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or Win32Exception or JsonException or LegacyLaunchException or ArgumentException or OperationCanceledException)
            { logger.LogWarning(new EventId(1063, "LaunchPacketRefused"), "Launch packet refused with {ExceptionType}; no transport replay", failure.GetType().Name); }
            finally
            {
                // Участник может закрыться по истечении срока, пока этот процесс приостановлен. Ошибка чтения или записи
                // переводит управляемый поток в Broken: IsConnected равен false, но Disconnect
                // всё ещё необходим и поддерживается. Сохраняем исходный дескриптор ядра первого экземпляра и выбор основного процесса.
                if (!lifetime.IsCancellationRequested)
                {
                    try { server.Disconnect(); }
                    catch (ObjectDisposedException) when (lifetime.IsCancellationRequested) { }
                    catch (Exception failure) when (failure is IOException or InvalidOperationException)
                    {
                        resetFailed = true;
                        try { logger.LogWarning(new EventId(1063, "LaunchPacketRefused"), "Launch listener reset failed with {ExceptionType}; owner retained, no transport replay", failure.GetType().Name); } catch { }
                    }
                }
            }
            // Не зацикливаемся и не журналируем неисправимый дескриптор и не открываем его заново, допуская второй основной процесс.
            if (resetFailed) return;
        }
    }

    private static async Task<byte[]> ReadPacketAsync(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[4]; await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 1 or > MaximumPacketBytes) throw new LegacyLaunchException("LaunchPacketLimit");
        byte[] body = new byte[length]; await stream.ReadExactlyAsync(body, token).ConfigureAwait(false); return body;
    }
    private static async Task WritePacketAsync(Stream stream, byte[] body, CancellationToken token)
    {
        if (body.Length is < 1 or > MaximumPacketBytes) throw new LegacyLaunchException("LaunchPacketLimit");
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false); await stream.WriteAsync(body, token).ConfigureAwait(false); await stream.FlushAsync(token).ConfigureAwait(false);
    }

    private static bool SafeCode(string code) => code is { Length: > 0 and <= 100 } && code.All(char.IsAsciiLetterOrDigit);
    private static void VerifyPeer(SafePipeHandle pipe, bool isServer, int expectedSession, string expectedSid)
    {
        bool found = isServer ? GetNamedPipeClientProcessId(pipe, out uint id) : GetNamedPipeServerProcessId(pipe, out id);
        if (!found || id == 0 || !ProcessIdToSessionId(id, out uint actualSession) || actualSession != expectedSession)
            throw new LegacyLaunchException("LaunchPeerSessionRefused");
        // Запрашиваем маркер процесса по данным ядра, а не SID/PID из пакета или имени канала.
        using var process = OpenProcess(0x1000, false, id);
        if (process.IsInvalid || !OpenProcessToken(process, 0x0008, out var accessToken)) throw new LegacyLaunchException("LaunchPeerIdentityUnavailable");
        using (accessToken)
        using (var identity = new WindowsIdentity(accessToken.DangerousGetHandle()))
            if (identity.User?.Value != expectedSid) throw new LegacyLaunchException("LaunchPeerIdentityRefused");
    }

    /// <summary>Прерывает ввод-вывод канала и дожидается собственного действующего слушателя; процесс и внешний маршрут не удаляются.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref stopping, 1) == 0) { lifetime.Cancel(); server.Dispose(); }
        await listener.ConfigureAwait(false);
        if (Interlocked.Exchange(ref disposed, 1) == 0) lifetime.Dispose();
    }

    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);
    [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
