using System.Diagnostics;
using System.IO.Pipes;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Runs one private print command in a job-limited child; no driver/COM operation enters the desktop process.</summary>
/// <remarks>B wires --native-print-worker before desktop startup. A named-pipe connection is required before the
/// command is sent, so the child cannot touch a printer before the parent assigns its kill-on-close job.</remarks>
public sealed class NativePrintProcess(string executable)
{
    private static readonly SemaphoreSlim slots = new(2, 2);
    /// <summary>Awaits one command and child exit; timeout/cancellation kills only this owned child and drains it.</summary>
    public async ValueTask<NativePrintResponse> ExecuteAsync(NativePrintCommand command, CancellationToken token)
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
        catch { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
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
            catch { throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); }
            finally { process?.Dispose(); slots.Release(); }
        }
    }
}
