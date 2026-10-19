namespace DocView.Presentation.Core;

/// <summary>Legacy row-menu families; a disk/scanner row never acquires archive commands.</summary>
public enum LegacyListMenuKind60 { Archive, DiskImages, Scanner, OuterScanner }

/// <summary>Already observed selection state. This policy performs no reads or mutations.</summary>
public sealed record LegacyListMenuContext60(LegacyListMenuKind60 Kind, int SelectedCount, bool InWork = false, bool ReadMarks = false);

/// <summary>One legacy row-menu entry. Null keys delimit groups, normalized by the WPF renderer.</summary>
public sealed record LegacyListMenuEntry60(string? Key, string Caption = "", string Gesture = "");

/// <summary>Source order from DBDocsStyle, DiskImagesStyle, ScanerStyle and OuterScanerStyle.</summary>
public static class LegacyListMenu60
{
    /// <summary>Returns descriptions only; the owning surface resolves real command ports separately.</summary>
    public static IReadOnlyList<LegacyListMenuEntry60> Describe(LegacyListMenuContext60 context)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(context.SelectedCount);
        List<LegacyListMenuEntry60> result = [];
        void Item(string key, string caption, string gesture = "") => result.Add(new(key, caption, gesture));
        void Separator() => result.Add(new(null));
        void Open() => Item("OpenWindow", "Открыть в новом окне", "Ctrl+W");
        void Refresh() => Item("Refresh", "Обновить", "F5");
        void Properties() => Item("Properties", "Свойства…", "F6");
        void Save()
        {
            Item("Save", "Сохранить…", "F2");
            Item("SavePart", "Сохранить отдельные страницы…", "Ctrl+F2");
            Item("SaveSelected", "Сохранить выделенное…");
        }
        if (context.Kind == LegacyListMenuKind60.OuterScanner)
        {
            if (context.SelectedCount == 1) Properties();
            return result;
        }
        if (context.Kind is LegacyListMenuKind60.Scanner or LegacyListMenuKind60.DiskImages)
        {
            if (context.SelectedCount == 1)
            {
                Save(); Separator(); Open(); Separator();
                if (context.Kind == LegacyListMenuKind60.Scanner) { Refresh(); Separator(); Properties(); }
                else { Properties(); Separator(); Refresh(); }
            }
            else if (context.SelectedCount > 1)
            {
                Open();
                if (context.Kind == LegacyListMenuKind60.DiskImages) { Separator(); Refresh(); }
            }
            else if (context.Kind == LegacyListMenuKind60.Scanner) Refresh();
            return result;
        }
        if (context.SelectedCount == 0) return result;
        if (context.SelectedCount == 1)
        {
            Item("ScannerAdd", "Сканировать изображение текущего документа…");
            Item("AddImage", "Добавить новое изображение текущего документа…");
            Item("ChildForm", "Создать вытекающий документ…"); Separator();
            Item("SavePart", "Сохранить отдельные страницы…", "Ctrl+F2");
            Item("SaveSelected", "Сохранить выделенное…"); Separator();
            Item("AddForm", "Добавить эл. форму текущему документу…"); Separator();
            Item("SendMessage", "Отправить сообщение…", "F7");
            Item("AnswerForm", "Создать ответ…"); Separator();
        }
        if (context.ReadMarks) Item("MarkRead", "Отметить сообщения как прочитанные");
        if (context.SelectedCount > 1) { Separator(); Item("SendMessage", "Отправить сообщение…", "F7"); Separator(); }
        if (context.InWork)
        {
            Item("WorkPlaces", "Размещение в рабочих папках…"); Separator();
            Item("EndWork", "Завершить работу с документом", "Del");
        }
        else Item("AddToWork", "Добавить в работу…");
        Separator();
        if (context.SelectedCount == 1) Item("PersonFolder", "Перейти к папке…");
        Open();
        if (context.SelectedCount == 1)
        {
            Separator(); Item("DeleteDocument", "Удалить из архива"); Separator();
            Item("CopyId", "Копировать код документа", "Ctrl+C");
            Item("CopyName", "Копировать название документа");
            Item("CopyLink", "Копировать ссылку на документ"); Separator();
            Refresh(); Separator(); Properties();
        }
        return result;
    }
}
