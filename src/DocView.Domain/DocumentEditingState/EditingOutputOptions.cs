namespace DocView.Domain;

/// <summary>Explicit checked output choices for one draft; null fields preserve the previous value.</summary>
/// <remarks>Used by the editor's Apply dialog and later output-plan workflows. These are metadata intents,
/// not native capability/fidelity proofs, signature changes, file preparation or database persistence.</remarks>
public sealed record EditingOutputOptions(EditingColorMode? Color = null, EditingAnnotationOutput? Annotations = null,
    EditingStampOutput? Stamps = null, EditingOutputFormat? Format = null)
{
    /// <summary>At least one page-level field requires explicit included-page targets.</summary>
    public bool HasPageChoices => Color is not null || Annotations is not null || Stamps is not null;
    /// <summary>Whether the user actually checked a field; an empty dialog cannot perform an Apply action.</summary>
    public bool HasChoices => HasPageChoices || Format is not null;
    /// <summary>Rejects invalid enum or empty selections before building any page/format delta.</summary>
    public void Validate()
    {
        if (!HasChoices || Color is { } color && !Enum.IsDefined(color) || Annotations is { } notes && !Enum.IsDefined(notes) ||
            Stamps is { } stamps && !Enum.IsDefined(stamps) || Format is { } format && !Enum.IsDefined(format))
            throw new ArgumentException("Invalid output options.");
    }
}

/// <summary>Atomic checked output settings in the same history as pages and annotation edits.</summary>
public sealed partial class DocumentEditingState
{
    /// <summary>Applies all checked fields and document format as one validated shared history action.</summary>
    /// <remarks>Application has already checked current access/revision. Unknown/excluded/duplicate targets,
    /// invalid choices or any invalid final page reject the complete batch before Record changes anything.
    /// Explicit colour applies even to a grayscale source (DIV-116); encoding remains the native writer's job.</remarks>
    public bool ApplyOutputOptions(IEnumerable<Guid> targets, EditingOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(targets); ArgumentNullException.ThrowIfNull(options); options.Validate();
        var selected = targets.Take(MaximumPages + 1).ToArray();
        if (options.HasPageChoices && selected.Length == 0) throw new ArgumentException("Output options need page targets.", nameof(targets));
        return ChangePages(selected, page => page with
        {
            Color = options.Color ?? page.Color,
            AnnotationOutput = options.Annotations ?? page.AnnotationOutput,
            StampOutput = options.Stamps ?? page.StampOutput
        },
            includedOnly: true, afterFormat: options.Format);
    }
}
