using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Owned shared-folder properties or confirmed scoped membership command; never edits the owner's root or archive content.</summary>
/// <remarks>Properties recheck effective access. Detached ID input and confirmation precede one controller write.
/// View owns/drains all actions and the controller on close; confirmed transitions are registered by Core, not this View.</remarks>
internal sealed class SharedFolderMembershipWindow : Window, IOwnedLookupWindow
{
    private readonly SharedFolderCommandsController controller;
    private readonly SharedFolderMembershipViewModel model;
    private readonly bool? present;
    private readonly TextBlock details = new() { TextWrapping = TextWrapping.Wrap }, status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox ids = new() { MaxLength = 1100, Margin = new Thickness(0, 8, 0, 8) };
    private readonly Button apply;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task active = Task.CompletedTask; private bool closing, allowClose;
    internal SharedFolderMembershipWindow(SharedFolderCommandsController controller, string caption, ILogger logger, bool? present = null, IReadOnlyList<int>? documentIds = null)
    {
        model = new(controller, present, documentIds, ConfirmRemovalAsync, logger); DataContext = model;
        this.controller = controller; this.present = present; Title = present is null ? $"Свойства общей папки «{caption}»" : $"Расположения в общей папке «{caption}»"; Width = 550; Height = 290; MinWidth = 450; MinHeight = 240; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, present is null ? "SharedProperties.Window" : "SharedMembership.Window"); var body = new DockPanel { Margin = new Thickness(14) }; Content = body;
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(buttons, Dock.Bottom); body.Children.Add(buttons);
        apply = new() { Content = present == true ? "Добавить в папку" : "Удалить из папки", Command = model.ApplyCommand, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(apply, "SharedMembership.Apply"); apply.Visibility = present is null ? Visibility.Collapsed : Visibility.Visible; buttons.Children.Add(apply);
        var refresh = new Button { Content = "Обновить", Command = model.RefreshCommand, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(refresh, "SharedMembership.Refresh"); buttons.Children.Add(refresh); buttons.Children.Add(Button("Закрыть", "SharedMembership.Close", () => { Close(); return Task.CompletedTask; }));
        var content = new StackPanel(); body.Children.Add(content); AutomationProperties.SetAutomationId(details, "SharedProperties.Details"); content.Children.Add(details);
        if (present is not null)
        {
            content.Children.Add(new TextBlock { Text = present == true ? "Коды документов (до 100, через ;):" : "Удаляются только расположения этой общей папки. Архивные документы сохраняются.", TextWrapping = TextWrapping.Wrap });
            ids.SetBinding(TextBox.TextProperty, new Binding(nameof(model.Input)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            ids.SetBinding(IsEnabledProperty, new Binding(nameof(model.IsInputEnabled))); ids.IsReadOnly = present == false; AutomationProperties.SetAutomationId(ids, "SharedMembership.Ids"); content.Children.Add(ids);
        }
        details.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Details))); status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status)));
        AutomationProperties.SetAutomationId(status, "SharedMembership.Status"); content.Children.Add(status); Loaded += async (_, _) => await model.RefreshCommand.ExecuteAsync(); Closed += (_, _) => completion.TrySetResult();
    }
    internal Task ShowAsync() { Show(); return completion.Task; }
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    private Button Button(string text, string id, Func<Task> action) { var button = new Button { Content = text, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4, 0, 0, 0) }; AutomationProperties.SetAutomationId(button, id); button.Click += async (_, _) => { if (!closing && !controller.IsBusy) { active = RunAsync(action); await active; } }; return button; }
    private async Task<bool> ConfirmRemovalAsync()
    {
        var confirmation = new SearchDecisionWindow("Удалить выбранные расположения общей папки? Архив и другие папки сохранятся.") { Owner = this, Title = "Общая папка" };
        AutomationProperties.SetAutomationId(confirmation, "SharedMembership.ConfirmRemove"); return await confirmation.AskAsync();
    }
    private Task RunAsync(Func<Task> action) => action();
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true; if (closing) return; closing = true; IsEnabled = false; controller.CancelCurrent();
        try { foreach (var child in OwnedWindows.Cast<Window>().ToArray()) { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); } await active; await model.DisposeAsync(); }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
}
