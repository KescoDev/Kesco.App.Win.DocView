using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Прежний SaveAsDialog: сохранённые имена над новым именем, затем Save/Cancel, клиентская область 224×237.</summary>
/// <remarks>Names load one bounded page on opening; a context menu exposes further pages without eager catalog
/// materialization. The borrowed FoundSearchViewModel owns CAS/overwrite/reconciliation. Closing cancels and
/// awaits only this View's accepted task; its search-window owner disposes the shared controller afterwards.</remarks>
internal sealed class SearchSaveAsWindow : Window, IOwnedLookupWindow
{
    private readonly FoundSearchViewModel controller;
    private readonly ListBox names;
    private readonly TextBox name;
    private readonly Button apply;
    private readonly TextBlock status;
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task active = Task.CompletedTask;
    private bool accepted, closing, allowClose, busy;
    internal SearchSaveAsWindow(FoundSearchViewModel controller)
    {
        this.controller = controller;
        Title = "Сохранить как запрос ...";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.SaveAs.Window");
        var panel = new Canvas { Width = 224, Height = 237, Background = InterfaceBrushes.Control }; Content = panel;
        void Place(FrameworkElement item, int x, int y, int width, int height, string id)
        { item.Width = width; item.Height = height; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); panel.Children.Add(item); }
        Place(DialogCaptions.Static(new TextBlock { Text = "Сохраненные запросы:" }, TextBlock.TextProperty), 0, 8, 224, 16, "Found.SaveAs.SavedLabel");
        names = new ListBox { DisplayMemberPath = nameof(SavedQuerySummary.Name) }; TypeSelectionWindow.Virtualize(names);
        Place(names, 0, 24, 224, 114, "Found.SaveAs.Names");
        var rowStyle = new Style(typeof(ListBoxItem)); rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,
            new Binding(nameof(SavedQuerySummary.Id)) { StringFormat = "Found.SaveAs.Query.{0}" })); CompletedDialogVisuals.FullCaption(rowStyle, nameof(SavedQuerySummary.Name)); names.ItemContainerStyle = rowStyle;
        Place(DialogCaptions.Static(new TextBlock { Text = "Сохраняемый запрос:" }, TextBlock.TextProperty), 0, 140, 224, 16, "Found.SaveAs.NameLabel");
        name = new TextBox { MaxLength = 300, Text = controller.OpenedQuery?.Name ?? "" }; Place(name, 0, 156, 224, 20, "Found.SaveAs.Name");
        DialogCaptions.Name(name, "Сохраняемый запрос");
        status = new TextBlock { Foreground = InterfaceBrushes.Firebrick, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap };
        Place(status, 0, 178, 224, 26, "Found.SaveAs.Status");
        apply = DialogCaptions.Static(new Button { Content = "Сохранить", IsDefault = true }, ContentControl.ContentProperty); Place(apply, 64, 208, 75, 23, "Found.SaveAs.Save");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Place(cancel, 144, 208, 75, 23, "Found.SaveAs.Cancel");
        names.SelectionChanged += (_, _) => { if (!busy && names.SelectedItem is SavedQuerySummary query) name.Text = query.Name; };
        name.TextChanged += (_, _) => { controller.InvalidateSavedConfirmation(); Update(); };
        names.ContextMenu = new ContextMenu { FontFamily = FontFamily, FontSize = FontSize };
        names.ContextMenuOpening += (_, args) =>
        {
            if (busy || closing) { args.Handled = true; return; }
            var menu = names.ContextMenu; menu.Items.Clear();
            void Page(string caption, int offset)
            { var item = new MenuItem { Header = caption }; DesktopLanguagePresentation.Mark(item, MenuItem.HeaderProperty); item.Click += async (_, _) => await RunAsync(() => controller.RefreshSavedAsync(offset)); menu.Items.Add(item); }
            Page("Обновить", controller.SavedOffset);
            if (controller.SavedOffset > 0) Page("Предыдущие запросы", Math.Max(0, controller.SavedOffset - 100));
            if (controller.SavedHasMore) Page("Следующие запросы", checked(controller.SavedOffset + 100));
        };
        apply.Click += async (_, _) => await RunAsync(SaveAsync); cancel.Click += (_, _) => Close();
        controller.PropertyChanged += Changed;
        Loaded += async (_, _) => await RunAsync(() => controller.RefreshSavedAsync());
        Closed += (_, _) => completion.TrySetResult(accepted); Update();
    }
    private async Task SaveAsync()
    {
        if (controller.SavedRequiresReconciliation) { await controller.RefreshSavedAsync(); return; }
        if (controller.CriteriaDocument is not { } document) return;
        long version = controller.SavedWriteVersion;
        await controller.SaveQueryAsync(name.Text, document.Xml, saveAs: true);
        if (closing) return;
        if (controller.CanConfirmSavedChange)
        {
            bool answer = await new SearchDecisionWindow(controller.SavedStatus) { Owner = this }.AskAsync();
            if (closing) return;
            if (answer) await controller.ConfirmSavedChangeAsync(); else controller.InvalidateSavedConfirmation();
        }
        accepted = controller.SavedWriteVersion > version && !controller.SavedRequiresReconciliation;
        if (accepted && !closing) Close();
    }
    /// <summary>Одна принятая задача одновременно; завершение ожидает её без получения владения общим контроллером.</summary>
    private Task RunAsync(Func<Task> action)
    {
        if (closing || busy) return active;
        busy = true; Update(); active = ExecuteAsync(action); return active;
    }
    private async Task ExecuteAsync(Func<Task> action)
    { try { await action(); } finally { busy = false; if (!closing) Update(); } }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        if (closing) return;
        names.ItemsSource = controller.SavedItems; names.IsEnabled = name.IsEnabled = !busy && !controller.IsBusy;
        apply.IsEnabled = !busy && !controller.IsBusy && (controller.SavedRequiresReconciliation || !string.IsNullOrWhiteSpace(name.Text));
        apply.Content = controller.SavedRequiresReconciliation ? "Проверить" : "Сохранить";
        status.Text = controller.SavedStatus; status.ToolTip = controller.SavedStatus;
    }
    /// <summary>Завершается при фактическом закрытии; false означает отсутствие подтверждённого сохранения в этом собственном диалоге.</summary>
    internal Task<bool> SaveAsAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        foreach (var child in OwnedWindows.Cast<Window>().ToArray())
        { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); }
        if (busy && !accepted) controller.Cancel();
        await active; controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
