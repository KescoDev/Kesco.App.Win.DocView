using System.Diagnostics;
using System.IO.Pipes;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Выполняет закрытую команду печати в дочернем процессе ограниченного задания; драйвер и COM не работают в основном процессе приложения.</summary>
/// <remarks>B wires --native-print-worker before desktop startup. A named-pipe connection is required before the
/// command is sent, so the child cannot touch a printer before the parent assigns its kill-on-close job.</remarks>
public sealed class NativePrintProcess(string executable, ILogger<NativePrintProcess>? logger = null)
{
    private readonly ILogger diagnostics = logger ?? NullLogger<NativePrintProcess>.Instance;
    private static readonly SemaphoreSlim slots = new(2, 2);
    /// <summary>Ожидает команду и выход дочернего процесса; срок и отмена завершают только собственного ребёнка и дожидаются его.</summary>
    public async ValueTask<NativePrintResponse> ExecuteAsync(NativePrintCommand command, CancellationToken token)
    {
        var requestId = Guid.NewGuid(); var watch = Stopwatch.StartNew();
        string step = command.Operation switch
        {
            "list" or "surface" or "submit" or "status" or "cancel" or "udc-profile" or "udc-status" or
            "wia-list" or "wia-capture" or "wia-scan" or "wia-items" or "render" or "render-xps" or "udc-find" or "eform-report" => command.Operation,
            _ => "Unknown"
        };
        using var operation = command.Intent != Guid.Empty ? DiagnosticOperationScope.Begin(diagnostics, command.Intent) : null;
        using var requestScope = DiagnosticOperationScope.BeginRequest(diagnostics, requestId);
        try
        {
            Trace("Started", DeliveryIssue.None, 0, null);
            var result = await ExecuteCoreAsync(command, token).ConfigureAwait(false);
            Trace(Enum.IsDefined(result.FailureStage) ? result.FailureStage.ToString() : "Unknown", result.Issue, result.FailureHResult, null, result.JobId); return result;
        }
        catch (Exception error)
        {
            Trace("Failed", error is DeliveryRefusalException refusal ? refusal.Issue : error is OperationCanceledException ?
                token.IsCancellationRequested ? DeliveryIssue.Cancelled : DeliveryIssue.TimedOut : DeliveryIssue.Unavailable, error.HResult, error);
            throw;
        }
        void Trace(string outcome, DeliveryIssue issue, int number, Exception? error, int jobId = 0)
        {
            try
            {
                diagnostics.Log(error is null ? LogLevel.Information : error is DeliveryRefusalException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                    new EventId(error is null ? 2410 : 2411, error is null ? "NativeDeviceCommand" : "NativeDeviceFailure"), error,
                    "Native device {RequestId} {Step} ended with {Outcome}; issue {IssueCode}; code {Number}; job {JobId}; elapsed {ElapsedMs} ms",
                    requestId, step, outcome, issue, number, jobId, watch.ElapsedMilliseconds);
            }
            catch { /* Приёмник диагностики не может менять отправку обработчику, подтверждения и собственную очистку. */ }
        }
    }

    private async ValueTask<NativePrintResponse> ExecuteCoreAsync(NativePrintCommand command, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(executable) ||
            executable.StartsWith("\\\\", StringComparison.Ordinal) ||
            !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            new DriveInfo(Path.GetPathRoot(executable)!).DriveType != DriveType.Fixed)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90));
        await slots.WaitAsync(deadline.Token).ConfigureAwait(false);
        Process? process = null; DecoderJob? job = null;
        try
        {
            string pipeName = "docview-native-print-" + Guid.NewGuid().ToString("N");
            await using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--native-print-worker"); start.ArgumentList.Add(pipeName);
            process = await Task.Run(() => Process.Start(start), deadline.Token).ConfigureAwait(false)
                ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            job = new DecoderJob(process);
            await pipe.WaitForConnectionAsync(deadline.Token).ConfigureAwait(false);
            await NativePrintProtocol.WriteAsync(pipe, command, deadline.Token).ConfigureAwait(false);
            var result = await NativePrintProtocol.ReadAsync<NativePrintResponse>(pipe, deadline.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (DeliveryRefusalException) { throw; }
        catch (Exception error)
        {
            try
            {
                diagnostics.LogError(new EventId(2412, "NativeDeviceTransportFailure"), error,
                "Native device transport failed with {ExceptionType}", error.GetType().Name);
            }
            catch { }
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        }
        finally
        {
            try
            {
                job?.Dispose();
                if (process is not null && !process.HasExited)
                {
                    process.Kill(true);
                    using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await process.WaitForExitAsync(drain.Token).ConfigureAwait(false);
                }
            }
            catch (Exception error)
            {
                try
                {
                    diagnostics.LogError(new EventId(2413, "NativeDeviceCleanupFailure"), error,
                    "Native device owned cleanup failed with {ExceptionType}", error.GetType().Name);
                }
                catch { }
                throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            }
            finally { process?.Dispose(); slots.Release(); }
        }
    }
}
