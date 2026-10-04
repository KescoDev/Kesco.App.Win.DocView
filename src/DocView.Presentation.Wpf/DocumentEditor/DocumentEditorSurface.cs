using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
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
        scroll = new ScrollViewer { Content = page, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.AliceBlue, BorderBrush = SystemColors.ControlDarkBrush, BorderThickness = new Thickness(1) };
        AutomationProperties.SetAutomationId(scroll, "Editor.PageScroll");

        // Legacy InitializeComponent: output settings, compact view tools, then 150-DIP lane and page.
        // Secondary editing actions are revealed on demand instead of permanently consuming page height.
        var output = new WrapPanel { Margin = new Thickness(3), MinHeight = 27 }; SetDock(output, Dock.Top); Children.Add(output);
        AutomationProperties.SetAutomationId(output, "Editor.OutputToolbar");
        output.Children.Add(new TextBlock { Text = "Документ:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 5, 0) });
        Choice(output, "Editor.Format", editor.OutputCommand, () => editor.State?.Graph.Format, new Dictionary<EditingOutputFormat, string> { [EditingOutputFormat.Tiff] = "TIF", [EditingOutputFormat.Pdf] = "PDF" });
        output.Children.Add(new TextBlock { Text = "Страница:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) });
        Choice(output, "Editor.Color", editor.ColorCommand, () => editor.ActivePage?.Color, new Dictionary<EditingColorMode, string> { [EditingColorMode.Preserve] = "Исходный цвет", [EditingColorMode.Color] = "Цветная", [EditingColorMode.Grayscale] = "Оттенки серого", [EditingColorMode.BlackWhite] = "Чёрно-белая" });
        Choice(output, "Editor.AnnotationOutput", editor.AnnotationOutputCommand, () => editor.ActivePage?.AnnotationOutput, new Dictionary<EditingAnnotationOutput, string> { [EditingAnnotationOutput.Keep] = "Сохранить заметки", [EditingAnnotationOutput.Burn] = "Внедрить заметки", [EditingAnnotationOutput.Remove] = "Убрать заметки" });
        Choice(output, "Editor.StampOutput", editor.StampOutputCommand, () => editor.ActivePage?.StampOutput, new Dictionary<EditingStampOutput, string> { [EditingStampOutput.Burn] = "Внедрить штампы", [EditingStampOutput.Remove] = "Убрать штампы" });
        Add(output, "Применить к выбранным…", "Editor.Apply.Selected", Local(token => ApplyAsync(false, token), () => editor.CanEdit));
        Add(output, "Ко всем…", "Editor.Apply.All", Local(token => ApplyAsync(true, token), () => editor.CanEdit));

        var tools = new WrapPanel { Margin = new Thickness(3, 0, 3, 3), MinHeight = 28 }; SetDock(tools, Dock.Top); Children.Add(tools);
        AutomationProperties.SetAutomationId(tools, "Editor.ViewToolbar");
        Compact(tools, "Отменить", "Editor.Undo", editor.UndoCommand); Compact(tools, "Повторить", "Editor.Redo", editor.RedoCommand);
        var show = new ToggleButton { Content = CommandIcons.Content("Editor.ShowThumbnails", "Миниатюры", true), ToolTip = "Миниатюры", IsChecked = true, Width = 28, Height = 26, Margin = new Thickness(2, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(show, "Editor.ShowThumbnails"); AutomationProperties.SetName(show, "Миниатюры"); tools.Children.Add(show);
        show.Click += (_, _) =>
        {
            bool visible = show.IsChecked == true;
            if (!visible) thumbnailWidth = Math.Max(1, thumbnailColumn.ActualWidth);
            thumbnailColumn.Width = new GridLength(visible ? thumbnailWidth : 0);
            splitterColumn.Width = new GridLength(visible ? 5 : 0);
            thumbnails.Visibility = thumbnailSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            Demand();
        };
        Compact(tools, "Предыдущая", "Editor.Previous", editor.NavigateCommand, EditorPageNavigation.Previous);
        var number = new TextBox { Width = 46, MaxLength = 12, Margin = new Thickness(2), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(number, "Editor.PageNumber");
        number.SetBinding(TextBox.TextProperty, new Binding(nameof(editor.PageNumber)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        number.InputBindings.Add(new KeyBinding(editor.GoToPageCommand, Key.Enter, ModifierKeys.None)); tools.Children.Add(number);
        var go = Add(tools, "Перейти", "Editor.Go", editor.GoToPageCommand); go.Content = "↵"; go.Width = 23;
        Compact(tools, "Следующая", "Editor.Next", editor.NavigateCommand, EditorPageNavigation.Next);
        Choice(tools, "Editor.ZoomMode", editor.DisplayModeCommand, () => (EditorDisplayMode?)editor.DisplayMode, new Dictionary<EditorDisplayMode, string> { [EditorDisplayMode.FitWidth] = "По ширине", [EditorDisplayMode.FitHeight] = "По высоте", [EditorDisplayMode.FitPage] = "Вся страница", [EditorDisplayMode.PixelPercent] = "Масштаб", [EditorDisplayMode.PhysicalSize] = "Физический размер" }, requireEdit: false);
        var percent = new ComboBox { Width = 65, Margin = new Thickness(2), ItemsSource = new double[] { .1, .25, .33, .5, .75, 1, 2, 5 }, DisplayMemberPath = "" };
        percent.ItemsSource = new Dictionary<double, string> { [.1] = "10%", [.25] = "25%", [.33] = "33%", [.5] = "50%", [.75] = "75%", [1] = "100%", [2] = "200%", [5] = "500%" };
        percent.DisplayMemberPath = "Value"; percent.SelectedValuePath = "Key"; AutomationProperties.SetAutomationId(percent, "Editor.ZoomPercent"); tools.Children.Add(percent);
        percent.SelectionChanged += async (_, _) => { if (!closing && !updating && percent.SelectedValue is double value) await editor.DisplayScaleCommand.ExecuteAsync(value); };
        refreshers.Add(() =>
        {
            percent.SelectedValue = editor.DisplayMode == EditorDisplayMode.PixelPercent ? editor.DisplayScale : null;
            percent.Visibility = editor.DisplayMode == EditorDisplayMode.PixelPercent ? Visibility.Visible : Visibility.Collapsed;
        });
        Compact(tools, "Увеличить", "Editor.ZoomIn", editor.ZoomInCommand); Compact(tools, "Уменьшить", "Editor.ZoomOut", editor.ZoomOutCommand);
        Compact(tools, "Повернуть влево", "Editor.RotateLeft", editor.RotateCounterclockwiseCommand); Compact(tools, "Повернуть вправо", "Editor.RotateRight", editor.RotateClockwiseCommand);
        Compact(tools, "Отразить по горизонтали", "Editor.FlipHorizontal", editor.FlipHorizontalCommand); Compact(tools, "Отразить по вертикали", "Editor.FlipVertical", editor.FlipVerticalCommand);

        var actions = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(3) };
        AutomationProperties.SetAutomationId(actions, "Editor.Actions");
        var reveal = new ToggleButton { Content = CommandIcons.Content("Editor.Actions.Toggle", "Страницы и заметки ▾"), ToolTip = "Дополнительные действия со страницами и заметками", Height = 26, Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(4, 0, 4, 0) };
        AutomationProperties.SetAutomationId(reveal, "Editor.Actions.Toggle"); AutomationProperties.SetName(reveal, "Страницы и заметки"); tools.Children.Add(reveal);
        reveal.Checked += (_, _) => actions.Visibility = Visibility.Visible;
        reveal.Unchecked += (_, _) => actions.Visibility = Visibility.Collapsed;
        Compact(tools, "Фрагмент", "Editor.Fragment", Local(_ => { creationKind = null; page.FragmentMode = true; page.CancelGesture(); return Task.CompletedTask; }, () => editor.CanEdit));

        var pageActions = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) }; actions.Children.Add(pageActions);
        crop = Add(pageActions, "Обрезать", "Editor.Crop", editor.CropCommand); Add(pageActions, "Убрать обрезку", "Editor.Uncrop", editor.UncropCommand);
        Add(pageActions, "Раньше", "Editor.Earlier", editor.EarlierCommand); Add(pageActions, "Позже", "Editor.Later", editor.LaterCommand);
        Add(pageActions, "Удалить страницу", "Editor.Delete", editor.DeleteCommand); Add(pageActions, "Восстановить", "Editor.Restore", editor.RestoreCommand);
        if (registerImport is not null) Add(pageActions, "Добавить страницы…", "Editor.Import", Local(ImportAsync, () => editor.CanEdit));

        var notes = new WrapPanel(); actions.Children.Add(notes);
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

        var area = new Grid { Margin = new Thickness(3, 0, 3, 0) }; area.ColumnDefinitions.Add(thumbnailColumn); area.ColumnDefinitions.Add(splitterColumn); area.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        area.Children.Add(thumbnails); Grid.SetColumn(thumbnailSplitter, 1); area.Children.Add(thumbnailSplitter); Grid.SetColumn(scroll, 2); area.Children.Add(scroll);
        var footer = new DockPanel { LastChildFill = true, MinHeight = 28 };
        var outputAction = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 1, 3, 1) };
        Add(outputAction, "Подготовить файл", "Editor.Prepare", editor.PrepareOutputCommand); footer.Children.Add(outputAction);
        footer.Children.Add(status); SetDock(footer, Dock.Bottom); Children.Add(footer);
        SetDock(actions, Dock.Bottom); Children.Add(actions);
        AutomationProperties.SetAutomationId(status, "Editor.Status"); Children.Add(area);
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
    /// <summary>Preserves source icon-only toolbar density with explicit accessible names and tooltips.</summary>
    private Button Compact(Panel parent, string caption, string id, AsyncUiCommand command, object? parameter = null)
    {
        var button = Add(parent, caption, id, command, parameter);
        button.Content = CommandIcons.Content(id, caption, iconOnly: true); button.Width = 28; button.Height = 26;
        button.Padding = new Thickness(3); button.BorderThickness = new Thickness(0); button.Background = Brushes.Transparent;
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
            status.ToolTip = status.Text;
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
