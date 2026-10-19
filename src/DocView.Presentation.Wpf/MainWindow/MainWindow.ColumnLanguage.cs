using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Dictionary<DataGridColumn, ColumnCaptionObservation> columnCaptionObservers = [];
    private string columnCaptionLanguage = "ru";
    private bool applyingColumnCaptions;
    private sealed class ColumnCaptionObservation(EventHandler changed)
    {
        internal EventHandler Changed { get; } = changed;
        internal string? Source, Last;
    }
    private static readonly DependencyPropertyDescriptor ColumnCaptionProperty =
        DependencyPropertyDescriptor.FromProperty(DataGridColumn.HeaderProperty, typeof(DataGridColumn));

    /// <summary>Владеет только подписками метаданных; действующие обработчики сортировки и контекста не меняются.</summary>
    internal void AttachColumnCaptionPreferences()
    {
        if (columnCaptionObservers.Count != 0) return;
        foreach (var column in documents.Columns)
        {
            if (!Enum.TryParse<DocumentSortField>(column.SortMemberPath, out var field) || !Enum.IsDefined(field)) continue;
            var observation = new ColumnCaptionObservation((_, _) => ApplyColumnCaption(column));
            columnCaptionObservers.Add(column, observation);
            ColumnCaptionProperty.AddValueChanged(column, observation.Changed);
        }
    }
    internal void ApplyColumnCaptionPreferences(string language)
    {
        columnCaptionLanguage = language;
        foreach (var column in columnCaptionObservers.Keys) ApplyColumnCaption(column);
    }
    private void ApplyColumnCaption(DataGridColumn column)
    {
        if (applyingColumnCaptions || !columnCaptionObservers.TryGetValue(column, out var observation)) return;
        if (BindingOperations.IsDataBound(column, DataGridColumn.HeaderProperty) || column.Header is not string current ||
            !Enum.TryParse<DocumentSortField>(column.SortMemberPath, out var field) || !Enum.IsDefined(field))
        { observation.Source = observation.Last = null; return; }
        string? source = current == observation.Last ? observation.Source : current;
        if (!DocumentColumnCaption.TryTranslate(field, source, columnCaptionLanguage, out string translated))
        { observation.Source = observation.Last = null; return; }
        observation.Source = source; observation.Last = translated;
        applyingColumnCaptions = true;
        try { column.SetCurrentValue(DataGridColumn.HeaderProperty, translated); }
        finally { applyingColumnCaptions = false; }
    }
    internal void DetachColumnCaptionPreferences()
    {
        foreach (var pair in columnCaptionObservers) ColumnCaptionProperty.RemoveValueChanged(pair.Key, pair.Value.Changed);
        columnCaptionObservers.Clear();
    }
}
