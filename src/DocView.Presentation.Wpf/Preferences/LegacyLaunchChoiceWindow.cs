using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходные варианты ответа документа, нового документа и отмены без сохранения, печати, объединения и автоматического выбора.</summary>
internal sealed class LegacyLaunchChoiceWindow : Window, IOwnedLookupWindow
{
    private readonly LegacyLaunchChoiceViewModel model;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource<int> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Button previous, next, accept, newDocument;
    private readonly TextBlock status;
    private Task initial = Task.CompletedTask, action = Task.CompletedTask;
    private Task? drain;
    private bool allowClose;
    private int result;
    internal LegacyLaunchChoiceWindow(LegacyLaunchChoiceViewModel model, byte personSearchMode = 0, Action<SimilarDocumentMode>? changeMode = null)
    {
        this.model = model; LegacyParityVisuals.Dialog(this); Title = "Выбор документа"; Width = 640; Height = 440; MinWidth = 500; MinHeight = 300; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Launch.Choice.Window"); DesktopLanguagePresentation.Mark(this, TitleProperty);
        var root = new DockPanel { Margin = new Thickness(10) }; Content = root;
        if (personSearchMode > 0 && changeMode is not null)
        {
            var modes = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(modes, Dock.Top); root.Children.Add(modes);
            foreach (var (caption, mode) in new[] { ("По лицам и дате", SimilarDocumentMode.PersonsAndDate), ("По дате", SimilarDocumentMode.Date), ("По типу", SimilarDocumentMode.TypeDefault) })
            {
                if (personSearchMode == 1 && mode == SimilarDocumentMode.Date) continue;
                var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, Margin = new Thickness(3), MinWidth = 100 }); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
                AutomationProperties.SetAutomationId(button, "Launch.Choice.Mode." + mode); modes.Children.Add(button);
                button.Click += (_, _) => { if (!model.IsBusy) { changeMode(mode); action = model.LoadAsync(0, lifetime.Token); } };
                model.PropertyChanged += (_, _) => button.IsEnabled = !model.IsBusy;
            }
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
        Button Button(string caption, string id)
        { var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 85, Margin = new Thickness(3) }); AutomationProperties.SetAutomationId(button, "Launch.Choice." + id); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty); buttons.Children.Add(button); return button; }
        previous = Button("Назад", "Previous"); next = Button("Далее", "Next"); newDocument = Button("Новый", "New"); accept = Button("Выбрать", "Accept"); var cancel = Button("Отмена", "Cancel"); cancel.IsCancel = true; accept.IsDefault = true;
        newDocument.Visibility = model.AllowNew ? Visibility.Visible : Visibility.Collapsed;
        status = new TextBlock { TextWrapping = TextWrapping.Wrap }; AutomationProperties.SetAutomationId(status, "Launch.Choice.Status"); DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var grid = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, CanUserSortColumns = false, SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true, EnableColumnVirtualization = true };
        DocumentRowSelection60.Apply(grid);
        AutomationProperties.SetAutomationId(grid, "Launch.Choice.Documents"); TypeSelectionWindow.Virtualize(grid); grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Items)) { Source = model });
        foreach (var (caption, name) in new[] { ("Код", nameof(LegacyLaunchCandidate.DocumentId)), ("Название", nameof(LegacyLaunchCandidate.Name)), ("Тип", nameof(LegacyLaunchCandidate.TypeName)), ("Номер", nameof(LegacyLaunchCandidate.Number)), ("Дата", nameof(LegacyLaunchCandidate.Date)) })
        { var column = new DataGridTextColumn { Header = caption, Binding = new Binding(name), Width = new DataGridLength(1, DataGridLengthUnitType.Star) }; DesktopLanguagePresentation.Mark(column, DataGridColumn.HeaderProperty); grid.Columns.Add(column); }
        grid.SelectionChanged += (_, _) => model.Select((grid.SelectedItem as LegacyLaunchCandidate)?.DocumentId); root.Children.Add(grid);
        cancel.Click += (_, _) => Close(); newDocument.Click += (_, _) => { if (!model.IsBusy) { result = -2; Close(); } };
        previous.Click += (_, _) => action = model.LoadAsync(Math.Max(0, model.Offset - 100), lifetime.Token); next.Click += (_, _) => action = model.LoadAsync(checked(model.Offset + 100), lifetime.Token);
        accept.Click += (_, _) => action = AcceptAsync();
        model.PropertyChanged += Changed; Loaded += (_, _) => { if (drain is null) initial = model.LoadAsync(0, lifetime.Token); };
        Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    internal Task<int> ChooseAsync() { Show(); return completion.Task; }
    private async Task AcceptAsync() { if (await model.AcceptAsync(lifetime.Token) is { } id) { result = id; Close(); } }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    { previous.IsEnabled = !model.IsBusy && model.Offset > 0; next.IsEnabled = !model.IsBusy && model.HasMore; accept.IsEnabled = model.CanAccept; newDocument.IsEnabled = !model.IsBusy; DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, model.Status); }
    public Task CloseOwnedAsync() => drain ??= DrainAsync();
    private async Task DrainAsync()
    { await Task.Yield(); lifetime.Cancel(); await model.DisposeAsync(); await Task.WhenAll(initial, action); model.PropertyChanged -= Changed; lifetime.Dispose(); allowClose = true; Close(); }
    protected override async void OnClosing(CancelEventArgs args) { base.OnClosing(args); if (allowClose) return; args.Cancel = true; await CloseOwnedAsync(); }
}
