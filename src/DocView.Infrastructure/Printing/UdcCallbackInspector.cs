using System.Security.Cryptography;
using System.Text;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Проверяет фактическое завершённое исходное задание UDC и удерживаемый TIFF до существующей операции Return сохранения.</summary>
/// <remarks>Caller persists the original pending job capture. Disappearance from spooler is Unknown, not completion.
/// This inspector performs no save, move or delete, and does not replace B13 fresh target/rights/recovery authority.</remarks>
public sealed class UdcCallbackInspector(NativePrintProcess worker, ProcessEditingArtifactProvider provider, string callbackExecutable,
    ILogger<UdcCallbackInspector>? diagnosticLogger = null)
{
    private readonly ILogger logger = diagnosticLogger ?? NullLogger<UdcCallbackInspector>.Instance;
    /// <summary>Возвращает удерживаемый оригинал только для чтения после проверки профиля, задания, папки, TIFF и страниц.</summary>
    public async ValueTask<InspectedUdcOutput> InspectAsync(UdcPendingJob pending, string callbackPath, CancellationToken token)
    {
        using var scope = DiagnosticOperationScope.Begin(logger, pending.IntentId);
        string step = "ValidateCallback";
        try
        {
            var result = await InspectCoreAsync(pending, callbackPath, token, phase => step = phase).ConfigureAwait(false);
            Trace(step, null);
            return result;
        }
        catch (Exception error)
        {
            Trace(step, error);
            if (error is DocumentSaveOperationException or OperationCanceledException) throw;
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        }
    }

    private void Trace(string step, Exception? error)
    {
        try
        {
            logger.Log(error is null ? LogLevel.Information : error is DocumentSaveOperationException or DeliveryRefusalException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                new EventId(error is null ? 2432 : 2433, error is null ? "UdcCallbackInspected" : "UdcCallbackInspectionFailed"), error,
                "UDC callback {Step} ended with {Outcome} and {IssueCode}", step, error is null ? "Prepared" : "Refused",
                error is DocumentSaveOperationException refusal ? refusal.Issue.ToString() : error is DeliveryRefusalException dependency ? dependency.Issue.ToString() :
                error is OperationCanceledException ? "Cancelled" : error is null ? "None" : "DependencyFailed");
        }
        catch { /* Диагностика не может оставить исследованный исходный дескриптор без владельца. */ }
    }

    private async ValueTask<InspectedUdcOutput> InspectCoreAsync(UdcPendingJob pending, string callbackPath, CancellationToken token, Action<string> phase)
    {
        if (!pending.IsValid() || !Path.IsPathFullyQualified(callbackPath) || callbackPath.StartsWith("\\\\", StringComparison.Ordinal))
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        string expectedRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Documents"));
        string expectedPath = Path.Combine(expectedRoot, pending.FileName);
        if (!Path.GetFullPath(callbackPath).Equals(expectedPath, StringComparison.OrdinalIgnoreCase))
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90));
        phase("ReadProfile");
        var profile = await worker.ExecuteAsync(new("udc-profile", pending.Printer), deadline.Token).ConfigureAwait(false);
        phase("ValidateProfile");
        if (profile.Issue != DeliveryIssue.None || !MatchesLegacyProfile(profile.UdcProfile, callbackExecutable))
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        phase("ReadJob");
        var job = await worker.ExecuteAsync(new("udc-status", pending.Printer, pending.IntentId, pending.ActorId,
            JobId: pending.JobId, UdcJobName: Path.GetFileNameWithoutExtension(pending.FileName)), deadline.Token).ConfigureAwait(false);
        phase("ValidateCompletedJob");
        if (job.Issue != DeliveryIssue.None || !job.Observed || !job.JobCompleted || job.JobId != pending.JobId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        FileStream? original = null;
        try
        {
            phase("OpenOriginal");
            original = await Task.Run(() =>
            {
                for (DirectoryInfo? ancestor = new(expectedRoot); ancestor is not null; ancestor = ancestor.Parent)
                    if ((ancestor.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
                var file = new FileInfo(expectedPath);
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.CreationTimeUtc < pending.SubmittedUtc.AddSeconds(-2))
                    throw new IOException();
                return new FileStream(expectedPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
            }, deadline.Token).ConfigureAwait(false);
            phase("InspectTiff");
            using var registration = provider.RegisterHeldImport(original, "TIF");
            await using var inspected = await provider.OpenImportAsync(registration.Selection, deadline.Token).ConfigureAwait(false);
            if (inspected.PreferredOutput != EditingOutputFormat.Tiff || inspected.NativePages.Length is <= 0 or > DocumentEditingState.MaximumPages)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            // Те же исходные задание и содержимое дают ту же версию обратного вызова после перезапуска; другое намерение остаётся отдельным.
            phase("BindVersion");
            byte[] identity = SHA256.HashData(Encoding.UTF8.GetBytes(pending.IntentId.ToString("N") + ":" + inspected.Sha256));
            var request = new UdcReturnRequest(pending.IntentId, pending.ActorId, new Guid(identity.AsSpan(0, 16)),
                pending.FileName, pending.DocumentId, pending.PrintedFormId, inspected.NativePages.Length);
            original.Position = 0;
            var result = new InspectedUdcOutput(request, original); original = null; return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (DocumentSaveOperationException) { throw; }
        finally { if (original is not null) await original.DisposeAsync().ConfigureAwait(false); }
    }

    /// <summary>Проверяет исходные значения профиля версии 6; общую конфигурацию принтера не переписывает.</summary>
    public static bool MatchesLegacyProfile(UdcProfileSnapshot? profile, string executable) => profile?.IsValid() == true
        && profile.Version is >= 6 and < 7 && profile.Overwrite
        && profile.ResolutionX <= 204 && profile.ResolutionY <= 200 && profile.Format == 3 && profile.LocationMode == 1
        && profile.FolderPattern == @"&[TEMP]\Documents" && profile.FilePattern == "&[DocName(0)].&[ImageType]"
        && profile.PostProcessingMode == 3 && profile.CallbackArguments == "\"&[OutFile(0)]\""
        && Path.IsPathFullyQualified(executable) && profile.CallbackApplication.Equals(executable, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Владеет исходным дескриптором обратного вызова до окончания и завершения HeldUdcSaveRequestFactory/Return.</summary>
public sealed class InspectedUdcOutput : IAsyncDisposable
{
    /// <summary>Проверенные исходные намерение, документ и форма и фактическое число страниц TIFF.</summary>
    public UdcReturnRequest Request { get; }
    /// <summary>Заимствуется существующей фабрикой удерживаемого источника; вызывающие стороны не открывают путь интерфейса заново.</summary>
    public FileStream Original { get; }
    internal InspectedUdcOutput(UdcReturnRequest request, FileStream original) { Request = request; Original = original; }
    /// <summary>Закрывает только удерживаемый исходный дескриптор; исходный файл не удаляет.</summary>
    public ValueTask DisposeAsync() => Original.DisposeAsync();
}
