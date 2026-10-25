using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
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
    private readonly TextBox name = new(), pages = new();
    private readonly ComboBox pageMode = new();
    private readonly DockPanel editorBody = new();
    private FrameworkElement imageOptions = null!;
    private FrameworkElement emptyEditor = null!;
    private bool changing, closing, allowClose;
    private Task shutdown = Task.CompletedTask;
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
        Width = 800; Height = 600; MinWidth = 650; MinHeight = 450; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, model.Mode == OutputTransport.Email ? "B15.Compose" : "ArchiveOutput.Window");
        var root = new DockPanel { Margin = new Thickness(4) }; Content = root;
        var tools = new ToolBar { Padding = new Thickness(0), BorderThickness = new Thickness(0) };
        tools.Items.Add(Action("Добавить документы…", "Output.AddDocuments", AddDocumentAsync));
        if (model.Mode == OutputTransport.Email || model.AllowLocalFiles)
            tools.Items.Add(Action("Добавить файлы…", "Output.AddFiles", AddFileAsync));
        DockPanel.SetDock(tools, Dock.Top); root.Children.Add(tools);
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        receipts.ItemsSource = model.Receipts; receipts.Visibility = Visibility.Collapsed; DockPanel.SetDock(receipts, Dock.Bottom); root.Children.Add(receipts);
        body.ColumnDefinitions.Add(new() { Width = new GridLength(250), MinWidth = 75 });
        body.ColumnDefinitions.Add(new() { Width = new GridLength(5) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 350 });
        AutomationProperties.SetAutomationId(tree, "Output.Images"); tree.SelectedItemChanged += (_, _) =>
        { if (!changing && tree.SelectedItem is TreeViewItem { Tag: ImageOutputRow row }) { model.Selected = row; ShowImage(row); } };
        body.Children.Add(tree);
        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext, ShowsPreview = true };
        Grid.SetColumn(splitter, 1); body.Children.Add(splitter); Grid.SetColumn(tabs, 2); body.Children.Add(tabs); root.Children.Add(body);
        AutomationProperties.SetAutomationId(tabs, "Output.Tabs");
        var editTab = new TabItem { Header = "Редактирование", Content = editorBody }; tabs.Items.Add(editTab);
        var options = new DockPanel { Margin = new Thickness(3) }; imageOptions = options; DockPanel.SetDock(options, Dock.Top); editorBody.Children.Add(options);
        var parameters = new StackPanel { Orientation = Orientation.Horizontal };
        parameters.Children.Add(Action("Применить к выбранным", "Output.ApplySelectedImages", () => ApplyParametersAsync(false)));
        parameters.Children.Add(Action("Применить ко всем", "Output.ApplyAllImages", () => ApplyParametersAsync(true)));
        DockPanel.SetDock(parameters, Dock.Bottom); options.Children.Add(parameters);
        var naming = new DockPanel(); DockPanel.SetDock(naming, Dock.Top); options.Children.Add(naming);
        naming.Children.Add(new TextBlock { Text = "Имя файла:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3) });
        AutomationProperties.SetAutomationId(name, "Output.Name"); name.MinWidth = 100; naming.Children.Add(name);
        name.TextChanged += (_, _) => { if (!changing && model.Selected is { } row) row.Name = name.Text; };
        var range = new DockPanel(); options.Children.Add(range);
        pageMode.ItemsSource = new[] { new PageChoice(ImageOutputPageMode.All, "Все страницы"), new PageChoice(ImageOutputPageMode.Span, "Диапазон"), new PageChoice(ImageOutputPageMode.List, "Список страниц") };
        pageMode.DisplayMemberPath = nameof(PageChoice.Caption); pageMode.SelectedValuePath = nameof(PageChoice.Value);
        AutomationProperties.SetAutomationId(pageMode, "Output.PageMode"); pageMode.MinWidth = 140; DockPanel.SetDock(pageMode, Dock.Left); range.Children.Add(pageMode);
        pageMode.SelectionChanged += (_, _) => { if (!changing && model.Selected is { } row && pageMode.SelectedValue is ImageOutputPageMode value) { row.PageMode = value; pages.IsEnabled = model.CanEdit && value != ImageOutputPageMode.All; } };
        AutomationProperties.SetAutomationId(pages, "Output.Pages"); pages.ToolTip = "Диапазон: 2-4. Список: 1,3,5."; range.Children.Add(pages);
        pages.TextChanged += (_, _) => { if (!changing && model.Selected is { } row) row.Pages = pages.Text; };
        editorBody.Children.Add(editorHost);
        editorHost.Content = emptyEditor = new OutputEditorChrome().Unavailable("Выберите изображение.");
        var transport = new DockPanel();
        var commands = new StackPanel { Orientation = Orientation.Horizontal };
        execute = Action(model.Mode == OutputTransport.Email ? "Отправить" : "Выгрузить", model.Mode == OutputTransport.Email ? "B15.Send" : "ArchiveOutput.Save", model.ExecuteAsync);
        commands.Children.Add(execute); commands.Children.Add(Action("Отмена", "Output.Cancel", () => { if (model.IsBusy) model.Cancel(); else Close(); return Task.CompletedTask; }));
        checkSend = Action("Проверить отправку", "B15.Reconcile", model.CheckSendAsync); checkSend.Visibility = Visibility.Collapsed; commands.Children.Add(checkSend);
        DockPanel.SetDock(commands, Dock.Top); transport.Children.Add(commands);
        if (model.Mode == OutputTransport.Email) BuildMail(transport); else BuildDisk(transport);
        tabs.Items.Add(new TabItem { Header = model.Mode == OutputTransport.Email ? "Отправка" : "Выгрузка", Content = transport });
        tabs.SelectedIndex = 1;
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
            catch (Exception) { status.Text = "Действие не завершено. Проверьте выбранные параметры."; completion.TrySetResult(); }
            finally { viewActions.Remove(completion.Task); }
        }
    }
    private async Task ApplyParametersAsync(bool allImages)
    {
        if (!model.CanEdit) return;
        var capture = model.CaptureParameters(allImages);
        using var choices = new EditorOutputOptionsDialogViewModel(capture.TemplateEditor, capture.Template);
        var dialog = new EditorOutputOptionsWindow(choices) { Owner = this };
        var root = (FrameworkElement)Content; root.IsEnabled = false;
        try
        {
            await OwnedWindowRequest.ObserveAsync(dialog, dialog.PickAsync(), lifetime.Token);
            if (dialog.Result is { } result) await model.ApplyParametersAsync(capture, result.Options);
        }
        finally { if (dialog.IsVisible) dialog.Close(); root.IsEnabled = true; UpdateState(); }
    }
    private void BuildDisk(DockPanel transport)
    {
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); transport.Children.Add(header);
        transportInputs.Add(header);
        var directory = new TextBox { Margin = new Thickness(3) }; directory.SetBinding(TextBox.TextProperty, Edit(nameof(model.Directory), model));
        AutomationProperties.SetAutomationId(directory, "ArchiveOutput.Directory");
        header.Children.Add(FeatureUi.Row("Путь…", FilesystemPathField.WithFolderPicker(this, directory, "ArchiveOutput.BrowseDirectory")));
        var reason = new TextBox { Margin = new Thickness(3) }; reason.SetBinding(TextBox.TextProperty, Edit(nameof(model.Reason), model));
        AutomationProperties.SetAutomationId(reason, "ArchiveOutput.Reason"); header.Children.Add(FeatureUi.Row("Причина:", reason));
        var overwrite = new CheckBox { Content = "Заменять существующие файлы", Margin = new Thickness(4) };
        overwrite.SetBinding(CheckBox.IsCheckedProperty, Edit(nameof(model.OverwriteFiles), model)); AutomationProperties.SetAutomationId(overwrite, "Output.OverwriteFiles"); header.Children.Add(overwrite);
        AddAttachmentList(transport);
    }
    private void BuildMail(DockPanel transport)
    {
        if (model.Mail is not { } mail) return;
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); transport.Children.Add(header);
        transportInputs.Add(header);
        if (mail.Senders.Length > 1)
        {
            var sender = new ComboBox { ItemsSource = mail.Senders, DisplayMemberPath = nameof(MailRecipient.Address), Margin = new Thickness(3) };
            sender.SetBinding(ComboBox.SelectedItemProperty, Edit(nameof(mail.Sender), mail)); AutomationProperties.SetAutomationId(sender, "B15.From");
            header.Children.Add(FeatureUi.Row("От:", sender));
        }
        var recipients = new DockPanel();
        var choose = Action("Кому…", "B15.ChooseRecipient", async () =>
        {
            if (ChooseRecipient is null) return;
            var chosen = await ChooseRecipient(this, lifetime.Token); if (chosen is not null) mail.AddRecipient(chosen);
        }); DockPanel.SetDock(choose, Dock.Right); recipients.Children.Add(choose);
        var to = new TextBox { Margin = new Thickness(3) }; to.SetBinding(TextBox.TextProperty, Edit(nameof(mail.To), mail)); AutomationProperties.SetAutomationId(to, "B15.To"); recipients.Children.Add(to);
        header.Children.Add(FeatureUi.Row("Кому:", recipients));
        var subject = new TextBox { Margin = new Thickness(3) }; subject.SetBinding(TextBox.TextProperty, Edit(nameof(mail.Subject), mail)); AutomationProperties.SetAutomationId(subject, "B15.Subject");
        header.Children.Add(FeatureUi.Row("Тема:", subject));
        var attachments = new DockPanel { Height = 115 }; DockPanel.SetDock(attachments, Dock.Top); transport.Children.Add(attachments); AddAttachmentList(attachments);
        if (mail.ResponseContext is { Forward: true } response && !response.OriginalAttachments.IsEmpty)
        {
            var inherited = new ListBox { ItemsSource = response.OriginalAttachments, DisplayMemberPath = nameof(MailMessageAttachment.Name), MaxHeight = 70 };
            DockPanel.SetDock(inherited, Dock.Top); transport.Children.Add(inherited);
        }
        var bodyEditor = new MailRichTextEditor(mail.HtmlBody, html => mail.HtmlBody = html, mail.InlineResources); transportInputs.Add(bodyEditor); transport.Children.Add(bodyEditor);
    }
    private void AddAttachmentList(DockPanel parent)
    {
        var caption = new TextBlock { Text = model.Mode == OutputTransport.Email ? "Вложения:" : "Файлы:", Margin = new Thickness(4) };
        DockPanel.SetDock(caption, Dock.Top); parent.Children.Add(caption);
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
    private void RowChanged(object? sender, PropertyChangedEventArgs args) { RefreshFiles(); UpdateState(); }
    private void ShowImage(ImageOutputRow row)
    {
        changing = true;
        try
        {
            name.Text = row.Name; pages.Text = row.Pages; pageMode.SelectedValue = row.PageMode;
            if (row.Editor is null) { editorHost.Content = new OutputEditorChrome().Unavailable(row.Source.Refusal); return; }
            if (!imageSurfaces.TryGetValue(row, out var surface))
            {
                surface = new DocumentEditorSurface(row.Editor, logging, outputCopy: true); imageSurfaces.Add(row, surface); surfaces.Add(surface);
            }
            editorHost.Content = surface;
        }
        finally { changing = false; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => UpdateState();
    private void UpdateState()
    {
        status.Text = model.Status; tree.IsEnabled = editorBody.IsEnabled = model.CanEdit;
        imageOptions.IsEnabled = model.CanEdit && model.Selected?.Editor is not null;
        files.IsEnabled = model.CanEdit; foreach (var input in transportInputs) input.IsEnabled = model.CanEdit;
        checkSend.Visibility = model.Mail?.Receipt?.State == DeliveryState.Unknown ? Visibility.Visible : Visibility.Collapsed;
        checkSend.IsEnabled = !model.IsBusy;
        receipts.Visibility = model.Receipts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        execute.IsEnabled = model.CanEdit; pages.IsEnabled = model.CanEdit && model.Selected?.PageMode != ImageOutputPageMode.All;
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
        catch { status.Text = "Освобождение ресурсов не завершено. Повторите закрытие."; closing = false; IsEnabled = true; }
    }
}
