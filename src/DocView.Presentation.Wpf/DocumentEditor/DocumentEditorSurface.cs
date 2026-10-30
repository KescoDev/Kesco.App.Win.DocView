using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Domain;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Legacy-shaped programmatic WPF page editor, bound to one portable shared-draft view.</summary>
/// <remarks>Owns viewport coordination, visual copies, local interaction models and finite child requests.
/// The window separately owns the editor VM/lease. This View calls observed Core commands only; no
/// persistence/native decoding occurs in event handlers. Prepare means temporary output, never B13 save.</remarks>
internal sealed partial class DocumentEditorSurface : DockPanel, IAsyncDisposable
{
    private readonly DocumentEditorViewModel editor;
    private Func<DocumentEditorViewModel, CancellationToken, Task>? nativeSave;
    internal void ConfigureNativeSave(Func<DocumentEditorViewModel, CancellationToken, Task> save) => nativeSave = save;
    private readonly bool outputCopy;
    private readonly ILogger logger;
    private readonly Func<string, IEditingImportRegistration>? registerImport;
    private readonly Func<DocumentEditorViewModel, EditorAnnotationGroupsViewModel>? createGroups;
    private readonly EditorViewportLoadCoordinator viewport;
    private readonly EditorThumbnailLane thumbnails;
    private readonly EditorPageCanvas page;
    private readonly ScrollViewer scroll;
    private readonly EditorDisplayObserver? display;
    private readonly ColumnDefinition thumbnailColumn = new() { Width = new GridLength(ThumbnailVisuals.InitialWidth) };
    private readonly ColumnDefinition splitterColumn = new() { Width = new GridLength(5) };
    private readonly CancelablePreviewGridSplitter thumbnailSplitter = new() { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, ShowsPreview = true, ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
    private double thumbnailWidth = ThumbnailVisuals.InitialWidth;
    private readonly ToggleButton showThumbnails = new() { IsChecked = true };
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
    private readonly List<AsyncUiCommand> localCommands = [];
    private readonly List<Action> refreshers = [];
    private readonly List<Window> children = [];
    private bool updating, closing, restoring;
    private string error = "";
    private Task? disposal;
    private DispatcherOperation? restoreScroll, releaseScroll;
    private EditorDisplayLayout? scrollLayout;
    private Guid? scrollPage;
    private double requestedScrollX, requestedScrollY;
    private DispatcherOperation? viewportMeasure;
    private long resizeSuppressed;
    private Guid? resizeOrigin;
    private long? resizeRevision;
    private Guid? resizePage;
    private bool measuringViewport;
    private EditingPage? scrollBarPage;
    private EditorDisplayMode? scrollBarMode;
    internal void ResizeStateChanged(bool deferred)
    {
        if (closing) return;
        if (deferred)
        {
            resizeOrigin = ImageResizeGesture.Operation(this); resizeRevision = editor.State?.Graph.Revision; resizePage = editor.ActivePage?.Id;
            resizeSuppressed = 0; viewportMeasure?.Abort(); viewportMeasure = null;
        }
        else
        {
            try { logger.LogDebug("Editor resize released {ParentId}: suppressed {SuppressedCount}, generation {Generation}", resizeOrigin, resizeSuppressed, ImageResizeGesture.Generation(this)); } catch { }
            if (resizeRevision != editor.State?.Graph.Revision || resizePage != editor.ActivePage?.Id) resizeOrigin = null;
            MeasureViewport();
        }
    }

    private readonly Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocView.Domain.DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave;
    private readonly Func<DocumentEditorViewModel, EditorArchiveCopyCapture, EditorCropIntent, CancellationToken, Task>? nativeStampMaintenance;
    internal DocumentEditorSurface(DocumentEditorViewModel editor, ILoggerFactory logging, Func<string, IEditingImportRegistration>? registerImport = null,
        Func<DocumentEditorViewModel, EditorAnnotationGroupsViewModel>? createGroups = null, IPhysicalDisplayReader? physicalDisplay = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativeSaveAs = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativeDownload = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativeMail = null,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativePrint = null,
        Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocView.Domain.DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave = null,
        Func<DocumentEditorViewModel, EditorArchiveCopyCapture, EditorCropIntent, CancellationToken, Task>? nativeStampMaintenance = null,
        bool outputCopy = false)
    {
        this.outputCopy = outputCopy;
        this.nativeSelectionSave = nativeSelectionSave; this.nativeStampMaintenance = nativeStampMaintenance;
        this.editor = editor; this.registerImport = registerImport; this.createGroups = createGroups; logger = logging.CreateLogger<DocumentEditorSurface>(); DataContext = editor; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Editor.Surface");
        page = new(editor, logger); thumbnails = new(editor);
        if (outputCopy) thumbnails.SelectionMode = SelectionMode.Single;
        scroll = new ScrollViewer { Content = page, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = InterfaceBrushes.AliceBlue, BorderBrush = InterfaceBrushes.ControlDark, BorderThickness = new Thickness(1) };
        AutomationProperties.SetAutomationId(scroll, "Editor.PageScroll");
        InitializeWaitPanels();

        // Legacy InitializeComponent: output settings, compact view tools, then 150-DIP lane and page.
        // Editing actions belong to the page/thumbnail context menus, as in the source control.
        if (outputCopy) CreateOutputCopyChrome();
        else
        {
            var output = new WrapPanel { Margin = new Thickness(3), MinHeight = 27 }; SetDock(output, Dock.Top); Children.Add(output);
            AutomationProperties.SetAutomationId(output, "Editor.OutputToolbar");
            output.Children.Add(new TextBlock { Text = "Документ:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 5, 0) });
            Choice(output, "Editor.Format", editor.OutputCommand, () => editor.State?.Graph.Format, new Dictionary<EditingOutputFormat, string> { [EditingOutputFormat.Tiff] = "TIF", [EditingOutputFormat.Pdf] = "PDF" });
            output.Children.Add(new TextBlock { Text = "Страница:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) });
            Choice(output, "Editor.Color", editor.ColorCommand, () => editor.ActivePage?.Color, new Dictionary<EditingColorMode, string> { [EditingColorMode.Preserve] = "Исходный цвет", [EditingColorMode.Color] = "Цветная", [EditingColorMode.Grayscale] = "Оттенки серого", [EditingColorMode.BlackWhite] = "Чёрно-белая" });
            Choice(output, "Editor.AnnotationOutput", editor.AnnotationOutputCommand, () => editor.ActivePage?.AnnotationOutput, new Dictionary<EditingAnnotationOutput, string> { [EditingAnnotationOutput.Keep] = "Сохранить заметки", [EditingAnnotationOutput.Burn] = "Внедрить заметки", [EditingAnnotationOutput.Remove] = "Убрать заметки" });
            Choice(output, "Editor.StampOutput", editor.StampOutputCommand, () => editor.ActivePage?.StampOutput, new Dictionary<EditingStampOutput, string> { [EditingStampOutput.Burn] = "Внедрить штампы", [EditingStampOutput.Remove] = "Убрать штампы" });
            Compact(output, "Применить к…", "Editor.Apply", Local(token => ApplyAsync(false, token), () => editor.CanEdit, finiteAction: false));

            var tools = new WrapPanel { Margin = new Thickness(3, 0, 3, 3), MinHeight = 28 }; SetDock(tools, Dock.Top); Children.Add(tools);
            AutomationProperties.SetAutomationId(tools, "Editor.ViewToolbar");
            Compact(tools, "Отменить", "Editor.Undo", editor.UndoCommand); Compact(tools, "Повторить", "Editor.Redo", editor.RedoCommand);
            var show = showThumbnails;
            show.Content = CommandIcons.Content("Editor.ShowThumbnails", "Миниатюры", true); show.ToolTip = "Миниатюры";
            show.Width = 28; show.Height = 26; show.Margin = new Thickness(2, 0, 4, 0); show.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(show, "Editor.ShowThumbnails"); AutomationProperties.SetName(show, "Миниатюры"); tools.Children.Add(show);
            void ChangeThumbnailVisibility(object sender, RoutedEventArgs args)
            {
                UpdateThumbnailVisibility();
                Demand();
            }
            show.Checked += ChangeThumbnailVisibility; show.Unchecked += ChangeThumbnailVisibility;
            Compact(tools, "Предыдущая", "Editor.Previous", editor.NavigateCommand, EditorPageNavigation.Previous);
            AddPageChoice(tools);
            Compact(tools, "Следующая", "Editor.Next", editor.NavigateCommand, EditorPageNavigation.Next);
            AddScaleChoice(tools);
            Compact(tools, "Увеличить", "Editor.ZoomIn", editor.ZoomInCommand); Compact(tools, "Уменьшить", "Editor.ZoomOut", editor.ZoomOutCommand);
            Compact(tools, "Повернуть влево", "Editor.RotateLeft", editor.RotateCounterclockwiseCommand); Compact(tools, "Повернуть вправо", "Editor.RotateRight", editor.RotateClockwiseCommand);
            if (!outputCopy) { Compact(tools, "Отразить по горизонтали", "Editor.FlipHorizontal", editor.FlipHorizontalCommand); Compact(tools, "Отразить по вертикали", "Editor.FlipVertical", editor.FlipVerticalCommand); }

            if (!outputCopy) AddPageRanges(tools);
            var fragment = new ToggleButton { Content = CommandIcons.Content("Editor.Fragment", "Выделить фрагмент", true), ToolTip = "Выделить фрагмент", Width = 28, Height = 26 };
            AutomationProperties.SetAutomationId(fragment, "Editor.Fragment"); AutomationProperties.SetName(fragment, "Выделить фрагмент"); tools.Children.Add(fragment);
            void FragmentChanged(object sender, RoutedEventArgs args)
            {
                bool enabled = fragment.IsChecked == true;
                if (page.FragmentMode == enabled) return;
                page.FragmentMode = enabled; page.CancelGesture();
            }
            fragment.Checked += FragmentChanged; fragment.Unchecked += FragmentChanged;
            refreshers.Add(() => { fragment.IsChecked = page.FragmentMode; fragment.IsEnabled = editor.CanEdit; });
        }
        var area = new Grid { Margin = new Thickness(3, 0, 3, 0) }; area.ColumnDefinitions.Add(thumbnailColumn); area.ColumnDefinitions.Add(splitterColumn); area.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        area.Children.Add(thumbnails); Grid.SetColumn(thumbnailSplitter, 1); area.Children.Add(thumbnailSplitter); Grid.SetColumn(scroll, 2); area.Children.Add(scroll);
        var footer = new DockPanel { LastChildFill = true, MinHeight = 28 };
        footer.Children.Add(status);
        AutomationProperties.SetAutomationId(status, "Editor.Status");
        if (outputCopy) ConfigureOutputLayout(area, area.ColumnDefinitions[2], footer);
        else { SetDock(footer, Dock.Bottom); Children.Add(footer); Children.Add(new AdornerDecorator { Child = area }); }
        AutomationProperties.SetAutomationId(thumbnailSplitter, "Editor.ThumbnailSplitter");
        ImageResizeGesture.Track(thumbnailSplitter, this, logger, "EditorThumbnailSplitter");
        // Start the owned consumer only after the visual tree and trusted resources were constructed successfully.
        viewport = new(editor, logging.CreateLogger<EditorViewportLoadCoordinator>());
        if (physicalDisplay is not null) display = new(scroll, physicalDisplay, MeasureViewport, logging.CreateLogger<EditorDisplayObserver>());
        ConfigureMenus(nativeDownload, nativeSaveAs, nativeMail, nativePrint);
        editor.PropertyChanged += Changed; viewport.PropertyChanged += Changed; page.Selection.PropertyChanged += Changed;
        thumbnails.ViewportChanged += (_, _) => Demand();
        Loaded += (_, _) => { if (Window.GetWindow(this) is { } owner) ImageResizeGesture.Attach(owner, logger); display?.Attach(); MeasureViewport(); }; Unloaded += (_, _) => display?.Detach(); SizeChanged += (_, _) => MeasureViewport();
        scroll.ScrollChanged += (_, args) =>
        {
            if (closing) return;
            if (!restoring) editor.RecordDisplayScroll(scroll.HorizontalOffset, scroll.VerticalOffset);
            if (args.ViewportWidthChange != 0 || args.ViewportHeightChange != 0 || args.HorizontalChange != 0 || args.VerticalChange != 0) MeasureViewport();
        };
        InputBindings.Add(new KeyBinding(editor.UndoCommand, Key.Z, ModifierKeys.Control)); InputBindings.Add(new KeyBinding(editor.RedoCommand, Key.Y, ModifierKeys.Control));
        // Handle Escape for the whole editor, even after focus moved from the page to its toolbar.
        PreviewKeyDown += (_, args) =>
        {
            if (args.Handled || args.Key != Key.Escape) return;
            // Let GridSplitter receive Escape before any Thumb completion. Track handles focus elsewhere.
            if (thumbnailSplitter.IsDragging) return;
            if (!CloseEditorPopup(this)) page.CancelGesture();
            args.Handled = true;
        };
        Refresh();
    }

    private Button Add(Panel parent, string caption, string id, AsyncUiCommand command, object? parameter = null)
    {
        var button = new Button { Content = CommandIcons.Content(id, caption), ToolTip = caption, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 2, 0), Command = command, CommandParameter = parameter };
        AutomationProperties.SetAutomationId(button, id); AutomationProperties.SetName(button, caption); parent.Children.Add(button); return button;
    }
    /// <summary>Preserves source icon-only toolbar density with explicit accessible names and tooltips.</summary>
    private Button Compact(Panel parent, string caption, string id, AsyncUiCommand command, object? parameter = null)
    {
        var button = Add(parent, caption, id, command, parameter);
        button.Content = CommandIcons.Content(id, caption, iconOnly: true); button.Width = button.Content is Image ? 28 : double.NaN; button.Height = 26;
        button.Padding = new Thickness(3); button.BorderThickness = new Thickness(0); button.Background = Brushes.Transparent;
        if (id is "Editor.Previous" or "Editor.Next" or "Editor.First" or "Editor.Last") StableNavigationButton.Apply(button);
        return button;
    }
    private void Choice<T>(Panel parent, string id, AsyncUiCommand command, Func<T?> current, Dictionary<T, string> choices, bool requireEdit = true) where T : struct, Enum
    {
        var combo = new ComboBox { SelectedValuePath = "Tag", Margin = new Thickness(2), MinWidth = id == "Editor.Format" ? 55 : 85, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var choice in choices) combo.Items.Add(new ComboBoxItem { Content = choice.Value, Tag = choice.Key });
        AutomationProperties.SetAutomationId(combo, id); parent.Children.Add(combo);
        combo.SelectionChanged += async (_, _) => { if (!closing && !updating && combo.SelectedValue is T value) { await command.ExecuteAsync(value); Refresh(); } };
        refreshers.Add(() =>
        {
            combo.SelectedValue = current(); combo.IsEnabled = !closing && (!requireEdit || editor.CanEdit);
            foreach (ComboBoxItem item in combo.Items) item.IsEnabled = !closing && command.CanExecute(item.Tag);
        });
    }
    private bool CanTransport(bool selected) => editor.CanEdit && editor.ArchiveKey is not null &&
        (selected ? editor.SelectedPages.Any(id => editor.FindPage(id)?.IsIncluded == true) : editor.Pages.Any(page => page.IsIncluded));
    private AsyncUiCommand Local(Func<CancellationToken, Task> action, Func<bool> enabled, bool finiteAction = true)
    {
        var command = new AsyncUiCommand(async (_, token) =>
        {
            using var panelRoute = editorWait.Route();
            error = ""; using var deadline = new CancellationTokenSource(finiteAction ? TimeSpan.FromMinutes(2) : Timeout.InfiniteTimeSpan);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            try { await action(linked.Token); }
            catch (DeliveryRefusalException refusal)
            {
                try { logger.LogWarning("Editor output refused with {IssueCode}", refusal.Issue); }
                catch { /* Retain the typed refusal even if logging is unavailable. */ }
                error = refusal.Issue switch
                {
                    DeliveryIssue.Denied => "Действие недоступно по текущим правам.",
                    DeliveryIssue.SourceChanged => "Исходное изображение изменилось. Откройте его заново.",
                    DeliveryIssue.Unavailable => "Подготовка недоступна: проверьте конфигурацию и выбранное устройство.",
                    _ => "Подготовка не выполнена. Подробности сохранены в журнале."
                };
                throw;
            }
        }, logger, _ => !closing && enabled() && !localCommands.Any(value => value.IsRunning), () => { if (string.IsNullOrEmpty(error)) error = "Не удалось завершить действие редактора. Черновик сохранён."; Refresh(); });
        localCommands.Add(command); command.PropertyChanged += Changed; return command;
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) { if (ReferenceEquals(sender, editor)) refreshPageRanges = true; Refresh(); }
    private void Refresh()
    {
        if (closing || updating) return;
        updating = true;
        try
        {
            UpdateWaitPanels();
            UpdateThumbnailVisibility();
            foreach (var refresh in refreshers) refresh();
            // Show one current issue/action, with failures taking precedence over ordinary progress.
            status.Text = new[] { error, editor.RenderError, editor.DetailError, editor.DisplayError, viewport.Status, editor.Status }
                .FirstOrDefault(value => !string.IsNullOrEmpty(value)) ?? "";
            string warning = RasterReadWarning.For(editor.Frame);
            status.TextWrapping = warning.Length > 0 ? TextWrapping.Wrap : TextWrapping.NoWrap;
            status.TextTrimming = warning.Length > 0 ? TextTrimming.None : TextTrimming.CharacterEllipsis;
            if (warning.Length > 0) status.Text = string.Join(" · ", new[] { status.Text, warning }.Where(value => value.Length > 0));
            foreach (var command in localCommands) command.NotifyCanExecuteChanged();
            UpdateOutputPageAlignment();
            RestoreScroll();
            if (scrollBarPage != editor.ActivePage || scrollBarMode != editor.DisplayMode) MeasureViewport();
            Demand();
        }
        finally { updating = false; }
    }
    /// <summary>Metadata context, rather than loaded thumbnail pixels, controls visibility; empty context preserves local user choice/width.</summary>
    private void UpdateThumbnailVisibility()
    {
        bool visible = showThumbnails.IsChecked == true && editor.Pages.Count > 0;
        if (!visible && thumbnailColumn.Width.Value > 0)
        {
            thumbnailWidth = outputCopy ? thumbnailColumn.Width.Value : thumbnailColumn.ActualWidth > 0 ? thumbnailColumn.ActualWidth : thumbnailColumn.Width.Value;
            thumbnailColumn.Width = new GridLength(0);
        }
        else if (visible && thumbnailColumn.Width.Value == 0)
            thumbnailColumn.Width = new GridLength(thumbnailWidth);
        splitterColumn.Width = new GridLength(visible ? (outputCopy ? OutputThumbnailGap : 5) : 0);
        thumbnails.Visibility = thumbnailSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (outputCopy) ConstrainOutputLayout();
    }
    private void MeasureViewport()
    {
        if (closing || !IsLoaded || scroll.ActualWidth <= 0 || scroll.ActualHeight <= 0) return;
        if (ImageResizeGesture.IsDeferred(this)) { resizeSuppressed++; return; }
        if (viewportMeasure is { Status: DispatcherOperationStatus.Pending }) return;
        viewportMeasure = Dispatcher.InvokeAsync(() => { viewportMeasure = null; MeasureViewportCore(); }, DispatcherPriority.Loaded);
    }
    private void MeasureViewportCore()
    {
        if (closing || !IsLoaded) return;
        if (ImageResizeGesture.IsDeferred(this)) { resizeSuppressed++; return; }
        var origin = resizeOrigin; resizeOrigin = null;
        measuringViewport = true;
        try
        {
            display?.RequestRead();
            var dpi = VisualTreeHelper.GetDpi(scroll);
            if (editor.ActivePage is { IsIncluded: true } current)
            {
                scrollBarPage = current; scrollBarMode = editor.DisplayMode;
                var policy = EditorScrollBarPolicy.For(current, editor.DisplayMode,
                    new(Math.Max(1, scroll.ActualWidth - scroll.BorderThickness.Left - scroll.BorderThickness.Right - scroll.Padding.Left - scroll.Padding.Right),
                        Math.Max(1, scroll.ActualHeight - scroll.BorderThickness.Top - scroll.BorderThickness.Bottom - scroll.Padding.Top - scroll.Padding.Bottom), dpi.DpiScaleX, dpi.DpiScaleY));
                static ScrollBarVisibility Visibility(bool? visible) => visible is null ? ScrollBarVisibility.Auto : visible.Value ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
                scroll.HorizontalScrollBarVisibility = Visibility(policy.HorizontalVisible);
                scroll.VerticalScrollBarVisibility = Visibility(policy.VerticalVisible);
            }
            var density = display?.Density;
            editor.SetDisplayMetrics(new(Math.Max(1, scroll.ViewportWidth), Math.Max(1, scroll.ViewportHeight), dpi.DpiScaleX, dpi.DpiScaleY,
                density?.PixelsPerInchX, density?.PixelsPerInchY));
            UpdateOutputPageAlignment();
        }
        finally { measuringViewport = false; }
        Demand(origin);
    }
    private void Demand(Guid? resizeOperation = null)
    {
        if (measuringViewport) return;
        if (ImageResizeGesture.IsDeferred(this)) { resizeSuppressed++; return; }
        if (!closing && IsLoaded && viewportMeasure is not { Status: DispatcherOperationStatus.Pending } && editor.DisplayLayout is { } layout)
        {
            var dpi = VisualTreeHelper.GetDpi(scroll);
            var metrics = new EditorViewportMetrics(Math.Max(1, scroll.ViewportWidth), Math.Max(1, scroll.ViewportHeight), dpi.DpiScaleX, dpi.DpiScaleY);
            var detail = editor.ActivePage is { } active ? EditorDetailGeometry.For(active, layout, metrics,
                scroll.HorizontalOffset, scroll.VerticalOffset) : null;
            viewport.SetViewport(layout.RenderWidth, layout.RenderHeight, thumbnails.VisiblePages(), resizeOperation, detail);
        }
    }
    private Task RetryViewportAsync(CancellationToken token) { viewport.Refresh(); return Task.CompletedTask; }

    /// <summary>Restores metadata offsets after layout, suppressing feedback until WPF processes its queued scroll.</summary>
    private void RestoreScroll()
    {
        var layout = editor.DisplayLayout; var id = editor.ActivePage?.Id;
        double x = editor.DisplayScrollX, y = editor.DisplayScrollY;
        if (layout == scrollLayout && id == scrollPage && x == requestedScrollX && y == requestedScrollY) return;
        scrollLayout = layout; scrollPage = id; requestedScrollX = x; requestedScrollY = y;
        restoreScroll?.Abort(); releaseScroll?.Abort(); restoring = true;
        restoreScroll = Dispatcher.InvokeAsync(() =>
        {
            restoreScroll = null; if (closing) return;
            scroll.ScrollToHorizontalOffset(requestedScrollX); scroll.ScrollToVerticalOffset(requestedScrollY);
            releaseScroll = Dispatcher.InvokeAsync(() =>
            {
                releaseScroll = null; restoring = false;
                if (!closing) editor.RecordDisplayScroll(scroll.HorizontalOffset, scroll.VerticalOffset);
            }, DispatcherPriority.ContextIdle);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Stops child requests and drains the sole viewport consumer before releasing borrowed editor state.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        closing = true; IsEnabled = false; editor.PropertyChanged -= Changed; viewport.PropertyChanged -= Changed;
        if (page.ContextMenu is { } pageMenu) pageMenu.IsOpen = false;
        if (thumbnails.ContextMenu is { } rowMenu) rowMenu.IsOpen = false;
        restoreScroll?.Abort(); releaseScroll?.Abort(); restoreScroll = releaseScroll = null;
        viewportMeasure?.Abort(); viewportMeasure = null;
        if (display is not null) await display.DisposeAsync();
        page.Selection.PropertyChanged -= Changed;
        foreach (var window in children.ToArray()) window.Close();
        foreach (var command in localCommands) { await command.DisposeAsync(); command.PropertyChanged -= Changed; }
        await viewport.DisposeAsync(); thumbnails.Dispose(); page.Dispose(); scroll.Content = null; DisposeWaitPanels();
    }
}
