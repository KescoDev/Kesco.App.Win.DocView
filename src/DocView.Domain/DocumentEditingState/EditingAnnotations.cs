using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Explicit persisted-layer intent, independent of window-local visibility or selection.</summary>
/// <remarks>Used by the editing graph and later output preparation. Intent is not proof that a native writer
/// can preserve/burn a particular source. Unknown content must not be silently dropped to satisfy the choice.</remarks>
public enum EditingAnnotationOutput
{
    /// <summary>Preserve original layers, including hidden/opaque content.</summary>
    Keep,
    /// <summary>Explicitly incorporate layers into page content; the adapter must establish fidelity first.</summary>
    Burn,
    /// <summary>Explicit destructive removal, subject to current Application permission.</summary>
    Remove
}

/// <summary>Legacy DB-stamp output choices; stamps have no independent file-layer Keep choice.</summary>
public enum EditingStampOutput
{
    /// <summary>Include the authorized stamp appearance in prepared page content.</summary>
    Burn,
    /// <summary>Explicitly exclude stamp appearance from output.</summary>
    Remove
}

/// <summary>Business-facing layer kinds; native payload/appearance resources remain in the source artifact.</summary>
public enum EditingAnnotationKind
{
    /// <summary>Content is retained, but cannot be faithfully interpreted as editable metadata.</summary>
    Opaque,
    /// <summary>Source line/freehand geometry, retained without offering incomplete style editing.</summary>
    Line,
    /// <summary>Source embedded image, retained in its owned artifact rather than in undo state.</summary>
    Image,
    /// <summary>Filled rectangle created by the marker command.</summary>
    Marker,
    /// <summary>Outline rectangle with explicit colour and thickness.</summary>
    Frame,
    /// <summary>Typed text with foreground colour and font.</summary>
    Text,
    /// <summary>Text with a background/frame, preserving both colours and line width.</summary>
    Note,
    /// <summary>Other supported read-only source appearance; no invented editable replacement.</summary>
    Other
}

/// <summary>Portable author-facing font choice in points; it owns no UI/native font resource.</summary>
/// <remarks>Verified legacy LOGFONTA/GetFont treats positive lfHeight as point size. Native adapters retain
/// unrepresented source flags independently; this value must never be used to overwrite opaque fonts.</remarks>
public sealed record EditingAnnotationFont(string Family, double PointSize, int Weight = 400,
    bool Italic = false, bool Underline = false, bool Strikeout = false)
{
    /// <summary>Rejects unbounded names/nonfinite sizes before retaining a style or creating native resources.</summary>
    public void Validate()
    {
        if (string.IsNullOrEmpty(Family) || Family.Length > 256 || Family.Contains('\0') ||
            !double.IsFinite(PointSize) || PointSize is <= 0 or > 4096 || Weight is < 0 or > 1000)
            throw new ArgumentException("Invalid annotation font.");
    }
}

/// <summary>Complete undoable style; colours are packed ARGB and line width uses original page units.</summary>
public sealed record EditingAnnotationStyle(uint PrimaryColor, uint SecondaryColor, double LineWidth = 0,
    EditingAnnotationFont? Font = null)
{
    /// <summary>Validates the metadata contract without resolving a machine font or drawing any pixels.</summary>
    public void Validate()
    {
        if (!double.IsFinite(LineWidth) || LineWidth < 0) throw new ArgumentException("Invalid annotation line width.");
        Font?.Validate();
    }
}

/// <summary>One stable layer's portable metadata, separate from selection, view filters and owned native bytes.</summary>
/// <remarks>SourceOrdinal locates the original layer within this page's immutable artifact; it is not a DB ID
/// or authority. Null denotes a new layer. Group/IndexLabel are preserved display/order metadata, never access
/// tokens. Opaque/read-only layers may lack geometry/style/text but always retain their original identity.
/// Soft removal is explicit and reversible. Text/labels must never be logged or sent in diagnostic callbacks.</remarks>
public sealed record EditingAnnotation(Guid Id, int? SourceOrdinal, EditingAnnotationKind Kind,
    EditingRectangle? Bounds = null, string? Group = null, string? IndexLabel = null,
    EditingAnnotationStyle? Style = null, string? Text = null, bool CanEdit = false, bool IsRemoved = false)
{
    /// <summary>Whether this is one of the four legacy authoring commands, independent of current permission.</summary>
    public bool IsAuthoringKind => Kind is EditingAnnotationKind.Marker or EditingAnnotationKind.Frame or
        EditingAnnotationKind.Text or EditingAnnotationKind.Note;
    /// <summary>Conservative retained-string charge; used for current/history memory reservations.</summary>
    internal int Characters => (Group?.Length ?? 0) + (IndexLabel?.Length ?? 0) + (Text?.Length ?? 0) + (Style?.Font?.Family.Length ?? 0);
    /// <summary>Rejects invalid source/draft metadata; off-page original geometry remains representable for Keep.</summary>
    public void Validate()
    {
        if (Id == Guid.Empty || SourceOrdinal is < 0 || !Enum.IsDefined(Kind) ||
            Bounds is { } bounds && !bounds.IsFinite ||
            Group?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || Group?.Contains('\0') == true ||
            IndexLabel?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || IndexLabel?.Contains('\0') == true ||
            Text?.Length > DocumentEditingState.MaximumAnnotationTextCharacters || Text?.Contains('\0') == true)
            throw new ArgumentException("Invalid annotation metadata.");
        Style?.Validate();
        if (CanEdit && (!IsAuthoringKind || Bounds is not { Width: > 0, Height: > 0 } || Style is null ||
            Kind is EditingAnnotationKind.Text or EditingAnnotationKind.Note && (Text is null || Style.Font is null)))
            throw new ArgumentException("Incomplete editable annotation.");
    }
}

/// <summary>Lazy selected-page source inspection, not a renderer/save/permission capability.</summary>
/// <remarks>HasOpaqueContent protects unrepresented original blocks. Oversized/incomplete inspection must be
/// refused by the adapter, not reported as an empty successful page. Application owns native source resources.</remarks>
public sealed record EditingAnnotationInspection(ImmutableArray<EditingAnnotation> Marks, bool HasOpaqueContent = false);

/// <summary>Shared immutable annotation state for one hydrated logical page, excluding window selection/filter.</summary>
public sealed record EditingPageAnnotations(Guid Page, ImmutableArray<EditingAnnotation> Marks, bool HasOpaqueContent, bool IsModified = false);

/// <summary>Window-local visibility choices; changing these never mutates output intent or content history.</summary>
public enum EditingAnnotationViewMode
{
    /// <summary>Show all retained layers.</summary>
    All,
    /// <summary>Hide all layers in this view.</summary>
    Hidden,
    /// <summary>Show the current user's display group.</summary>
    CurrentGroup,
    /// <summary>Show only explicitly selected display groups.</summary>
    SelectedGroups
}

/// <summary>Pure visibility predicate shared by portable editor state; group matching preserves legacy ordinal semantics.</summary>
/// <remarks>It is intentionally absent from native output/removal requests. Group membership grants no write right.</remarks>
public sealed record EditingAnnotationView(EditingAnnotationViewMode Mode = EditingAnnotationViewMode.All,
    string? CurrentGroup = null, ImmutableHashSet<string>? Groups = null)
{
    /// <summary>Bounds detached view metadata at Application/Core entry; labels remain content and confer no authority.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || CurrentGroup?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || CurrentGroup?.Contains('\0') == true ||
            Groups?.Count > DocumentEditingState.MaximumAnnotationsPerPage)
            throw new ArgumentException("Invalid annotation view.");
        long characters = CurrentGroup?.Length ?? 0;
        if (Groups is not null)
            foreach (string group in Groups)
            {
                if (group is null || group.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || group.Contains('\0'))
                    throw new ArgumentException("Invalid annotation view group.");
                characters += group.Length;
            }
        if (characters > 8 * 1024 * 1024) throw new ArgumentException("Annotation view content exceeds budget.");
    }

    /// <summary>Determines transient visibility, without changing a mark, granting authority or deleting content.</summary>
    public bool Includes(EditingAnnotation mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        if (mark.IsRemoved) return false;
        return Mode switch
        {
            EditingAnnotationViewMode.All => true,
            EditingAnnotationViewMode.Hidden => false,
            EditingAnnotationViewMode.CurrentGroup => string.Equals(mark.Group, CurrentGroup, StringComparison.Ordinal),
            EditingAnnotationViewMode.SelectedGroups => mark.Group is { } group && ContainsOrdinal(group),
            _ => throw new ArgumentException("Invalid annotation view mode.")
        };
    }
    /// <summary>Uses normalized sets directly; an externally supplied comparer cannot broaden legacy ordinal matching.</summary>
    private bool ContainsOrdinal(string group) => Groups is { } groups &&
        (groups.KeyComparer.Equals(StringComparer.Ordinal) ? groups.Contains(group) : groups.Any(value => string.Equals(value, group, StringComparison.Ordinal)));
}
