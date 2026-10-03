namespace DocView.Imaging.Contracts;

/// <summary>One retained authoring layer's captured metadata; null ordinal denotes an explicitly new mark.</summary>
/// <remarks>Only worker-private content. No viewer filter or permission crosses this boundary. The native
/// writer rechecks the targeted source's actual supported kind/encoding. Removal uses separate original
/// ordinals; opaque source layers are never fabricated as an editable shape or sent as raw DIB/tag bytes.</remarks>
public sealed record NativeAnnotationEdit(int? SourceOrdinal, string Kind, NativeAnnotationBounds Bounds,
    NativeAnnotationStyle Style, string? Group = null, string? IndexLabel = null, string? Text = null)
{
    /// <summary>Admits only complete bounded authoring metadata; native integer/encoding representability remains the writer's responsibility.</summary>
    public void Validate()
    {
        if (SourceOrdinal is < 0 or >= AnnotationInspectionProtocol.MaximumMarks)
            throw new InvalidDataException("Invalid source annotation edit ordinal.");
        AnnotationInspectionProtocol.Validate(AsMetadata());
    }

    /// <summary>Conservative string charge without retaining or logging any formatted content.</summary>
    public int Characters => AnnotationInspectionProtocol.Characters(AsMetadata());

    private NativeAnnotationMark AsMetadata() => new(SourceOrdinal ?? 0, Kind, Bounds, Group, IndexLabel, Style, Text, CanEdit: true);
}
