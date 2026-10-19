using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный выбор области с единственным выбором, признаком вложенных папок и явными просмотром и применением.</summary>
/// <remarks>Replaces PropertiesFolderRuleApplyDialog. IDs, not captions, determine scope and destination.
/// Virtualized path list retains source hierarchy labels without eagerly realizing a complete visual tree.
/// The ViewModel checks known conflicts, distinguishes exact history from server acknowledgement and owns completion.</remarks>
internal sealed class FolderRuleApplyWindow : Window, IOwnedLookupWindow
{
    private readonly FolderRulesViewModel controller;
    private readonly ListBox sources = new();
    private readonly CheckBox nested = DialogCaptions.Static(new CheckBox(){ Content = "Применять во вложенных папках", Margin = new Thickness(0, 8, 0, 6) }, ContentControl.ContentProperty);
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button preview, apply;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task active = Task.CompletedTask;
    private bool closing, allowClose;
    internal FolderRuleApplyWindow(FolderRulesViewModel controller)
    {
        this.controller = controller; Title = $"Применение правила «{controller.Applying!.Definition.Name}»";
        Width = 380; Height = 479; MinWidth = 320; MinHeight = 390; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "FolderRule.Apply.Window");
        var panel = new DockPanel { Margin = new Thickness(12) }; Content = panel;
        var caption = DialogCaptions.Static(new TextBlock { Text = "Выберите исходную папку:", Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty); DockPanel.SetDock(caption, Dock.Top); panel.Children.Add(caption);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer); footer.Children.Add(nested); footer.Children.Add(status);
        AutomationProperties.SetAutomationId(nested, "FolderRule.Apply.Nested"); CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "FolderRule.Apply.Status");
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) }; footer.Children.Add(actions);
        preview = Button("Предварительный просмотр", "FolderRule.Apply.Preview", async () =>
        { if (sources.SelectedItem is FolderDestination source) await controller.PreviewAsync(source.Key, nested.IsChecked == true); });
        apply = Button("Применить", "FolderRule.Apply.Confirm", async () =>
        { if (sources.SelectedItem is FolderDestination source) { long version = controller.AppliedVersion; await controller.ApplyAsync(source.Key, nested.IsChecked == true); if (!closing && controller.AppliedVersion > version) Close(); } });
        actions.Children.Add(preview); actions.Children.Add(apply); actions.Children.Add(Button("Отмена", "FolderRule.Apply.Cancel", () => { Close(); return Task.CompletedTask; }));
        sources.ItemsSource = controller.Sources; sources.DisplayMemberPath = nameof(FolderDestination.Caption); sources.SelectionMode = SelectionMode.Single;
        AutomationProperties.SetAutomationId(sources, "FolderRule.Apply.Sources");
        var style = new Style(typeof(ListBoxItem)); style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding("Key.FolderId") { StringFormat = "FolderRule.Scope.{0}", TargetNullValue = "FolderRule.Scope.Root" })); CompletedDialogVisuals.FullCaption(style, nameof(FolderDestination.Caption)); sources.ItemContainerStyle = style;
        style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(FolderDestination.Caption))));
        VirtualizingPanel.SetIsVirtualizing(sources, true); VirtualizingPanel.SetVirtualizationMode(sources, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(sources, new VirtualizationCacheLength(0)); ScrollViewer.SetCanContentScroll(sources, true); panel.Children.Add(sources);
        sources.SelectionChanged += (_, _) => { controller.InvalidatePreview(); Render(); };
        nested.Checked += (_, _) => { controller.InvalidatePreview(); Render(); }; nested.Unchecked += (_, _) => { controller.InvalidatePreview(); Render(); };
        controller.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult(); Render();
    }
    internal Task ShowAsync() { Show(); return completion.Task; }
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    private Button Button(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(5, 2, 5, 2), MinHeight = 23, Margin = new Thickness(4, 0, 0, 3) }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty); AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => { if (!closing && !controller.IsBusy) { active = action(); await active; } }; return button;
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Render();
    private void Render()
    {
        bool idle = !closing && !controller.IsBusy; sources.IsEnabled = nested.IsEnabled = idle;
        preview.IsEnabled = idle && sources.SelectedItem is FolderDestination;
        apply.IsEnabled = idle && sources.SelectedItem is FolderDestination source && controller.CanApply(source.Key, nested.IsChecked == true);
        status.Text = controller.IsBusy ? "Выполняется операция…" : controller.Status;
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; controller.CancelCurrent();
        try { await active; controller.CancelApply(); controller.PropertyChanged -= Changed; }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
}
