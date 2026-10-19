namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    /// <summary>Статус только для чтения собственных представлений настроек без новых функциональных методов MainWindow.</summary>
    internal bool LocalProfileWritesEnabled => display.CanPersist;
    /// <summary>Заимствованный владелец профиля; дочерние окна сохраняют исходные значения без изменения других открытых окон.</summary>
    internal DocView.Presentation.Core.WorkspaceDisplayViewModel LocalDisplayPreferences => display;
    /// <summary>Явно допускает известные исходнику постоянные названия столбцов; связанные данные и SQL-названия исключены.</summary>
    internal void MarkKnownColumnCaptions()
    {
        foreach(var column in documents.Columns)
            if (Enum.TryParse<DocView.Domain.DocumentSortField>(column.SortMemberPath,out var field) && Enum.IsDefined(field) &&
                column.Header is string caption && caption == DocView.Presentation.Core.DocumentColumnDraft.CaptionFor(field))
                DesktopLanguagePresentation.Mark(column,System.Windows.Controls.DataGridColumn.HeaderProperty);
    }
}
