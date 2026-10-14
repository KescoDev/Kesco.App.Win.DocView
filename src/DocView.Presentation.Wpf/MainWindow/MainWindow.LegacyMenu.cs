using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Dictionary<string, MenuItem> legacyMenuCommands = new(StringComparer.Ordinal);

    /// <summary>Source order from MainFormDialog.Designer.cs; service/recovery commands remain registered, not exposed as legacy menu items.</summary>
    private void ApplyLegacyMainMenu(Menu menu)
    {
        void Remember(ItemCollection items)
        {
            foreach (var item in items.OfType<MenuItem>())
            {
                string id = AutomationProperties.GetAutomationId(item);
                if (id.Length > 0) legacyMenuCommands[id] = item;
                Remember(item.Items);
            }
        }
        Remember(menu.Items);
        var document = legacyMenuCommands["Menu.Document"];
        RebuildLegacyDocumentMenu(document);
        document.SubmenuOpened += (_, e) => { if (ReferenceEquals(e.OriginalSource, document)) RebuildLegacyDocumentMenu(document); };
        document.SubmenuClosed += async (_, e) =>
        {
            if (!ReferenceEquals(e.OriginalSource, document)) return;
            var owned = documentPeople; documentPeople = null;
            if (owned is not null) await owned.DisposeAsync();
        };
        var view = legacyMenuCommands["Menu.View"]; view.Items.Clear();
        Add(view, "Menu.Refresh", "Обновить"); Add(view, "Menu.Grouping", "Группировка..."); Add(view, "Menu.Filter", "Фильтр..."); Sep(view);
        Direct(view, "Menu.ShowPages", "Панель страниц", model.Preview?.ToggleThumbnailsCommand);
        Direct(view, "Menu.ShowWeb", "Эл.форма под документом", model.Preview?.ToggleWebCommand);
        Add(view, "Menu.ShowMessages", "Отображать сообщения"); Sep(view);
        var pages = Group(view, "Страница", "Menu.Page");
        Add(pages, "Menu.PagePrevious", "Предыдущая"); Add(pages, "Menu.PageNext", "Следующая");
        Direct(pages, "Menu.RotateLeft", "Повернуть влево", model.Preview?.RotateLeftCommand);
        Direct(pages, "Menu.RotateRight", "Повернуть вправо", model.Preview?.RotateCommand);
        Editor(pages, "Editor.Menu.Earlier", "Сдвинуть назад"); Editor(pages, "Editor.Menu.Later", "Сдвинуть вперед");
        var scale = Group(view, "Масштаб", "Menu.Scale");
        Direct(scale, "Menu.ChooseScale", "Выбрать масштаб", LegacyAction("Menu.ChooseScale", () => { contentSurface?.FocusScaleChoice(); return Task.CompletedTask; }));
        Add(scale, "Menu.ZoomIn", "Увеличить масштаб"); Add(scale, "Menu.ZoomOut", "Уменьшить масштаб");
        Editor(scale, "Editor.Menu.Fragment", "Выбрать фрагмент"); Editor(scale, "Editor.Menu.ZoomSelection", "Масштаб по фрагменту");
        var notes = legacyMenuCommands["Menu.Notes"]; notes.IsEnabled = true;
        void Notes()
        {
            notes.Items.Clear();
            Direct(notes, "Menu.NoteBar", "Панель заметок", LegacyAction("Menu.NoteBar", () => {
                display.SetLayout(display.Current.Layout with { ShowNoteBar = !display.Current.Layout.ShowNoteBar }); contentSurface?.ApplyLoadPreferences(); return Task.CompletedTask;
            }));
            Editor(notes, "Editor.Menu.Create.Marker", "Заметка-маркер"); Editor(notes, "Editor.Menu.Create.Frame", "Заметка-рамка");
            Editor(notes, "Editor.Menu.Create.Text", "Заметка-текст"); Editor(notes, "Editor.Menu.Create.Note", "Заметка-текст с фоном");
            Direct(notes, "Menu.Stamp", "Штамп", contentSurface?.FindViewCommand("Preview.Stamp"), DocumentSignatureKind.Stamp);
            Direct(notes, "Menu.Internal", "Для использования внутри компании", contentSurface?.FindViewCommand("Preview.DSP"), DocumentSignatureKind.Internal);
            Editor(notes, "Editor.Menu.Annotation.Hide", "Не показывать"); Editor(notes, "Editor.Menu.Annotation.Own", "Только свои");
            Editor(notes, "Editor.Menu.Annotation.Show", "Показывать все");
        }
        Notes(); notes.SubmenuOpened += (_, e) => { if (ReferenceEquals(e.OriginalSource, notes)) Notes(); };
        var settings = legacyMenuCommands["Menu.Settings"];
        // Keep actual instances: late preference attachment fills these same command slots.
        var keep = settings.Items.OfType<MenuItem>().ToDictionary(AutomationProperties.GetAutomationId);
        settings.Items.Clear();
        void Keep(string id, string caption)
        {
            var item = keep.GetValueOrDefault(id) ?? new MenuItem { IsEnabled = false };
            item.Header = caption; AutomationProperties.SetAutomationId(item, id); settings.Items.Add(item);
        }
        Keep("Menu.MessageSettings", "Сообщения и подтверждения..."); Keep("Archive.MailingLists", "Списки рассылки...");
        Keep("Menu.FaxSettings", "Отображение факсов..."); Keep("Messages.Placement", "Отображение сообщений...");
        Keep("Menu.LinkSettings", "Отображения связей..."); Keep("Menu.Columns", "Колонки...");
        var folders = Group(settings, "Папки...", "Menu.FolderSettings");
        Add(folders, "Menu.FolderRules", "Правила рабочей папки..."); Add(folders, "Menu.SharedAccess", "Общий доступ к рабочей папке...");
        Sep(settings);
        var interpolation = Group(settings, "Масштабирование...", "Menu.Interpolation");
        foreach (var (caption, mode) in new[] { ("оптимальное", System.Windows.Media.BitmapScalingMode.LowQuality), ("нормальное", System.Windows.Media.BitmapScalingMode.HighQuality), ("оттиск", System.Windows.Media.BitmapScalingMode.NearestNeighbor) })
            Direct(interpolation, "Menu.Interpolation." + mode, caption, LegacyAction("Menu.Interpolation." + mode, () => { contentSurface?.SetDisplayInterpolation(mode); return Task.CompletedTask; }));
        Keep("Menu.DocumentLoadSettings", "Изображения документа..."); Sep(settings);
        Keep("Menu.AlwaysPrintSettings", "Всегда отображать окно настроек печати"); Keep("Menu.ScannerSettings", "Выбор сканера...");
        // Language is hidden in the legacy resource. Keep it attached for existing localization lifecycle.
        if (keep.TryGetValue("Menu.Language", out var languageItem)) { languageItem.Visibility = Visibility.Collapsed; settings.Items.Add(languageItem); }
        var go = legacyMenuCommands["Menu.Goto"]; go.Items.Clear();
        Add(go, "Menu.GotoWork", "в рабочую папку"); Add(go, "Menu.GotoFound", "к найденным документам");
        Add(go, "Menu.GotoCatalog", "в архив документов"); Add(go, "Menu.GotoFax", "к входящим факсам"); Add(go, "Menu.GotoScan", "к сканированным документам");
        var send = legacyMenuCommands["Menu.Send"]; send.Items.Clear();
        Add(send, "Menu.Print", "изображение на печать"); Editor(send, "Editor.Menu.PrintFragment", "фрагмент на печать");
        Direct(send, "Menu.PrintDocument", "документ на печать", legacyMenuCommands.GetValueOrDefault("Menu.PrintDocument")?.Command); Sep(send);
        Add(send, "Archive.SendMessage", "сообщение сотруднику..."); Add(send, "Menu.Email", "выделенные документы по эл.почте...");
        Add(send, "Menu.ArchiveImageOutput", "выделенные документы на выгрузку...");
        var links = legacyMenuCommands["Menu.Link"]; links.Items.Clear();
        Direct(links, "Menu.LinkOpenDocument", "с открытым документом", null);
        Add(links, "Menu.LinkDocument", "с документом в архиве");
        legacyMenuCommands["Menu.Folder"].Visibility = Visibility.Collapsed;
        var help = legacyMenuCommands["Menu.Help"]; help.Items.Clear(); help.Command = legacyMenuCommands["Menu.LegacyHelp"].Command;
        foreach (var root in new[] { view, send })
            root.SubmenuOpened += (_, _) => RefreshLegacyEditorCommands(root);
    }

    private void RebuildLegacyDocumentMenu(MenuItem document)
    {
        document.Items.Clear(); bool single = HasSingleMainSelection, archived = single && !workspace.IsExternalFile;
        Add(document, "Menu.NewForm", "Создать новый документ по эл. форме..."); Add(document, "Menu.Scan", "Сканировать новый документ...");
        if (archived) {
            Add(document, "Menu.ScannerAdd", "Сканировать изображение текущего элемента..."); Add(document, "Menu.NativeRendition", "Добавить новое изображение текущего элемента...");
            var bindings = CaptureDocumentMenuBindings60(out _);
            if (bindings.TryGetValue("ChildForm", out var childForm)) document.Items.Add(childForm);
        }
        Sep(document); Add(document, "Menu.Search", "Найти..."); Add(document, "Menu.FindDocument", "Найти по коду..."); Sep(document);
        Add(document, "Menu.Save", "Сохранить..."); if (single) Editor(document, "Editor.Menu.SavePart", "Сохранить отдельные страницы...");
        Editor(document, "Editor.Menu.SaveFragment", "Сохранить выделенное..."); Editor(document, "Editor.Menu.SaveSelectedAsStamp", "Сохранить выделенное как штамп...");
        if (archived) { Sep(document); Add(document, "Menu.AddForm", "Добавить эл. форму текущему документу..."); Sep(document);
            if (workspace.IsWork) { Add(document, "Archive.WorkPlaces", "Размещение в рабочих папках..."); Add(document, "Archive.EndWork", "Завершить работу с документом"); }
            else if (CaptureDocumentMenuBindings60(out _).TryGetValue("AddToWork", out var add)) document.Items.Add(add);
        }
        if (archived && documents.SelectedItem is DocView.Presentation.Core.ArchiveDocumentRow row && workspace.ReadContext is { } context && workspace.Catalog.Preferences?.Order.Contains('L') == true)
        {
            CaptureDocumentMenuBindings60(out var current);
            document.Items.Add(CreatePersonFolderMenu(context, row, current));
        }
        if (single) { Sep(document); Add(document, "Menu.NewWindow", "Открыть в отдельном окне"); }
        if (archived) { Editor(document, "Editor.Menu.Delete", "Удалить часть документа"); Add(document, "Menu.NativeDocumentDelete", "Удалить из архива"); }
        if (workspace.IsSearch && single)
            Direct(document, "Menu.RemoveFound", "Удалить из найденного", LegacyAction("Menu.RemoveFound", () => workspace.Search!.RemoveAsync(workspace.Details!.DocumentId)));
        Sep(document); Add(document, "Menu.Email", "выделенные документы по эл.почте..."); Add(document, "Menu.ArchiveImageOutput", "выделенные документы на выгрузку...");
        Sep(document); if (single) Add(document, "Menu.Properties", "Свойства..."); Add(document, "Menu.Exit", "Выход из программы");
    }
    private ICommand LegacyAction(string id, Func<Task> action) => shell.Commands.GetValueOrDefault(id) ?? shell.Register(id, action);
    private void Add(MenuItem parent, string id, string caption) => Direct(parent, id, caption, legacyMenuCommands.GetValueOrDefault(id)?.Command);
    private static MenuItem Direct(MenuItem parent, string id, string caption, ICommand? command, object? parameter = null)
    {
        var item = new MenuItem { Header = caption, Command = command, CommandParameter = parameter, IsEnabled = command is not null, Icon = CommandIcons.Create(id) };
        AutomationProperties.SetAutomationId(item, id); parent.Items.Add(item); return item;
    }
    private static MenuItem Group(MenuItem parent, string caption, string id)
    { var item = new MenuItem { Header = caption }; AutomationProperties.SetAutomationId(item, id); parent.Items.Add(item); return item; }
    private static void Sep(MenuItem parent) => parent.Items.Add(new Separator());
    private void Editor(MenuItem parent, string id, string caption)
    {
        var commands = (externalEditorSurface ?? contentSurface?.ActiveEditorSurface)?.CaptureListMenuCommands60();
        Direct(parent, id, caption, commands?.GetValueOrDefault(id));
    }

    private void RefreshLegacyEditorCommands(MenuItem parent)
    {
        var commands = (externalEditorSurface ?? contentSurface?.ActiveEditorSurface)?.CaptureListMenuCommands60();
        void Refresh(ItemCollection items)
        {
            foreach (var item in items.OfType<MenuItem>())
            {
                string id = AutomationProperties.GetAutomationId(item);
                if (id.StartsWith("Editor.", StringComparison.Ordinal))
                {
                    item.Command = commands?.GetValueOrDefault(id);
                    item.IsEnabled = item.Command is not null;
                }
                Refresh(item.Items);
            }
        }
        Refresh(parent.Items);
    }
}
