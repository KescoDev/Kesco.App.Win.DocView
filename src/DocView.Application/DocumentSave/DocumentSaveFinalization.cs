using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Одна исходная граница завершения и следующая достоверная версия документа, отделённые от ресурсов поставщика.</summary>
/// <remarks>None means the exact requested step was verified. Missing or uncertain receipts do not authorize replay.
/// Private requisites/persons remain in this owned workflow result and never enter the journal or logging.</remarks>
public sealed record DocumentSaveFinalizationStep(DocumentSaveIssue Issue, DocumentPropertySnapshot? Current = null);

/// <summary>Исходные операции лиц, общих связей и факса без общей клиентской транзакции.</summary>
/// <remarks>Used only after exact content confirmation by DocumentSaveFinalization. Each provider operation rechecks
/// its current captured authority and full revision, owns finite IO, and returns a canonical next revision. A failed
/// operation may already have effects; no implicit retry, compensation, field-link mutation or file RPC is permitted.</remarks>
public interface IDocumentSaveFinalizationStore
{
    /// <summary>Выполняет исходный упорядоченный набор лиц и проверяет выбранные, производные и защищённые подписью строки.</summary>
    Task<DocumentSaveFinalizationStep> SetPersonsAsync(DocumentSaveRequest request, DocumentSaveIdentities identities,
        DocumentPropertySnapshot expected, CancellationToken token);
    /// <summary>Сохраняет существующую прямую связь либо ровно один раз вызывает исходную процедуру общей связи.</summary>
    Task<DocumentSaveFinalizationStep> EnsureLinkAsync(DocumentSaveRequest request, DocumentSaveIdentities identities,
        DocumentPropertySnapshot expected, DocumentSaveLink link, CancellationToken token);
    /// <summary>Проверяет или создаёт только зафиксированную исходную пару факса и изображения; не обещает выдуманную единственность изображения факса.</summary>
    Task<DocumentSaveFinalizationStep> AssociateFaxAsync(DocumentSaveRequest request, DocumentSaveIdentities identities,
        DocumentPropertySnapshot expected, CancellationToken token);
}

/// <summary>Безопасное подтверждение частичного завершения отдельных исходных серверных операций.</summary>
/// <remarks>The coordinator persists these confirmed bits with an independent finite deadline. This exception never
/// claims rollback, includes raw provider data, or authorizes repeating content/finalization automatically.</remarks>
public sealed class DocumentSaveFinalizationException : Exception
{
    /// <summary>Только полностью проверенные группы шагов; частично обработанный список связей не устанавливает Links.</summary>
    public DocumentSaveRequiredSteps Completed { get; }
    /// <summary>Причина оставшейся неподтверждённой работы из замкнутого набора, без сообщений драйвера и закрытых реквизитов.</summary>
    public DocumentSaveIssue Issue { get; }

    /// <summary>Сохраняет наблюдаемое завершение независимо от последующей ошибки и отмены.</summary>
    public DocumentSaveFinalizationException(DocumentSaveRequiredSteps completed, DocumentSaveIssue issue) :
        base("Required document finalization did not complete.")
    {
        const DocumentSaveRequiredSteps all = DocumentSaveRequiredSteps.PropertiesAndPersons |
            DocumentSaveRequiredSteps.Links | DocumentSaveRequiredSteps.FaxAssociation;
        if ((completed & ~all) != 0) throw new ArgumentOutOfRangeException(nameof(completed));
        if (!Enum.IsDefined(issue) || issue == DocumentSaveIssue.None) throw new ArgumentOutOfRangeException(nameof(issue));
        Completed = completed; Issue = issue;
    }
}

/// <summary>Согласует исходное реальное завершение в порядке: лица, родительские связи, дочерние связи, факс.</summary>
/// <remarks>Called once by the save coordinator after authorized independent content confirmation. One active action
/// and sixteen waiting tasks bound demand; a two-minute deadline includes waiting. Every caller owns its task,
/// no Dispatcher/background task is required, and recovery never invokes this service automatically. The provider
/// preserves individual commits and returns new canonical revisions, including server-owned link autodate effects.</remarks>
public sealed class DocumentSaveFinalization(IDocumentSaveFinalizationStore store,
    ILogger<DocumentSaveFinalization> logger) : IDocumentSaveFinalization
{
    // Bounds finalization IO; the coordinator separately owns one-shot admission and durable recovery evidence.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <inheritdoc />
    public async Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(content);
        content.Identities.Validate();
        if (content.Backend != DocumentSaveBackend.NativeArchive || !content.ContentConfirmed ||
            content.ArchiveId != request.Intent.ArchiveId || content.Properties is null || content.Image is null ||
            content.Properties.DocumentId != content.Identities.DocumentId || content.Properties.ActorId != request.ActorId ||
            content.Image.ImageId != content.Identities.ImageId || content.Image.DocumentId != content.Identities.DocumentId ||
            request.Intent.DocumentId is { } documentId && documentId != content.Identities.DocumentId ||
            request.Intent.ImageId is { } imageId && imageId != content.Identities.ImageId ||
            (content.Completed & ~request.Required) != 0)
            throw new DocumentSaveFinalizationException(DocumentSaveRequiredSteps.None, DocumentSaveIssue.InvalidReceipt);
        var completed = content.Completed;
        if (completed == request.Required) return completed;
        if (request.Links.Any(link => link.FieldId is not null))
            throw new DocumentSaveFinalizationException(completed, DocumentSaveIssue.CapabilityUnavailable);
        if (request.Links.GroupBy(link => (link.Target.DocumentId, link.Direction)).Any(group => group.Count() != 1))
            throw new DocumentSaveFinalizationException(completed, DocumentSaveIssue.InvalidReceipt);
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveFinalizationException(completed, DocumentSaveIssue.Busy); }
        bool entered = false; var watch = Stopwatch.StartNew(); var issue = DocumentSaveIssue.None;
        using var correlation = DiagnosticOperationScope.Begin(logger, request.OperationId);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var current = content.Properties;
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            if (!completed.HasFlag(DocumentSaveRequiredSteps.PropertiesAndPersons))
            {
                current = Next(await store.SetPersonsAsync(request, content.Identities, current, linked.Token).ConfigureAwait(false));
                completed |= DocumentSaveRequiredSteps.PropertiesAndPersons;
            }
            if (request.Required.HasFlag(DocumentSaveRequiredSteps.Links) && !completed.HasFlag(DocumentSaveRequiredSteps.Links))
            {
                foreach (var link in request.Links.OrderBy(value => value.Direction == CatalogLinkDirection.Bases ? 0 : 1))
                {
                    linked.Token.ThrowIfCancellationRequested();
                    current = Next(await store.EnsureLinkAsync(request, content.Identities, current, link, linked.Token).ConfigureAwait(false));
                }
                completed |= DocumentSaveRequiredSteps.Links;
            }
            if (request.Required.HasFlag(DocumentSaveRequiredSteps.FaxAssociation) && !completed.HasFlag(DocumentSaveRequiredSteps.FaxAssociation))
            {
                linked.Token.ThrowIfCancellationRequested();
                current = Next(await store.AssociateFaxAsync(request, content.Identities, current, linked.Token).ConfigureAwait(false));
                completed |= DocumentSaveRequiredSteps.FaxAssociation;
            }
            // Проверенный окончательный ответ переживает позднюю отмену; его нельзя превращать в неподтверждённое изменение.
            return completed;
        }
        catch (Exception error)
        {
            issue = error is DocumentSaveOperationException known ? known.Issue :
                token.IsCancellationRequested ? DocumentSaveIssue.Cancelled : deadline.IsCancellationRequested ?
                DocumentSaveIssue.TimedOut : error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.DependencyFailed;
            try { DocumentSaveDiagnosticEvents.FinalizationFailure(logger, request.OperationId, completed, error.GetType().Name, error); } catch { }
            DocumentSaveDiagnosticEvents.UnexpectedDependency(logger, request.OperationId, "Finalization", error);
            throw new DocumentSaveFinalizationException(completed, issue);
        }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { DocumentSaveDiagnosticEvents.FinalizationEnded(logger, request.OperationId, completed, issue, watch.ElapsedMilliseconds); } catch { }
        }

        DocumentPropertySnapshot Next(DocumentSaveFinalizationStep step)
        {
            if (step is null || !Enum.IsDefined(step.Issue)) throw new InvalidDataException("Invalid finalization step.");
            if (step.Issue != DocumentSaveIssue.None) throw new DocumentSaveOperationException(step.Issue);
            if (step.Current is not { } next || next.DocumentId != content.Identities.DocumentId || next.ActorId != request.ActorId)
                throw new InvalidDataException("Invalid finalization revision.");
            return next;
        }
    }
}
