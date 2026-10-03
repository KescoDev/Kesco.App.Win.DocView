using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Filters original PDF annotation appearances only in the worker's ephemeral in-memory document.</summary>
/// <remarks>PageDecoder lends a native page opened from a sealed read-only source for one rendition. This
/// adapter never saves it, executes actions, reconstructs AP, substitutes fonts or interprets author groups
/// as permissions. It closes borrowed annotation handles before descending removal and leaves native
/// appearance resources for PDFium. New/changed appearances remain a separate unsupported capability.</remarks>
internal static class PdfAnnotationPreview
{
    /// <summary>Applies captured original removals and transient group visibility, retaining original index identities until all decisions are made.</summary>
    internal static void Apply(FpdfPageT page, AnnotationRenderPlan plan)
    {
        if (!plan.Edits.IsDefaultOrEmpty) throw new UnsupportedDocumentFeaturesException();
        int count = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (count is < 0 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
        var removed = plan.Removed.IsDefault ? [] : plan.Removed.ToHashSet();
        if (removed.Any(ordinal => ordinal < 0 || ordinal >= count)) throw new FileMetadataMismatchException();
        // Hidden means no annotation rendering flag; no author decode or native page mutation is needed.
        if (plan.Mode == "Hidden") return;
        if (plan.Mode is "CurrentGroup" or "SelectedGroups")
        {
            var groups = plan.Groups.IsDefault ? new HashSet<string>(StringComparer.Ordinal) : plan.Groups.ToHashSet(StringComparer.Ordinal);
            int remaining = AnnotationInspectionProtocol.MaximumCharacters;
            for (int ordinal = 0; ordinal < count; ordinal++)
            {
                if (removed.Contains(ordinal)) continue;
                var annotation = fpdf_annot.FPDFPageGetAnnot(page, ordinal) ?? throw new UnsupportedDocumentFeaturesException();
                try
                {
                    string? group = PdfAnnotationMetadataReader.ReadGroupForFiltering(annotation, Math.Min(remaining, AnnotationInspectionProtocol.MaximumLabelCharacters));
                    remaining -= group?.Length ?? 0;
                    bool visible = plan.Mode == "CurrentGroup" ? string.Equals(group, plan.CurrentGroup, StringComparison.Ordinal) : group is not null && groups.Contains(group);
                    if (!visible) removed.Add(ordinal);
                }
                finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
            }
        }
        foreach (int ordinal in removed.OrderDescending())
            if (fpdf_annot.FPDFPageRemoveAnnot(page, ordinal) == 0) throw new InvalidDataException("Native annotation preview filtering failed.");
        if (fpdf_annot.FPDFPageGetAnnotCount(page) != count - removed.Count) throw new InvalidDataException("Native annotation preview count mismatch.");
    }
}
