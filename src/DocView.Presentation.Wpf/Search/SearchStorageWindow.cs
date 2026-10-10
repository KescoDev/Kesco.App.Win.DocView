using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source ХранилищеSearchForm: current name, Choose, include descendants, inherited footer (346×143 client).</summary>
/// <remarks>Owns the field controller and optional source tree chooser. Name lookup is read-only; only the chooser
/// edits the detached ID. Close drains both lifetimes before the parent search may complete its XML session.</remarks>
internal sealed class SearchStorageWindow : Window, IOwnedLookupWindow
{
    private readonly SearchStorageEditorViewModel controller;
    private readonly TextBox name = new() { IsReadOnly = true };
    private readonly CheckBox subnodes = DialogCaptions.Static(new CheckBox(){ Content = "Включая вложенные" }, ContentControl.ContentProperty);
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    private StoragePickerWindow? child;
    private Task childTask = Task.CompletedTask;
    private bool closing, allowClose;
    internal SearchStorageWindow(SearchEditorOption option, CatalogBrowser browser)
    {
        controller = new(option, browser); Title = "Хранилище"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty);         SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Storage.Window");
        var panel = new Canvas { Width = 346, Height = 143, Background = SystemColors.ControlBrush }; Content = panel;
        void Put(FrameworkElement item, int x, int y, int w, int h, string id)
        { item.Width = w; item.Height = h; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); panel.Children.Add(item); }
        Put(name, 16, 16, 208, 20, "Found.Storage.Name");
        AutomationProperties.SetName(name, "Хранилище");
        var choose = DialogCaptions.Static(new Button { Content = "Выбрать" }, ContentControl.ContentProperty); Put(choose, 232, 16, 75, 23, "Found.Storage.Choose");
        Put(subnodes, 16, 48, 136, 24, "Found.Storage.Subnodes");
        CompletedDialogVisuals.BoundedText(status, 28); Put(status, 16, 76, 314, 28, "Found.Storage.Status");
        var ok = new Button { Content = "OK", IsDefault = true }; Put(ok, 186, 111, 75, 23, "Found.Storage.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 266, 111, 75, 23, "Found.Storage.Cancel");
        subnodes.Checked += (_, _) => controller.Draft.Subnodes = true;
        subnodes.Unchecked += (_, _) => controller.Draft.Subnodes = false;
        choose.Click += (_, _) =>
        {
            if (closing || child is not null) return;
            child = new(new StoragePickerViewModel(browser), controller.Draft.Id) { Owner = this };
            IsEnabled = false; childTask = ChooseAsync();
        };
        ok.Click += (_, _) => { result = controller.Draft.Attributes(); Close(); };
        cancel.Click += (_, _) => Close(); controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { if (!closing) await controller.LoadNameAsync(); };
        Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    private async Task ChooseAsync()
    {
        try { var entry = await child!.ChooseAsync(); if (!closing && entry is not null) controller.Choose(entry); }
        finally { child = null; if (!closing) IsEnabled = true; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update() { if (closing) return; name.Text = controller.Caption; subnodes.IsChecked = controller.Draft.Subnodes; status.Text = controller.Status; }
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; controller.PropertyChanged -= Changed;
        if (child is { } owned) await owned.CloseOwnedAsync(); await childTask;
        await controller.DisposeAsync(); await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
