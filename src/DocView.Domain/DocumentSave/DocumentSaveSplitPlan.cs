using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Отделённые описания выбранных страниц и остатка, совместно зафиксированные из одной версии редактора.</summary>
/// <remarks>B13 preparation borrows the original leases only while encoding these recipes. Neither recipe
/// owns artifacts or authorizes a source replacement. The source editor, history and dirty checkpoint remain
/// untouched. A null remainder means every currently included page was selected, not an empty output file.</remarks>
public sealed record DocumentSaveSplitPlan(long SourceRevision, DocumentEditingSnapshot Selected,
    DocumentEditingSnapshot? Remainder)
{
    /// <summary>Не допускает текст аннотаций и закрытые метаданные источника в случайную диагностику.</summary>
    public override string ToString() => nameof(DocumentSaveSplitPlan);
}

public static partial class DocumentSaveGraphPolicy
{
    /// <summary>Фиксирует выбранные страницы и дополнение до включённых страниц в текущем порядке графа.</summary>
    /// <remarks>The remainder retains source output choices, transforms, crop and annotations, independently
    /// of selected-output conversion. DIV-128 prevents old excluded pages from being resurrected. Fragments
    /// have a different continuation and are rejected here. This performs metadata work only, with no IO.</remarks>
    public static DocumentSaveSplitPlan CaptureSplit(DocumentEditingSnapshot source, DocumentSaveSelection selection)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(selection); selection.Validate();
        if (selection.Fragment is not null || !selection.ClientPageIndices.IsEmpty || !Enum.IsDefined(source.Format))
            throw new ArgumentException("A page remainder requires an editing-page selection, without a fragment.");
        // Фиксация сначала проверяет исходный граф и отклоняет отсутствующие или исключённые выделенные идентификаторы.
        var validated = Capture(source, selection);
        var chosen = validated.Pages.Select(page => page.Id).ToHashSet();
        var included = source.Pages.Where(page => page.IsIncluded).ToImmutableArray();
        var selectedIds = included.Where(page => chosen.Contains(page.Id)).Select(page => page.Id).ToImmutableArray();
        var remainingIds = included.Where(page => !chosen.Contains(page.Id)).Select(page => page.Id).ToImmutableArray();
        var selected = Capture(source, selection with { EditingPages = selectedIds });
        var remainder = remainingIds.IsEmpty ? null : Capture(source, new(source.Format, remainingIds, []));
        return new(source.Revision, selected, remainder);
    }
}
