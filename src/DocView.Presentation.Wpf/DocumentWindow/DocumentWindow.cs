using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное отдельное представление документа, заменяющее область содержимого SubFormDialog той же повторно используемой поверхностью C#.</summary>
/// <remarks>Owner deduplicates by exact context/ID and closes all children before the shared registry.
/// Each child owns a fresh portable controller/viewport and an optional local file observer; database services and
/// renderer registry are borrowed. Main's notification queue serializes external refresh, no additional timer.
/// Closing cancels/drains loaded work, browser, thumbnails and lease before actual HWND closure. Source InfoGrid
/// remains hidden by default and is created lazily for left/bottom placements; stage GUI acceptance is still pending.</remarks>
internal sealed partial class DocumentWindow : Window
{
    private readonly DocumentWindowViewModel controller;
    private readonly DocumentContentSurface surface;
    private readonly TextBlock caption = new() { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap };
    private readonly SelectedImageFileObserver? files;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ILogger logger;
    private readonly Grid body = new();
    private MessagePane? messagePane;
    private GridSplitter? messageSplitter;
    private Task initial = Task.CompletedTask;
    private readonly TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Exception? shutdownFailure;
    private bool closing, allowClose;
    internal DocumentSessionKey SessionKey => new(controller.Context, controller.DocumentId);
    internal DocumentContentSurface OverlaySurface => surface;
    /// <summary>Основной владелец предоставляет сведения пользователя только для отображения без нового чтения справочника и выдачи прав.</summary>
    internal void SetMessageDisplayActor(int? actorId) => controller.SetMessageDisplayActor(actorId);
    internal DocumentWindow(DocumentWindowViewModel controller, ElectronicFormNavigationService? forms, WebFormConfiguration? configuration,
        ILogger logger, SelectedImageFileObserver? files = null,
        Func<PreviewViewModel, Window, DocumentSignaturePanelViewModel>? signaturePanelFactory = null,
        Func<DocumentReadContext, int, Window, DocumentPropertiesWindow>? propertiesFactory = null,
        Func<ElectronicFormEntryRequest, Window, ElectronicFormWorkflowWindow>? formsFactory = null,
        Action<int>? publish = null, Func<PreviewViewModel, Window, DocumentEditorEntryViewModel>? editingEntryFactory = null,
        Func<PreviewViewModel, Window, DocumentContentSurface, DocumentStampEntryViewModel>? stampEntryFactory = null,
        Func<DocumentReadContext, int, Window, CancellationToken, Task<MessageSendWindow>>? messageFactory = null)
    {
        this.controller = controller; this.logger = logger; this.files = files;
        Title = $"Документ {controller.DocumentId}"; Width = 1000; Height = 700; MinWidth = 600; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Document.Window"); AutomationProperties.SetAutomationId(caption, "Document.Caption");
        var root = new DockPanel(); var toolbar = new WrapPanel { Orientation = Orientation.Horizontal };
        actionToolbar61 = toolbar;
        var refresh = new Button { Content = "Обновить (F5)", Margin = new Thickness(3) }; AutomationProperties.SetAutomationId(refresh, "Document.Refresh");
        CommandIcons.Toolbar(refresh, "Document.Refresh", "Обновить (F5)");
        refresh.Click += async (_, _) => { if (!closing && !actionHeld) await RefreshAsync(actionLifetime.Token); }; toolbar.Children.Add(refresh); DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);
        var placement = messagePlacement = new ComboBox { Width = 170, Margin = new Thickness(3), ItemsSource = new[] { "Сообщения скрыты", "Сообщения слева", "Сообщения снизу" }, SelectedIndex = 0 };
        AutomationProperties.SetAutomationId(placement, "Document.MessagePlacement"); toolbar.Children.Add(placement);
        placement.SelectionChanged += async (_, _) => { await ChangeMessagePlacementAsync(placement.SelectedIndex); };
        ConfigureActions(toolbar, propertiesFactory, formsFactory, publish, messageFactory);
        DockPanel.SetDock(caption, Dock.Top); root.Children.Add(caption);
        surface = new(controller.Preview, logger, forms, configuration?.AllowedOrigins, configuration?.Fallback,
            signaturePanel: signaturePanelFactory?.Invoke(controller.Preview, this), editingEntry: editingEntryFactory?.Invoke(controller.Preview, this),
            stampEntryFactory: stampEntryFactory is null ? null : view => stampEntryFactory(controller.Preview, this, view), hostCommands: true);
        toolbar.Children.Add(surface.HostCommandBand!); body.Children.Add(surface); root.Children.Add(body); Content = root;
        BuildMenu61(root);
        controller.PropertyChanged += Changed; controller.Preview.PropertyChanged += Changed;
        Loaded += async (_, _) => { if (!closing) { initial = InitializeWithPreferencesAsync(); loaded.TrySetResult(); await initial; } };
        PreviewKeyDown += async (_, args) =>
        {
            if (closing) return;
            if (await surface.TryHandlePageNavigationAsync(args)) return;
            if (!args.Handled && !args.IsRepeat && args.Key == Key.F5 && !closing && !actionHeld) { args.Handled = true; await RefreshAsync(actionLifetime.Token); }
        };
        Closing += OnClosing;
        SourceInitialized += (_, _) => AttachCloseTrace();
        Closed += (_, _) =>
        {
            TraceClose("Closed"); if (closeTraceSource?.IsDisposed == false) closeTraceSource.RemoveHook(ObserveCloseMessage);
            if (shutdownFailure is { } failure) completion.TrySetException(failure);
            else completion.TrySetResult();
        };
        Update();
    }
    internal Task RefreshAsync(CancellationToken token)
    {
        if (closing) return Task.CompletedTask;
        menuPorts61?.Refresh?.Invoke(); return controller.RefreshAsync(token);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) { if (!closing) { Update(); UpdateActions(); } }
    private void Update()
    {
        caption.Text = controller.Status.Length > 0 ? controller.Status : controller.Details?.Title ?? "Загрузка документа…";
        files?.Select(controller.Preview.ContentContext, controller.Preview.SelectedImage);
        UpdateMessages();
    }
    /// <summary>Создаёт визуальные элементы InfoGrid при первом явном показе; меняет координаты сетки без отключения системного браузера.</summary>
    private void UpdateMessages()
    {
        if (messagePane is null && controller.Messages is { } messages) messagePane = new(messages, async action =>
        { try { if (!closing) await action(); } catch (Exception error) { logger.LogWarning("Document message action failed: {ExceptionType}", error.GetType().Name); } });
        int position = controller.MessagePosition;
        if ((int?)body.Tag == position) return; body.Tag = position;
        // HwndHost владеет одним собственным подключением всё время жизни. Удаление поверхности содержимого
        // уничтожило бы HWND и прервало браузер даже при безвредной перестановке InfoGrid.
        if (messagePane is not null) body.Children.Remove(messagePane);
        if (messageSplitter is not null) body.Children.Remove(messageSplitter);
        messageSplitter = null;
        body.RowDefinitions.Clear(); body.ColumnDefinitions.Clear(); Grid.SetRow(surface, 0); Grid.SetColumn(surface, 0);
        if (position == 0 || messagePane is null) return;
        Grid.SetRow(messagePane, 0); Grid.SetColumn(messagePane, 0);
        var splitter = new GridSplitter
        {
            Background = InterfaceBrushes.ControlDark,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            ShowsPreview = true
        };
        if (position == 1)
        {
            body.ColumnDefinitions.Add(new() { Width = new GridLength(200), MinWidth = 50 }); body.ColumnDefinitions.Add(new() { Width = new GridLength(5) });
            body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 100 });
            splitter.ResizeDirection = GridResizeDirection.Columns; Grid.SetColumn(splitter, 1); Grid.SetColumn(surface, 2);
        }
        else
        {
            body.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 100 }); body.RowDefinitions.Add(new() { Height = new GridLength(5) });
            body.RowDefinitions.Add(new() { Height = new GridLength(200), MinHeight = 50 });
            splitter.ResizeDirection = GridResizeDirection.Rows; Grid.SetRow(splitter, 1); Grid.SetRow(messagePane, 2);
        }
        AutomationProperties.SetAutomationId(splitter, "Document.MessageSplitter"); messageSplitter = splitter; body.Children.Add(messagePane); body.Children.Add(splitter);
    }
    /// <summary>Ожидает единственное завершение, включая фактическое Closed, до выдачи ошибки собственной очистки.</summary>
    internal async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    private async void OnClosing(object? sender, CancelEventArgs args)
    {
        TraceClose("ClosingEntered", args.Cancel);
        if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false; loaded.TrySetCanceled(); actionLifetime.Cancel();
        placementUpdates.Cancel();
        var failures = new List<Exception>();
        try
        {
            TraceClose("DrainStarted", args.Cancel);
            if (activeAction is { } childAction) try
            {
                if (childAction is IOwnedLookupWindow ownedAction) await ownedAction.CloseOwnedAsync();
                else childAction.Close();
            } catch (Exception error) { failures.Add(error); }
            try { await actionTask; } catch (Exception error) { failures.Add(error); }
            if (menuPorts61?.Dispose is { } disposeMenu) try { await disposeMenu(); } catch (Exception error) { failures.Add(error); }
            if (files is not null) try { await files.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
            try { await surface.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
            TraceClose("SurfaceDrained");
            try { await controller.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
            TraceClose("ControllerDrained");
            try { await placementChanges; } catch (Exception error) { failures.Add(error); }
            try { await placementUpdates.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
            try { messagePane?.Dispose(); } catch (Exception error) { failures.Add(error); }
            try { await initial; } catch (Exception error) { failures.Add(error); }
            actionLifetime.Dispose();
        }
        finally
        {
            controller.PropertyChanged -= Changed; controller.Preview.PropertyChanged -= Changed;
            if (failures.Count > 0)
            { logger.LogWarning("Document window cleanup failed in {Count} owned operations", failures.Count); shutdownFailure = new AggregateException(failures); }
            allowClose = true;
            TraceClose("FinalCloseQueued");
            // Каждое ожидание очистки может завершиться синхронно. Ставим окончательный Close библиотеки
            // в очередь, чтобы начальный отменяемый Closing вернулся до проверки повторного входа WPF.
            try { await Dispatcher.InvokeAsync(Close); }
            catch (Exception error)
            {
                logger.LogWarning("Document window final close failed: {ExceptionType}", error.GetType().Name);
                completion.TrySetException(shutdownFailure is null ? error : new AggregateException(shutdownFailure, error));
            }
        }
    }
}

