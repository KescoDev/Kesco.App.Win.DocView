using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly IExternalListProfileStore? externalProfileStore;
    private ExternalListProfileBinding? externalProfileBinding;
    private LegacyWorkspaceContext? externalProfileContext;
    private readonly System.Collections.ObjectModel.ObservableCollection<LocalFileNavigationNode> externalGridRows = [];
    private async Task ConfigureExternalProfileAsync()
    {
        if (externalFileList is not { } grid) return;
        var context = externalFolderKind == IncomingFolderKind.Scanner ? LegacyWorkspaceContext.Scaner : LegacyWorkspaceContext.SystemFolder;
        if (context == externalProfileContext) return;
        if (externalProfileBinding is not null) await externalProfileBinding.DisposeAsync();
        externalProfileBinding = null; externalProfileContext = null;
        grid.Columns.Clear();
        if (grid.ContextMenu is { } menu)
            foreach (var item in menu.Items.OfType<MenuItem>().Where(item => item.IsCheckable).ToArray()) menu.Items.Remove(item);
        void Column(string caption, IncomingFileSortField field, string property, double width, string? format = null)
            => grid.Columns.Add(new DataGridTextColumn { Header = caption, Width = width, SortMemberPath = field.ToString(),
                Binding = new Binding(property) { StringFormat = format } });
        const string dateFormat = "dd.MM.yyyy HH:mm:ss";
        if (context == LegacyWorkspaceContext.Scaner)
        {
            Column("Время создания местное", IncomingFileSortField.Date, nameof(LocalFileNavigationNode.DocumentDate), 100, dateFormat);
            Column("Время изменения", IncomingFileSortField.ChangedDate, nameof(LocalFileNavigationNode.FileChangedDate), 100, dateFormat);
            Column("Описание", IncomingFileSortField.Description, nameof(LocalFileNavigationNode.Description), 220);
        }
        else
        {
            Column("Дата", IncomingFileSortField.Date, nameof(LocalFileNavigationNode.DocumentDate), 100, dateFormat);
            Column("Имя", IncomingFileSortField.Name, nameof(LocalFileNavigationNode.Caption), 100);
        }
        var binding = new ExternalListProfileBinding(externalProfileStore, context, logger);
        externalProfileBinding = binding; externalProfileContext = context;
        await binding.InitializeAsync(grid, grid.Columns.Select(column => column.SortMemberPath).ToArray());
        ApplyExternalProfile();
    }
    private void ApplyExternalProfile()
    {
        if (externalFileList is not { } grid) return;
        DocumentGridPresentation.Apply(grid);
        foreach (var column in grid.Columns)
            column.SortDirection = externalFolder is { } folder && column.SortMemberPath == folder.Sort.Field.ToString()
                ? folder.Sort.Ascending ? System.ComponentModel.ListSortDirection.Ascending : System.ComponentModel.ListSortDirection.Descending : null;
    }
    private static IReadOnlyList<LocalFileNavigationNode> SortExternalRows(IReadOnlyList<LocalFileNavigationNode> rows) => rows;
}
