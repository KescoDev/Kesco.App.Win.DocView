using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Управляемая маршрутизация исходных AddEForm/AddDocData и явных передач дочерним формам; серверное сохранение принадлежит механизму сохранения.</summary>
internal sealed partial class MainWindow
{
    private readonly Func<ElectronicFormEntryRequest, Window, ElectronicFormWorkflowWindow>? formWorkflowFactory;
    private int? previousFormTypeId;
    private ElectronicFormDirection previousFormDirection;
    /// <summary>Регистрирует независимо принадлежащую форму зафиксированных подтверждённых идентификаторов без заимствования основного черновика и просмотра.</summary>
    internal async Task<DocumentSaveIssue> OpenSavedFormNativeAsync(DocumentSaveIdentities identities, bool slave, CancellationToken token)
        => (await OpenSavedFormHandoffAsync(identities, slave, token)).Route.SaveIssue;

    /// <summary>Наблюдает фактическую инициализацию и отделяет владение необязательной формой от квитанции зафиксированного Save.</summary>
    internal async Task<CommittedSaveFormResult> OpenSavedFormHandoffAsync(DocumentSaveIdentities identities, bool slave, CancellationToken token)
    {
        Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        var handoff = new CommittedSaveFormHandoff(identities, slave);
        if (!CanRunSaveFollowUps || formWorkflowFactory is null) return new(handoff, false, new(ElectronicFormRouteState.Unavailable));
        string key = $"SavedForm:{handoff.Scope.DocumentId}:{slave}";
        var request = new ElectronicFormEntryRequest(slave ? ElectronicFormEntryKind.Child : ElectronicFormEntryKind.Existing,
            handoff.Scope, null, null, null, ElectronicFormDirection.None, IsMainWindow: false);
        ElectronicFormWorkflowWindow? window = featureWindows.TryGetValue(key, out var existing) ? existing.View as ElectronicFormWorkflowWindow : null;
        bool registered = window is not null;
        ElectronicFormRouteResult route;
        try
        {
            await OpenCapturedFeatureAsync(key, constructionToken =>
            {
                token.ThrowIfCancellationRequested(); constructionToken.ThrowIfCancellationRequested();
                window = formWorkflowFactory(request, this);
                window.RouteFailed += Failed;
                window.Closed += (_, _) => window.RouteFailed -= Failed;
                return Task.FromResult<Window>(window);
            });
            if (window is null && featureWindows.TryGetValue(key, out var owned)) window = owned.View as ElectronicFormWorkflowWindow;
            if (window is null) return new(handoff, false, new(ElectronicFormRouteState.Unavailable));
            registered = true;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, startupLifetime.Token);
            // Дочерние стадии SQL и браузера владеют своими сроками; это ожидание сохраняет отмену вызывающего и закрытия.
            route = await window.WaitForInitialRouteAsync(deadline.Token);
            if (existing.View is ElectronicFormWorkflowWindow && route.Accepted)
                route = await window.RecheckRouteAsync(deadline.Token);
        }
        catch (OperationCanceledException) { route = new(token.IsCancellationRequested || startupLifetime.IsCancellationRequested
            ? ElectronicFormRouteState.Cancelled : ElectronicFormRouteState.TimedOut); }
        catch (DocumentContentException) { route = new(ElectronicFormRouteState.Unavailable); }
        catch (Exception error)
        {
            route = new(ElectronicFormRouteState.Failed);
            logger.LogWarning("Committed form handoff failed for {DocumentId}/{Child}: {ExceptionType}", identities.DocumentId, slave, error.GetType().Name);
        }
        if (!route.Accepted && window is not null) await window.CloseOwnedAsync();
        logger.LogInformation("Committed form handoff ended for {DocumentId}/{Child}: {RouteOutcome}; owned={Owned}; persisted={Persisted}",
            identities.DocumentId, slave, route.State, registered, route.PersistedFormConfirmed);
        return new(handoff, registered, route);

        void Failed(ElectronicFormRouteResult failure)
        {
            logger.LogWarning("Committed form route stopped for {DocumentId}/{Child}: {RouteOutcome}; save retained", identities.DocumentId, slave, failure.State);
            if (!closing)
            {
                nativeSaveFeedback.Text = "Документ сохранён в архиве, но редактор электронной формы недоступен. Повторять сохранение не требуется.";
                nativeSaveFeedback.Visibility = Visibility.Visible;
            }
        }
    }

    /// <summary>Существующие электронные данные выбираются в собственном зафиксированном окне документа без замены текущего основного выбора.</summary>
    internal async Task SelectSavedElectronicFormAsync(DocumentLinkScope scope, int requestedId, CancellationToken token)
    {
        Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (requestedId != scope.DocumentId) throw new DocumentContentException("Документ электронной формы изменился.");
        await OpenDocumentAsync(scope.Origin, requestedId, token);
        var key = new DocumentSessionKey(scope.Origin, requestedId);
        if (!documentWindows.TryGetValue(key, out var owned)) throw new DocumentContentException("Просмотр сохранённого документа недоступен.");
        await owned.SelectElectronicFormAsync(scope, token);
    }

    private async Task OpenFormWorkflowAsync(ElectronicFormEntryKind kind)
    {
        if (closing || formWorkflowFactory is null || workWindow is not null || catalogDialog is not null ||
            (kind != ElectronicFormEntryKind.New && !shell.CanOpenDocumentProperties)) return;
        DocumentLinkScope? source = kind == ElectronicFormEntryKind.New ? null : workspace.ReadContext is { } context && workspace.Details is { } details ? new(context, details.DocumentId) : null;
        if (kind != ElectronicFormEntryKind.New && source is null) return;
        var request = new ElectronicFormEntryRequest(kind, source, model.Preview,
            workspace.Catalog.Preferences?.CurrentOrganizationId, previousFormTypeId, previousFormDirection);
        var window = formWorkflowFactory(request, this); workWindow = window; UpdateState();
        try { await window.ShowOwnedAsync(); }
        finally
        {
            await window.CloseOwnedAsync();
            if (kind == ElectronicFormEntryKind.New) { previousFormTypeId = window.SelectedTypeId; previousFormDirection = window.Direction; }
            if (ReferenceEquals(workWindow, window)) workWindow = null;
            if (!closing) { if (source is not null) PublishDocumentMutation(source.DocumentId); UpdateState(); }
        }
    }
}

/// <summary>Исходные входы форм; ни один не подразумевает новый сохранённый документ и подставной идентификатор.</summary>
internal enum ElectronicFormEntryKind { Existing, New, Child }
/// <summary>Зафиксированные контекст выбора и редактора и настройки сеанса; имена и элементы интерфейса не являются полномочиями.</summary>
internal sealed record ElectronicFormEntryRequest(ElectronicFormEntryKind Kind, DocumentLinkScope? Scope, PreviewViewModel? Preview,
    int? CurrentPersonId, int? PreviousTypeId, ElectronicFormDirection PreviousDirection, bool IsMainWindow = true);
