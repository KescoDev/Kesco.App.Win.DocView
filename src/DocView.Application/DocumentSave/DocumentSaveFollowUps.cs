using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Подтверждённый результат взаимодействия с сообщением; показ диалога выбора не означает успешную отправку.</summary>
public enum DocumentSaveMessageOutcome
{
    /// <summary>Владеющая операция сообщений подтвердила фактическую отправку, а не только открытие диалога выбора.</summary>
    Accepted,
    /// <summary>Пользователь явно отменил действие; только это состояние разрешает исходный переход к Work при принудительном сообщении.</summary>
    Cancelled,
    /// <summary>Отправка или передача не подтверждены либо недоступны; отмена не предполагается, автоматическая повторная отправка запрещена.</summary>
    Failed
}
/// <summary>Необязательный результат сообщения из замкнутого набора; только явная пользовательская Cancel разрешает исходный переход к Work при принудительном сообщении.</summary>
public sealed record DocumentSaveMessageResult(DocumentSaveMessageOutcome Outcome, DocumentSaveIssue Issue = DocumentSaveIssue.None);
/// <summary>Постоянные имена необязательных действий для безопасных рабочих журналов, без закрытого пользовательского выбора и тел сообщений.</summary>
public enum DocumentSaveFollowUpKind
{
    /// <summary>Исходное необязательное обновление настроек выбора сохранения, отдельное от завершения документа.</summary>
    Preferences,
    /// <summary>Исходное выбранное действие AddToWork.</summary>
    Work,
    /// <summary>Управляемая передача новому окну сохранённого документа.</summary>
    NewWindow,
    /// <summary>Одно зафиксированное взаимодействие с сообщением и подтверждённые отправка или отмена.</summary>
    Message,
    /// <summary>Исходный переход к AddToWork после явной отмены принудительного сообщения.</summary>
    ForcedCancelWork,
    /// <summary>Обновление текущего контекста и необязательный выбор фактических сохранённых идентификаторов.</summary>
    Navigation,
    /// <summary>Передача существующему редактору обычной электронной формы без утверждения о сохранении.</summary>
    ElectronicForm,
    /// <summary>Отдельная исходная операция подчинённой формы и выбор текущего договора.</summary>
    SlaveForm
}

/// <summary>Существующие операции Work, сообщений, навигации и форм за переносимыми интерфейсами действий после сохранения.</summary>
/// <remarks>Composition supplies owned finite implementations with current actor/rights checks and original DB
/// access patterns. No new fields/procedures/client transaction are authorized. Opening a window/form completes
/// on the owned handoff, not its eventual user close; message completes only on actual dispatch or explicit Cancel.
/// Ports propagate cancellation and observe/drain their tasks, including loss of the owning window.</remarks>
public interface IDocumentSavePostSaveActions
{
    /// <summary>Использует исходную операцию AddDocToEmployee для зафиксированных фактических исполнителя и документа.</summary>
    Task<DocumentSaveIssue> AddToWorkAsync(int actorId, DocumentSaveIdentities identities, CancellationToken token);
    /// <summary>Открывает управляемое новое окно документа по фактическим идентификаторам; не очищает посторонний черновик редактирования.</summary>
    Task<DocumentSaveIssue> OpenWindowAsync(DocumentSaveIdentities identities, CancellationToken token);
    /// <summary>Выполняет управляемый выбор сообщения и отправку; ошибка и потеря ответа не превращаются в пользовательскую Cancel.</summary>
    Task<DocumentSaveMessageResult> ComposeMessageAsync(int actorId, DocumentSaveIdentities identities, bool forced, CancellationToken token);
    /// <summary>Обновляет исходный контекст и при необходимости выбирает сохранённый документ после проверки текущей области.</summary>
    Task<DocumentSaveIssue> RefreshAndNavigateAsync(DocumentSaveIdentities identities, bool navigate, CancellationToken token);
    /// <summary>Использует существующую отдельную передачу обычной или подчинённой форме; открытие URL не считается сохранением в БД.</summary>
    Task<DocumentSaveIssue> OpenFormAsync(DocumentSaveIdentities identities, bool slave, CancellationToken token);
}

/// <summary>Необязательные реальные действия после точного обязательного завершения; ошибка не повторяет и не отменяет сохранение.</summary>
/// <remarks>Called once by DocumentSaveCoordinator, never by recovery/reload. One active action+sixteen waiting
/// caller-owned tasks, two-minute deadline including queue, no Dispatcher or fire-and-forget. DIV-125 serializes
/// interactions; current ports retain original Work/message/form contracts. Simulator receipts are rejected before
/// memory/preferences/native effects. Private draft values and message results never enter diagnostic fields.</remarks>
public sealed class DocumentSaveFollowUps(DocumentSaveTemplateSession templates, DocumentSavePreferencesService preferences,
    IDocumentSavePostSaveActions actions, ILogger<DocumentSaveFollowUps> logger) : IDocumentSaveFollowUps
{
    // Serializes optional native continuations; coordinator owns one-shot dispatch/recovery and task admission.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <inheritdoc />
    public async Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(completion);
        if (!completion.IsComplete || completion.Issue != DocumentSaveIssue.None || completion.Completed != completion.Required ||
            completion.OperationId != request.OperationId || completion.Required != request.Required ||
            request.Intent.DocumentId is { } documentId && documentId != completion.Identities!.DocumentId ||
            request.Intent.ImageId is { } imageId && imageId != completion.Identities!.ImageId)
            return [DocumentSaveIssue.InvalidReceipt];
        if (!completion.CanCheckpointNativeSource) return [DocumentSaveIssue.CapabilityUnavailable];
        if (request.PostSave is not { } plan) return [];
        using var correlation = DiagnosticOperationScope.Begin(logger, request.OperationId);
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); return [DocumentSaveIssue.Busy]; }
        bool entered = false; var watch = Stopwatch.StartNew();
        var issues = ImmutableArray.CreateBuilder<DocumentSaveIssue>();
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var identities = completion.Identities!;
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            if (!templates.RecordCompleted(request, completion, plan.RememberTemplate))
                return [DocumentSaveIssue.InvalidReceipt];
            await Run(DocumentSaveFollowUpKind.Preferences, async ct =>
                await preferences.SaveAsync(request.ActorId, plan.Choices, ct).ConfigureAwait(false) ?
                DocumentSaveIssue.None : DocumentSaveIssue.DependencyFailed).ConfigureAwait(false);
            if (plan.ContinueOnDesktop && plan.Choices.AddToWork)
                await Run(DocumentSaveFollowUpKind.Work, ct => actions.AddToWorkAsync(request.ActorId, identities, ct)).ConfigureAwait(false);
            if (plan.ContinueOnDesktop && plan.OpenInNewWindow)
                await Run(DocumentSaveFollowUpKind.NewWindow, ct => actions.OpenWindowAsync(identities, ct)).ConfigureAwait(false);
            if (plan.OfferMessage)
            {
                DocumentSaveMessageResult? response = null;
                await Run(DocumentSaveFollowUpKind.Message, async ct =>
                {
                    var value = await actions.ComposeMessageAsync(request.ActorId, identities, plan.ForceMessage, ct).ConfigureAwait(false);
                    if (value is null || !Enum.IsDefined(value.Outcome) || !Enum.IsDefined(value.Issue) ||
                        value.Outcome == DocumentSaveMessageOutcome.Accepted && value.Issue != DocumentSaveIssue.None ||
                        value.Outcome == DocumentSaveMessageOutcome.Cancelled && value.Issue is not (DocumentSaveIssue.None or DocumentSaveIssue.Cancelled) ||
                        value.Outcome == DocumentSaveMessageOutcome.Failed && value.Issue == DocumentSaveIssue.None)
                        return DocumentSaveIssue.InvalidReceipt;
                    response = value;
                    return value.Outcome == DocumentSaveMessageOutcome.Cancelled ? DocumentSaveIssue.Cancelled : value.Issue;
                }).ConfigureAwait(false);
                if (response?.Outcome == DocumentSaveMessageOutcome.Cancelled && plan.ForceMessage)
                    await Run(DocumentSaveFollowUpKind.ForcedCancelWork, ct => actions.AddToWorkAsync(request.ActorId, identities, ct)).ConfigureAwait(false);
            }
            await Run(DocumentSaveFollowUpKind.Navigation, ct => actions.RefreshAndNavigateAsync(identities,
                plan.ContinueOnDesktop && plan.Choices.OpenSaved, ct)).ConfigureAwait(false);
            if (plan.ContinueOnDesktop && plan.CreateElectronicForm)
                await Run(DocumentSaveFollowUpKind.ElectronicForm, ct => actions.OpenFormAsync(identities, false, ct)).ConfigureAwait(false);
            if (plan.CreateSlaveElectronicForm)
                await Run(DocumentSaveFollowUpKind.SlaveForm, ct => actions.OpenFormAsync(identities, true, ct)).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        { AddIssue(token.IsCancellationRequested ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.TimedOut); }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try
            {
                DocumentSaveDiagnosticEvents.FollowUpsEnded(logger, request.OperationId,
                issues.Count == 0 ? "Completed" : "CompletedWithIssues", watch.ElapsedMilliseconds);
            }
            catch { }
        }
        return issues.ToImmutable();

        async Task Run(DocumentSaveFollowUpKind kind, Func<CancellationToken, Task<DocumentSaveIssue>> action)
        {
            linked.Token.ThrowIfCancellationRequested();
            var stepWatch = Stopwatch.StartNew(); DocumentSaveIssue issue;
            try
            {
                issue = await action(linked.Token).ConfigureAwait(false);
                if (!Enum.IsDefined(issue)) issue = DocumentSaveIssue.InvalidReceipt;
            }
            catch (Exception error)
            {
                issue = error is DocumentSaveOperationException known ? known.Issue : token.IsCancellationRequested ?
                    DocumentSaveIssue.Cancelled : deadline.IsCancellationRequested ? DocumentSaveIssue.TimedOut :
                    error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.DependencyFailed;
                try { DocumentSaveDiagnosticEvents.FollowUpFailure(logger, request.OperationId, kind, error.GetType().Name, error); } catch { }
                DocumentSaveDiagnosticEvents.UnexpectedDependency(logger, request.OperationId, kind.ToString(), error);
            }
            if (issue != DocumentSaveIssue.None) AddIssue(issue);
            try { DocumentSaveDiagnosticEvents.FollowUpEnded(logger, request.OperationId, kind, issue, stepWatch.ElapsedMilliseconds); } catch { }
        }
        void AddIssue(DocumentSaveIssue issue) { if (!issues.Contains(issue)) issues.Add(issue); }
    }
}
