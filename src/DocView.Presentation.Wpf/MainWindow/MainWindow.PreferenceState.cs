namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    /// <summary>Read-only B19 status for owned preference views; no new functional MainWindow methods.</summary>
    internal bool LocalProfileWritesEnabled => display.CanPersist;
    /// <summary>Borrowed B19 profile owner; children persist defaults without changing other open windows.</summary>
    internal DocView.Presentation.Core.WorkspaceDisplayViewModel LocalDisplayPreferences => display;
    /// <summary>Explicitly admits source-known static column labels; bound data and SQL captions are excluded.</summary>
    internal void MarkKnownColumnCaptions()
    {
        foreach(var column in documents.Columns)
            if (Enum.TryParse<DocView.Domain.DocumentSortField>(column.SortMemberPath,out var field) && Enum.IsDefined(field) &&
                column.Header is string caption && caption == DocView.Presentation.Core.DocumentColumnDraft.CaptionFor(field))
                DesktopLanguagePresentation.Mark(column,System.Windows.Controls.DataGridColumn.HeaderProperty);
    }
}
