using System.Collections.Immutable;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Защищает исходные данные завершения в существующем журнале до любой файловой или серверной отправки.</summary>
public interface IDocumentSaveCompletionRetention
{
    /// <summary>Непрозрачные метаданные, защищённые для текущего пользователя; при восстановлении не являются исполняемым запросом сохранения файла.</summary>
    Task<string> RetainCompletionAsync(DocumentSaveRequest request, CancellationToken token);
}

/// <summary>Инфраструктурная защита исходного запроса, используемая только для явного завершения недостающих групп.</summary>
public interface INativeDocumentSaveCompletionCapture
{
    /// <summary>Защищает ограниченные метаданные без путей и байтов документа до допуска.</summary>
    string Protect(DocumentSaveRequest request);
    /// <summary>Возвращает точные исходные метаданные, связанные с журналом; без промежуточного размещения, повторного открытия источника и отправки содержимого.</summary>
    DocumentSaveRequest Recover(DocumentSaveJournalEntry entry);
}

/// <summary>Реальное завершение и явное продолжение недостающих групп через существующий журнал и исходную операцию.</summary>
/// <remarks>Each attempt has a durable fence before its first original group. Confirmed groups never repeat.
/// A lost/uncertain group leaves the fence open and prohibits another attempt. Read-only recovery never writes.
/// Preflight is not SQL CAS; individual original commits remain separate. The coordinator owns/drains all calls.</remarks>
public sealed class NativeDocumentSaveCompletion(IDocumentSaveFinalization original, IDocumentSaveJournal journal,
    IDocumentSaveServer server, INativeDocumentSaveCompletionCapture captures, DocumentPropertyService properties,
    DocumentCreationReviewService creation, ILogger<NativeDocumentSaveCompletion> logger)
    : IDocumentSaveFinalization, IDocumentSaveCompletionContinuation, IDocumentSaveCompletionRetention
{
    /// <inheritdoc />
    public Task<string> RetainCompletionAsync(DocumentSaveRequest request, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(captures.Protect(request)); }

    /// <inheritdoc />
    public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token)
        => AttemptAsync(request, content, Guid.NewGuid(), token);

    /// <inheritdoc />
    public async Task<DocumentSaveCompletionReview> ReadCompletionAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        DocumentSaveJournalRules.Validate(entry); var request = captures.Recover(entry);
        if (entry.Backend != DocumentSaveBackend.NativeArchive || entry.Identities is null || entry.StageToken is null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        if (entry.CompletionAttemptId is not null && !entry.CompletionAttemptClosed)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var content = await server.ProbeAsync(entry, token).ConfigureAwait(false);
        if (!DocumentSaveJournalRules.ConfirmsContent(entry, content)) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        DocumentReadContext origin = request.Intent.DocumentId is null ? new DocumentNodeContext(entry.Identities.DocumentId) : request.DestinationOrigin!;
        var current = await properties.ReadAsync(origin, entry.Identities.DocumentId, token).ConfigureAwait(false);
        if (current is null || current.ActorId != entry.ActorId || current.AllowedFields != DocumentPropertyFields.All)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (!current.HasSameRevision(content!.Properties!)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var links = ImmutableArray.CreateBuilder<DocumentSaveCompletionLink>();
        foreach (var link in request.Links)
        {
            var target = await properties.ReadAsync(link.Target.Origin, link.Target.DocumentId, token).ConfigureAwait(false);
            if (target is null || target.ActorId != entry.ActorId || target.AllowedFields != DocumentPropertyFields.All)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            // Существующий SQL EnsureLink независимо отличает подтверждённую существующую исходную связь от записи.
            links.Add(new(target, link.Direction, link.FieldId, false));
        }
        var validation = await creation.ReviewAsync(entry.OperationId, entry.ActorId, request.Intent.Properties, token).ConfigureAwait(false);
        if (validation is null || !validation.Validation.IsValid) throw new DocumentSaveOperationException(DocumentSaveIssue.ReviewRequired);
        if (validation.Validation.Confirmations.Any(issue => issue != DocumentPropertyIssue.CountryMismatch && !request.Confirmations.Contains(issue)))
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReviewRequired);
        var review = new DocumentSaveCompletionReview(entry.OperationId, origin, checked(entry.Revision + 1), content,
            entry.Required, entry.Mode, entry.StageToken.Value, request.Intent.Properties, links.ToImmutable(), request.Fax)
        { RequiredConfirmations = [.. validation.Validation.Confirmations.Where(issue => issue == DocumentPropertyIssue.CountryMismatch)] };
        review.Validate(); return review;
    }

    /// <inheritdoc />
    public async Task<DocumentSaveRequiredSteps> ContinueCompletionAsync(DocumentSaveCompletionApproval approval, CancellationToken token)
    {
        approval.Validate(); var entry = await journal.ReadAsync(approval.Review.OperationId, token).ConfigureAwait(false)
            ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var fresh = await ReadCompletionAsync(entry, token).ConfigureAwait(false);
        if (!Same(fresh, approval.Review)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var retained = captures.Recover(entry);
        var request = retained with
        {
            DestinationBaseline = retained.Intent.DocumentId is null ? null : fresh.Content.Properties,
            Links = retained.Links.Select((link, index) => link with { Baseline = fresh.Links[index].Target }).ToImmutableArray(),
            Confirmations = retained.Confirmations.Concat(approval.Confirmations).Distinct().ToImmutableArray(), PostSave = null
        };
        request.Validate(); token.ThrowIfCancellationRequested();
        return await AttemptAsync(request, fresh.Content, approval.AttemptId, token).ConfigureAwait(false);
    }

    private async Task<DocumentSaveRequiredSteps> AttemptAsync(DocumentSaveRequest request, DocumentSaveProbe content, Guid attemptId, CancellationToken token)
    {
        var entry = await journal.ReadAsync(request.OperationId, token).ConfigureAwait(false)
            ?? throw new DocumentSaveFinalizationException(content.Completed, DocumentSaveIssue.JournalUnavailable);
        if (entry.Phase != DocumentSavePhase.ContentConfirmed || entry.CompletionAttemptId is not null && !entry.CompletionAttemptClosed ||
            !DocumentSaveJournalRules.ConfirmsContent(entry, content))
            throw new DocumentSaveFinalizationException(content.Completed, DocumentSaveIssue.ReconciliationRequired);
        var fenced = entry with { Revision = checked(entry.Revision + 1), CompletionAttemptId = attemptId, CompletionAttemptClosed = false };
        await journal.WriteAsync(fenced, entry.Revision, token).ConfigureAwait(false);
        try { logger.LogInformation("Native completion attempt fenced: {OperationId}/{AttemptId}; completed={Completed}", entry.OperationId, attemptId, entry.Completed); } catch { }
        var completed = content.Completed;
        try
        {
            completed = await original.CompleteAsync(request, content, token).ConfigureAwait(false);
            await CloseAsync(fenced, completed).ConfigureAwait(false); return completed;
        }
        catch (DocumentSaveFinalizationException partial) when (partial.Issue is DocumentSaveIssue.Denied or DocumentSaveIssue.Conflict or DocumentSaveIssue.ReviewRequired or DocumentSaveIssue.CapabilityUnavailable)
        {
            // Исходный поставщик возвращает эти фиксированные коды до записи отклонённой группы; ранее подтверждённые признаки сохраняются.
            await CloseAsync(fenced, partial.Completed).ConfigureAwait(false); throw;
        }
        catch (DocumentSaveFinalizationException) { throw; }
        catch (Exception) { throw new DocumentSaveFinalizationException(completed, DocumentSaveIssue.ReconciliationRequired); }
    }
    private async Task CloseAsync(DocumentSaveJournalEntry entry, DocumentSaveRequiredSteps completed)
    {
        using var observation = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
        if ((entry.Completed & ~completed) != 0 || (completed & ~entry.Required) != 0)
            throw new DocumentSaveFinalizationException(entry.Completed, DocumentSaveIssue.InvalidReceipt);
        try { await journal.WriteAsync(entry with { Revision = checked(entry.Revision + 1), Completed = completed, CompletionAttemptClosed = true }, entry.Revision, observation.Token).ConfigureAwait(false); }
        catch { throw new DocumentSaveFinalizationException(completed, DocumentSaveIssue.JournalUnavailable); }
    }
    private static bool Same(DocumentSaveCompletionReview first, DocumentSaveCompletionReview second) =>
        first.OperationId == second.OperationId && first.Origin == second.Origin && first.Revision == second.Revision && first.Required == second.Required &&
        first.Mode == second.Mode && first.StageToken == second.StageToken && first.Content.Identities == second.Content.Identities &&
        first.Content.Artifact == second.Content.Artifact && first.Content.Image == second.Content.Image && first.Content.MainImageId == second.Content.MainImageId &&
        first.Content.Completed == second.Content.Completed && first.Content.Properties!.HasSameRevision(second.Content.Properties!) &&
        first.Links.Length == second.Links.Length && first.Links.Zip(second.Links).All(pair => pair.First.Direction == pair.Second.Direction &&
            pair.First.FieldId == pair.Second.FieldId && pair.First.Target.HasSameRevision(pair.Second.Target)) && first.Fax == second.Fax &&
        first.RequiredConfirmations.SequenceEqual(second.RequiredConfirmations);
}
