using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentWindow
{
    private readonly Dictionary<string, DocumentMenuCommand61> menuCommands61 = [];
    private readonly Dictionary<string, Func<DocumentWindowAction61, Task>> menuOperations61 = [];
    private DocumentWindowMenuPorts61? menuPorts61;
    private Menu? documentMenu61;
    private MenuItem? documentRoot61, notesRoot61;
    private Panel? actionToolbar61;
    internal bool HasMenuAction61 => actionHeld;
    internal void NotifyMenu61() { if (!closing) UpdateActions(); }
    internal void RunCapturedMenu61(DocumentWindowAction61 capture, Func<Task> action)
    {
        if (closing || actionHeld || !capture.IsCurrent()) return;
        actionHeld = true; UpdateActions(); actionTask = RunActionAsync(action);
    }

    internal void ConfigureMenu61(DocumentWindowMenuPorts61 ports)
    {
        if (closing || menuPorts61 is not null) throw new InvalidOperationException("Configure document menu once before loading.");
        menuPorts61 = ports;
        foreach (var (id, action) in ports.Actions) RegisterMenuAction61(id, action);
        if (actionToolbar61 is { } toolbar)
            foreach (var (id, text) in new[] { ("Menu.Print", "Печать"), ("Menu.Email", "Отправить документ по эл.почте"),
                ("Menu.ArchiveImageOutput", "Отправить документ на выгрузку"), ("Menu.LinkDocument", "Связи документа") })
                if (menuCommands61.TryGetValue(id, out var command))
                {
                    var button = new Button { Command = command, Margin = new Thickness(3) };
                    CommandIcons.Toolbar(button, id, text); AutomationProperties.SetAutomationId(button, "Document." + id[5..]); toolbar.Children.Add(button);
                }
        UpdateActions();
    }

    private DocumentMenuCommand61 RegisterMenuAction61(string id, Func<DocumentWindowAction61, Task> action)
    {
        menuOperations61[id] = action;
        if (!menuCommands61.TryGetValue(id, out var command))
        {
            command = new(() => CanMenuAction61(id), () => BeginMenuAction61(id)); menuCommands61.Add(id, command);
        }
        return command;
    }
    private bool CanMenuAction61(string id)
    {
        bool available = menuOperations61.ContainsKey(id);
        if (menuPorts61?.Capabilities.GetValueOrDefault(id) is { } capability)
            available &= capability(controller.Preview.SelectedImage, controller.Preview.SelectedVariant);
        if (id == "Menu.AddForm" && menuPorts61?.CanAddForm is { } canAdd) available &= canAdd();
        if (id == "Archive.EndWork") available &= menuPorts61?.InWork?.Invoke() == true;
        if (id == "Archive.WorkPlaces") available &= menuPorts61?.InWork?.Invoke() == true;
        if (id == "Archive.AddToWork") available &= menuPorts61?.InWork?.Invoke() == false;
        if (id == "Document.CopyLink") available &= menuPorts61?.HttpLink?.Invoke() is not null;
        if (id == "Menu.Print") available &= controller.Preview.SelectedImage is not null || controller.Preview.SelectedVariant?.Kind == ContentVariantKind.ElectronicData;
        return DocumentMenu61.CanInvoke(!closing, controller.CanOpenActions && !controller.Preview.IsContentBusy &&
            !controller.Preview.IsBusy && !controller.Preview.IsTransitionBusy, actionHeld, available);
    }
    private DocumentWindowAction61? CaptureMenuAction61()
    {
        if (closing || !controller.CanOpenActions || controller.Details is not { } details) return null;
        var image = controller.Preview.SelectedImage; var variant = controller.Preview.SelectedVariant; int page = controller.Preview.PageIndex;
        bool Current() => !closing && controller.CanOpenActions && ReferenceEquals(details, controller.Details) &&
            controller.Preview.SelectedImage == image && controller.Preview.SelectedVariant == variant && controller.Preview.PageIndex == page &&
            !controller.Preview.IsContentBusy && !controller.Preview.IsTransitionBusy;
        return new(this, controller.Context, controller.DocumentId, details, image, variant, page, actionLifetime.Token, Current,
            factory => ShowMenuWindow61Async(factory, Current));
    }
    private void BeginMenuAction61(string id)
    {
        if (!CanMenuAction61(id) || CaptureMenuAction61() is not { } capture || !menuOperations61.TryGetValue(id, out var action)) return;
        actionHeld = true; UpdateActions();
        actionTask = RunActionAsync(async () => { if (capture.IsCurrent()) await action(capture); });
    }
    private async Task ShowMenuWindow61Async(Func<CancellationToken, Task<Window>> factory, Func<bool> current)
    {
        actionLifetime.Token.ThrowIfCancellationRequested(); if (!current()) return;
        var view = await factory(actionLifetime.Token);
        activeAction = view;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        view.Closed += (_, _) => closed.TrySetResult();
        view.Owner = this;
        if (closing || actionLifetime.IsCancellationRequested || !current())
        {
            if (view is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else view.Close();
            await closed.Task; return;
        }
        try { view.Show(); await OwnedWindowRequest.ObserveAsync(view, closed.Task, actionLifetime.Token); }
        finally
        {
            if (view is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else view.Close();
            await closed.Task;
        }
    }
    private void BuildMenu61(DockPanel root)
    {
        var menu = documentMenu61 = new Menu(); AutomationProperties.SetAutomationId(menu, "Document.Menu");
        documentRoot61 = new() { Header = "Документ" }; AutomationProperties.SetAutomationId(documentRoot61, "Menu.Document"); menu.Items.Add(documentRoot61);
        notesRoot61 = new() { Header = "Заметки" }; AutomationProperties.SetAutomationId(notesRoot61, "Menu.Notes"); menu.Items.Add(notesRoot61);
        var links = new MenuItem { Header = "Связать..." }; AutomationProperties.SetAutomationId(links, "Menu.Link"); menu.Items.Add(links);
        menu.AddHandler(MenuItem.SubmenuOpenedEvent, new RoutedEventHandler((_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, documentRoot61)) RebuildDocumentMenu61();
            else if (ReferenceEquals(e.OriginalSource, notesRoot61)) RebuildNotesMenu61();
            else if (ReferenceEquals(e.OriginalSource, links))
            {
                links.Items.Clear(); AddMenu61(links, "Menu.LinkDocument", "с документом в архиве");
            }
        }));
        RebuildDocumentMenu61(); RebuildNotesMenu61();
        DockPanel.SetDock(menu, Dock.Top); root.Children.Insert(0, menu);
        PreviewKeyDown += (_, args) =>
        {
            if (args.Handled || args.IsRepeat) return;
            Key key = args.Key == Key.System ? args.SystemKey : args.Key;
            if (TryExecuteDocumentMenuShortcut61(key, Keyboard.Modifiers, args.OriginalSource)) args.Handled = true;
        };
    }
    private bool TryExecuteDocumentMenuShortcut61(Key key, ModifierKeys modifiers, object source)
    {
        if (closing || source is TextBoxBase or PasswordBox or ComboBox) return false;
        string? id = menuCommands61.Keys.FirstOrDefault(id => DocumentMenu61.Gesture(id) is { } gesture && gesture.Key == key && gesture.Modifiers == modifiers);
        if (id is null || !CanMenuAction61(id)) return false;
        menuCommands61[id].Execute(null); return true;
    }
    private void AddMenu61(MenuItem parent, string id, string caption)
    {
        var command = menuCommands61.GetValueOrDefault(id);
        var item = DocumentMenu61.Add(parent, id, caption, command);
        if (command is null) item.ToolTip = "Для этого действия не подключён обработчик текущего окна.";
    }
    private void RebuildDocumentMenu61()
    {
        if (documentRoot61 is not { } root) return; root.Items.Clear();
        var editor = surface.ActiveEditorSurface?.CaptureListMenuCommands60();
        foreach (var (id, caption) in DocumentMenu61.DocumentActions)
        {
            if (id is "Menu.Save") continue; // Исходный SubForm скрывает Save для сохранённого документа БД.
            if (id == "Menu.RemoveFound" && controller.Context is not FoundDocumentContext) continue;
            if (id is "Editor.Menu.SavePart" or "Editor.Menu.Delete" or "Archive.AddToWork") Separate61(root);
            if (id.StartsWith("Editor.", StringComparison.Ordinal))
            {
                // Редактор владеет проверками версии, страницы и выделения. Подстановка редактора другого окна запрещена.
                if (editor?.GetValueOrDefault(id) is { } command) DocumentMenu61.Add(root, id, caption, command);
                else if (controller.Preview.SelectedImage is not null && id is "Editor.Menu.SavePart" or "Editor.Menu.Delete")
                {
                    var item = DocumentMenu61.Add(root, id, caption, null);
                    item.ToolTip = "Действие доступно в редакторе изображения этого окна.";
                }
                continue;
            }
            bool? inWork = menuPorts61?.InWork?.Invoke();
            if (id == "Archive.AddToWork" && inWork == true || id is "Archive.WorkPlaces" or "Archive.EndWork" && inWork == false) continue;
            if (id is "Menu.AddForm" or "Menu.Properties" or "Menu.Email") Separate61(root);
            AddMenu61(root, id, caption);
            if (id == "Menu.NativeRendition" && CaptureMenuAction61() is { } capture && menuPorts61?.TypedChildren?.Invoke(capture) is { } typed) root.Items.Add(typed);
            if (id == "Menu.Properties")
            {
                foreach (var (key, text) in new[] { ("Document.CopyId", "Копировать код документа"), ("Document.CopyName", "Копировать название документа"), ("Document.CopyLink", "Копировать ссылку на документ") }) AddMenu61(root, key, text);
                if (CaptureMenuAction61() is { } personCapture && menuPorts61?.PersonFolder?.Invoke(personCapture.IsCurrent) is { } person)
                { Separate61(root); root.Items.Add(person); }
            }
        }
    }
    private void RebuildNotesMenu61()
    {
        if (notesRoot61 is not { } notes) return; notes.Items.Clear();
        var editor = surface.ActiveEditorSurface?.CaptureListMenuCommands60();
        var noteBar = DocumentMenu61.Add(notes, "Menu.NoteBar", "Панель заметок", new DocumentMenuCommand61(() => !closing,
            () => { if (preferences is { } owner) { owner.SetLayout(owner.Current.Layout with { ShowNoteBar = !owner.Current.Layout.ShowNoteBar }); surface.ApplyLoadPreferences(); } }));
        noteBar.IsEnabled = preferences is not null;
        Separate61(notes);
        foreach (var (id, text) in new[] { ("Editor.Menu.Create.Marker", "Заметка-маркер"), ("Editor.Menu.Create.Frame", "Заметка-рамка"),
            ("Editor.Menu.Create.Text", "Заметка-текст"), ("Editor.Menu.Create.Note", "Заметка-текст с фоном"),
            ("Preview.Stamp", "Штамп"), ("Preview.DSP", "Для использования внутри компании"),
            ("Editor.Menu.Annotation.Hide", "Не показывать"), ("Editor.Menu.Annotation.Show", "Показывать все") })
        {
            if (id is "Preview.Stamp" or "Editor.Menu.Annotation.Hide") Separate61(notes);
            DocumentMenu61.Add(notes, id, text, editor?.GetValueOrDefault(id) ?? surface.FindViewCommand(id),
                id == "Preview.Stamp" ? DocumentSignatureKind.Stamp : id == "Preview.DSP" ? DocumentSignatureKind.Internal : null);
        }
        var own = DocumentMenu61.Add(notes, "Editor.Menu.Annotation.Own", "Только свои", editor?.GetValueOrDefault("Editor.Menu.Annotation.Own"));
        notes.Items.Remove(own); notes.Items.Insert(notes.Items.Count - 1, own);
    }
    private static void Separate61(MenuItem root) { if (root.Items.Count > 0 && root.Items[^1] is not Separator) root.Items.Add(new Separator()); }
}
