using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Reusable C# document visual: upper variants/signatures, own host command band and thumbnail lane beside the image/browser.</summary>
/// <remarks>Main and separate document windows borrow their independent preview/controller and own this surface.
/// Views forward actions to portable MVVM controllers, copy only displayed frames into frozen WPF images and retain
/// normalized window-local scroll. No SQL, file decode or form-save rule occurs here. Programmatic virtualization
/// applies to variants and pages; form/browser resources are created only on explicit electronic selection.
/// Host mode supplies one fresh unparented band for that same window, with an explicit preview DataContext;
/// the surface still owns visibility and disables/drains it on close. No control crosses window owners.
/// Close drains thumbnails/forms and detaches events before the owning window disposes its preview lease.</remarks>
internal sealed partial class DocumentContentSurface : DockPanel, IAsyncDisposable
{
    internal bool IsMainDocumentLoading => electronic?.IsLoading == true;
    private readonly PreviewViewModel preview;
    private readonly ILogger logger;
    // Keep one caption line plus WPF's horizontal scrollbar readable when the window is at its minimum width.
    private readonly ListView variants = new() { BorderThickness = new Thickness(1), BorderBrush = InterfaceBrushes.ControlDark, Background = InterfaceBrushes.Window, SelectionMode = SelectionMode.Single };
    private readonly Image page = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid pageVisual = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private StampPlacementVisual? pointer;
    private readonly ScrollViewer scroll;
    private readonly TextBlock status = new() { Padding = new Thickness(4), TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox number = new() { Width = 58, Height = 23, IsEditable = true, IsTextSearchEnabled = false, MaxDropDownHeight = 240, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly List<Button> commands = [];
    private readonly WrapPanel toolbar = new() { Margin = new Thickness(0, 2, 0, 2) };
    private readonly ToolBar? hostedToolbar;
    private bool hostCommandsAvailable;
    private readonly ThumbnailLane thumbnails;
    private readonly Grid imageArea = new();
    private GridLength thumbnailWidth = new(ThumbnailVisuals.InitialWidth);
    private readonly CancelablePreviewGridSplitter thumbnailSplitter;
    private readonly ContentControl web = new();
    private readonly Button? requestCopy;
    private readonly ElectronicFormViewModel? electronic;
    private readonly DocumentSignaturesPane? signatures;
    private readonly Grid contentHeader = new();
    private readonly Grid contentLayout = new();
    private readonly DockPanel documentBody = new();
    private readonly DocumentEditorEntryViewModel? editingEntry;
    private readonly DocumentStampEntryViewModel? stamps;
    private PageFrame? displayed;
    private DetailPublicationDiagnostics.EdgeGeometryState? edgeGeometry;
    private IReadOnlyList<DocumentVariantChoice>? displayedVariants;
    private DispatcherOperation? restoreScroll;
    private bool updating, closing, capturingScroll;
    private Task? disposal;
    private readonly bool hostCommands;
    private int displayedPageCount = -1;

    /// <summary>Fresh unparented command band for this surface's own window; null when using the existing internal layout.</summary>
    /// <remarks>The creating host attaches it once during construction. It is never shared across windows;
    /// The main window receives a persistent overflow toolbar gated by selection and displayed-frame readiness;
    /// separate viewers retain their internal wrap layout and visibility rules. This surface owns bindings and shutdown.</remarks>
    internal FrameworkElement? HostCommandBand => (FrameworkElement?)hostedToolbar ?? (hostCommands ? toolbar : null);
    /// <summary>Applies the host selection/operation gate without changing command-row geometry.</summary>
    internal void SetHostCommandsAvailable(bool available)
    {
        hostCommandsAvailable = available;
        UpdateHostedCommands();
    }
    private void UpdateHostedCommands()
    {
        if (hostedToolbar is not null)
            hostedToolbar.IsEnabled = hostCommandsAvailable && !closing && inlineEditor?.Editor is null
                && preview.HasImageContext && preview.IsImageReady && ReferenceEquals(displayed, preview.Frame) && page.Source is not null;
    }
    internal DocumentEditorSurface? ActiveEditorSurface => editorSurface;
    internal System.Windows.Input.ICommand? FindViewCommand(string id) => commands.FirstOrDefault(button => AutomationProperties.GetAutomationId(button) == id)?.Command;
    internal void FocusScaleChoice() { zoom.Focus(); zoom.IsDropDownOpen = true; }
    internal void SetDisplayInterpolation(BitmapScalingMode mode)
    { RenderOptions.SetBitmapScalingMode(page, mode); RenderOptions.SetBitmapScalingMode(sourceDetailImage, mode); }

    internal DocumentContentSurface(PreviewViewModel preview, ILogger logger, ElectronicFormNavigationService? forms = null,
        IReadOnlySet<string>? origins = null, Uri? fallback = null, bool mainWindow = false,
        DocumentSignaturePanelViewModel? signaturePanel = null, DocumentEditorEntryViewModel? editingEntry = null,
        Func<DocumentContentSurface, DocumentStampEntryViewModel>? stampEntryFactory = null, DocumentEditingRuntime? embeddedRuntime = null,
        bool hostCommands = false)
    {
        this.preview = preview; this.logger = logger; this.editingEntry = editingEntry; this.hostCommands = hostCommands;
        DataContext = toolbar.DataContext = preview; Background = InterfaceBrushes.Control; Margin = new Thickness(2);
        AutomationProperties.SetAutomationId(toolbar, "Preview.CommandBand");
        // Explicit source typography also applies in the independent viewer, whose owner uses a different window font.
        SetResourceReference(TextElement.FontFamilyProperty, ExperimentalVisualTheme.FontResource);
        SetResourceReference(TextElement.FontSizeProperty, ExperimentalVisualTheme.FontSizeResource);
        this.embeddedRuntime = embeddedRuntime;
        if (embeddedRuntime is not null)
        {
            inlineEditor = embeddedRuntime.CreatePane(preview, DrainEmbeddedEditorAsync);
            this.editingEntry = editingEntry = embeddedRuntime.CreatePaneEntry(preview, inlineEditor);
            inlineEditor.PropertyChanged += Changed;
        }
        stamps = stampEntryFactory?.Invoke(this);
        AutomationProperties.SetAutomationId(this, "Preview.Surface"); AutomationProperties.SetAutomationId(variants, "Preview.Variants");
        variants.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        variants.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        VirtualizingPanel.SetIsVirtualizing(variants, true); VirtualizingPanel.SetVirtualizationMode(variants, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(variants, new VirtualizationCacheLength(0));
        var factory = new FrameworkElementFactory(typeof(VariantTilePanel));
        variants.ItemsPanel = new ItemsPanelTemplate(factory); variants.ItemTemplate = VariantTileTemplate.Create();
        variants.SetBinding(IsEnabledProperty, new Binding(nameof(preview.CanSelectVariant)));
        var variantStyle = new Style(typeof(ListViewItem)); variantStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentVariantChoice.AutomationId))));
        variants.ItemContainerStyle = variantStyle;
        variants.SelectionChanged += async (_, _) =>
        {
            if (updating || closing || variants.SelectedItem is not DocumentVariantChoice selected) return;
            using var route = viewerWait.Route(); CaptureScroll();
            // Selection is latest intent, not a mutually-exclusive button command that drops repeat input.
            try { await preview.SelectVariantAsync(selected.Variant.Key); }
            catch (OperationCanceledException) { }
            catch (Exception error) { logger.LogWarning(error, "Variant selection failed for {VariantKey}", selected.Variant.Key); }
        };
        // DocControl's fixed upper section places variants beside signatures, independently of the image body.
        contentHeader.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        contentHeader.ColumnDefinitions.Add(new() { Width = new GridLength(0) });
        contentHeader.ColumnDefinitions.Add(new() { Width = new GridLength(0) });
        contentHeader.Children.Add(variants);
        AutomationProperties.SetAutomationId(contentHeader, "Preview.ContentHeader");
        // Legacy DocControl: a 50-pixel upper band, a horizontal splitter, and the
        // document below. The right signature panel keeps its content width;
        // the variants list fills the space on its left, even with one version.
        contentLayout.RowDefinitions.Add(new() { Height = new GridLength(50), MinHeight = 32 });
        contentLayout.RowDefinitions.Add(new() { Height = new GridLength(4) });
        contentLayout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 40 });
        contentLayout.Children.Add(contentHeader);
        var headerDivider = new GridSplitter { Height = 4, HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch, ResizeDirection = GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext, ShowsPreview = true, Background = InterfaceBrushes.Control };
        AutomationProperties.SetAutomationId(headerDivider, "Preview.HeaderSplitter");
        Grid.SetRow(headerDivider, 1); contentLayout.Children.Add(headerDivider);
        Grid.SetRow(documentBody, 2); contentLayout.Children.Add(documentBody); Children.Add(contentLayout);
        Button Add(string caption, string id, AsyncUiCommand command)
        {
            var button = new Button
            {
                Content = CommandContent(caption, id),
                ToolTip = caption,
                MinWidth = 25,
                Height = 23,
                Padding = new Thickness(3, 1, 3, 1),
                // Group spacing changes only measurement; child order, focus and command ownership stay intact.
                Margin = new Thickness(id is "Preview.First" or "Preview.Rotate" or "Preview.Edit" or "Preview.Stamp" ? 6 : 0, 0, 2, 0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent
            };
            AutomationProperties.SetAutomationId(button, id); AutomationProperties.SetName(button, caption);
            if (id is "Preview.Previous" or "Preview.Next" or "Preview.First" or "Preview.Last") StableNavigationButton.Apply(button);
            button.Command = command; commands.Add(button); toolbar.Children.Add(button); return button;
        }
        Add("Миниатюры", "Preview.ShowThumbnails", preview.ToggleThumbnailsCommand);
        Add("Предыдущая страница", "Preview.Previous", preview.PreviousCommand);
        AutomationProperties.SetAutomationId(number, "Preview.PageNumber"); DialogCaptions.Name(number, "Номер страницы"); toolbar.Children.Add(number);
        var totalPages = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0) };
        totalPages.SetBinding(TextBlock.TextProperty, new Binding("Frame.PageCount") { StringFormat = "/ {0}", FallbackValue = "/ 0", TargetNullValue = "/ 0" });
        toolbar.Children.Add(totalPages);
        var pageMenu = new ContextMenu();
        pageMenu.Items.Add(new MenuItem { Header = "Первая страница", Command = preview.FirstCommand });
        pageMenu.Items.Add(new MenuItem { Header = "Последняя страница", Command = preview.LastCommand });
        number.ContextMenu = pageMenu;
        number.SetBinding(ComboBox.TextProperty, new Binding(nameof(preview.PageNumber)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        number.SetBinding(IsEnabledProperty, new Binding(nameof(preview.IsImageReady)));
        VirtualizingPanel.SetIsVirtualizing(number, true); VirtualizingPanel.SetVirtualizationMode(number, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(number, true);
        number.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        number.SelectionChanged += async (_, _) =>
        {
            if (updating || closing || number.SelectedItem is not int selected) return;
            using var route = viewerWait.Route(); preview.PageNumber = selected.ToString(CultureInfo.InvariantCulture); await preview.GoCommand.ExecuteAsync();
        };
        number.InputBindings.Add(new KeyBinding(preview.GoCommand, Key.Enter, ModifierKeys.None));
        Add("Следующая страница", "Preview.Next", preview.NextCommand);
        Add("Повернуть влево", "Preview.RotateLeft", preview.RotateLeftCommand);
        Add("Повернуть вправо", "Preview.RotateRight", preview.RotateCommand);
        Add("−", "Preview.ZoomOut", preview.ZoomOutCommand); Add("+", "Preview.ZoomIn", preview.ZoomInCommand);
        AddPreviewScaleChoice();
        if (editingEntry is not null)
        { Add("Редактировать изображение…", "Preview.Edit", editingEntry.OpenCommand); editingEntry.PropertyChanged += Changed; }
        if (stamps is not null)
        {
            Add("Штамп…", "Preview.Stamp", stamps.BeginCommand).CommandParameter = DocumentSignatureKind.Stamp;
            Add("ДСП", "Preview.DSP", stamps.BeginCommand).CommandParameter = DocumentSignatureKind.Internal;
            stamps.PropertyChanged += Changed;
        }
        if (preview.CanRequestCopy)
        {
            requestCopy = new() { Content = "Копия", Height = 23, Padding = new Thickness(4, 1, 4, 1), Margin = new Thickness(6, 0, 0, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, ToolTip = "Запросить копию" };
            AutomationProperties.SetAutomationId(requestCopy, "Preview.RequestCopy"); toolbar.Children.Add(requestCopy);
            DialogCaptions.Name(requestCopy, "Запросить копию");
            requestCopy.Command = preview.RequestCopyCommand;
        }
        if (!hostCommands) { SetDock(toolbar, Dock.Top); documentBody.Children.Add(toolbar); }
        else if (mainWindow)
        {
            hostedToolbar = new ToolBar { DataContext = preview, Background = InterfaceBrushes.Control,
                Padding = new Thickness(0), BorderThickness = new Thickness(0), IsEnabled = false };
            AutomationProperties.SetAutomationId(hostedToolbar, "Preview.CommandBand");
            foreach (UIElement control in toolbar.Children.Cast<UIElement>().ToArray())
            { toolbar.Children.Remove(control); hostedToolbar.Items.Add(control); }
        }
        AutomationProperties.SetAutomationId(status, "Preview.Status"); SetDock(status, Dock.Bottom); documentBody.Children.Add(status);
        if (signaturePanel is not null)
        {
            signatures = new(signaturePanel);
            contentHeader.ColumnDefinitions[1].Width = new GridLength(4);
            contentHeader.ColumnDefinitions[2].Width = GridLength.Auto;
            var divider = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Stretch,
                ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext, ShowsPreview = true };
            Grid.SetColumn(divider, 1); contentHeader.Children.Add(divider);
            Grid.SetColumn(signatures, 2); contentHeader.Children.Add(signatures);
        }
        SizeChanged += (_, _) => FitContentHeader(); FitContentHeader();
        imageArea.ColumnDefinitions.Add(new() { Width = new GridLength(ThumbnailVisuals.InitialWidth) }); imageArea.ColumnDefinitions.Add(new() { Width = new GridLength(5) });
        imageArea.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        thumbnails = new(preview, logger); imageArea.Children.Add(thumbnails);
        thumbnailSplitter = new CancelablePreviewGridSplitter
        {
            Width = 5,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            ShowsPreview = true,
            Background = InterfaceBrushes.ControlDark
        };
        Grid.SetColumn(thumbnailSplitter, 1); imageArea.Children.Add(thumbnailSplitter);
        pageVisual.Children.Add(page);
        sourceDetailLayer.Children.Add(sourceDetailImage); pageVisual.Children.Add(sourceDetailLayer);
        scroll = new() { Content = pageVisual, Background = InterfaceBrushes.WhiteSmoke, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        WirePreviewZoomScroll();
        AutomationProperties.SetAutomationId(page, "Preview.Page"); AutomationProperties.SetAutomationId(scroll, "Preview.ImageViewport");
        scroll.ScrollChanged += (_, args) => { if (capturingScroll && (args.HorizontalChange != 0 || args.VerticalChange != 0)) CaptureScroll(); if (args.ViewportWidthChange != 0 || args.ViewportHeightChange != 0) UpdateWidth(); QueueSourceDetail(); };
        scroll.SizeChanged += (_, _) => UpdateWidth(); Grid.SetColumn(scroll, 2); imageArea.Children.Add(scroll);
        var body = new Grid(); body.Children.Add(imageArea); body.Children.Add(web); body.Children.Add(editingBody); documentBody.Children.Add(body);
        if (forms is not null && origins is not null)
        {
            var display = new ElectronicFormDisplay(web, Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe"), origins, logger);
            electronic = new(preview, forms, display, async action => await (await Dispatcher.InvokeAsync(action)), origins, fallback, mainWindow, logger);
            electronic.PropertyChanged += Changed;
        }
        ImageResizeGesture.Track(thumbnailSplitter, this, logger, "PreviewThumbnailSplitter");
        Loaded += (_, _) => { if (Window.GetWindow(this) is { } owner) ImageResizeGesture.Attach(owner, logger); QueueSourceDetail(); };
        InitializeWaitPanels();
        foreach (var button in commands) if (button.Command is { } command) button.Command = new PanelScopedCommand(command, viewerWait);
        number.InputBindings.Clear(); number.InputBindings.Add(new KeyBinding(new PanelScopedCommand(preview.GoCommand, viewerWait), Key.Enter, ModifierKeys.None));
        preview.PropertyChanged += Changed; Render();
    }
    private static object CommandContent(string caption, string id)
    {
        return CommandIcons.Content(id, caption, iconOnly: true);
    }
    private DispatcherOperation? renderRefresh;
    private bool renderDirty;
    private void Changed(object? sender, PropertyChangedEventArgs args) { if (!closing) { Render(); ObserveOverlayReadiness(); } }
    /// <summary>Renders already-authorized state only; catalog/variant changes never construct all page visuals.</summary>
    internal void Render()
    {
        if (closing) return; Dispatcher.VerifyAccess();
        if (updating)
        {
            // Binding callbacks can reenter through the host while a selector transaction
            // is open. Reconcile the latest complete state once that transaction finishes.
            renderDirty = true;
            return;
        }
        bool priorUpdating = updating; updating = true;
        try
        {
            if (!ReferenceEquals(displayedVariants, preview.VariantChoices))
            {
                displayedVariants = preview.VariantChoices; variants.ItemsSource = VariantPresentation57.Order(displayedVariants); FitContentHeader();
                if (displayedVariants.Any(choice => choice.Variant.Image is { SavedAt: var date } && date == default))
                    logger.LogWarning("Variant tile has missing SavedAt metadata for document {DocumentId}", preview.ContentDocumentId);
            }
            variants.SelectedItem = variants.Items.Cast<DocumentVariantChoice>().FirstOrDefault(x => x.Variant.Key == preview.RequestedVariant);
            bool editing = RenderEmbeddedEditor();
            bool isWeb = preview.SelectedVariant is { Kind: ContentVariantKind.ElectronicData } && !preview.IsContentBusy;
            toolbar.Visibility = !editing && preview.HasImageContext ? Visibility.Visible : Visibility.Collapsed;
            int pageCount = preview.NavigationPageCount;
            if (pageCount != displayedPageCount) { displayedPageCount = pageCount; number.ItemsSource = new PreviewPageNumbers(pageCount); }
            int targetIndex = pageCount > 0 ? preview.NavigationPageIndex : -1;
            if (!number.IsKeyboardFocusWithin && number.SelectedIndex != targetIndex)
            {
                // Updating selection first makes editable ComboBox replace its text and
                // SelectAll, synchronously notifying Text Services twice. Publish text
                // first and group the edit; preserve bindings and an unchanged input draft.
                long selectorAt = System.Diagnostics.Stopwatch.GetTimestamp();
                var textBox = number.Template?.FindName("PART_EditableTextBox", number) as TextBox;
                textBox?.BeginChange();
                try
                {
                    number.SetCurrentValue(ComboBox.TextProperty, targetIndex >= 0 ? (targetIndex + 1).ToString(CultureInfo.InvariantCulture) : "");
                    number.SelectedIndex = targetIndex;
                }
                finally { textBox?.EndChange(); }
                logger.LogTrace("Page selector synchronized: target {Target}, elapsed {ElapsedMs} ms", targetIndex, System.Diagnostics.Stopwatch.GetElapsedTime(selectorAt).TotalMilliseconds);
            }
            web.Visibility = isWeb && !editing ? Visibility.Visible : Visibility.Collapsed; imageArea.Visibility = isWeb || editing ? Visibility.Collapsed : Visibility.Visible;
            UpdateWaitPanels();
            bool showThumbnails = preview.ThumbnailsVisible && preview.HasImageContext;
            if (!showThumbnails && imageArea.ColumnDefinitions[0].Width.Value > 0)
            { thumbnailWidth = imageArea.ColumnDefinitions[0].Width; imageArea.ColumnDefinitions[0].Width = new(0); }
            else if (showThumbnails && imageArea.ColumnDefinitions[0].Width.Value == 0)
                imageArea.ColumnDefinitions[0].Width = thumbnailWidth;
            imageArea.ColumnDefinitions[1].Width = new(showThumbnails ? 5 : 0);
            thumbnails.Visibility = thumbnailSplitter.Visibility = showThumbnails ? Visibility.Visible : Visibility.Collapsed;
            status.Text = string.Join(" · ", new[] { overlayStatus, preview.ContentStatus, preview.CopyStatus, preview.CommandError, preview.DetailStatus, editingEntry?.Status, inlineEditor?.Status, stamps?.Status, isWeb ? (electronic?.Status ?? "Браузерный адаптер недоступен.") : preview.Status }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!isWeb && RasterReadWarning.For(preview.Frame) is { Length: > 0 } warning) status.Text += " · " + warning;
            var frame = preview.Frame;
            if (!ReferenceEquals(displayed, frame))
            {
                restoreScroll?.Abort(); capturingScroll = false; displayed = frame;
                if (frame is null) page.Source = null;
                else
                {
                    var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4);
                    bitmap.Freeze(); page.Source = AnnulledPageImage.Apply(frame, bitmap); UpdateWidth(); var target = preview.ScrollPosition;
                    DetailPublicationDiagnostics.WriteEdges(logger, "Overview", frame, (BitmapSource)page.Source);
                    // One owned deferred layout action per displayed frame; superseded frames abort it before applying.
                    restoreScroll = Dispatcher.InvokeAsync(() =>
                    {
                        if (closing || !ReferenceEquals(displayed, frame)) return;
                        scroll.ScrollToHorizontalOffset(target.Horizontal * scroll.ScrollableWidth);
                        scroll.ScrollToVerticalOffset(target.Vertical * scroll.ScrollableHeight); capturingScroll = true;
                    }, DispatcherPriority.Background);
                }
            }
            UpdateWidth(); RenderSourceDetail(); thumbnails.Update();
        }
        finally
        {
            UpdateHostedCommands();
            updating = priorUpdating;
            if (!updating && renderDirty && !closing)
            {
                renderDirty = false;
                // TSF can pump the Dispatcher inside its edit transaction. Only the
                // outer unwind schedules a pass; a pumped callback cannot reschedule itself.
                if (renderRefresh is not { Status: DispatcherOperationStatus.Pending })
                    renderRefresh = Dispatcher.InvokeAsync(() => { renderRefresh = null; Render(); }, DispatcherPriority.DataBind);
            }
        }
    }
    private void CaptureScroll()
    {
        if (!capturingScroll || preview.Frame is null) return;
        preview.CaptureScroll(new(scroll.ScrollableWidth > 0 ? Math.Clamp(scroll.HorizontalOffset / scroll.ScrollableWidth, 0, 1) : 0,
            scroll.ScrollableHeight > 0 ? Math.Clamp(scroll.VerticalOffset / scroll.ScrollableHeight, 0, 1) : 0));
    }
    private void UpdateWidth()
    {
        if (preview.Frame is not { } frame) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var panel = new EditorViewportMetrics(Math.Max(1, scroll.ActualWidth - scroll.BorderThickness.Left - scroll.BorderThickness.Right - scroll.Padding.Left - scroll.Padding.Right),
            Math.Max(1, scroll.ActualHeight - scroll.BorderThickness.Top - scroll.BorderThickness.Bottom - scroll.Padding.Top - scroll.Padding.Bottom), dpi.DpiScaleX, dpi.DpiScaleY);
        if (preview.CalculateDisplayLayout(panel) is { } panelLayout)
        {
            var policy = EditorScrollBarPolicy.For(preview.DisplayMode, panelLayout, panel);
            static ScrollBarVisibility Visibility(bool? visible) => visible is null ? ScrollBarVisibility.Auto : visible.Value ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
            scroll.HorizontalScrollBarVisibility = Visibility(policy.HorizontalVisible);
            scroll.VerticalScrollBarVisibility = Visibility(policy.VerticalVisible);
        }
        var layout = preview.CalculateDisplayLayout(new(Math.Max(1, scroll.ViewportWidth > 0 ? scroll.ViewportWidth : scroll.ActualWidth - 24),
            Math.Max(1, scroll.ViewportHeight > 0 ? scroll.ViewportHeight : scroll.ActualHeight - 24), dpi.DpiScaleX, dpi.DpiScaleY));
        if (layout is null) return;
        double width = layout.Width;
        if (pointer is not null && width != page.Width) pointer.Cancel();
        page.Width = width;
        if (page.Source is BitmapSource bitmap)
            DetailPublicationDiagnostics.WriteEdgeGeometry(logger, "Overview", frame, bitmap, dpi,
                page.Width, page.Width * frame.Height / frame.Width, null, ref edgeGeometry);
        QueueSourceDetail();
    }
    /// <summary>Bounds only the upper visual section; source variants/signature actions scroll while the image retains a viewport.</summary>
    private void FitContentHeader()
    {
        if (closing) return;
        double budget = Math.Max(32, ActualHeight - 80);
        contentLayout.RowDefinitions[0].MaxHeight = budget;
        double available = Math.Max(1, ActualWidth - (signatures is null ? 0 : 4));
        contentHeader.ColumnDefinitions[0].MinWidth = Math.Min(80, available);
        if (signatures is not null) signatures.MaxWidth = Math.Max(1, available - Math.Min(80, available));
    }
    /// <summary>Stops input, browser and thumbnail producers; owner then releases its portable preview/session lease.</summary>
    public ValueTask DisposeAsync()
    {
        Dispatcher.VerifyAccess(); if (disposal is not null) return new(disposal);
        closing = true; UpdateHostedCommands(); renderRefresh?.Abort(); IsEnabled = toolbar.IsEnabled = false; restoreScroll?.Abort(); detailMeasure?.Abort(); preview.SetDetailViewport(null); preview.PropertyChanged -= Changed;
        preview.PropertyChanged -= UpdateZoom;
        if (electronic is not null) electronic.PropertyChanged -= Changed;
        if (editingEntry is not null) editingEntry.PropertyChanged -= Changed;
        if (inlineEditor is not null) inlineEditor.PropertyChanged -= Changed;
        if (stamps is not null) stamps.PropertyChanged -= Changed;
        return new(disposal = CloseAsync());
    }
    private async Task CloseAsync()
    {
        if (stamps is not null) await stamps.DisposeAsync();
        pointer?.Cancel();
        if (editingEntry is not null) await editingEntry.DisposeAsync();
        if (inlineEditor is not null) await inlineEditor.DisposeAsync();
        try { if (signatures is not null) await signatures.DisposeAsync(); }
        finally { try { if (electronic is not null) await electronic.DisposeAsync(); } finally { await thumbnails.DisposeAsync(); DisposeWaitPanels(); page.Source = null; variants.ItemsSource = null; number.ItemsSource = null; toolbar.DataContext = null; if (hostedToolbar is not null) hostedToolbar.DataContext = null; } }
    }
}
