using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Legacy-shaped passive from/to/subject/body composer with attachment list and explicit receipt check.</summary>
public sealed class MailComposeWindow : OwnedFeatureWindow
{
    /// <summary>Creates a modeless view for its exclusive compose model; optional release drains the workflow owner.</summary>
    public MailComposeWindow(MailComposeViewModel model, Func<ValueTask>? release = null)
        : base(model, "Отправить документы по электронной почте", "B15.Compose", release)
    {
        var layout = new DockPanel { Margin = new Thickness(8) }; var header = new StackPanel();
        var sender = new ComboBox { ItemsSource = model.Senders, DisplayMemberPath = nameof(MailRecipient.Address), Margin = new Thickness(4) };
        AutomationProperties.SetAutomationId(sender, "B15.From"); sender.SetBinding(ComboBox.SelectedItemProperty, new Binding(nameof(model.Sender)) { Mode = BindingMode.TwoWay });
        header.Children.Add(FeatureUi.Row("От:", sender));
        header.Children.Add(FeatureUi.Row("Кому:", FeatureUi.Input(nameof(model.To), "B15.To")));
        header.Children.Add(FeatureUi.Row("Тема:", FeatureUi.Input(nameof(model.Subject), "B15.Subject")));
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        var commands = new WrapPanel();
        commands.Children.Add(FeatureUi.Button("Отправить", "B15.Send", model.SendAsync));
        commands.Children.Add(FeatureUi.Button("Проверить исход", "B15.Reconcile", model.ReconcileAsync));
        commands.Children.Add(FeatureUi.Button("Отмена", "B15.Cancel", () => { model.Cancel(); return Task.CompletedTask; }));
        commands.Children.Add(FeatureUi.Button("Закрыть", "B15.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Bottom); layout.Children.Add(commands);
        var status = FeatureUi.Status("B15.Status"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var files = FeatureUi.Grid("B15.Attachments", ("Вложение", "Name.RawDisplayName"), ("Формат", "Name.OriginalExtension"));
        files.Height = 140; files.SelectionMode = DataGridSelectionMode.Extended; files.ItemsSource = model.Attachments.Items.ToArray();
        foreach (var item in model.Attachments.Items.Where(x => x.IsSelected)) files.SelectedItems.Add(item);
        files.SelectionChanged += (_, _) => model.SelectAttachments(files.SelectedItems.Cast<OutputSelectionItem>().Select(x => x.CapturedFacts.ItemId));
        DockPanel.SetDock(files, Dock.Bottom); layout.Children.Add(files);
        var body = FeatureUi.Input(nameof(model.HtmlBody), "B15.Body", multiline: true); layout.Children.Add(body); Content = layout;
        model.PropertyChanged += (_, _) => header.IsEnabled = files.IsEnabled = body.IsEnabled = !model.IsBusy;
    }
}
