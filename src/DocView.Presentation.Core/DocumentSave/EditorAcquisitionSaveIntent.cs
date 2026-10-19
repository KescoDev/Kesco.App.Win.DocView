using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Заимствованные неархивированные черновик и версия и рецепт SaveAll для общей проверки нового документа.</summary>
/// <remarks>The original registered fax supplies defaults and association identity; edited bytes are prepared
/// only by its actual shared owner. Capture performs no IO, grants no permission and transfers no lease.
/// Explicit fragments/subsets/remainders are unavailable until their acquisition contract is assigned.</remarks>
public sealed record EditorAcquisitionSaveIntent(EditedAcquiredFaxDocumentSaveSource Source, DocumentSaveSelection Selection)
{
    /// <summary>Проверяет конечную структуру фиксации до проверки или вывода; пустой список страниц означает все включённые страницы.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Selection);
        Source.Validate(); Selection.Validate();
        if (!Selection.ClientPageIndices.IsEmpty || !Selection.EditingPages.IsEmpty ||
            Selection.Fragment is not null || Selection.RetainPageRemainder)
            throw new ArgumentException("Acquisition editing supports SaveAll only.");
    }

    /// <summary>Исключает исходные метаданные факса и отпечатки документа из диагностики записи.</summary>
    public override string ToString() => nameof(EditorAcquisitionSaveIntent);
}
