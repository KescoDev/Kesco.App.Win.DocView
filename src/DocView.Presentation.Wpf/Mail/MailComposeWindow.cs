using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивный редактор почты прежней компоновки: отправитель, получатели, тема, тело, список вложений и явная проверка квитанции.</summary>
public sealed class MailComposeWindow : OwnedFeatureWindow
{
    /// <summary>Создаёт немодальное представление исключительной модели составления; необязательное освобождение завершает владельца операции.</summary>
    public MailComposeWindow(MailComposeViewModel model, Func<ValueTask>? release = null)
        : base(model, "Отправить документы по электронной почте", "B15.Compose", release)
    {
        LegacyParityVisuals.Dialog(this);
        var layout = new DockPanel { Margin = new Thickness(8) }; var header = new StackPanel();
        var sender = new ComboBox { ItemsSource = model.Senders, DisplayMemberPath = nameof(MailRecipient.Address), Margin = new Thickness(4) };
        AutomationProperties.SetAutomationId(sender, "B15.From"); sender.SetBinding(ComboBox.SelectedItemProperty, new Binding(nameof(model.Sender)) { Mode = BindingMode.TwoWay });
        header.Children.Add(FeatureVisuals.AccessibleRow("От:", sender));
        header.Children.Add(FeatureVisuals.AccessibleRow("Кому:", FeatureUi.Input(nameof(model.To), "B15.To")));
        header.Children.Add(FeatureVisuals.AccessibleRow("Тема:", FeatureUi.Input(nameof(model.Subject), "B15.Subject")));
        if (model.ResponseContext is { } response)
        {
            header.Children.Add(new TextBlock
            {
                Text = response.Forward
                ? "Пересылка исходного письма вместе с его вложениями. Документы ниже будут добавлены к ним."
                : "Ответ на выбранное письмо. Документы ниже будут приложены к ответу.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8)
            });
            if (response.Forward && !response.OriginalAttachments.IsEmpty)
            {
                var inherited = FeatureVisuals.SourceGrid("B15.ForwardAttachments", ("Вложения исходного письма", nameof(MailMessageAttachment.Name)));
                inherited.Height = 90; inherited.ItemsSource = response.OriginalAttachments; header.Children.Add(inherited);
            }
        }
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        var commands = new WrapPanel();
        var send = FeatureVisuals.Button("Отправить", "B15.Send", model.SendAsync); commands.Children.Add(send);
        commands.Children.Add(FeatureVisuals.Button("Проверить исход", "B15.Reconcile", model.ReconcileAsync));
        commands.Children.Add(FeatureVisuals.Button("Отмена", "B15.Cancel", () => { model.Cancel(); return Task.CompletedTask; }));
        commands.Children.Add(FeatureVisuals.Button("Закрыть", "B15.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Bottom); layout.Children.Add(commands);
        var status = FeatureUi.Status("B15.Status"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var files = FeatureVisuals.SourceGrid("B15.Attachments", ("Вложение", "Name.RawDisplayName"), ("Формат", "Name.OriginalExtension"));
        files.Height = 140; files.SelectionMode = DataGridSelectionMode.Extended; files.ItemsSource = model.Attachments.Items.ToArray();
        foreach (var item in model.Attachments.Items.Where(x => x.IsSelected)) files.SelectedItems.Add(item);
        files.SelectionChanged += (_, _) => model.SelectAttachments(files.SelectedItems.Cast<OutputSelectionItem>().Select(x => x.CapturedFacts.ItemId));
        DockPanel.SetDock(files, Dock.Bottom); layout.Children.Add(files);
        var body = FeatureUi.Input(nameof(model.HtmlBody), "B15.Body", multiline: true);
        DialogCaptions.Name(body, "HTML письма");
        var formatting = new WrapPanel();
        foreach (var format in new[] { ("Жирный", "b"), ("Курсив", "i"), ("Подчёркнутый", "u") })
        {
            var tag = format.Item2;
            formatting.Children.Add(FeatureVisuals.Button(format.Item1, "B15.Format." + tag, () =>
            {
                if (model.IsBusy || body.Text.Length + tag.Length * 2 + 5 > 2 * 1024 * 1024) return Task.CompletedTask;
                body.SelectedText = "<" + tag + ">" + body.SelectedText + "</" + tag + ">";
                body.GetBindingExpression(TextBox.TextProperty)?.UpdateSource(); body.Focus();
                return Task.CompletedTask;
            }));
        }
        formatting.Children.Add(DialogCaptions.Static(new TextBlock { Text = "HTML письма", Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty));
        DockPanel.SetDock(formatting, Dock.Top); layout.Children.Add(formatting);
        layout.Children.Add(body); Content = layout;
        model.PropertyChanged += (_, _) => send.IsEnabled = header.IsEnabled = files.IsEnabled = body.IsEnabled = !model.IsBusy;
    }
}
