using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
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
    private readonly ILogger logger;
    private readonly Func<string, IEditingImportRegistration>? registerImport;
    private readonly Func<DocumentEditorViewModel, EditorAnnotationGroupsViewModel>? createGroups;
    private readonly EditorViewportLoadCoordinator viewport;
    private readonly EditorThumbnailLane thumbnails;
    private readonly EditorPageCanvas page;
    private readonly ScrollViewer scroll;
    private readonly EditorDisplayObserver? display;
    private readonly ColumnDefinition thumbnailColumn = new() { Width = new GridLength(150) };
    private readonly ColumnDefinition splitterColumn = new() { Width = new GridLength(5) };
    private readonly GridSplitter thumbnailSplitter = new() { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch };
    private double thumbnailWidth = 150;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
    private readonly List<AsyncUiCommand> localCommands = [];
    private readonly List<Action> refreshers = [];
    private readonly List<Window> children = [];
    private readonly Button crop;
    private bool updating, closing, restoring;
    private string error = "";
    private EditingAnnotationKind? creationKind;
    private Task? disposal;
    private DispatcherOperation? restoreScroll, releaseScroll;
    private EditorDisplayLayout? scrollLayout;
    private Guid? scrollPage;
    private double requestedScrollX, requestedScrollY;

    internal DocumentEditorSurface(DocumentEditorViewModel editor, ILoggerFactory logging, Func<string, IEditingImportRegistration>? registerImport = null,
        Func<DocumentEditorViewModel, EditorAnnotationGroupsViewModel>? createGroups = null, IPhysicalDisplayReader? physicalDisplay = null)
    {
        this.editor = editor; this.registerImport = registerImport; this.createGroups = createGroups; logger = logging.CreateLogger<DocumentEditorSurface>(); DataContext = editor; Background = SystemColors.ControlBrush;
        AutomationProperties.SetAutomationId(this, "Editor.Surface");
        page = new(editor); thumbnails = new(editor);
        scroll = new ScrollViewer { Content = page, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = SystemColors.AppWorkspaceBrush };
        AutomationProperties.SetAutomationId(scroll, "Editor.PageScroll");

        // Source groups: document/output settings above the separate navigation and edit toolbar.
        var output = new WrapPanel { Margin = new Thickness(3) }; SetDock(output, Dock.Top); Children.Add(output);
        Add(output, "Подготовить файл", "Editor.Prepare", editor.PrepareOutputCommand);
        output.Children.Add(new TextBlock { Text = "Формат документа", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) });
        Choice(output, "Editor.Format", editor.OutputCommand, () => editor.State?.Graph.Format, new Dictionary<EditingOutputFormat, string> { [EditingOutputFormat.Tiff] = "TIF", [EditingOutputFormat.Pdf] = "PDF" });
        output.Children.Add(new TextBlock { Text = "Страница", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) });
        Choice(output, "Editor.Color", editor.ColorCommand, () => editor.ActivePage?.Color, new Dictionary<EditingColorMode, string> { [EditingColorMode.Preserve] = "Исходный цвет", [EditingColorMode.Color] = "Цветная", [EditingColorMode.Grayscale] = "Оттенки серого", [EditingColorMode.BlackWhite] = "Чёрно-белая" });
        Choice(output, "Editor.AnnotationOutput", editor.AnnotationOutputCommand, () => editor.ActivePage?.AnnotationOutput, new Dictionary<EditingAnnotationOutput, string> { [EditingAnnotationOutput.Keep] = "Сохранить заметки", [EditingAnnotationOutput.Burn] = "Внедрить заметки", [EditingAnnotationOutput.Remove] = "Убрать заметки" });
        Choice(output, "Editor.StampOutput", editor.StampOutputCommand, () => editor.ActivePage?.StampOutput, new Dictionary<EditingStampOutput, string> { [EditingStampOutput.Burn] = "Внедрить штампы", [EditingStampOutput.Remove] = "Убрать штампы" });
        Add(output, "Применить к выбранным…", "Editor.Apply.Selected", Local(token => ApplyAsync(false, token), () => editor.CanEdit));
        Add(output, "Ко всем страницам…", "Editor.Apply.All", Local(token => ApplyAsync(true, token), () => editor.CanEdit));

        var tools = new WrapPanel { Margin = new Thickness(3, 0, 3, 3) }; SetDock(tools, Dock.Top); Children.Add(tools);
        Add(tools, "Отменить", "Editor.Undo", editor.UndoCommand); Add(tools, "Повторить", "Editor.Redo", editor.RedoCommand);
        var show = new CheckBox { Content = "Миниатюры", IsChecked = true, Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(show, "Editor.ShowThumbnails"); tools.Children.Add(show);
        show.Click += (_, _) =>
        {
            bool visible = show.IsChecked == true;
            if (!visible) thumbnailWidth = Math.Max(1, thumbnailColumn.ActualWidth);
            thumbnailColumn.Width = new GridLength(visible ? thumbnailWidth : 0);
            splitterColumn.Width = new GridLength(visible ? 5 : 0);
            thumbnails.Visibility = thumbnailSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            Demand();
        };
        Add(tools, "Предыдущая", "Editor.Previous", editor.NavigateCommand, EditorPageNavigation.Previous);
        var number = new TextBox { Width = 46, MaxLength = 12, Margin = new Thickness(2), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(number, "Editor.PageNumber");
        number.SetBinding(TextBox.TextProperty, new Binding(nameof(editor.PageNumber)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        number.InputBindings.Add(new KeyBinding(editor.GoToPageCommand, Key.Enter, ModifierKeys.None)); tools.Children.Add(number);
        Add(tools, "Перейти", "Editor.Go", editor.GoToPageCommand);
        Add(tools, "Следующая", "Editor.Next", editor.NavigateCommand, EditorPageNavigation.Next);
        Choice(tools, "Editor.ZoomMode", editor.DisplayModeCommand, () => (EditorDisplayMode?)editor.DisplayMode, new Dictionary<EditorDisplayMode, string> { [EditorDisplayMode.FitWidth] = "По ширине", [EditorDisplayMode.FitHeight] = "По высоте", [EditorDisplayMode.FitPage] = "Вся страница", [EditorDisplayMode.PixelPercent] = "Масштаб", [EditorDisplayMode.PhysicalSize] = "Физический размер" }, requireEdit: false);
        var percent = new ComboBox { Width = 65, Margin = new Thickness(2), ItemsSource = new double[] { .1, .25, .33, .5, .75, 1, 2, 5 }, DisplayMemberPath = "" };
        percent.ItemsSource = new Dictionary<double, string> { [.1] = "10%", [.25] = "25%", [.33] = "33%", [.5] = "50%", [.75] = "75%", [1] = "100%", [2] = "200%", [5] = "500%" };
        percent.DisplayMemberPath = "Value"; percent.SelectedValuePath = "Key"; AutomationProperties.SetAutomationId(percent, "Editor.ZoomPercent"); tools.Children.Add(percent);
        percent.SelectionChanged += async (_, _) => { if (!closing && !updating && percent.SelectedValue is double value) await editor.DisplayScaleCommand.ExecuteAsync(value); };
        refreshers.Add(() => percent.SelectedValue = editor.DisplayMode == EditorDisplayMode.PixelPercent ? editor.DisplayScale : null);
        Add(tools, "−", "Editor.ZoomOut", editor.ZoomOutCommand); Add(tools, "+", "Editor.ZoomIn", editor.ZoomInCommand);
        Add(tools, "Повернуть влево", "Editor.RotateLeft", editor.RotateCounterclockwiseCommand); Add(tools, "Повернуть вправо", "Editor.RotateRight", editor.RotateClockwiseCommand);
        Add(tools, "Отразить по горизонтали", "Editor.FlipHorizontal", editor.FlipHorizontalCommand); Add(tools, "Отразить по вертикали", "Editor.FlipVertical", editor.FlipVerticalCommand);
        Add(tools, "Фрагмент", "Editor.Fragment", Local(_ => { creationKind = null; page.FragmentMode = true; page.CancelGesture(); return Task.CompletedTask; }, () => editor.CanEdit));
        crop = Add(tools, "Обрезать", "Editor.Crop", editor.CropCommand); Add(tools, "Убрать обрезку", "Editor.Uncrop", editor.UncropCommand);
        Add(tools, "Раньше", "Editor.Earlier", editor.EarlierCommand); Add(tools, "Позже", "Editor.Later", editor.LaterCommand);
        Add(tools, "Удалить страницу", "Editor.Delete", editor.DeleteCommand); Add(tools, "Восстановить", "Editor.Restore", editor.RestoreCommand);
        if (registerImport is not null) Add(tools, "Добавить страницы…", "Editor.Import", Local(ImportAsync, () => editor.CanEdit));

        var notes = new WrapPanel { Margin = new Thickness(3, 0, 3, 3) }; SetDock(notes, Dock.Top); Children.Add(notes);
        foreach (var (kind, caption) in new[] { (EditingAnnotationKind.Marker, "Маркер"), (EditingAnnotationKind.Frame, "Рамка"), (EditingAnnotationKind.Text, "Текст"), (EditingAnnotationKind.Note, "Заметка") })
            Add(notes, caption, "Editor.Create." + kind, Local(_ => { creationKind = kind; page.FragmentMode = true; page.CancelGesture(); return Task.CompletedTask; }, () => editor.CanEdit && editor.ActiveAnnotations is not null));
        Add(notes, "Изменить заметку…", "Editor.Annotation.Edit", Local(EditAnnotationAsync, () => editor.CanEdit && editor.SelectedAnnotation?.CanEdit == true));
        Add(notes, "Удалить заметку", "Editor.Annotation.Delete", editor.RemoveAnnotationCommand);
        Add(notes, "Выбирать заметки", "Editor.Annotation.Select", Local(_ => { creationKind = null; page.FragmentMode = false; page.CancelGesture(); return Task.CompletedTask; }, () => !editor.IsClosed));
        var visibility = new ComboBox { Margin = new Thickness(2), DisplayMemberPath = "Value", SelectedValuePath = "Key", ItemsSource = new Dictionary<EditingAnnotationViewMode, string> { [EditingAnnotationViewMode.All] = "Все заметки", [EditingAnnotationViewMode.Hidden] = "Без заметок" } };
        AutomationProperties.SetAutomationId(visibility, "Editor.Annotation.Visibility"); notes.Children.Add(visibility);
        visibility.SelectionChanged += (_, _) => { if (!closing && !updating && visibility.SelectedValue is EditingAnnotationViewMode mode) editor.SetAnnotationView(new(mode)); };
        refreshers.Add(() => visibility.SelectedValue = editor.AnnotationView.Mode);
        if (createGroups is not null) Add(notes, "Группы заметок…", "Editor.Annotation.Groups", Local(GroupsAsync, () => !editor.IsClosed && editor.ActiveAnnotations is not null));
        Add(notes, "Обновить отображение", "Editor.Refresh", Local(RetryViewportAsync, () => !editor.IsClosed));

        var area = new Grid(); area.ColumnDefinitions.Add(thumbnailColumn); area.ColumnDefinitions.Add(splitterColumn); area.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        area.Children.Add(thumbnails); Grid.SetColumn(thumbnailSplitter, 1); area.Children.Add(thumbnailSplitter); Grid.SetColumn(scroll, 2); area.Children.Add(scroll);
        SetDock(status, Dock.Bottom); Children.Add(status); AutomationProperties.SetAutomationId(status, "Editor.Status"); Children.Add(area);
        // Start the owned consumer only after the visual tree and trusted resources were constructed successfully.
        viewport = new(editor, logging.CreateLogger<EditorViewportLoadCoordinator>());
        if (physicalDisplay is not null) display = new(scroll, physicalDisplay, MeasureViewport, logging.CreateLogger<EditorDisplayObserver>());
        ConfigureMenus();
        editor.PropertyChanged += Changed; viewport.PropertyChanged += Changed; page.Selection.PropertyChanged += Changed;
        thumbnails.ViewportChanged += (_, _) => Demand(); page.SelectionCompleted += SelectionCompleted;
        Loaded += (_, _) => { display?.Attach(); MeasureViewport(); }; Unloaded += (_, _) => display?.Detach(); SizeChanged += (_, _) => MeasureViewport();
        scroll.ScrollChanged += (_, args) =>
        {
            if (closing) return;
            if (!restoring) editor.RecordDisplayScroll(scroll.HorizontalOffset, scroll.VerticalOffset);
            if (args.ViewportWidthChange != 0 || args.ViewportHeightChange != 0) MeasureViewport();
        };
        InputBindings.Add(new KeyBinding(editor.UndoCommand, Key.Z, ModifierKeys.Control)); InputBindings.Add(new KeyBinding(editor.RedoCommand, Key.Y, ModifierKeys.Control));
        Refresh();
    }

    private Button Add(Panel parent, string caption, string id, AsyncUiCommand command, object? parameter = null)
    {
        var button = new Button { Content = CommandIcons.Content(id, caption), ToolTip = caption, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 2, 0), Command = command, CommandParameter = parameter };
        AutomationProperties.SetAutomationId(button, id); AutomationProperties.SetName(button, caption); parent.Children.Add(button); return button;
    }
    private void Choice<T>(Panel parent, string id, AsyncUiCommand command, Func<T?> current, Dictionary<T, string> choices, bool requireEdit = true) where T : struct, Enum
    {
        var combo = new ComboBox { SelectedValuePath = "Tag", Margin = new Thickness(2), MinWidth = 85 };
        foreach (var choice in choices) combo.Items.Add(new ComboBoxItem { Content = choice.Value, Tag = choice.Key });
        AutomationProperties.SetAutomationId(combo, id); parent.Children.Add(combo);
        combo.SelectionChanged += async (_, _) => { if (!closing && !updating && combo.SelectedValue is T value) { await command.ExecuteAsync(value); Refresh(); } };
        refreshers.Add(() =>
        {
            combo.SelectedValue = current(); combo.IsEnabled = !closing && (!requireEdit || editor.CanEdit);
            foreach (ComboBoxItem item in combo.Items) item.IsEnabled = !closing && command.CanExecute(item.Tag);
        });
    }
    private AsyncUiCommand Local(Func<CancellationToken, Task> action, Func<bool> enabled)
    {
        var command = new AsyncUiCommand(async (_, token) =>
        {
            error = ""; using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            await action(linked.Token);
        }, logger, _ => !closing && enabled() && !localCommands.Any(value => value.IsRunning), () => { error = "Не удалось завершить действие редактора. Черновик сохранён."; Refresh(); });
        localCommands.Add(command); command.PropertyChanged += Changed; return command;
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Refresh();
    private void Refresh()
    {
        if (closing || updating) return;
        updating = true;
        try
        {
            foreach (var refresh in refreshers) refresh();
            crop.CommandParameter = page.Selection.CropIntent;
            status.Text = string.Join("  ", new[] { error, editor.Status, editor.RenderError, editor.DisplayError, viewport.Status, editor.ColorConversionNotice, editor.OutputFormatNotice }.Where(value => !string.IsNullOrEmpty(value)));
            foreach (var command in localCommands) command.NotifyCanExecuteChanged();
            RestoreScroll();
            Demand();
        }
        finally { updating = false; }
    }
    private void MeasureViewport()
    {
        if (closing || !IsLoaded || scroll.ActualWidth <= 0 || scroll.ActualHeight <= 0) return;
        display?.RequestRead();
        var dpi = VisualTreeHelper.GetDpi(scroll);
        var density = display?.Density;
        editor.SetDisplayMetrics(new(Math.Max(1, scroll.ViewportWidth), Math.Max(1, scroll.ViewportHeight), dpi.DpiScaleX, dpi.DpiScaleY,
            density?.PixelsPerInchX, density?.PixelsPerInchY));
        Demand();
    }
    private void Demand()
    { if (!closing && IsLoaded && editor.DisplayLayout is { } layout) viewport.SetViewport(layout.RenderWidth, layout.RenderHeight, thumbnails.VisiblePages()); }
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
        if (display is not null) await display.DisposeAsync();
        page.Selection.PropertyChanged -= Changed; page.SelectionCompleted -= SelectionCompleted;
        foreach (var window in children.ToArray()) window.Close();
        foreach (var command in localCommands) { await command.DisposeAsync(); command.PropertyChanged -= Changed; }
        await viewport.DisposeAsync(); thumbnails.Dispose(); page.Dispose(); scroll.Content = null;
    }
}
