using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Дополнительный предел исходных заметок одного последовательного средства записи при преобразовании TIFF/PDF.</summary>
/// <remarks>Seeded once with all supplied edits, then reserves only retained originals absent from input.
/// Duplicate included pages count independently. Holds counts only; appearance allocations and per-page
/// source decoding have separate limits. Used by both native output writers, never for permission or logs.</remarks>
internal sealed class NativeConvertedLayerBudget
{
    private long marks, characters;
    /// <summary>Учитывает все допущенные входные метаданные до создания любого исходного слоя.</summary>
    internal NativeConvertedLayerBudget(NativeOutputPlan plan)
    {
        foreach (var page in plan.Pages)
            if (!page.Edits.IsDefaultOrEmpty)
                foreach (var edit in page.Edits) { marks++; characters += edit.Characters; }
        Check();
    }
    /// <summary>Резервирует один неизменённый сохранённый исходный слой до добавления в преобразованное неизменное намерение.</summary>
    internal void Reserve(NativeAnnotationEdit edit) { marks++; characters += edit.Characters; Check(); }
    private void Check()
    {
        if (marks > NativeOutputProtocol.MaximumAnnotationEdits || characters > AnnotationInspectionProtocol.MaximumCharacters)
            throw new UnsupportedDocumentFeaturesException();
    }
}
