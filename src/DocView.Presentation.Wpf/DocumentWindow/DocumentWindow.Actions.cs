using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Исходная маршрутизация свойств и AddEForm SubForm через неизменную область этого окна и независимый просмотр.</summary>
internal sealed partial class DocumentWindow
{
    /// <summary>Ожидает фактическую начальную загрузку и выбирает реальный сохранённый вариант только в данном зафиксированном просмотрщике.</summary>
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

    /// <summary>Ожидает фактическую начальную загрузку до применения подтверждённого исходного выбора запуска.</summary>
    internal async Task ApplyLaunchSelectionAsync(OpenDocumentLaunch request, CancellationToken token)
    {
        await loaded.Task.WaitAsync(token); await initial;
        token.ThrowIfCancellationRequested();
        if (closing) throw new LegacyLaunchException("LaunchWindowClosing");
        await controller.ApplyLaunchSelectionAsync(request.ImageId, request.Page, token);
    }
    private Window? activeAction;
    private Task actionTask = Task.CompletedTask;
    private bool actionHeld;
    private readonly CancellationTokenSource actionLifetime = new();
    private void ConfigureActions(Panel toolbar,
        Func<DocumentReadContext, int, Window, DocumentPropertiesWindow>? properties,
        Func<ElectronicFormEntryRequest, Window, ElectronicFormWorkflowWindow>? forms, Action<int>? publish,
        Func<DocumentReadContext, int, Window, CancellationToken, Task<MessageSendWindow>>? messages)
    {
        void Action(string caption, string id, string menuId, Func<DocumentWindowAction61, Task> operation)
        {
            var button = new Button { Content = caption, Margin = new Thickness(3) }; AutomationProperties.SetAutomationId(button, id);
            if (id is "Document.Properties" or "Document.SendMessage") CommandIcons.Toolbar(button, id, caption);
            button.Command = RegisterMenuAction61(menuId, operation);
            toolbar.Children.Add(button);
        }
        if (properties is not null) Action("Свойства…", "Document.Properties", "Menu.Properties", async capture =>
        {
            var window = properties(controller.Context, controller.DocumentId, this); activeAction = window;
            var result = await window.ShowOwnedAsync(); if (capture.IsCurrent() && result.NeedsRefresh) publish?.Invoke(controller.DocumentId);
        });
        if (forms is not null) Action("Электронная форма…", "Document.AddForm", "Menu.AddForm", async capture =>
        {
            var request = new ElectronicFormEntryRequest(ElectronicFormEntryKind.Existing, new(controller.Context, controller.DocumentId), controller.Preview,
                null, null, ElectronicFormDirection.None, IsMainWindow: false);
            var window = forms(request, this); activeAction = window; await window.ShowOwnedAsync(); if (capture.IsCurrent()) publish?.Invoke(controller.DocumentId);
        });
        if (messages is not null) Action("Отправить сообщение…", "Document.SendMessage", "Archive.SendMessage", async capture =>
        {
            await capture.ShowAsync(async token => await messages(capture.Context, capture.DocumentId, this, token));
            if (capture.IsCurrent()) publish?.Invoke(controller.DocumentId);
        });
        UpdateActions();
    }
    private async Task RunActionAsync(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception error) { logger.LogWarning("Owned document action failed: {ExceptionType}", error.GetType().Name); if (!closing) caption.Text = "Не удалось завершить действие. Обновите документ."; }
        finally
        {
            try { if (activeAction is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); }
            finally
            {
                activeAction = null; actionHeld = false;
                if (!closing) { UpdateActions(); Activate(); }
            }
        }
    }
    private void UpdateActions()
    {
        foreach (var command in menuCommands61.Values) command.Update();
        if (surface is not null) surface.IsEnabled = !closing && !actionHeld;
    }
}
