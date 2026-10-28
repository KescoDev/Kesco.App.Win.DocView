using System.Collections.Immutable;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source-shaped page/thumbnail menus using the same observed commands and captured local scope.</summary>
internal sealed partial class DocumentEditorSurface
{
    private Func<Func<bool>, FrameworkElement>? outputParameters;
    private Func<bool>? outputParametersCurrent;
    /// <summary>Adds output-row choices to both actual working-area menus without replacing editor commands.</summary>
    internal void ConfigureOutputParameters(Func<Func<bool>, FrameworkElement> build, Func<bool> current)
    { outputParameters = build; outputParametersCurrent = current; }
    /// <summary>Ends detached working-area popups when their output row loses its owner scope.</summary>
    internal void CloseOutputMenus()
    { page.ContextMenu?.SetCurrentValue(ContextMenu.IsOpenProperty, false); thumbnails.ContextMenu?.SetCurrentValue(ContextMenu.IsOpenProperty, false); }
    private void ConfigureMenus(
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? download,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? saveAs,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? mail,
        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? print)
    {
        var menu = new ContextMenu(); page.ContextMenu = menu;
        AutomationProperties.SetAutomationId(menu, "Editor.PageMenu");
        var rows = new ContextMenu(); thumbnails.ContextMenu = rows;
        AutomationProperties.SetAutomationId(rows, "Editor.ThumbnailMenu");
        Guid? capturedPage = null, capturedAnnotation = null; long revision = -1; ImmutableHashSet<Guid> selected = [];
        EditorCropIntent? fragment = null;
        var outputScopes = new Dictionary<ContextMenu, (MenuItem Item, Func<bool> Current)>();
        refreshers.Add(() => { foreach (var scope in outputScopes.Values) scope.Item.IsEnabled = scope.Current(); });
        bool Current() => editor.IsRevisionCurrent(revision) && editor.ActivePage?.Id == capturedPage &&
            editor.SelectedAnnotation?.Id == capturedAnnotation && selected.SetEquals(editor.SelectedPages);
        void Capture()
        {
            capturedPage = editor.ActivePage?.Id; revision = editor.State?.Graph.Revision ?? -1;
            capturedAnnotation = editor.SelectedAnnotation?.Id;
            selected = editor.SelectedPages.ToImmutableHashSet(); fragment = page.Selection.CropIntent;
        }
        void Open(ContextMenu target)
        {
            Capture(); foreach (var command in localCommands) command.NotifyCanExecuteChanged();
            foreach (var old in target.Items.OfType<MenuItem>().Where(item => AutomationProperties.GetAutomationId(item) == "Output.ImageParameters").ToArray())
                target.Items.Remove(old);
            outputScopes.Remove(target);
            if (!outputCopy || outputParameters is null) return;
            // An independent opening stamp prevents a later menu opening from renewing an old popup.
            var pageId = capturedPage; var annotationId = capturedAnnotation; long openingRevision = revision; var openingSelection = selected;
            bool CurrentOutput() => !closing && editor.CanEdit && outputParametersCurrent?.Invoke() == true &&
                editor.IsRevisionCurrent(openingRevision) && editor.ActivePage?.Id == pageId &&
                editor.SelectedAnnotation?.Id == annotationId && openingSelection.SetEquals(editor.SelectedPages);
            var parameters = new MenuItem { Header = "Параметры изображения", StaysOpenOnClick = true, IsEnabled = CurrentOutput() };
            AutomationProperties.SetAutomationId(parameters, "Output.ImageParameters");
            parameters.Items.Add(new MenuItem { Header = outputParameters(CurrentOutput), StaysOpenOnClick = true });
            outputScopes[target] = (parameters, CurrentOutput);
            target.Items.Insert(0, parameters);
        }
        menu.Opened += (_, _) => Open(menu);
        rows.Opened += (_, _) => Open(rows);
        void Output(string caption, string icon, string prefix, Func<DocumentEditorViewModel, bool, CancellationToken, Task>? operation, bool transport = false)
        {
            if (operation is null) return;
            // Both menus borrow the same guarded commands; only visual MenuItems are duplicated.
            // Output callbacks include owned review dialogs; individual IO remains bounded by its adapters.
            var all = Local(ct => operation(editor, false, ct), () => Current() && (transport ? CanTransport(false) : editor.CanEdit), finiteAction: false);
            var chosen = Local(ct => operation(editor, true, ct), () => Current() && (transport ? CanTransport(true) : editor.CanEdit && editor.SelectedPages.Any(id => editor.FindPage(id)?.IsIncluded == true)), finiteAction: false);
            foreach (var parent in new[] { menu, rows })
            {
                var group = new MenuItem { Header = caption, Icon = CommandIcons.Create(icon) };
                AutomationProperties.SetAutomationId(group, prefix + ".Menu");
                foreach (var (text, id, command) in new[] { ("Текущую редакцию…", prefix + "All", all), ("Выбранные страницы…", prefix + "Selected", chosen) })
                {
                    var item = new MenuItem { Header = text, Command = command };
                    AutomationProperties.SetAutomationId(item, id); DesktopLanguagePresentation.Mark(item, HeaderedItemsControl.HeaderProperty); group.Items.Add(item);
                }
                DesktopLanguagePresentation.Mark(group, HeaderedItemsControl.HeaderProperty); parent.Items.Add(group);
            }
        }
        var saveCurrent = Local(ct => nativeSave!(editor, ct), () => Current() && editor.ArchiveKey is not null &&
            nativeSave is not null && editor.CanEdit && editor.State?.Graph.IsDirty == true, finiteAction: false);
        foreach (var parent in new[] { menu, rows })
        {
            var item = new MenuItem { Header = "Сохранить", Icon = CommandIcons.Create("Menu.Save"), Command = saveCurrent };
            AutomationProperties.SetAutomationId(item, "Editor.Save"); parent.Items.Add(item);
        }
        Output("Выгрузить", "Menu.DiskFolder", "Editor.Download", download);
        Output("Сохранить как новый документ", "Menu.Save", "Editor.NativeSave", saveAs);
        Output("Отправить по почте", "Menu.Email", "Editor.Mail", mail, transport: true);
        Output("Печать", "Menu.Print", "Editor.Print", print, transport: true);
        if (menu.Items.Count > 0) { menu.Items.Add(new Separator()); rows.Items.Add(new Separator()); }
        void Action(ContextMenu parent, string caption, string id, AsyncUiCommand command)
        {
            var guarded = Local(_ => command.ExecuteAsync(), () => Current() && command.CanExecute(null));
            var item = new MenuItem { Header = caption, Command = guarded, Icon = CommandIcons.Create(id) };
            AutomationProperties.SetAutomationId(item, id); parent.Items.Add(item);
        }
        Action(menu, "Отменить", "Editor.Menu.Undo", editor.UndoCommand); Action(menu, "Повторить", "Editor.Menu.Redo", editor.RedoCommand); menu.Items.Add(new Separator());
        foreach (var (kind, caption) in new[] { (EditingAnnotationKind.Marker, "Маркер"), (EditingAnnotationKind.Frame, "Рамка"), (EditingAnnotationKind.Text, "Текст"), (EditingAnnotationKind.Note, "Заметка") })
        {
            var command = Local(async token =>
            {
                if (fragment is not { } captured) return;
                page.FragmentMode = false; page.CancelGesture();
                using var model = EditorAnnotationDialogViewModel.Create(editor, kind, captured.SourceBounds);
                var window = new EditorAnnotationWindow(model); await ShowChildAsync(window, window.PickAsync, token);
                if (window.Result is { } intent) await editor.AddAnnotationCommand.ExecuteAsync(intent);
            }, () => Current() && editor.CanEdit && fragment is not null && editor.ActiveAnnotations is not null, finiteAction: false);
            var item = new MenuItem { Header = caption, Command = command, Icon = CommandIcons.Create("Editor.Menu.Create." + kind) }; AutomationProperties.SetAutomationId(item, "Editor.Menu.Create." + kind); menu.Items.Add(item);
        }
        var edit = new MenuItem { Header = "Изменить заметку…", Command = Local(EditAnnotationAsync, () => Current() && editor.CanEdit && editor.SelectedAnnotation?.CanEdit == true, finiteAction: false) };
        AutomationProperties.SetAutomationId(edit, "Editor.Menu.Annotation.Edit"); menu.Items.Add(edit);
        Action(menu, "Удалить заметку", "Editor.Menu.Annotation.Delete", editor.RemoveAnnotationCommand); menu.Items.Add(new Separator());
        var cropCommand = Local(_ => editor.CropCommand.ExecuteAsync(fragment), () => Current() && fragment is not null && editor.CropCommand.CanExecute(fragment));
        var cropItem = new MenuItem { Header = "Обрезать выделенный фрагмент", Command = cropCommand }; AutomationProperties.SetAutomationId(cropItem, "Editor.Menu.Crop"); menu.Items.Add(cropItem);
        Action(menu, "Убрать обрезку", "Editor.Menu.Uncrop", editor.UncropCommand);
        Action(menu, "Повернуть влево", "Editor.Menu.RotateLeft", editor.RotateCounterclockwiseCommand); Action(menu, "Повернуть вправо", "Editor.Menu.RotateRight", editor.RotateClockwiseCommand);
        Action(menu, "Отразить по горизонтали", "Editor.Menu.FlipHorizontal", editor.FlipHorizontalCommand); Action(menu, "Отразить по вертикали", "Editor.Menu.FlipVertical", editor.FlipVerticalCommand);
        menu.Items.Add(new Separator());
        void ViewAction(string caption, string id, Func<CancellationToken, Task> action, Func<bool> enabled, bool finiteAction = true)
        {
            var item = new MenuItem { Header = caption, Command = Local(action, () => Current() && enabled(), finiteAction) };
            if (id is "Editor.Menu.ZoomSelection" or "Editor.Menu.SaveFragment" or "Editor.Menu.SavePart" or "Editor.Menu.SaveSelectedAsStamp")
                DesktopLanguagePresentation.Mark(item, HeaderedItemsControl.HeaderProperty);
            AutomationProperties.SetAutomationId(item, id); menu.Items.Add(item);
        }
        ViewAction("Выбирать заметки", "Editor.Menu.Annotation.Select", _ => { page.FragmentMode = false; page.CancelGesture(); return Task.CompletedTask; }, () => !editor.IsClosed);
        ViewAction("Выбрать фрагмент", "Editor.Menu.Fragment", _ => { page.FragmentMode = true; page.CancelGesture(); return Task.CompletedTask; }, () => editor.CanEdit);
        ViewAction("Показать все заметки", "Editor.Menu.Annotation.Show", _ => { editor.SetAnnotationView(new(EditingAnnotationViewMode.All)); return Task.CompletedTask; }, () => !editor.IsClosed);
        ViewAction("Скрыть заметки", "Editor.Menu.Annotation.Hide", _ => { editor.SetAnnotationView(new(EditingAnnotationViewMode.Hidden)); return Task.CompletedTask; }, () => !editor.IsClosed);
        if (createGroups is not null) ViewAction("Группы заметок…", "Editor.Menu.Annotation.Groups", GroupsAsync, () => !editor.IsClosed && editor.ActiveAnnotations is not null, finiteAction: false);
        ViewAction("Масштаб по выделению", "Editor.Menu.ZoomSelection", _ => editor.FitSelectionCommand.ExecuteAsync(fragment), () => fragment is not null && editor.FitSelectionCommand.CanExecute(fragment));
        if (nativeStampMaintenance is not null) ViewAction("Сохранить выделение как штамп…", "Editor.Menu.SaveSelectedAsStamp", async token =>
        {
            if (fragment is not { } captured) return;
            var expected = editor.CaptureArchiveCopy(false);
            if (expected.Revision != captured.Revision) throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.Conflict);
            await nativeStampMaintenance(editor, expected, captured, token);
        }, () => editor.CanEdit && fragment is not null, finiteAction: false);
        if (nativeSelectionSave is not null) ViewAction("Сохранить выделенный фрагмент…", "Editor.Menu.SaveFragment", async token =>
        {
            if (fragment is not { } captured) return;
            var expected = editor.CaptureArchiveCopy(false);
            if (expected.Revision != captured.Revision) throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.Conflict);
            var choice = new DocumentSaveSelection(editor.State!.Graph.Format, [captured.Page], [], Fragment: captured.SourceBounds);
            await nativeSelectionSave(editor, expected, choice, token);
        }, () => editor.CanEdit && fragment is not null, finiteAction: false);
        if (nativeSelectionSave is not null) ViewAction("Сохранить часть…", "Editor.Menu.SavePart", async token =>
        {
            var expected = editor.CaptureArchiveCopy(false);
            var graph = editor.State!.Graph;
            var chooser = new DocumentSavePageSelectionViewModel(graph, editor.ActivePage!.Id,
                graph.Pages.Where(value => value.IsIncluded && editor.SelectedPages.Contains(value.Id)).Select(value => value.Id).ToImmutableArray());
            var window = new DocumentSavePageSelectionWindow(chooser, graph.Format);
            await ShowChildAsync(window, window.ChooseAsync, token);
            token.ThrowIfCancellationRequested();
            if (window.Selection is { } choice)
                await nativeSelectionSave(editor, expected, choice, token);
        }, () => editor.CanEdit && editor.ActivePage is not null && editor.Pages.Count(value => value.IsIncluded) > 1, finiteAction: false);
        ViewAction("Обновить отображение", "Editor.Menu.Refresh", RetryViewportAsync, () => !editor.IsClosed);
        menu.Items.Add(new Separator());
        Action(menu, "Подготовить файл", "Editor.Prepare", editor.PrepareOutputCommand);
        Action(rows, "Раньше", "Editor.Menu.Earlier", editor.EarlierCommand); Action(rows, "Позже", "Editor.Menu.Later", editor.LaterCommand);
        Action(rows, "Удалить страницу", "Editor.Menu.Delete", editor.DeleteCommand); Action(rows, "Восстановить страницу", "Editor.Menu.Restore", editor.RestoreCommand);
        if (registerImport is not null)
        {
            var import = new MenuItem { Header = "Добавить страницы…", Command = Local(ImportAsync, () => Current() && editor.CanEdit, finiteAction: false) };
            AutomationProperties.SetAutomationId(import, "Editor.Menu.Import"); rows.Items.Add(import);
        }
        if (outputCopy)
        {
            var forbidden = new HashSet<string> { "Editor.Menu.Crop", "Editor.Menu.Uncrop", "Editor.Menu.FlipHorizontal", "Editor.Menu.FlipVertical",
                "Editor.Menu.Delete", "Editor.Menu.Restore", "Editor.Menu.Import", "Editor.Prepare" };
            foreach (var target in new[] { menu, rows })
                foreach (var item in target.Items.OfType<MenuItem>().Where(x => forbidden.Contains(AutomationProperties.GetAutomationId(x))).ToArray()) target.Items.Remove(item);
        }
    }
}
