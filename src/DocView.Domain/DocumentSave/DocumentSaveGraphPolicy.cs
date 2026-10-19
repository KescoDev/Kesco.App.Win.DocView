using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Фиксирует описание метаданных только для сохранения из точного снимка редактора без изменения графа и истории.</summary>
/// <remarks>Called by the shared editing consumer for B13 preparation. Stable included page IDs determine output
/// order; original annotation snapshots remain attached only to those pages. Output choices/crop are detached
/// recipes, not dirty checkpoints, native-fidelity proof or server authority. No bitmap or file is allocated.</remarks>
public static partial class DocumentSaveGraphPolicy
{
    /// <summary>Выбирает включённые страницы и применяет зафиксированные фрагмент в исходных координатах и параметры вывода.</summary>
    public static DocumentEditingSnapshot Capture(DocumentEditingSnapshot source, DocumentSaveSelection selection)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(selection); selection.Validate();
        if (source.Revision < 0 || source.Pages.IsDefaultOrEmpty || source.Pages.Length > DocumentEditingState.MaximumPages ||
            !selection.ClientPageIndices.IsEmpty || source.Pages.Any(page => page is null) ||
            source.Pages.Select(page => page.Id).Distinct().Count() != source.Pages.Length)
            throw new ArgumentException("Invalid captured shared editing graph.");
        var included = source.Pages.Where(page => page.IsIncluded).ToImmutableArray();
        var byId = included.ToDictionary(page => page.Id);
        var pages = selection.EditingPages.IsEmpty ? included : selection.EditingPages.Select(id =>
            byId.TryGetValue(id, out var page) ? page : throw new ArgumentException("Captured save page is no longer included.")).ToImmutableArray();
        if (pages.IsEmpty) throw new ArgumentException("Save output needs an included page.");
        if (selection.Fragment is { } crop) pages = [pages[0] with { Crop = crop }];
        if (selection.Options is { } options)
            pages = pages.Select(page => page with
            {
                Color = options.Color ?? page.Color,
                AnnotationOutput = options.Annotations ?? page.AnnotationOutput,
                StampOutput = options.Stamps ?? page.StampOutput
            }).ToImmutableArray();
        foreach (var page in pages) page.Validate();
        var selected = pages.Select(page => page.Id).ToHashSet();
        var annotations = source.Annotations?.Where(pair => selected.Contains(pair.Key)).ToImmutableDictionary();
        return source with { Pages = pages, Format = selection.Format, Annotations = annotations };
    }
}
