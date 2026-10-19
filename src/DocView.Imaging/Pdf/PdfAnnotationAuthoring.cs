using System.Collections.Immutable;
using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Применяет зафиксированные поддерживаемые правки слоёв PDF к закрытой странице без изменения источника и посторонних аннотаций.</summary>
/// <remarks>Preview/output lend the native document/page and share the appearance budget for their request.
/// Existing ordinals remain stable; new layers append in intent order. Failures require discarding the entire
/// private document. The adapter never removes unrelated layers, executes actions or decides permissions.
/// Native imports, page handles and pinned encoded appearance buffers are owned only until each AP is attached.</remarks>
internal static class PdfAnnotationAuthoring
{
    /// <summary>Зафиксированные идентичность до удаления и направление для проверки закрытого результата; строки заимствуются из неизменного намерения.</summary>
    internal sealed record ExpectedLayer(int Ordinal, NativeAnnotationEdit Edit, int NativeQuarterTurns, NativePdfBox NativeBounds);

    /// <summary>Ограниченные общие импортированные ресурсы библиотеки, разделяемые всеми страницами одного выходного запроса.</summary>
    internal sealed class Budget
    {
        private int remaining = IPdfAnnotationAppearance.MaximumRequestBytes;
        internal void Charge(int bytes)
        {
            if (bytes is < 1 or > IPdfAnnotationAppearance.MaximumBytes || bytes > remaining) throw new UnsupportedDocumentFeaturesException();
            remaining -= bytes;
        }
    }

    /// <summary>Перепроверяет возможности исходных правок до создания оформления; неполная страница не выдаётся.</summary>
    internal static ImmutableArray<ExpectedLayer> Apply(FpdfDocumentT document, FpdfPageT page, NativeEditingPage prepared,
        ImmutableArray<NativeAnnotationEdit> edits, IPdfAnnotationAppearance? backend, Budget budget, CancellationToken token)
    {
        if (edits.IsDefaultOrEmpty) return [];
        var geometry = PdfSourceGeometry.TryCreate(prepared) ?? throw new UnsupportedDocumentFeaturesException();
        int originalCount = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (originalCount is < 0 or > AnnotationInspectionProtocol.MaximumMarks ||
            originalCount + edits.Count(edit => edit.SourceOrdinal is null) > AnnotationInspectionProtocol.MaximumMarks)
            throw new UnsupportedDocumentFeaturesException();
        var targets = new HashSet<int>(); var unchanged = new HashSet<int>(); var orientations = new Dictionary<int, int>(); long characters = 0;
        foreach (var edit in edits)
        {
            token.ThrowIfCancellationRequested();
            edit.Validate(); characters += edit.Characters;
            if (characters > AnnotationInspectionProtocol.MaximumCharacters)
                throw new UnsupportedDocumentFeaturesException();
            if (edit.SourceOrdinal is not { } ordinal) continue;
            if (ordinal >= originalCount || !targets.Add(ordinal)) throw new FileMetadataMismatchException();
            var annotation = fpdf_annot.FPDFPageGetAnnot(page, ordinal) ?? throw new FileMetadataMismatchException();
            try
            {
                using var rect = new FS_RECTF_();
                if (fpdf_annot.FPDFAnnotGetRect(annotation, rect) == 0) throw new UnsupportedDocumentFeaturesException();
                var bounds = geometry.Normalize(rect.Left, rect.Bottom, rect.Right, rect.Top) ?? throw new UnsupportedDocumentFeaturesException();
                string? group = PdfAnnotationMetadataReader.ReadString(annotation, "T", AnnotationInspectionProtocol.MaximumLabelCharacters, true);
                string? text = PdfAnnotationMetadataReader.ReadString(annotation, "Contents", AnnotationInspectionProtocol.MaximumTextCharacters, true);
                if (PdfEditableAnnotation.TryRead(annotation, ordinal, bounds, group, text) is not { } supported ||
                    supported.Mark.Kind != edit.Kind) throw new UnsupportedDocumentFeaturesException();
                var original = supported.Mark; orientations.Add(ordinal, supported.NativeQuarterTurns);
                if (original.Bounds == edit.Bounds && original.Style == edit.Style && original.Group == edit.Group &&
                    original.IndexLabel == edit.IndexLabel && original.Text == edit.Text) unchanged.Add(ordinal);
            }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
        }
        var expected = ImmutableArray.CreateBuilder<ExpectedLayer>(edits.Length);
        foreach (var edit in edits)
        {
            int ordinal = edit.SourceOrdinal ?? fpdf_annot.FPDFPageGetAnnotCount(page);
            int orientation = edit.SourceOrdinal is { } source ? orientations[source] : prepared.Pdf!.QuarterTurns;
            var box = geometry.Denormalize(edit.Bounds);
            expected.Add(new(ordinal, edit, orientation, box));
            if (edit.SourceOrdinal is { } existing && unchanged.Contains(existing)) continue;
            if (edit.Bounds.X < 0 || edit.Bounds.Y < 0 || edit.Bounds.X + edit.Bounds.Width > prepared.Width ||
                edit.Bounds.Y + edit.Bounds.Height > prepared.Height) throw new UnsupportedDocumentFeaturesException();
            int relativeTurns = (prepared.Pdf!.QuarterTurns - orientation + 4) % 4;
            var local = relativeTurns % 2 == 0 ? edit : edit with { Bounds = new(0, 0, edit.Bounds.Height, edit.Bounds.Width) };
            token.ThrowIfCancellationRequested();
            byte[] appearance = (backend ?? throw new UnsupportedDocumentFeaturesException()).Create(local, token); budget.Charge(appearance.Length);
            var annotation = edit.SourceOrdinal is null ? fpdf_annot.FPDFPageCreateAnnot(page, 13) : fpdf_annot.FPDFPageGetAnnot(page, ordinal);
            if (annotation is null) throw new InvalidDataException("PDF annotation allocation failed.");
            try
            {
                using var rect = new FS_RECTF_ { Left = (float)box.Left, Bottom = (float)box.Bottom, Right = (float)box.Right, Top = (float)box.Top };
                if (!float.IsFinite(rect.Left) || !float.IsFinite(rect.Right) || !float.IsFinite(rect.Top) || !float.IsFinite(rect.Bottom) ||
                    rect.Right <= rect.Left || rect.Top <= rect.Bottom || fpdf_annot.FPDFAnnotSetRect(annotation, rect) == 0 ||
                    fpdf_annot.FPDFAnnotSetFlags(annotation, 4) == 0) throw new UnsupportedDocumentFeaturesException();
                PdfEditableAnnotation.Write(annotation, edit, new(rect.Left, rect.Bottom, rect.Right, rect.Top), orientation);
                // Новый поток сбрасывает BBox и ресурсы. Повторно открываем аннотацию, чтобы отбросить старый кэш разобранной формы PDFium.
                ushort empty = 0;
                if (fpdf_annot.FPDFAnnotSetAP(annotation, 0, ref empty) == 0) throw new InvalidDataException("PDF annotation appearance reset failed.");
            }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
            annotation = fpdf_annot.FPDFPageGetAnnot(page, ordinal) ?? throw new InvalidDataException("PDF annotation missing after reset.");
            try { Attach(document, annotation, appearance, geometry.PlaceAppearance(edit.Bounds, relativeTurns), token); }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
        }
        return expected.MoveToImmutable();
    }

    /// <summary>Импортирует локальную страницу PDF как Form XObject во владении; только AppendObject передаёт владение формой.</summary>
    private static void Attach(FpdfDocumentT destination, FpdfAnnotationT annotation, byte[] bytes,
        (double A, double B, double C, double D, double E, double F) matrix, CancellationToken token)
    {
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var source = fpdfview.FPDF_LoadMemDocument(pin.AddrOfPinnedObject(), bytes.Length, null) ?? throw new InvalidDataException("PDF appearance cannot be opened.");
            try
            {
                if (fpdfview.FPDF_GetPageCount(source) != 1) throw new InvalidDataException("Invalid PDF appearance page count.");
                token.ThrowIfCancellationRequested();
                var template = fpdf_ppo.FPDF_NewXObjectFromPage(destination, source, 0) ?? throw new InvalidDataException("PDF appearance import failed.");
                try
                {
                    var form = fpdf_ppo.FPDF_NewFormObjectFromXObject(template) ?? throw new InvalidDataException("PDF appearance form allocation failed.");
                    bool transferred = false;
                    try
                    {
                        fpdf_edit.FPDFPageObjTransform(form, matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F);
                        if (fpdf_annot.FPDFAnnotAppendObject(annotation, form) == 0) throw new InvalidDataException("PDF appearance attachment failed.");
                        transferred = true;
                        if (fpdf_annot.FPDFAnnotGetObjectCount(annotation) != 1) throw new InvalidDataException("PDF appearance object count differs.");
                    }
                    finally { if (!transferred) fpdf_edit.FPDFPageObjDestroy(form); }
                }
                finally { fpdf_ppo.FPDF_CloseXObject(template); }
            }
            finally { fpdfview.FPDF_CloseDocument(source); }
        }
        finally { pin.Free(); }
    }
}
