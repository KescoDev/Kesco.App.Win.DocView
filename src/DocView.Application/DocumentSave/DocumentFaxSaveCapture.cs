using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Строка получения и исходные значения только для чтения перед открытием общей проверки сохранения факса.</summary>
/// <remarks>Adapters bind actual origin/actor/fax rows; this model grants no file lease, source deletion,
/// archive image identity or dispatch permission. Sender address/names are private draft/display data,
/// never generic journal or logging fields. Transfer date differs from user document date.</remarks>
public sealed record DocumentFaxSaveFacts(DocumentReadContext Origin, int ActorId, DocumentSaveFax Fax, int FolderId,
    DateTime? TransferEndedAt, int? AssociatedImageId, string SenderAddress,
    int SenderPersonId, string SenderName, int RecipientPersonId, string RecipientName)
{
    /// <summary>Необязательное исходное имя файла просмотра факса для удержания реального файла и обнаружения изменений; не для диагностики.</summary>
    public string SourceFileName { get; init; } = "";
    /// <summary>Отклоняет неверные фактические наблюдения без выдумывания отправителя, значений по умолчанию и даты.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Origin); ArgumentNullException.ThrowIfNull(Fax);
        if (ActorId <= 0 || Fax.FaxId <= 0 || FolderId <= 0 || AssociatedImageId is <= 0 ||
            SenderPersonId < 0 || RecipientPersonId < 0 || SenderAddress is null || SenderAddress.Length > 4096 ||
            SenderName is null || SenderName.Length > 1024 || RecipientName is null || RecipientName.Length > 1024 ||
            SenderAddress.Contains('\0') || SenderName.Contains('\0') || RecipientName.Contains('\0') ||
            SourceFileName is null || SourceFileName.Length > 2048 || SourceFileName.Contains('\0') ||
            !HasMatchingOrigin(Origin, ActorId, Fax))
            throw new ArgumentException("Invalid fax acquisition facts.");
    }

    /// <summary>Проверяет привязки пространства получения, не считая их разрешением поставщика.</summary>
    internal static bool HasMatchingOrigin(DocumentReadContext origin, int actorId, DocumentSaveFax fax) => origin switch
    {
        SimulatorDocumentContext context => context.ActorId == actorId && context.CatalogId != Guid.Empty,
        FaxAcquisitionContext context => context.ActorId == actorId && context.FaxId == fax.FaxId && context.Incoming == fax.Incoming,
        _ => false
    };
    /// <summary>Не допускает адреса и имена в случайное форматирование диагностики.</summary>
    public override string ToString() => nameof(DocumentFaxSaveFacts);
}

/// <summary>Независимое от БД чтение строки факса и исходных значений; рабочая реализация использует исходную матрицу запросов представления и контактов только для чтения.</summary>
/// <remarks>Used by DocumentFaxSaveCaptureService before source preparation/requisites review. A stand adapter
/// must read explicitly registered private acquisition facts, not grant permission by integer coincidence.
/// Caller owns the awaited task; adapters must propagate cancellation and bound actual dependency calls.
/// An absent row returns null. Returned facts carry no source file path or prepared-content authority.</remarks>
public interface IDocumentFaxSaveFactsReader
{
    /// <summary>Читает точный зафиксированный факс, контекст и существующие значения отправителя и получателя без записи регистрации и статуса.</summary>
    Task<DocumentFaxSaveFacts?> ReadAsync(DocumentReadContext origin, int actorId, DocumentSaveFax fax, CancellationToken token);
}

/// <summary>Зафиксированные значения несохранённого получения; общая проверка остаётся редактируемой и отдельно проверяет полномочия источника и вывода.</summary>
public sealed record DocumentFaxSaveCapture(Guid CaptureId, DocumentFaxSaveFacts Facts)
{
    /// <summary>Исключает закрытые поля черновика из случайного форматирования.</summary>
    public override string ToString() => nameof(DocumentFaxSaveCapture);
}

/// <summary>Асинхронная исходная проверка входа сохранения факса до подготовки файлов и архивных команд.</summary>
/// <remarks>Presentation/acquisition composition calls with captured origin/actor/identity. One read has a
/// two-minute deadline and observed timing/errors; no Dispatcher, source open, new image, association or
/// default current-date substitution. Downstream save must recheck association before dispatch/finalization.
/// Production/stand adapters separately own their authorization and numeric namespace contracts.</remarks>
public sealed class DocumentFaxSaveCaptureService(IDocumentFaxSaveFactsReader reader, ILogger<DocumentFaxSaveCaptureService> logger)
{
    private readonly IDocumentFaxSaveFactsReader source = reader ?? throw new ArgumentNullException(nameof(reader));
    private readonly ILogger diagnostics = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>Фиксирует исходные значения отправителя и получателя и фактическую дату передачи только существующего несвязанного факса.</summary>
    public async Task<DocumentFaxSaveCapture> CaptureAsync(DocumentReadContext origin, int actorId, DocumentSaveFax fax, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(origin); ArgumentNullException.ThrowIfNull(fax);
        if (actorId <= 0 || fax.FaxId <= 0 || !DocumentFaxSaveFacts.HasMatchingOrigin(origin, actorId, fax))
            throw new ArgumentException("An actual acquisition origin and actor are required.");
        Guid operation = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var correlation = DiagnosticOperationScope.Begin(diagnostics, operation);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            try { diagnostics.LogDebug("Fax save capture started for {OperationId}", operation); } catch { }
            var facts = await source.ReadAsync(origin, actorId, fax, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (facts is null) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            facts.Validate();
            if (facts.Origin != origin || facts.ActorId != actorId || facts.Fax != fax)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            if (facts.AssociatedImageId is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (facts.TransferEndedAt is null || facts.TransferEndedAt == DateTime.MinValue)
                throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            outcome = "Captured"; return new(operation, facts);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (OperationCanceledException) { outcome = "Cancelled"; throw; }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { diagnostics.LogError(error, "Fax save capture failed for {OperationId} with {ExceptionType}", operation, error.GetType().Name); } catch { }
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            try { diagnostics.LogInformation("Fax save capture ended for {OperationId} with {Outcome} in {ElapsedMs} ms", operation, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
