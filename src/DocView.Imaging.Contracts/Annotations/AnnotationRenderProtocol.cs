using System.Collections.Immutable;

namespace DocView.Imaging.Contracts;

/// <summary>Private immutable preview intent, distinct from native output policy and current write authority.</summary>
/// <remarks>Original ordinals address only the sealed selected source page. All labels/text are private
/// content. Groups/removed/edits are bounded and stream one item per frame, never one whole-page JSON array.</remarks>
public sealed record AnnotationRenderPlan(PageRequest Request, bool HasModifiedLayers = false,
    ImmutableArray<NativeAnnotationEdit> Edits = default, ImmutableArray<int> Removed = default,
    string Mode = "All", string? CurrentGroup = null, ImmutableArray<string> Groups = default);

/// <summary>Counts and captured source/view facts admitted before streaming private annotation items.</summary>
public sealed record AnnotationRenderBegin(PageRequest Request, bool HasModifiedLayers, int EditCount, int RemovedCount,
    int GroupCount, string Mode, string? CurrentGroup);

/// <summary>Strict versioned discriminated input: Begin, ordered Groups, ordered Removes, ordered Edits, Finish and EOF.</summary>
public sealed record AnnotationRenderInput(string Kind, int Position = 0, AnnotationRenderBegin? Begin = null,
    string? Group = null, int? Removed = null, NativeAnnotationEdit? Edit = null, int Version = 1);

/// <summary>Shared admission and union validation for the private annotation preview process.</summary>
public static class AnnotationRenderProtocol
{
    /// <summary>Non-edit frames contain only bounded source paths, labels/counts or ordinals.</summary>
    public const int MaximumHeaderBytes = 32 * 1024;
    /// <summary>A single escaped UTF-8 text mark; checked before allocation on the receiving side.</summary>
    public const int MaximumEditBytes = AnnotationInspectionProtocol.MaximumReplyBytes;

    /// <summary>Checks initial counts/mode and positive source facts before any source/native IO.</summary>
    public static void Validate(AnnotationRenderBegin begin)
    {
        ArgumentNullException.ThrowIfNull(begin); ArgumentNullException.ThrowIfNull(begin.Request); PageProtocol.Validate(begin.Request);
        if (begin.Request.ProbeOnly || begin.Request.ExpectedPages <= 0 || begin.Request.ExpectedBytes is null ||
            begin.Request.ExpectedFormat is null || begin.EditCount is < 0 or > AnnotationInspectionProtocol.MaximumMarks ||
            begin.RemovedCount is < 0 or > AnnotationInspectionProtocol.MaximumMarks || begin.GroupCount is < 0 or > AnnotationInspectionProtocol.MaximumMarks ||
            begin.Mode is not ("All" or "Hidden" or "CurrentGroup" or "SelectedGroups") ||
            begin.Mode != "SelectedGroups" && begin.GroupCount != 0 || begin.Mode != "CurrentGroup" && begin.CurrentGroup is not null ||
            !begin.HasModifiedLayers && (begin.EditCount != 0 || begin.RemovedCount != 0))
            throw new InvalidDataException("Invalid annotation render begin.");
        ValidateLabel(begin.CurrentGroup);
    }

    /// <summary>Rejects payload ambiguity and unsupported versions before interpreting a discriminated message.</summary>
    public static void Validate(AnnotationRenderInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Version != 1 || input.Position < 0 || input.Kind switch
        {
            "Begin" => input.Position != 0 || input.Begin is null || input.Group is not null || input.Removed is not null || input.Edit is not null,
            "Group" => input.Begin is not null || input.Group is null || input.Removed is not null || input.Edit is not null,
            "Remove" => input.Begin is not null || input.Group is not null || input.Removed is null || input.Edit is not null,
            "Edit" => input.Begin is not null || input.Group is not null || input.Removed is not null || input.Edit is null,
            "Finish" => input.Position != 0 || input.Begin is not null || input.Group is not null || input.Removed is not null || input.Edit is not null,
            _ => true
        }) throw new InvalidDataException("Invalid annotation render frame.");
    }

    /// <summary>Validates aggregate retained content and collisions before producer serialization or worker rendering.</summary>
    public static AnnotationRenderBegin Validate(AnnotationRenderPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var begin = new AnnotationRenderBegin(plan.Request, plan.HasModifiedLayers, plan.Edits.IsDefault ? 0 : plan.Edits.Length,
            plan.Removed.IsDefault ? 0 : plan.Removed.Length, plan.Groups.IsDefault ? 0 : plan.Groups.Length, plan.Mode, plan.CurrentGroup);
        Validate(begin); long characters = plan.CurrentGroup?.Length ?? 0;
        var removed = new HashSet<int>(); var edited = new HashSet<int>(); var groups = new HashSet<string>(StringComparer.Ordinal);
        if (!plan.Removed.IsDefault)
            foreach (int ordinal in plan.Removed)
                if (ordinal is < 0 or >= AnnotationInspectionProtocol.MaximumMarks || !removed.Add(ordinal))
                    throw new InvalidDataException("Invalid annotation removal ordinal.");
        if (!plan.Groups.IsDefault)
            foreach (string group in plan.Groups)
            {
                ArgumentNullException.ThrowIfNull(group); ValidateLabel(group);
                if (!groups.Add(group)) throw new InvalidDataException("Repeated annotation view group.");
                characters += group.Length;
            }
        if (!plan.Edits.IsDefault)
            foreach (var edit in plan.Edits)
            {
                ArgumentNullException.ThrowIfNull(edit); edit.Validate(); characters += edit.Characters;
                if (edit.SourceOrdinal is { } ordinal && (removed.Contains(ordinal) || !edited.Add(ordinal)))
                    throw new InvalidDataException("Ambiguous annotation edit target.");
            }
        if (characters > AnnotationInspectionProtocol.MaximumCharacters) throw new InvalidDataException("Annotation preview content budget exceeded.");
        return begin;
    }

    /// <summary>Display labels are content, not authority; reject malformed/oversized values without logging them.</summary>
    public static void ValidateLabel(string? value)
    {
        if (value?.Length > AnnotationInspectionProtocol.MaximumLabelCharacters || value?.Contains('\0') == true)
            throw new InvalidDataException("Invalid annotation view label.");
    }
}
