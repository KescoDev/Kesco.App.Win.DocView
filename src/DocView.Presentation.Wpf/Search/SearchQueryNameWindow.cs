using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный EnterStringDialog переименования сохранённого запроса с клиентской областью 282×95 и контрактом оптимистичной записи.</summary>
/// <remarks>Owns the supplied controller and overwrite warning. Failures preserve input; uncertain outcomes expose
/// an explicit read reconciliation instead of retrying a write. Close cancels/drains both before completion.</remarks>
internal sealed class SearchQueryNameWindow : Window, IOwnedLookupWindow
{
    private readonly FoundSearchViewModel controller;
    private readonly TextBox name;
    private readonly TextBlock label;
    private readonly Button ok;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closing, allowClose;
    /// <summary>Только подтверждённая квитанция переименования задаёт возвращаемый идентификатор запроса.</summary>
    internal int? SavedQueryId { get; private set; }
    internal SearchQueryNameWindow(FoundSearchViewModel controller)
    {
        this.controller = controller; Title = "Имя запроса"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.QueryName.Window");
        var panel = new Canvas { Width = 282, Height = 95, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement control, int x, int y, int width, int height, string id)
        { control.Width = width; control.Height = height; Canvas.SetLeft(control, x); Canvas.SetTop(control, y); AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); }
        label = new() { Text = "Введите имя запроса:", TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap }; Put(label, 8, 4, 264, 26, "Found.QueryName.Status");
        name = new() { Text = controller.OpenedQuery?.Name ?? "", MaxLength = 110000 }; Put(name, 8, 32, 264, 20, "Found.QueryName.Text");
        DialogCaptions.Name(name, "Имя запроса");
        ok = new() { Content = "OK", IsDefault = true }; Put(ok, 120, 64, 75, 23, "Found.QueryName.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 200, 64, 75, 23, "Found.QueryName.Cancel");
        name.TextChanged += (_, _) => controller.InvalidateSavedConfirmation(); ok.Click += async (_, _) => await SaveAsync(); cancel.Click += (_, _) => Close();
        controller.PropertyChanged += Changed; Loaded += (_, _) => { name.Focus(); name.SelectAll(); }; Closed += (_, _) => completion.TrySetResult(); Update();
    }
    private async Task SaveAsync()
    {
        if (closing || controller.IsBusy) return;
        if (controller.SavedRequiresReconciliation) { await controller.RefreshSavedAsync(); SetStatus(controller.SavedStatus); return; }
        long version = controller.SavedWriteVersion;
        await controller.SaveQueryAsync(name.Text, "", renameOnly: true);
        if (!closing && controller.CanConfirmSavedChange)
        {
            IsEnabled = false;
            try { if (await new SearchDecisionWindow(controller.SavedStatus) { Owner = this }.AskAsync() && !closing) await controller.ConfirmSavedChangeAsync(); }
            finally { if (!closing) IsEnabled = true; }
        }
        if (closing) return;
        if (controller.SavedWriteVersion > version && !controller.SavedRequiresReconciliation && controller.OpenedQuery is { } query)
        { SavedQueryId = query.Id; Close(); }
        else SetStatus(controller.SavedStatus);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update() { if (closing) return; name.IsEnabled = !controller.IsBusy; ok.IsEnabled = !controller.IsBusy; ok.Content = controller.SavedRequiresReconciliation ? "Проверить" : "OK"; }
    private void SetStatus(string text) { label.Text = text; label.ToolTip = text; }
    internal Task ShowAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; controller.Cancel(); controller.PropertyChanged -= Changed;
        foreach (var child in OwnedWindows.Cast<Window>().ToArray()) { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); }
        await controller.DisposeAsync(); await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
