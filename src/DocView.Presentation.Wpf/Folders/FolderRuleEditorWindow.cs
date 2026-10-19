using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Редактор правил исходной компоновки: имя, входящие или исходящие, девять условий, объяснение и Save/Cancel.</summary>
/// <remarks>Owns a detached portable draft, lazy catalog/document chooser children and observed command tasks.
/// No SQL or matching belongs here. Cancel never saves, and write failure leaves the editor available for review.</remarks>
internal sealed class FolderRuleEditorWindow : Window, IOwnedLookupWindow
{
    private readonly FolderRulesViewModel controller;
    private readonly FolderRuleEditDraft draft;
    private readonly Func<LookupKind, string, LookupViewModel> lookup;
    private readonly Func<Window, string, CancellationToken, Task<DocumentDetails?>> chooseDocument;
    private readonly StackPanel conditions = new();
    private readonly Grid heading = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button save;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task active = Task.CompletedTask;
    private bool choosing, closing, allowClose;

    internal FolderRuleEditorWindow(FolderRulesViewModel controller, FolderRuleEditDraft draft,
        Func<LookupKind, string, LookupViewModel> lookup, Func<Window, string, CancellationToken, Task<DocumentDetails?>> chooseDocument)
    {
        this.controller = controller; this.draft = draft; this.lookup = lookup; this.chooseDocument = chooseDocument;
        Title = draft.Original is null ? "Создание правила папки" : "Изменение правила папки";
        Width = 640; Height = 550; MinWidth = 630; MinHeight = 460; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "FolderRule.Editor");
        var panel = new Grid { Margin = new Thickness(12) }; Content = panel;
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto })
            panel.RowDefinitions.Add(new() { Height = height });
        // Исходный заголовок по-прежнему владеет именем и направлением, поэтому недоступность Render наследуется.
        // Общие строки выравнивают этот охватывающий визуальный контейнер с соседними условиями и пояснением.
        Grid.SetIsSharedSizeScope(panel, true);
        for (int row = 0; row < 4; row++)
        {
            var definition = new RowDefinition { Height = panel.RowDefinitions[row].Height };
            if (row != 1) definition.SharedSizeGroup = panel.RowDefinitions[row].SharedSizeGroup = "RuleRow" + row;
            heading.RowDefinitions.Add(definition);
        }
        Grid.SetRowSpan(heading, 4); panel.Children.Add(heading);
        var top = new StackPanel(); heading.Children.Add(top);
        top.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Документ помещается в папку, если:", Margin = new Thickness(0, 0, 0, 4) }, TextBlock.TextProperty));
        var nameSection = new StackPanel();
        // Сохраняем исходный логический обход клавиатурой (имя, направление, действия, условия) независимо от визуальных строк.
        Grid.SetRow(nameSection, 3); heading.Children.Insert(0, nameSection);
        nameSection.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Название правила:" }, TextBlock.TextProperty));
        var name = new TextBox { Text = draft.Name, MaxLength = 300, Margin = new Thickness(0, 4, 0, 8) };
        AutomationProperties.SetAutomationId(name, "FolderRule.Name"); name.TextChanged += (_, _) => draft.Name = name.Text; nameSection.Children.Add(name);
        DialogCaptions.Name(name, "Название правила");
        var modes = new StackPanel { Margin = new Thickness(0, 0, 0, 8) }; top.Children.Add(modes);
        foreach (var (caption, mode) in new[] { ("При получении сообщения", FolderRuleMode.Received), ("При отправке сообщения", FolderRuleMode.Sent) })
        {
            var radio = new RadioButton { Content = caption, GroupName = "Direction", IsChecked = draft.Mode == mode, Margin = new Thickness(0, 0, 0, 4) }; DesktopLanguagePresentation.Mark(radio, RadioButton.ContentProperty);
            AutomationProperties.SetAutomationId(radio, "FolderRule.Mode." + mode);
            radio.Checked += (_, _) => { if (!closing && !controller.IsBusy && !choosing) { try { draft.SetMode(mode); BuildConditions(); } catch (ArgumentException error) { status.Text = error.Message; } } };
            modes.Children.Add(radio);
        }
        var footer = new StackPanel(); Grid.SetRow(footer, 2); panel.Children.Add(footer);
        var explanation = new TextBlock { Text = $"Совпадающие документы помещаются в «{controller.Caption}». Сохранение не применяет правило к текущим документам.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6) }; footer.Children.Add(FeatureVisuals.ReadableMessage(explanation));
        CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "FolderRule.Editor.Status"); Grid.SetRow(status, 4); panel.Children.Add(status);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) }; Grid.SetRow(buttons, 5); panel.Children.Add(buttons);
        save = Button("Сохранить", "FolderRule.Save", async () =>
        { long version = controller.SavedVersion; await controller.SaveAsync(draft); if (!closing && controller.SavedVersion > version) Close(); });
        buttons.Children.Add(save); buttons.Children.Add(Button("Отмена", "FolderRule.Cancel", () => { Close(); return Task.CompletedTask; }));
        // Резервируем место у края полосы прокрутки, чтобы элементы выбора с шириной Auto оставались полностью видимыми при минимальной ширине.
        var conditionScroll = new ScrollViewer { Content = conditions, Padding = new Thickness(0, 0, 8, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(conditionScroll, 1); panel.Children.Add(conditionScroll);
        BuildConditions(); controller.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult(); Render();
    }
    internal Task ShowAsync() { Show(); return completion.Task; }
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    private Button Button(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(5, 2, 5, 2), MinWidth = 24, MinHeight = 23, Margin = new Thickness(4, 0, 0, 0) }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty);
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => { if (!closing && !choosing && !controller.IsBusy) { active = RunAsync(action); await active; } }; return button;
    }
    private async Task RunAsync(Func<Task> action)
    { try { await action(); } catch (OperationCanceledException) { } catch (Exception) { if (!closing) status.Text = "Выбор недоступен. Исходное условие сохранено."; } }

    /// <summary>Создаёт только девять ограниченных строк; затратный поиск и просмотр начинаются исключительно явным выбором.</summary>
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
            AutomationProperties.SetLabeledBy(input, enabled);
            AutomationProperties.SetName(input, row.Caption);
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
                AutomationProperties.SetName(pick, "Выбрать: " + row.Caption);
            }
            conditions.Children.Add(grid);
            if (row.Key == "TypeId")
            {
                var flags = new WrapPanel { Margin = new Thickness(24, 0, 0, 6) };
                foreach (var (caption, flag) in new[] { ("С подтипами", FolderRuleTypeExpansion.Descendants), ("С синонимами", FolderRuleTypeExpansion.Synonyms) })
                {
                    var check = new CheckBox { Content = caption, IsChecked = draft.TypeExpansion.HasFlag(flag), Margin = new Thickness(0, 0, 16, 0) }; DesktopLanguagePresentation.Mark(check, CheckBox.ContentProperty);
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
