using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Независимое окно просмотра копии источника с виртуализированными метаданными страниц и отложенной отрисовкой текущей страницы.</summary>
/// <remarks>Owned by the standalone root, never the original editor. The copy host awaits visible
/// first-page readiness before transferring the sealed lease. Close joins render work/lease disposal
/// before actual Closed; a refused cleanup retains the window for explicit retry.</remarks>
internal sealed class DocumentDetachedCopyWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentDetachedCopyViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Image image = new() { Stretch = System.Windows.Media.Stretch.Uniform };
    private readonly TextBlock status = new() { Margin = new Thickness(8) };
    private readonly ListBox pages;
    private Task? shutdown;
    private bool closing, allowClose, changing;
    private DocView.Imaging.Contracts.PageFrame? displayed;

    internal DocumentDetachedCopyWindow(DocumentDetachedCopyViewModel model, ILoggerFactory logging)
    {
        this.model = model; logger = logging.CreateLogger<DocumentDetachedCopyWindow>(); DataContext = model;
        LegacyParityVisuals.Dialog(this);
        Title = "Копия документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 1100; Height = 780; MinWidth = 650; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Copy.Window");
        var root = new DockPanel(); Content = root; DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); AutomationProperties.SetAutomationId(status, "Save.Copy.Status");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
        DockPanel.SetDock(actions, Dock.Top); root.Children.Add(actions);
        var close = LegacyParityVisuals.ActionButton(new Button { Content = "Закрыть", MinWidth = 90, Padding = new Thickness(8, 4, 8, 4) });
        AutomationProperties.SetAutomationId(close, "Save.Copy.Close"); close.Click += (_, _) => Close(); actions.Children.Add(close);
        var body = new Grid(); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new() { Width = new GridLength(3, GridUnitType.Star) }); root.Children.Add(body);
        pages = new ListBox { ItemsSource = Enumerable.Range(1, model.PageCount), Margin = new Thickness(8) };
        VirtualizingPanel.SetIsVirtualizing(pages, true); VirtualizingPanel.SetVirtualizationMode(pages, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(pages, true); AutomationProperties.SetAutomationId(pages, "Save.Copy.Pages"); body.Children.Add(pages);
        var viewport = new ScrollViewer { Content = image, Margin = new Thickness(8), Background = InterfaceBrushes.AliceBlue };
        Grid.SetColumn(viewport, 1); body.Children.Add(viewport); AutomationProperties.SetAutomationId(image, "Save.Copy.Image");
        pages.SelectionChanged += async (_, _) => { if (!changing && pages.SelectedItem is int page) await model.SelectCommand.ExecuteAsync(page); };
        model.PropertyChanged += Changed;
        Closed += (_, _) => closed.TrySetResult();
    }
    /// <summary>Показывает фактическое окно и ожидает подлинную отрисовку средствами формата до подтверждения владения.</summary>
    internal async Task ShowReadyAsync()
    {
        Show(); await model.LoadCommand.ExecuteAsync();
        if (!IsVisible || !model.IsReady) throw new InvalidOperationException("Independent copy did not become ready.");
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (!ReferenceEquals(displayed, model.Frame))
        { displayed = model.Frame; image.Source = displayed is null ? null : EditorFrameImage.Create(displayed); }
        changing = true;
        try { pages.IsEnabled = !model.IsBusy; pages.SelectedItem = model.PageNumber > 0 ? model.PageNumber : null; }
        finally { changing = false; }
    }
    /// <inheritdoc />
    public async Task CloseOwnedAsync()
    {
        Dispatcher.VerifyAccess(); if (closed.Task.IsCompleted) return;
        if (!closing) Close(); if (shutdown is not null) await shutdown;
        if (!allowClose) throw new InvalidOperationException("Copy close was refused."); await closed.Task;
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; shutdown = DrainAsync(); await shutdown;
    }
    private async Task DrainAsync()
    {
        try
        {
            await model.DisposeAsync(); model.PropertyChanged -= Changed; displayed = null; image.Source = null;
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), error, "Independent copy close failed with {ExceptionType}", error.GetType().Name); } catch { }
            status.SetCurrentValue(TextBlock.TextProperty, "Не удалось закрыть копию. Повторите закрытие.");
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
