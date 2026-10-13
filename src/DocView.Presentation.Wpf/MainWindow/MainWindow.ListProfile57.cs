using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private DocumentListProfile? appliedExternalProfile;
    private readonly System.Collections.ObjectModel.ObservableCollection<LocalFileNavigationNode> externalGridRows = [];
    private void ApplyExternalProfile()
    {
        if (externalFileList is not { } grid) return;
        DocumentGridPresentation.Apply(grid);
        var profile = display.Profile(DocumentListStyle.DiskImages);
        if (!ReferenceEquals(profile, appliedExternalProfile))
        {
            bool previousApplying = applyingDisplay; applyingDisplay = true;
            try
            {
            foreach (var value in profile.Columns.OrderBy(x => x.Position))
            {
                var column = grid.Columns.Single(x => x.SortMemberPath == value.Field.ToString());
                column.Width = new(value.Width); column.Visibility = value.Visible ? Visibility.Visible : Visibility.Collapsed; column.DisplayIndex = value.Position;
            }
            appliedExternalProfile = profile;
            }
            finally { applyingDisplay = previousApplying; }
        }
        foreach (var column in grid.Columns)
        {
            var term = profile.Sort.Terms.FirstOrDefault(x => x.Field.ToString() == column.SortMemberPath);
            column.SortDirection = term is null ? null : term.Ascending ? System.ComponentModel.ListSortDirection.Ascending : System.ComponentModel.ListSortDirection.Descending;
        }
    }
    private void CaptureExternalColumns()
    {
        if (!displayReady || applyingDisplay || externalFileList is null) return;
        var profile = display.Profile(DocumentListStyle.DiskImages);
        var columns = externalFileList.Columns.Select(column => new DocumentColumnPreference(Enum.Parse<DocumentSortField>(column.SortMemberPath),
            column.DisplayIndex, Math.Clamp(column.ActualWidth,35,2000), column.Visibility == Visibility.Visible)).ToArray();
        if (!profile.Columns.OrderBy(x => x.Field).SequenceEqual(columns.OrderBy(x => x.Field)))
            display.SetProfile(profile with { Columns = Array.AsReadOnly(columns) });
        ApplyDisplayProfile();
    }
    private IReadOnlyList<LocalFileNavigationNode> SortExternalRows(IReadOnlyList<LocalFileNavigationNode> rows)
    {
        var sort = display.Profile(DocumentListStyle.DiskImages).Sort;
        IOrderedEnumerable<LocalFileNavigationNode> result = rows.OrderByDescending(row => row.IsDirectory);
        if (sort.Terms.Count == 0) result = result.ThenByDescending(row => row.File?.DisplayDate);
        foreach (var term in sort.Terms)
        {
            Func<LocalFileNavigationNode, IComparable?> key = term.Field switch
            {
                DocumentSortField.Title => row => row.Title,
                DocumentSortField.TypeName => row => row.TypeName,
                DocumentSortField.DocumentDate => row => row.DocumentDate,
                DocumentSortField.Description => row => row.Description,
                _ => _ => null
            };
            result = term.Ascending ? result.ThenBy(key, NeutralComparer.Instance) : result.ThenByDescending(key, NeutralComparer.Instance);
        }
        return result.ThenBy(row => row.FullPath, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    private sealed class NeutralComparer : IComparer<IComparable?>
    {
        internal static readonly NeutralComparer Instance = new();
        public int Compare(IComparable? x, IComparable? y) => x is string a && y is string b ? StringComparer.CurrentCultureIgnoreCase.Compare(a,b) :
            x is null ? y is null ? 0 : -1 : y is null ? 1 : x.CompareTo(y);
    }
}
