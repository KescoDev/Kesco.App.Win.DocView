using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source-shaped rule editor: name, incoming/outgoing choice, nine conditions, explanation and Save/Cancel.</summary>
/// <remarks>Owns a detached portable draft, lazy catalog/document chooser children and observed command tasks.
/// No SQL or matching belongs here. Cancel never saves, and write failure leaves the editor available for review.</remarks>
internal sealed class FolderRuleEditorWindow : Window, IOwnedLookupWindow
{
    private readonly FolderRulesController controller;
    private readonly FolderRuleEditDraft draft;
    private readonly Func<LookupKind, string, LookupController> lookup;
    private readonly Func<Window, string, CancellationToken, Task<DocumentDetails?>> chooseDocument;
    private readonly StackPanel conditions = new();
    private readonly StackPanel heading = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button save;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task active = Task.CompletedTask;
    private bool choosing, closing, allowClose;

    internal FolderRuleEditorWindow(FolderRulesController controller, FolderRuleEditDraft draft,
        Func<LookupKind, string, LookupController> lookup, Func<Window, string, CancellationToken, Task<DocumentDetails?>> chooseDocument)
    {
        this.controller = controller; this.draft = draft; this.lookup = lookup; this.chooseDocument = chooseDocument;
        Title = draft.Original is null ? "Создание правила папки" : "Изменение правила папки";
        Width = 740; Height = 560; MinWidth = 630; MinHeight = 460; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "FolderRule.Editor");
        var panel = new DockPanel { Margin = new Thickness(12) }; Content = panel;
        var top = heading; DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        top.Children.Add(new TextBlock { Text = "Название правила:" });
        var name = new TextBox { Text = draft.Name, MaxLength = 300, Margin = new Thickness(0, 4, 0, 8) };
        AutomationProperties.SetAutomationId(name, "FolderRule.Name"); name.TextChanged += (_, _) => draft.Name = name.Text; top.Children.Add(name);
        var modes = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; top.Children.Add(modes);
        foreach (var (caption, mode) in new[] { ("При получении сообщения", FolderRuleMode.Received), ("При отправке сообщения", FolderRuleMode.Sent) })
        {
            var radio = new RadioButton { Content = caption, GroupName = "Direction", IsChecked = draft.Mode == mode, Margin = new Thickness(0, 0, 18, 0) };
            AutomationProperties.SetAutomationId(radio, "FolderRule.Mode." + mode);
            radio.Checked += (_, _) => { if (!closing && !controller.IsBusy && !choosing) { try { draft.SetMode(mode); BuildConditions(); } catch (ArgumentException error) { status.Text = error.Message; } } };
            modes.Children.Add(radio);
        }
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        footer.Children.Add(new TextBlock { Text = $"Совпадающие документы помещаются в «{controller.Caption}». Сохранение не применяет правило к текущим документам.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6) });
        AutomationProperties.SetAutomationId(status, "FolderRule.Editor.Status"); footer.Children.Add(status);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) }; footer.Children.Add(buttons);
        save = Button("Сохранить", "FolderRule.Save", async () =>
        { long version = controller.SavedVersion; await controller.SaveAsync(draft); if (!closing && controller.SavedVersion > version) Close(); });
        buttons.Children.Add(save); buttons.Children.Add(Button("Отмена", "FolderRule.Cancel", () => { Close(); return Task.CompletedTask; }));
        panel.Children.Add(new ScrollViewer { Content = conditions, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        BuildConditions(); controller.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult(); Render();
    }
    internal Task ShowAsync() { Show(); return completion.Task; }
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    private Button Button(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => { if (!closing && !choosing && !controller.IsBusy) { active = RunAsync(action); await active; } }; return button;
    }
    private async Task RunAsync(Func<Task> action)
    { try { await action(); } catch (OperationCanceledException) { } catch (Exception) { if (!closing) status.Text = "Выбор недоступен. Исходное условие сохранено."; } }

    /// <summary>Creates only nine bounded rows; expensive lookup/preview work begins exclusively on an explicit chooser action.</summary>
    private void BuildConditions()
    {
        conditions.Children.Clear();
        foreach (var row in draft.Conditions)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(290) }); grid.ColumnDefinitions.Add(new()); grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var enabled = new CheckBox { Content = row.Caption, IsChecked = row.Enabled, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(enabled, "FolderRule.Condition." + row.Key);
            enabled.Checked += (_, _) => row.Enabled = true; enabled.Unchecked += (_, _) => row.Enabled = false; grid.Children.Add(enabled);
            var input = new TextBox { Text = row.Value, MaxLength = row.Key == "MessageText" ? 300 : 10, Margin = new Thickness(5, 0, 0, 0) };
            AutomationProperties.SetAutomationId(input, "FolderRule.Value." + row.Key); Grid.SetColumn(input, 1); grid.Children.Add(input);
            input.TextChanged += (_, _) => row.Value = input.Text;
            if (row.Lookup is not null || row.IsDocument)
            {
                var pick = Button("…", "FolderRule.Choose." + row.Key, async () =>
                {
                    choosing = true; Render();
                    try
                    {
                        string? value = row.IsDocument ? (await chooseDocument(this, row.Value, lifetime.Token))?.DocumentId.ToString()
                            : await LookupWindow.PickAsync(this, lookup(row.Lookup!.Value, row.Value));
                        if (!closing && value is not null) { row.Value = value; row.Enabled = true; input.Text = value; enabled.IsChecked = true; }
                    }
                    finally { choosing = false; Render(); }
                });
                Grid.SetColumn(pick, 2); grid.Children.Add(pick);
            }
            conditions.Children.Add(grid);
            if (row.Key == "TypeId")
            {
                var flags = new WrapPanel { Margin = new Thickness(24, 0, 0, 6) };
                foreach (var (caption, flag) in new[] { ("С подтипами", FolderRuleTypeExpansion.Descendants), ("С синонимами", FolderRuleTypeExpansion.Synonyms) })
                {
                    var check = new CheckBox { Content = caption, IsChecked = draft.TypeExpansion.HasFlag(flag), Margin = new Thickness(0, 0, 16, 0) };
                    AutomationProperties.SetAutomationId(check, "FolderRule.Type." + flag);
                    check.Checked += (_, _) => draft.TypeExpansion |= flag; check.Unchecked += (_, _) => draft.TypeExpansion &= ~flag; flags.Children.Add(check);
                }
                conditions.Children.Add(flags);
            }
        }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Render();
    private void Render()
    { save.IsEnabled = !closing && !choosing && !controller.IsBusy && !controller.IsUncertain; heading.IsEnabled = conditions.IsEnabled = !closing && !choosing && !controller.IsBusy; status.Text = controller.Status; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; lifetime.Cancel(); controller.CancelCurrent();
        try
        {
            foreach (var child in OwnedWindows.Cast<Window>().ToArray()) { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); }
            await active; controller.CancelEdit(draft); controller.PropertyChanged -= Changed; lifetime.Dispose();
        }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
}
