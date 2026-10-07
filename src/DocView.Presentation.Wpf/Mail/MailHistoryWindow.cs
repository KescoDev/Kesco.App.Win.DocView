using System.Windows;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Passive lazy conversation list for the captured Mails context, distinct from outgoing compose.</summary>
public sealed class MailHistoryWindow : OwnedFeatureWindow
{
    /// <summary>Creates history without preloading a mailbox or starting unowned subscriptions.</summary>
    public MailHistoryWindow(MailHistoryViewModel model) : base(model, "Переписка", "B15.History", null)
    {
        var layout = new DockPanel { Margin = new Thickness(8) }; var commands = new WrapPanel();
        commands.Children.Add(FeatureUi.Button("Обновить", "B15.HistoryLoad", () => model.LoadAsync()));
        commands.Children.Add(FeatureUi.Button("Далее", "B15.HistoryNext", () => model.Page?.Continuation is { } next ? model.LoadAsync(next) : Task.CompletedTask));
        commands.Children.Add(FeatureUi.Button("Открыть письмо", "B15.HistoryOpen", model.OpenAsync));
        commands.Children.Add(FeatureUi.Button("Подключить обновление", "B15.HistoryReconnect", model.ReconnectAsync));
        commands.Children.Add(FeatureUi.Button("Закрыть", "B15.HistoryClose", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Top); layout.Children.Add(commands);
        var status = FeatureUi.Status("B15.HistoryStatus"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var rows = FeatureUi.Grid("B15.Conversations", ("Тема", nameof(MailConversation.Subject)), ("Дата", nameof(MailConversation.SentAt)));
        var message = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 180,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        System.Windows.Automation.AutomationProperties.SetAutomationId(message, "B15.HistoryBody");
        DockPanel.SetDock(message, Dock.Bottom); layout.Children.Add(message);
        var attachments = FeatureUi.Grid("B15.HistoryAttachments", ("Вложение", nameof(MailMessageAttachment.Name)), ("Размер", nameof(MailMessageAttachment.Length)));
        attachments.Height = 100; DockPanel.SetDock(attachments, Dock.Bottom); layout.Children.Add(attachments);
        rows.SelectionChanged += (_, _) => model.Selected = rows.SelectedItem as MailConversation;
        layout.Children.Add(rows); Content = layout; MailConversationPage? shown = null;
        MailMessage? shownMessage = null;
        model.PropertyChanged += (_, _) => { rows.IsEnabled = !model.IsBusy; if (!ReferenceEquals(shown, model.Page)) { shown = model.Page; rows.ItemsSource = shown?.Items; }
            if (!ReferenceEquals(shownMessage, model.Message)) { shownMessage = model.Message; message.Text = shownMessage?.HtmlBody ?? ""; attachments.ItemsSource = shownMessage?.Attachments; } };
    }
}
