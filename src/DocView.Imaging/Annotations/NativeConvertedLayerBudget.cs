using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>One sequential writer's additional original-note budget for native TIFF/PDF format conversion.</summary>
/// <remarks>Seeded once with all supplied edits, then reserves only retained originals absent from input.
/// Duplicate included pages count independently. Holds counts only; appearance allocations and per-page
/// source decoding have separate limits. Used by both native output writers, never for permission or logs.</remarks>
internal sealed class NativeConvertedLayerBudget
{
    private long marks, characters;
    /// <summary>Charges all admitted input metadata before any original layer can be materialized.</summary>
    internal NativeConvertedLayerBudget(NativeOutputPlan plan)
    {
        foreach (var page in plan.Pages)
            if (!page.Edits.IsDefaultOrEmpty)
                foreach (var edit in page.Edits) { marks++; characters += edit.Characters; }
        Check();
    }
    /// <summary>Reserves one unedited retained source layer before adding it to converted immutable intent.</summary>
    internal void Reserve(NativeAnnotationEdit edit) { marks++; characters += edit.Characters; Check(); }
    private void Check()
    {
        if (marks > NativeOutputProtocol.MaximumAnnotationEdits || characters > AnnotationInspectionProtocol.MaximumCharacters)
            throw new UnsupportedDocumentFeaturesException();
    }
}
