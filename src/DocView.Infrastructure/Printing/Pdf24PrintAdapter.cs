using System.Diagnostics;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Необязательный обработчик командной строки PDF24 Reader для готового реального PDF печати, по умолчанию отключён.</summary>
/// <remarks>Official Creator manual: /newWindow /printTo queue file. Reader exit does not identify a spooler
/// job or prove physical printing, so every attempted launch stays Unknown without automatic replay. Deployment
/// supplies the installed binary's pinned digest. No installer, PDF24 online service or synthetic PDF backend.</remarks>
public sealed class Pdf24PrintAdapter(string executable, string sha256, int actorId, string printer,
    bool submissionEnabled = false, bool preparedLayoutValidated = false) : IPrintAdapter, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? staging;
    private bool closed;

    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token)
    {
        var request = preparation.Request;
        if (!submissionEnabled || request.ActorId != actorId || request.Printer != printer)
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
        // У Reader нет документированного интерфейса командной строки для копий и раскладки. Допускаем только одну копию после проверки при развёртывании,
        // что установленный Reader и очередь сохраняют подготовленную геометрию PDF. Настройки нельзя молча игнорировать.
        if (!preparedLayoutValidated || request.Copies != 1)
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
        if (!request.IsValid() || preparation is not IPreparedPdf24Print pdf || preparation.PreparationIssue != DeliveryIssue.None
            || pdf.PdfLength is < 5 or > 512L * 1024 * 1024 || !pdf.Pdf.CanRead || !pdf.Pdf.CanSeek || pdf.Pdf.Position != 0
            || pdf.Pdf.Length != pdf.PdfLength)
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Busy);
        Process? process = null; BrowserProcessJob? job = null; bool launched = false;
        DeliveryReceipt result = new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90));
        try
        {
            if (closed || staging is not null) return result with { Issue = DeliveryIssue.CleanupFailed };
            if (!Path.IsPathFullyQualified(executable) || executable.StartsWith("\\\\", StringComparison.Ordinal)
                || !Path.GetFileName(executable).Equals("pdf24-Reader.exe", StringComparison.OrdinalIgnoreCase)
                || new DriveInfo(Path.GetPathRoot(executable)!).DriveType != DriveType.Fixed
                || sha256.Length != 64 || !sha256.All(Uri.IsHexDigit)) return result;
            // Закрепляем настроенный исполняемый файл от записи и замены на всё время жизни процесса.
            await using var binary = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
            if (!Convert.ToHexString(await SHA256.HashDataAsync(binary, deadline.Token).ConfigureAwait(false)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
                return result;
            string root = Path.GetFullPath(Path.GetTempPath());
            var drive = new DriveInfo(Path.GetPathRoot(root)!);
            if (root.StartsWith("\\\\", StringComparison.Ordinal) || drive.DriveType != DriveType.Fixed || drive.AvailableFreeSpace < pdf.PdfLength + 256L * 1024 * 1024)
                return result with { Issue = DeliveryIssue.Capacity };
            staging = Path.Combine(root, "docview-pdf24-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(staging);
            string path = Path.Combine(staging, "prepared.pdf");
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            {
                byte[] header = new byte[5]; await pdf.Pdf.ReadExactlyAsync(header, deadline.Token).ConfigureAwait(false);
                if (!header.AsSpan().SequenceEqual("%PDF-"u8)) throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed);
                await output.WriteAsync(header, deadline.Token).ConfigureAwait(false);
                byte[] buffer = new byte[65536]; long total = 5; int count;
                while ((count = await pdf.Pdf.ReadAsync(buffer, deadline.Token).ConfigureAwait(false)) != 0)
                {
                    total += count; if (total > pdf.PdfLength) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                    await output.WriteAsync(buffer.AsMemory(0, count), deadline.Token).ConfigureAwait(false);
                }
                if (total != pdf.PdfLength) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            }
            using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("/newWindow"); start.ArgumentList.Add("/printTo"); start.ArgumentList.Add(printer); start.ArgumentList.Add(path);
            // Внешний исполняемый файл не имеет частного барьера допуска. Даже потеря подтверждения запуска означает неопределённость.
            launched = true;
            process = await Task.Run(() => Process.Start(start), deadline.Token).ConfigureAwait(false)
                ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            job = new BrowserProcessJob(process);
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            result = new(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        }
        catch (OperationCanceledException) { result = new(request.IntentId, launched ? DeliveryState.Unknown : DeliveryState.NotStarted, launched ? DeliveryIssue.Unconfirmed : DeliveryIssue.Cancelled); }
        catch (DeliveryRefusalException error) { result = new(request.IntentId, launched ? DeliveryState.Unknown : DeliveryState.NotStarted, launched ? DeliveryIssue.Unconfirmed : error.Issue); }
        catch { result = new(request.IntentId, launched ? DeliveryState.Unknown : DeliveryState.NotStarted, launched ? DeliveryIssue.Unconfirmed : DeliveryIssue.Unavailable); }
        finally
        {
            try
            {
                job?.Dispose();
                if (process is { HasExited: false })
                {
                    process.Kill(true);
                    using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await process.WaitForExitAsync(drain.Token).ConfigureAwait(false);
                }
                Cleanup();
            }
            catch { result = result with { Issue = DeliveryIssue.CleanupFailed }; }
            finally { process?.Dispose(); gate.Release(); }
        }
        return result;
    }

    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actor, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(new DeliveryReceipt(intentId, DeliveryState.Unknown, actor == actorId ? DeliveryIssue.Unconfirmed : DeliveryIssue.Denied)); }
    /// <inheritdoc />
    public ValueTask<bool> CancelAsync(string jobId, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(false); }
    /// <inheritdoc />
    public async ValueTask<bool> RetryCleanupAsync(CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try { Cleanup(); return true; } catch { return false; } finally { gate.Release(); }
    }
    /// <summary>Завершает принятые команды и освобождает только закрытые промежуточные файлы; неопределённую печать отозвать не может.</summary>
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try { closed = true; Cleanup(); } finally { gate.Release(); }
    }
    private void Cleanup()
    {
        if (staging is null) return;
        File.Delete(Path.Combine(staging, "prepared.pdf")); Directory.Delete(staging, false); staging = null;
    }
}
