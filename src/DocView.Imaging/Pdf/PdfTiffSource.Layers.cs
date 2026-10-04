using System.Collections.Immutable;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Canonical Wang-to-PDF note projection; unknown retained source data never becomes a guessed editable note.</summary>
internal sealed partial class PdfTiffSource
{
    /// <summary>Request-wide additional retained-note budget, seeded by every already admitted input edit.</summary>
    /// <remarks>One sequential PDF writer owns it; repeated included source pages reserve independently.
    /// String charges contain counts only. Appearance allocation has its own tighter native authoring budget.</remarks>
    internal sealed class LayerBudget
    {
        private long marks, characters;
        /// <summary>Charges already validated input metadata once; source-only notes reserve later when their page is selected.</summary>
        internal LayerBudget(NativeOutputPlan plan)
        {
            foreach (var page in plan.Pages)
                if (!page.Edits.IsDefaultOrEmpty)
                    foreach (var edit in page.Edits) { marks++; characters += edit.Characters; }
        }
        /// <summary>Reserves an original note absent from input edits, before it can enter converted output metadata.</summary>
        internal void Reserve(NativeAnnotationEdit edit)
        {
            marks++; characters += edit.Characters;
            if (marks > NativeOutputProtocol.MaximumAnnotationEdits || characters > AnnotationInspectionProtocol.MaximumCharacters)
                throw new UnsupportedDocumentFeaturesException();
        }
    }

    /// <summary>Owns one selected payload until canonical fields transfer into immutable native-note values; no tag-wide rewrite or raw bytes transfer.</summary>
    private ImmutableArray<NativeAnnotationEdit> ResolveLayers(ClassicTiffOutputSource.Directory directory,
        NativeOutputPage intent, LayerBudget budget, int? sourceCodePage, CancellationToken token)
    {
        if (intent.Annotations == NativeAnnotationOutput.Remove) return [];
        var tag = directory.Tags.SingleOrDefault(value => value.Number == 32932);
        byte[] data = tag is null ? [] : new byte[checked((int)tag.Bytes)];
        try
        {
            if (tag is not null) ClassicTiffOutputSource.ReadAt(source.Guard, tag.Position, data);
            token.ThrowIfCancellationRequested(); var envelope = WangAnnotationEnvelope.TakeOwnership(data);
            if (envelope.Issue != WangAnnotationEnvelopeIssue.None) throw new UnsupportedDocumentFeaturesException();
            var originalOrdinals = envelope.Blocks.Where(block => block.Kind == 5).Select(block => block.MarkOrdinal!.Value).ToHashSet();
            var removed = intent.RemovedOrdinals.IsDefault ? [] : intent.RemovedOrdinals.ToHashSet();
            if (!removed.IsSubsetOf(originalOrdinals)) throw new FileMetadataMismatchException();
            var supplied = intent.Edits.IsDefault ? ImmutableArray<NativeAnnotationEdit>.Empty : intent.Edits;
            var targets = supplied.Where(edit => edit.SourceOrdinal is not null).ToDictionary(edit => edit.SourceOrdinal!.Value);
            if (targets.Keys.Any(ordinal => !originalOrdinals.Contains(ordinal) || removed.Contains(ordinal))) throw new FileMetadataMismatchException();
            if (envelope.Blocks.IsEmpty || originalOrdinals.Count > 0 && originalOrdinals.SetEquals(removed))
                return supplied.Where(edit => edit.SourceOrdinal is null).ToImmutableArray();
            if (originalOrdinals.Count == 0) throw new UnsupportedDocumentFeaturesException();
            if (intent.Page.Tiff!.Orientation != 1) throw new UnsupportedDocumentFeaturesException();
            var values = WangAnnotationValueReader.Read(envelope, sourceCodePage ?? 0, token);
            if (values.Issues.Length != 0 || values.Marks.Length != originalOrdinals.Count) throw new UnsupportedDocumentFeaturesException();
            var result = ImmutableArray.CreateBuilder<NativeAnnotationEdit>();
            foreach (var mark in values.Marks)
            {
                token.ThrowIfCancellationRequested(); if (removed.Contains(mark.Ordinal)) continue;
                var original = CanonicalLayer(mark);
                NativeAnnotationEdit retained;
                if (targets.TryGetValue(mark.Ordinal, out var edited))
                {
                    if (edited.Kind != original.Kind || edited.IndexLabel != original.IndexLabel ||
                        edited.CreationUnixSeconds is { } created && created != original.CreationUnixSeconds)
                        throw new UnsupportedDocumentFeaturesException();
                    retained = edited with { SourceOrdinal = null, CreationUnixSeconds = original.CreationUnixSeconds };
                }
                else { retained = original; budget.Reserve(retained); }
                retained.Validate(); result.Add(retained);
            }
            foreach (var added in supplied.Where(edit => edit.SourceOrdinal is null)) result.Add(added);
            if (result.Count > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
            return result.ToImmutable();
        }
        finally { Array.Clear(data); }
    }

    /// <summary>Projects only the known neutral authoring profile; preserves actual author/index/style/text and creation time without ANSI re-encoding.</summary>
    private static NativeAnnotationEdit CanonicalLayer(WangAnnotationMark mark)
    {
        var projected = AnnotationInspectionDecoder.Project(mark, 1);
        if (!projected.CanEdit || projected.Group is null || mark.Attributes is not { } attributes || mark.Points is not null ||
            attributes.Visible != 1 || attributes.Highlighting != 0 || attributes.Transparent != 0 || attributes.UnixSeconds <= 0 ||
            attributes.Reserved1 != 0 || attributes.Reserved2 != 0 || attributes.Reserved3 != 0 || attributes.Reserved4 is not (0 or 1046591) ||
            attributes.ReservedTail.Any(value => value != 0) ||
            attributes.Font.Width != 0 || attributes.Font.Escapement != 0 || attributes.Font.Orientation != 0 ||
            attributes.Font.Italic > 1 || attributes.Font.Underline > 1 || attributes.Font.Strikeout > 1 ||
            mark.NamedRecords.Any(record => record.Name is not ("OiGroup" or "OiIndex" or "OiAnText" or "OiAnoDat")))
            throw new UnsupportedDocumentFeaturesException();
        if (mark.Text is { } text && (projected.Kind is not ("Text" or "Note") || text.Orientation != 0 || text.Reserved != 0 ||
            text.CreationScale != 0 || !text.Tail.IsEmpty)) throw new UnsupportedDocumentFeaturesException();
        if (mark.Rotation is { } rotation && (rotation.Rotation != 1 || rotation.Scale != 1000 || rotation.HorizontalResolution != 96 ||
            rotation.VerticalResolution != 96 || rotation.OriginalHorizontalResolution != 96 || rotation.OriginalVerticalResolution != 96 ||
            rotation.Reserved1 != 0 || rotation.Reserved2 != 0 || !rotation.Tail.IsEmpty)) throw new UnsupportedDocumentFeaturesException();
        var result = new NativeAnnotationEdit(null, projected.Kind, projected.Bounds!, projected.Style!, projected.Group,
            projected.IndexLabel, projected.Text, attributes.UnixSeconds);
        result.Validate(); return result;
    }
}
