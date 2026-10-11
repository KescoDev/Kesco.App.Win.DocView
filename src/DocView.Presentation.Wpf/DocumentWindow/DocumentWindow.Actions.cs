using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Source SubForm properties/AddEForm routing using this window's immutable scope and independent preview.</summary>
internal sealed partial class DocumentWindow
{
    /// <summary>Joins actual initial loading and selects a real persisted variant only in this captured viewer.</summary>
    internal async Task SelectElectronicFormAsync(DocumentLinkScope scope, CancellationToken token)
    {
        if (scope.Origin != controller.Context || scope.DocumentId != controller.DocumentId)
            throw new DocumentContentException("Документ электронной формы изменился.");
        await loaded.Task.WaitAsync(token); await initial.WaitAsync(token);
        token.ThrowIfCancellationRequested();
        if (closing) throw new DocumentContentException("Сохранённый документ недоступен.");
        await controller.RefreshAsync(token); token.ThrowIfCancellationRequested();
        if (closing || controller.Details is not { } fresh) throw new DocumentContentException("Сохранённый документ недоступен.");
        await controller.Preview.RefreshContextAsync(scope.Origin, fresh, token); token.ThrowIfCancellationRequested();
        if (!controller.Preview.Variants.Any(value => value.Key == new DocumentContentKey(ContentVariantKind.ElectronicData, scope.DocumentId)))
            throw new DocumentContentException("Сохранённая электронная форма недоступна.");
        await controller.Preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, scope.DocumentId), token);
        token.ThrowIfCancellationRequested();
        if (closing || controller.Preview.ContentContext != scope.Origin || controller.Preview.ContentDocumentId != scope.DocumentId ||
            controller.Preview.SelectedVariant != new DocumentContentKey(ContentVariantKind.ElectronicData, scope.DocumentId))
            throw new DocumentContentException("Сохранённая электронная форма недоступна.");
    }

    /// <summary>Joins actual initial loading before applying an authenticated source launch selection.</summary>
    internal async Task ApplyLaunchSelectionAsync(OpenDocumentLaunch request, CancellationToken token)
    {
        await loaded.Task.WaitAsync(token); await initial;
        token.ThrowIfCancellationRequested();
        if (closing) throw new LegacyLaunchException("LaunchWindowClosing");
        await controller.ApplyLaunchSelectionAsync(request.ImageId, request.Page, token);
    }
    private readonly List<Button> actionButtons = [];
    private Window? activeAction;
    private Task actionTask = Task.CompletedTask;
    private bool actionHeld;
    private readonly CancellationTokenSource actionLifetime = new();
    private void ConfigureActions(Panel toolbar,
        Func<DocumentReadContext, int, Window, DocumentPropertiesWindow>? properties,
        Func<ElectronicFormEntryRequest, Window, ElectronicFormWorkflowWindow>? forms, Action<int>? publish,
        Func<DocumentReadContext, int, Window, CancellationToken, Task<MessageSendWindow>>? messages)
    {
        void Action(string caption, string id, Func<Task> operation)
        {
            var button = new Button { Content = caption, Margin = new Thickness(3) }; AutomationProperties.SetAutomationId(button, id);
            if (id is "Document.Properties" or "Document.SendMessage") CommandIcons.Toolbar(button, id, caption);
            button.Click += async (_, _) => { if (closing || actionHeld || !controller.CanOpenActions) return; actionHeld = true; UpdateActions(); actionTask = RunActionAsync(operation); await actionTask; };
            actionButtons.Add(button); toolbar.Children.Add(button);
        }
        if (properties is not null) Action("Свойства…", "Document.Properties", async () =>
        {
            var window = properties(controller.Context, controller.DocumentId, this); activeAction = window;
            var result = await window.ShowOwnedAsync(); if (!closing && result.NeedsRefresh) publish?.Invoke(controller.DocumentId);
        });
        if (forms is not null) Action("Электронная форма…", "Document.AddForm", async () =>
        {
            var request = new ElectronicFormEntryRequest(ElectronicFormEntryKind.Existing, new(controller.Context, controller.DocumentId), controller.Preview,
                null, null, ElectronicFormDirection.None, IsMainWindow: false);
            var window = forms(request, this); activeAction = window; await window.ShowOwnedAsync(); if (!closing) publish?.Invoke(controller.DocumentId);
        });
        if (messages is not null) Action("Отправить сообщение…", "Document.SendMessage", async () =>
        {
            var window = await messages(controller.Context, controller.DocumentId, this, actionLifetime.Token);
            activeAction = window;
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();
            window.Show(); await OwnedWindowRequest.ObserveAsync(window, closed.Task, actionLifetime.Token);
            if (!closing) publish?.Invoke(controller.DocumentId);
        });
        UpdateActions();
    }
    private async Task RunActionAsync(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception error) { logger.LogWarning("Owned document action failed: {ExceptionType}", error.GetType().Name); if (!closing) caption.Text = "Не удалось завершить действие. Обновите документ."; }
        finally { if (activeAction is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); activeAction = null; actionHeld = false; if (!closing) UpdateActions(); }
    }
    private void UpdateActions() { foreach (var button in actionButtons) button.IsEnabled = !closing && !actionHeld && controller.CanOpenActions; }
}
