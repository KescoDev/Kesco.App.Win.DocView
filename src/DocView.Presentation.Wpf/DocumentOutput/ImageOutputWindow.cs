using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Documents;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>One legacy-shaped form: document tree, shared image editor and the chosen release tab.</summary>
public class ImageOutputWindow : Window, IOwnedLookupWindow
{
    private readonly ImageOutputViewModel model;
    private readonly ILoggerFactory logging;
    private readonly TreeView tree = new();
    private readonly TabControl tabs = new();
    private readonly ContentControl editorHost = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
    private readonly Grid body = new();
    private readonly Button execute;
    private readonly Button checkSend;
    private readonly ListBox receipts = new() { MaxHeight = 100 };
    private readonly List<DocumentEditorSurface> surfaces = [];
    private readonly List<FrameworkElement> transportInputs = [];
    private readonly HashSet<Task> viewActions = [];
    private readonly Dictionary<ImageOutputRow, DocumentEditorSurface> imageSurfaces = [];
    private readonly ListBox files = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource lifetime = new();
    private readonly DockPanel editorBody = new();
    private FrameworkElement emptyEditor = null!;
    private bool changing, closing, allowClose;
    private Task shutdown = Task.CompletedTask;
    private OutputNameWindow? renameWindow;
    private Action? constrainOutputWidth;
    internal Func<Window, CancellationToken, Task<ScopedDocumentChoice?>>? ChooseDocument { get; set; }
    internal Func<string, IEditingImportRegistration>? RegisterFile { get; set; }
    internal Func<Window, CancellationToken, Task<MailRecipient?>>? ChooseRecipient { get; set; }
    /// <summary>Builds the common visual without opening a source, auditing or sending anything.</summary>
    public ImageOutputWindow(ImageOutputViewModel model, ILoggerFactory logging)
    {
        this.model = model; this.logging = logging; DataContext = model; LegacyParityVisuals.Dialog(this);
        model.ConfirmWithoutAttachments = async token =>
        {
            var decision = new SearchDecisionWindow("Отправить письмо без вложений?") { Owner = this };
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            try { var choice = decision.AskAsync(); await OwnedWindowRequest.ObserveAsync(decision, choice, cancel.Token); return await choice; }
            finally { await decision.CloseOwnedAsync(); }
        };
        Title = "Отправка файлов";
        Width = 800; Height = 600; MinWidth = 300; MinHeight = 300; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, model.Mode == OutputTransport.Email ? "B15.Compose" : "ArchiveOutput.Window");
        var root = new DockPanel(); Content = root;
        var tools = new DockPanel { Height = 31, LastChildFill = false };
        var help = Action("?", "Output.Help", () => { MessageBox.Show(this, "Выберите документы в списке слева. Изображения можно изменить на вкладке «Редактирование». Для отправки или выгрузки откройте вторую вкладку. Щелчок по вложению возвращает его в редактор.", "Отправка файлов", MessageBoxButton.OK, MessageBoxImage.Information); return Task.CompletedTask; });
        help.Width = 21; help.Height = 21; help.MinWidth = help.MinHeight = 0; help.Padding = new Thickness(0); help.Margin = new Thickness(0, 3, 8, 0); help.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(help, Dock.Right); tools.Children.Add(help);
        var add = Action("Добавить документы", "Output.AddDocuments", AddDocumentAsync);
        add.Width = 135; add.Height = 21; add.MinWidth = add.MinHeight = 0; add.Padding = new Thickness(2, 0, 2, 0); add.Margin = new Thickness(3, 3, 4, 0); add.VerticalAlignment = VerticalAlignment.Top; tools.Children.Add(add);
        if (model.Mode == OutputTransport.Email)
        {
            var local = Action("Добавить файлы…", "Output.AddFiles", AddFileAsync);
            local.Content = CommandIcons.Content("Output.AddFiles", "Добавить файлы…", true); local.ToolTip = "Добавить файлы с компьютера";
            local.Width = local.Height = 21; local.MinWidth = local.MinHeight = 0; local.Padding = new Thickness(1); local.Margin = new Thickness(0, 3, 4, 0); local.VerticalAlignment = VerticalAlignment.Top;
            tools.Children.Add(local);
        }
        DockPanel.SetDock(tools, Dock.Top); root.Children.Add(tools);
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        receipts.ItemsSource = model.Receipts; receipts.Visibility = Visibility.Collapsed; DockPanel.SetDock(receipts, Dock.Bottom); root.Children.Add(receipts);
        var selectionColumn = new ColumnDefinition { Width = new GridLength(254), MinWidth = 75 };
        body.ColumnDefinitions.Add(selectionColumn);
        body.ColumnDefinitions.Add(new() { Width = new GridLength(5) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 75 });
        AutomationProperties.SetAutomationId(tree, "Output.Images"); tree.SelectedItemChanged += (_, _) =>
        { if (!changing && tree.SelectedItem is TreeViewItem { Tag: ImageOutputRow row }) { model.Selected = row; ShowImage(row); } };
        var selection = new DockPanel { Margin = new Thickness(6, 0, 4, 6) };
        var treeCaption = new TextBlock { Text = "Список документов", Height = 25, Padding = new Thickness(4, 4, 0, 0) }; DockPanel.SetDock(treeCaption, Dock.Top); selection.Children.Add(treeCaption); selection.Children.Add(tree); body.Children.Add(selection);
        if (model.Mode != OutputTransport.Email && model.AllowLocalFiles)
        {
            var menu = new ContextMenu(); var local = new MenuItem { Header = "Добавить файлы…" }; local.Click += async (_, _) => await RunViewActionAsync(AddFileAsync); menu.Items.Add(local); tree.ContextMenu = menu;
        }
        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext, ShowsPreview = true };
        AutomationProperties.SetAutomationId(splitter, "Output.ImagesSplitter");
        void ConstrainSelectionWidth()
        {
            if (splitter.IsDragging || !double.IsFinite(body.ActualWidth) || body.ActualWidth <= 0) return;
            // Width retains the initial/user-requested fixed-panel size. Only its current layout
            // maximum shrinks, so widening restores that preference without overwriting a drag.
            double rightMinimum = body.ColumnDefinitions[2].MinWidth;
            if (tabs.SelectedIndex == 0 && editorHost.Content is FrameworkElement editor && editor.IsVisible &&
                editor.IsMeasureValid && editor.IsArrangeValid && tabs.IsMeasureValid && tabs.IsArrangeValid &&
                editor.ActualWidth > 0 && tabs.ActualWidth > 0 &&
                double.IsFinite(editor.ActualWidth) && double.IsFinite(tabs.ActualWidth))
            {
                double required = editor switch { DocumentEditorSurface surface => surface.OutputMinimumWidth, OutputEditorLayout layout => layout.MinimumContentWidth, _ => 0 };
                double chrome = tabs.ActualWidth - editor.ActualWidth + tabs.Margin.Left + tabs.Margin.Right;
                if (double.IsFinite(required) && required > 0 && double.IsFinite(chrome) && chrome >= 0)
                    rightMinimum = Math.Max(rightMinimum, required + chrome);
            }
            double maximum = Math.Max(selectionColumn.MinWidth,
                body.ActualWidth - body.ColumnDefinitions[1].Width.Value - rightMinimum);
            if (selectionColumn.MaxWidth != maximum) selectionColumn.MaxWidth = maximum;
        }
        bool widthConstraintQueued = false;
        void RequestWidthConstraint()
        {
            if (closing || widthConstraintQueued) return;
            widthConstraintQueued = true;
            _ = Dispatcher.InvokeAsync(() =>
            {
                widthConstraintQueued = false;
                if (!closing) ConstrainSelectionWidth();
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        constrainOutputWidth = RequestWidthConstraint;
        body.Loaded += (_, _) => RequestWidthConstraint();
        body.SizeChanged += (_, _) => RequestWidthConstraint();
        splitter.DragCompleted += (_, _) => RequestWidthConstraint();
        tabs.SizeChanged += (_, _) => RequestWidthConstraint();
        tabs.SelectionChanged += (_, _) => RequestWidthConstraint();
        Grid.SetColumn(splitter, 1); body.Children.Add(splitter); Grid.SetColumn(tabs, 2); tabs.Margin = new Thickness(0, 0, 5, 5); body.Children.Add(tabs); root.Children.Add(body);
        AutomationProperties.SetAutomationId(tabs, "Output.Tabs");
        var editTab = new TabItem { Header = "Редактирование", Content = editorBody }; tabs.Items.Add(editTab);
        editorBody.Children.Add(editorHost);
        editorHost.Content = emptyEditor = new OutputEditorChrome().Unavailable("");
        ObserveUnavailableLayout(emptyEditor);
        var transport = new DockPanel();
        var commands = new StackPanel { Orientation = Orientation.Horizontal };
        execute = Action(model.Mode == OutputTransport.Email ? "Отправить" : "Выгрузить", model.Mode == OutputTransport.Email ? "B15.Send" : "ArchiveOutput.Save", model.ExecuteAsync);
        execute.MinWidth = 0; execute.MinHeight = 0; execute.Height = 24; execute.Padding = new Thickness(5, 0, 8, 0); execute.Margin = new Thickness(4);
        commands.Children.Add(execute);
        checkSend = Action("Проверить отправку", "B15.Reconcile", model.CheckSendAsync); checkSend.Visibility = Visibility.Collapsed; commands.Children.Add(checkSend);
        DockPanel.SetDock(commands, Dock.Top); transport.Children.Add(commands);
        if (model.Mode == OutputTransport.Email) BuildMail(transport); else BuildDisk(transport);
        tabs.Items.Add(new TabItem { Header = model.Mode == OutputTransport.Email ? "Отправка" : "Выгрузка", Content = transport });
        tabs.SelectedIndex = 0;
        files.SelectionChanged += (_, _) => { if (!changing && files.SelectedItem is ImageOutputRow row) { model.Selected = row; ShowImage(row); } };
        model.PropertyChanged += Changed; model.Items.CollectionChanged += (_, _) => RebuildTree();
        Loaded += async (_, _) => { await model.InitializeAsync(); RebuildTree(); UpdateState(); };
        Closed += (_, _) => completion.TrySetResult();
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape && !args.Handled) { args.Handled = true; if (model.IsBusy) model.Cancel(); else Close(); } };
        UpdateState();
    }
    private sealed record PageChoice(ImageOutputPageMode Value, string Caption);
    private static Binding Edit(string property, object source) => new(property) { Source = source, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged };
    private Button Action(string caption, string id, Func<Task> action) => FeatureUi.Button(caption, id, () => RunViewActionAsync(action));
    private Task RunViewActionAsync(Func<Task> action)
    {
        if (closing) return Task.CompletedTask;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); viewActions.Add(completion.Task);
        _ = ObserveAsync(); return completion.Task;
        async Task ObserveAsync()
        {
            try { await action(); UpdateState(); completion.TrySetResult(); }
            catch (OperationCanceledException) { completion.TrySetResult(); }
            catch (Exception) { status.Text = "Действие не завершено. Проверьте выбранные параметры."; status.Visibility = Visibility.Visible; completion.TrySetResult(); }
            finally { viewActions.Remove(completion.Task); }
        }
    }
    // Controls belong to the original row and menu revision, never to a later selection.
    private FrameworkElement BuildImageOptions(ImageOutputRow row, Func<bool> current)
    {
        bool CanChange() => !closing && model.CanEdit && ReferenceEquals(model.Selected, row) &&
            model.Items.Contains(row) && row.Editor is not null && current();
        var options = new DockPanel { Margin = new Thickness(3), Width = 360, IsEnabled = CanChange() };
        var parameters = new StackPanel { Orientation = Orientation.Horizontal };
        parameters.Children.Add(Action("Применить к выбранным", "Output.ApplySelectedImages", () => ApplyParametersAsync(false, row, current)));
        parameters.Children.Add(Action("Применить ко всем", "Output.ApplyAllImages", () => ApplyParametersAsync(true, row, current)));
        DockPanel.SetDock(parameters, Dock.Bottom); options.Children.Add(parameters);
        var naming = new DockPanel(); DockPanel.SetDock(naming, Dock.Top); options.Children.Add(naming);
        naming.Children.Add(new TextBlock { Text = "Имя файла:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3) });
        var name = new TextBox { Text = row.Name, MinWidth = 100 };
        AutomationProperties.SetAutomationId(name, "Output.Name"); naming.Children.Add(name);
        name.TextChanged += (_, _) => { if (CanChange()) row.Name = name.Text; };
        var range = new DockPanel(); options.Children.Add(range);
        var pageMode = new ComboBox
        {
            ItemsSource = new[] { new PageChoice(ImageOutputPageMode.All, "Все страницы"), new PageChoice(ImageOutputPageMode.Span, "Диапазон"), new PageChoice(ImageOutputPageMode.List, "Список страниц") },
            DisplayMemberPath = nameof(PageChoice.Caption), SelectedValuePath = nameof(PageChoice.Value), SelectedValue = row.PageMode, MinWidth = 140
        };
        AutomationProperties.SetAutomationId(pageMode, "Output.PageMode"); DockPanel.SetDock(pageMode, Dock.Left); range.Children.Add(pageMode);
        var pages = new TextBox { Text = row.Pages, ToolTip = "Диапазон: 2-4. Список: 1,3,5.", IsEnabled = CanChange() && row.PageMode != ImageOutputPageMode.All };
        AutomationProperties.SetAutomationId(pages, "Output.Pages"); range.Children.Add(pages);
        pageMode.SelectionChanged += (_, _) =>
        {
            if (!CanChange() || pageMode.SelectedValue is not ImageOutputPageMode value) return;
            row.PageMode = value; pages.IsEnabled = value != ImageOutputPageMode.All;
        };
        pages.TextChanged += (_, _) => { if (CanChange()) row.Pages = pages.Text; };
        return options;
    }
    private async Task ApplyParametersAsync(bool allImages, ImageOutputRow row, Func<bool> current)
    {
        if (!model.CanEdit || !ReferenceEquals(model.Selected, row) || !current()) return;
        var capture = model.CaptureParameters(allImages);
        imageSurfaces.GetValueOrDefault(row)?.CloseOutputMenus();
        using var choices = new EditorOutputOptionsDialogViewModel(capture.TemplateEditor, capture.Template);
        var dialog = new EditorOutputOptionsWindow(choices) { Owner = this };
        var root = (FrameworkElement)Content; root.IsEnabled = false;
        try
        {
            await OwnedWindowRequest.ObserveAsync(dialog, dialog.PickAsync(), lifetime.Token);
            if (dialog.Result is { } result && ReferenceEquals(model.Selected, row) && current()) await model.ApplyParametersAsync(capture, result.Options);
        }
        finally { if (dialog.IsVisible) dialog.Close(); root.IsEnabled = true; UpdateState(); }
    }
    private void BuildDisk(DockPanel transport)
    {
        var header = new Grid(); DockPanel.SetDock(header, Dock.Top); transport.Children.Add(header);
        transportInputs.Add(header);
        header.ColumnDefinitions.Add(new() { Width = new GridLength(100) }); header.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        header.RowDefinitions.Add(new() { Height = new GridLength(27) }); header.RowDefinitions.Add(new() { Height = new GridLength(27) });
        var directory = new TextBox { Height = 23, Margin = new Thickness(0, 0, 0, 4), VerticalContentAlignment = VerticalAlignment.Center }; directory.SetBinding(TextBox.TextProperty, Edit(nameof(model.Directory), model));
        AutomationProperties.SetAutomationId(directory, "ArchiveOutput.Directory");
        var path = new Hyperlink(new Run("Путь...")); var label = new TextBlock { Margin = new Thickness(2, 4, 0, 0) }; label.Inlines.Add(path); header.Children.Add(label);
        AutomationProperties.SetAutomationId(label, "ArchiveOutput.BrowseDirectory");
        path.Click += (_, _) => ChooseDirectory(directory);
        directory.PreviewKeyDown += (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; ChooseDirectory(directory); } };
        Grid.SetColumn(directory, 1); header.Children.Add(directory);
        var reason = new TextBox { Height = 23, Margin = new Thickness(0, 0, 0, 4), VerticalContentAlignment = VerticalAlignment.Center }; reason.SetBinding(TextBox.TextProperty, Edit(nameof(model.Reason), model));
        AutomationProperties.SetAutomationId(reason, "ArchiveOutput.Reason");
        var reasonCaption = new TextBlock { Text = "Причина:", Margin = new Thickness(2, 2, 0, 0) }; Grid.SetRow(reasonCaption, 1); header.Children.Add(reasonCaption);
        Grid.SetRow(reason, 1); Grid.SetColumn(reason, 1); header.Children.Add(reason);
        var attachments = new DockPanel(); transport.Children.Add(attachments);
        AddAttachmentList(attachments);
    }
    private void ChooseDirectory(TextBox directory)
    {
        if (!model.CanEdit || closing) return;
        try { var selected = CancellableEditorFilePicker.SelectFolder(this, lifetime.Token, directory.Text); if (selected is not null && model.CanEdit) directory.SetCurrentValue(TextBox.TextProperty, selected); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { status.Text = "Не удалось открыть выбор папки. Путь можно ввести вручную."; status.Visibility = Visibility.Visible; }
    }
    private void BuildMail(DockPanel transport)
    {
        if (model.Mail is not { } mail) return;
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); transport.Children.Add(header);
        transportInputs.Add(header);
        if (mail.Senders.Length > 1)
        {
            var sender = new ComboBox { ItemsSource = mail.Senders, DisplayMemberPath = nameof(MailRecipient.Address), Height = 23, Margin = new Thickness(0, 0, 0, 4) };
            sender.SetBinding(ComboBox.SelectedItemProperty, Edit(nameof(mail.Sender), mail)); AutomationProperties.SetAutomationId(sender, "B15.From");
            header.Children.Add(TransportRow("От:", sender));
        }
        var choose = new Hyperlink(new Run("Кому..."));
        choose.Click += async (_, _) => await RunViewActionAsync(async () =>
        {
            if (ChooseRecipient is null) return;
            var chosen = await ChooseRecipient(this, lifetime.Token); if (chosen is not null) mail.AddRecipient(chosen);
        });
        var recipientCaption = new TextBlock { Width = 100, Padding = new Thickness(2, 4, 0, 0) }; recipientCaption.Inlines.Add(choose); AutomationProperties.SetAutomationId(recipientCaption, "B15.ChooseRecipient");
        var to = new TextBox { Height = 23, Margin = new Thickness(0, 0, 0, 4), VerticalContentAlignment = VerticalAlignment.Center }; to.SetBinding(TextBox.TextProperty, Edit(nameof(mail.To), mail)); AutomationProperties.SetAutomationId(to, "B15.To");
        var recipients = new DockPanel(); DockPanel.SetDock(recipientCaption, Dock.Left); recipients.Children.Add(recipientCaption); recipients.Children.Add(to); header.Children.Add(recipients);
        var subject = new TextBox { Height = 23, Margin = new Thickness(0, 0, 0, 4), VerticalContentAlignment = VerticalAlignment.Center }; subject.SetBinding(TextBox.TextProperty, Edit(nameof(mail.Subject), mail)); AutomationProperties.SetAutomationId(subject, "B15.Subject");
        header.Children.Add(TransportRow("Тема:", subject));
        var attachments = new DockPanel { MaxHeight = 115, MinHeight = 27 }; DockPanel.SetDock(attachments, Dock.Top); transport.Children.Add(attachments); AddAttachmentList(attachments);
        if (mail.ResponseContext is { Forward: true } response && !response.OriginalAttachments.IsEmpty)
        {
            var inherited = new ListBox { ItemsSource = response.OriginalAttachments, DisplayMemberPath = nameof(MailMessageAttachment.Name), MaxHeight = 70 };
            DockPanel.SetDock(inherited, Dock.Top); transport.Children.Add(inherited);
        }
        var bodyEditor = new MailRichTextEditor(mail.HtmlBody, html => mail.HtmlBody = html, mail.InlineResources); transportInputs.Add(bodyEditor); transport.Children.Add(bodyEditor);
    }
    private static FrameworkElement TransportRow(string caption, FrameworkElement input)
    {
        var row = new DockPanel(); var label = new TextBlock { Text = caption, Width = 100, Padding = new Thickness(2, 4, 0, 0) }; DockPanel.SetDock(label, Dock.Left); row.Children.Add(label); row.Children.Add(input); return row;
    }
    private void AddAttachmentList(DockPanel parent)
    {
        var caption = new TextBlock { Text = model.Mode == OutputTransport.Email ? "Вложения:" : "Файлы:", Width = 100, Margin = new Thickness(2, 2, 0, 0) };
        DockPanel.SetDock(caption, Dock.Left); parent.Children.Add(caption);
        files.Background = System.Windows.Media.Brushes.Transparent; files.BorderThickness = new Thickness(0);
        files.DisplayMemberPath = nameof(ImageOutputRow.AttachmentCaption); AutomationProperties.SetAutomationId(files, "Output.Attachments"); parent.Children.Add(files);
        files.AllowDrop = true;
        Point start = default; ImageOutputRow? dragged = null, pressed = null; bool dragGesture = false;
        ImageOutputRow? RowAt(object? source)
        {
            var container = source is DependencyObject element ? ItemsControl.ContainerFromElement(files, element) as ListBoxItem : null;
            return container?.Content as ImageOutputRow;
        }
        files.PreviewMouseLeftButtonDown += (_, args) =>
        {
            start = args.GetPosition(files); dragGesture = false;
            pressed = args.ClickCount == 1 ? RowAt(files.InputHitTest(start)) : null; dragged = pressed;
        };
        files.PreviewMouseLeftButtonUp += (_, args) =>
        {
            var clicked = pressed; pressed = dragged = null;
            if (model.CanEdit && !dragGesture && clicked is not null && model.Items.Contains(clicked) &&
                ReferenceEquals(files.SelectedItem, clicked) && ReferenceEquals(RowAt(files.InputHitTest(args.GetPosition(files))), clicked))
                tabs.SelectedIndex = 0;
        };
        files.PreviewMouseMove += (_, args) =>
        {
            if (!model.CanEdit || dragged is null || args.LeftButton != MouseButtonState.Pressed) return;
            var point = args.GetPosition(files);
            if (Math.Abs(point.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var row = dragged; pressed = dragged = null; dragGesture = true;
            DragDrop.DoDragDrop(files, new DataObject(typeof(ImageOutputRow), row), DragDropEffects.Move);
        };
        files.DragOver += (_, args) =>
        {
            args.Effects = model.CanEdit && args.Data.GetData(typeof(ImageOutputRow)) is ImageOutputRow row && model.Items.Contains(row)
            ? DragDropEffects.Move : DragDropEffects.None; args.Handled = true;
        };
        files.Drop += (_, args) =>
        {
            if (args.Data.GetData(typeof(ImageOutputRow)) is not ImageOutputRow row) return;
            model.MoveBefore(row, RowAt(args.OriginalSource)); RefreshFiles(); args.Handled = true;
        };
        files.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter && files.SelectedItem is ImageOutputRow) { tabs.SelectedIndex = 0; args.Handled = true; return; }
            if (Keyboard.Modifiers != ModifierKeys.Control || args.Key is not (Key.Up or Key.Down) || files.SelectedItem is not ImageOutputRow row) return;
            model.Selected = row; model.Move(args.Key == Key.Up ? -1 : 1); RefreshFiles(); files.SelectedItem = row; args.Handled = true;
        };
    }
    private async Task AddDocumentAsync()
    {
        if (!model.CanEdit || ChooseDocument is null) return;
        var picked = await ChooseDocument(this, lifetime.Token);
        if (picked is not null) await model.AddDocumentsAsync(picked.Context, [picked.Document.DocumentId]);
    }
    private async Task AddFileAsync()
    {
        if (!model.CanEdit || RegisterFile is null) return;
        var path = CancellableEditorFilePicker.Select(this, lifetime.Token, "Добавить файлы"); if (path is null) return;
        using var registered = RegisterFile(path); await model.AddFileAsync(registered.Selection, System.IO.Path.GetFileName(path), OutputLocalProvenance.FreeFile);
    }
    private Task RenameOutputAsync(ImageOutputRow row) => RunViewActionAsync(async () =>
    {
        if (renameWindow is { } existing) { if (existing.IsVisible) existing.Activate(); return; }
        var previousFocus = Keyboard.FocusedElement;
        using var session = model.BeginRename(row); if (session is null) return;
        var dialog = new OutputNameWindow(session.OriginalName, row.Source.Initial.Name.AutomaticBaseName) { Owner = this };
        renameWindow = dialog;
        var root = (FrameworkElement)Content; bool wasEnabled = root.IsEnabled; root.IsEnabled = false;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, session.Cancellation);
        try
        {
            var result = dialog.PickAsync(); await OwnedWindowRequest.ObserveAsync(dialog, result, cancellation.Token);
            if (await result is { } selected && !closing) session.TryCommit(selected);
        }
        finally
        {
            await dialog.CloseOwnedAsync(); renameWindow = null; root.IsEnabled = wasEnabled;
            session.Dispose(); UpdateState();
            if (!closing && IsVisible)
            {
                Activate();
                if (previousFocus is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } focus) focus.Focus();
                else tree.Focus();
            }
        }
    });
    private void RebuildTree()
    {
        bool restoreFocus = tree.IsKeyboardFocusWithin;
        var oldFocus = Keyboard.FocusedElement;
        bool restoreCheck = Keyboard.FocusedElement is CheckBox;
        FrameworkElement? focusTarget = null;
        changing = true;
        try
        {
            tree.Items.Clear();
            foreach (string refusal in model.Refusals) tree.Items.Add(new TreeViewItem { Header = refusal, IsEnabled = false });
            foreach (var group in model.Items.GroupBy(x => x.DocumentIdentity))
            {
                string caption = group.First().DocumentCaption;
                if (model.Items.Any(x => x.DocumentCaption == caption && x.DocumentIdentity != group.Key))
                    caption += group.Key.ArchiveDocumentId is { } id ? $" (#{id})" :
                        $" ({model.Items.Select(x => x.DocumentIdentity).Distinct().ToList().IndexOf(group.Key) + 1})";
                var document = new TreeViewItem { Header = caption, Tag = group.Key, IsExpanded = true };
                foreach (var row in group)
                {
                    row.PropertyChanged -= RowChanged; row.PropertyChanged += RowChanged;
                    var check = new CheckBox { Content = row.Caption, IsEnabled = row.Editor is not null };
                    check.SetBinding(CheckBox.IsCheckedProperty, Edit(nameof(row.Included), row));
                    var image = new TreeViewItem { Header = check, Tag = row, IsSelected = row == model.Selected }; document.Items.Add(image);
                    if (row == model.Selected) focusTarget = restoreCheck ? check : image;
                }
                tree.Items.Add(document);
            }
            RefreshFiles(); if (model.Selected is { } selected) ShowImage(selected);
            if (restoreFocus && focusTarget is { } target)
                target.Loaded += (_, _) => { if (IsActive && (tree.IsKeyboardFocusWithin || Keyboard.FocusedElement is null || ReferenceEquals(Keyboard.FocusedElement, oldFocus))) target.Focus(); };
        }
        finally { changing = false; }
    }
    private void RefreshFiles()
    { changing = true; files.ItemsSource = model.Items.Where(x => x.Included).ToArray(); files.SelectedItem = null; changing = false; }
    private void RowChanged(object? sender, PropertyChangedEventArgs args)
    {
        RefreshFiles(); UpdateState();
    }
    private void ShowImage(ImageOutputRow row)
    {
        changing = true;
        try
        {
            if (row.Editor is null)
            {
                var unavailable = new OutputEditorChrome().Unavailable(row.Source.Refusal);
                ObserveUnavailableLayout(unavailable); editorHost.Content = unavailable; return;
            }
            if (!imageSurfaces.TryGetValue(row, out var surface))
            {
                surface = new DocumentEditorSurface(row.Editor, logging, outputCopy: true); imageSurfaces.Add(row, surface); surfaces.Add(surface);
                surface.ConfigureOutputName(row, () => RenameOutputAsync(row));
                surface.ConfigureOutputParameters(current => BuildImageOptions(row, current),
                    () => !closing && model.CanEdit && ReferenceEquals(model.Selected, row) && model.Items.Contains(row));
                surface.OutputMinimumWidthChanged += () => constrainOutputWidth?.Invoke();
                surface.SizeChanged += (_, _) => constrainOutputWidth?.Invoke();
                surface.Loaded += (_, _) => constrainOutputWidth?.Invoke();
            }
            editorHost.Content = surface;
        }
        finally { changing = false; }
    }
    private void ObserveUnavailableLayout(FrameworkElement editor)
    {
        if (editor is not OutputEditorLayout layout) return;
        layout.MinimumContentWidthChanged += () => constrainOutputWidth?.Invoke();
        layout.SizeChanged += (_, _) => constrainOutputWidth?.Invoke();
        layout.Loaded += (_, _) => constrainOutputWidth?.Invoke();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        foreach (var (row, surface) in imageSurfaces)
            if (!ReferenceEquals(model.Selected, row) || !model.CanEdit) surface.CloseOutputMenus();
        UpdateState();
    }
    private void UpdateState()
    {
        status.Text = model.Status; status.Visibility = string.IsNullOrEmpty(status.Text) ? Visibility.Collapsed : Visibility.Visible; tree.IsEnabled = editorBody.IsEnabled = model.CanEdit;
        files.IsEnabled = model.CanEdit; foreach (var input in transportInputs) input.IsEnabled = model.CanEdit;
        checkSend.Visibility = model.Mail?.Receipt?.State == DeliveryState.Unknown ? Visibility.Visible : Visibility.Collapsed;
        checkSend.IsEnabled = !model.IsBusy;
        receipts.Visibility = model.Receipts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        execute.IsEnabled = model.CanEdit;
        if (model.Selected is null) editorHost.Content = emptyEditor;
        else if (model.Selected is { } row && !ReferenceEquals(editorHost.Content, imageSurfaces.GetValueOrDefault(row))) ShowImage(row);
    }
    /// <summary>Completes only after the actual window and its owned workflows close.</summary>
    public Task ShowAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing && !allowClose) Close(); await shutdown; if (!allowClose) throw new DocumentContentException("Освобождение ресурсов не завершено."); await completion.Task; }
    /// <inheritdoc />
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; lifetime.Cancel(); model.Cancel(); shutdown = CloseCoreAsync(); await shutdown;
    }
    private async Task CloseCoreAsync()
    {
        try
        {
            await Task.WhenAll(viewActions.ToArray());
            foreach (var surface in surfaces) await surface.DisposeAsync();
            await model.DisposeAsync(); model.PropertyChanged -= Changed; allowClose = true;
            await Dispatcher.InvokeAsync(Close, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch { status.Text = "Освобождение ресурсов не завершено. Повторите закрытие."; status.Visibility = Visibility.Visible; closing = false; IsEnabled = true; }
    }
}
