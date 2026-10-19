namespace DocView.Imaging.Contracts;

/// <summary>One retained authoring layer's captured metadata; null ordinal denotes an explicitly new mark.</summary>
/// <remarks>Only worker-private content. No viewer filter or permission crosses this boundary. The native
/// writer rechecks the targeted source's actual supported kind/encoding. Removal uses separate original
/// ordinals; opaque source layers are never fabricated as an editable shape or sent as raw DIB/tag bytes.</remarks>
/// <param name="SourceOrdinal">Original immutable-page target; null denotes a newly authored or format-converted layer.</param>
/// <param name="Kind">One admitted authoring primitive, never a guessed replacement for opaque data.</param>
/// <param name="Bounds">Full source-space geometry before crop/flips/user turns, in native pixels or PDF points.</param>
/// <param name="Style">Complete colours, native-unit stroke and point-sized font used for independent output appearance.</param>
/// <param name="Group">Preserved source attribution or Application-supplied authenticated edit attribution; not an authority token.</param>
/// <param name="IndexLabel">Stable source-compatible stacking label; converting formats does not renumber unrelated notes.</param>
/// <param name="Text">Private Unicode content; source-codepage decoding/encoding belongs to the appropriate native adapter.</param>
/// <param name="CreationUnixSeconds">Optional preserved positive first-save instant used by native format conversion;
/// absent leaves an existing PDF creation date unchanged and uses the TIFF preparation timestamp for new Wang notes.</param>
public sealed record NativeAnnotationEdit(int? SourceOrdinal, string Kind, NativeAnnotationBounds Bounds,
    NativeAnnotationStyle Style, string? Group = null, string? IndexLabel = null, string? Text = null, int? CreationUnixSeconds = null)
{
    /// <summary>Admits only complete bounded authoring metadata; native integer/encoding representability remains the writer's responsibility.</summary>
    public void Validate()
    {
        if (SourceOrdinal is < 0 or >= AnnotationInspectionProtocol.MaximumMarks || CreationUnixSeconds is <= 0)
            throw new InvalidDataException("Invalid source annotation edit identity or creation instant.");
        AnnotationInspectionProtocol.Validate(AsMetadata());
    }

    /// <summary>Conservative string charge without retaining or logging any formatted content.</summary>
    public int Characters => AnnotationInspectionProtocol.Characters(AsMetadata());

    private NativeAnnotationMark AsMetadata() => new(SourceOrdinal ?? 0, Kind, Bounds, Group, IndexLabel, Style, Text, CanEdit: true);
}
