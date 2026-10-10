using System.Windows;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Passive lazy conversation list for the captured Mails context, distinct from outgoing compose.</summary>
public sealed class MailHistoryWindow : OwnedFeatureWindow
{
    /// <summary>Creates history without preloading a mailbox or starting unowned subscriptions.</summary>
    public MailHistoryWindow(MailHistoryViewModel model, Func<ValueTask>? releaseSource = null) : base(model, "Переписка", "B15.History", releaseSource)
    {
        LegacyParityVisuals.Dialog(this);
        var layout = new DockPanel { Margin = new Thickness(8) }; var commands = new WrapPanel();
        commands.Children.Add(FeatureVisuals.Button("Обновить", "B15.HistoryLoad", () => model.LoadAsync()));
        commands.Children.Add(FeatureVisuals.Button("Далее", "B15.HistoryNext", () => model.Page?.Continuation is { } next ? model.LoadAsync(next) : Task.CompletedTask));
        commands.Children.Add(FeatureVisuals.Button("Открыть письмо", "B15.HistoryOpen", model.OpenAsync));
        commands.Children.Add(FeatureVisuals.Button("Подключить обновление", "B15.HistoryReconnect", model.ReconnectAsync));
        var reply = FeatureVisuals.Button("Ответить", "B15.HistoryReply", () => model.RespondAsync(false)); commands.Children.Add(reply);
        var forward = FeatureVisuals.Button("Переслать с вложениями", "B15.HistoryForward", () => model.RespondAsync(true)); commands.Children.Add(forward);
        reply.IsEnabled = forward.IsEnabled = model.CanRespond;
        commands.Children.Add(FeatureVisuals.Button("Закрыть", "B15.HistoryClose", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Top); layout.Children.Add(commands);
        var status = FeatureUi.Status("B15.HistoryStatus"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var rows = FeatureVisuals.SourceGrid("B15.Conversations", ("Тема", nameof(MailConversation.Subject)), ("Дата", nameof(MailConversation.SentAt)));
        var message = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(message, "B15.HistoryBody");
        System.Windows.Automation.AutomationProperties.SetName(message, "Содержимое письма");
        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        Grid.SetRow(message, 2); content.Children.Add(message);
        var attachments = FeatureVisuals.SourceGrid("B15.HistoryAttachments", ("Вложение", nameof(MailMessageAttachment.Name)), ("Размер", nameof(MailMessageAttachment.Length)));
        Grid.SetRow(attachments, 1); content.Children.Add(attachments);
        commands.Children.Add(FeatureVisuals.Button("Сохранить вложение", "B15.HistorySaveAttachment", async () =>
        {
            if (model.IsBusy || attachments.SelectedItem is not MailMessageAttachment selected) return;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Сохранить вложение в новый файл",
                OverwritePrompt = true,
                AddExtension = false,
                CheckPathExists = true
            };
            if (dialog.ShowDialog(this) == true) await model.SaveAttachmentAsync(selected.Id, dialog.FileName);
        }));
        rows.SelectionChanged += (_, _) => model.Selected = rows.SelectedItem as MailConversation;
        content.Children.Add(rows); layout.Children.Add(content); Content = layout; MailConversationPage? shown = null;
        MailMessage? shownMessage = null;
        model.PropertyChanged += (_, _) =>
        {
            rows.IsEnabled = !model.IsBusy; reply.IsEnabled = forward.IsEnabled = model.CanRespond;
            if (!ReferenceEquals(shown, model.Page)) { shown = model.Page; rows.ItemsSource = shown?.Items; }
            if (!ReferenceEquals(shownMessage, model.Message)) { shownMessage = model.Message; message.Text = shownMessage?.HtmlBody ?? ""; attachments.ItemsSource = shownMessage?.Attachments; }
        };
    }
}
