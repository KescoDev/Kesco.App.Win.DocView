using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Lazy annotation metadata and whole-action deltas owned by the same single-consumer page graph.</summary>
public sealed partial class DocumentEditingState
{
    /// <summary>Per-page typed layer budget; the original native tag remains separately owned by its artifact.</summary>
    public const int MaximumAnnotationsPerPage = 4096;
    /// <summary>Distinct layer identities retained across current metadata and both history branches.</summary>
    public const int MaximumRetainedAnnotations = 65536;
    /// <summary>Authoring text limit in UTF-16 characters; native codecs additionally validate encoded bytes.</summary>
    public const int MaximumAnnotationTextCharacters = 64000;
    /// <summary>Group/index label budget, not an authorization rule or guessed source encoding.</summary>
    public const int MaximumAnnotationLabelCharacters = 4096;
    /// <summary>Maximum reserved string characters across each identity's largest current/history value.</summary>
    public const int MaximumAnnotationCharacters = 8 * 1024 * 1024;
    /// <summary>Conservative before/after string charge of retained annotation history; oldest actions are evicted.</summary>
    public const int MaximumAnnotationHistoryCharacters = 16 * 1024 * 1024;

    private sealed record AnnotationChange(Guid Page, int Index, EditingAnnotation? Before, EditingAnnotation After);
    private readonly Dictionary<Guid, AnnotationPage> annotationPages = [];
    private ImmutableDictionary<Guid, EditingPageAnnotations> annotationSnapshot = ImmutableDictionary<Guid, EditingPageAnnotations>.Empty;
    private long retainedAnnotationCharacters;

    /// <summary>Installs source metadata once without dirty/undo mutation, retaining native bytes outside Domain.</summary>
    /// <remarks>Application calls this only after current authorization and complete selected-page inspection.
    /// Repeated hydration cannot replace an already edited page. Previous page history remains valid because
    /// it never owns this separate source store. Revision advances to invalidate pre-inspection frames.</remarks>
    public bool LoadAnnotations(Guid pageId, EditingAnnotationInspection inspection)
    {
        ArgumentNullException.ThrowIfNull(inspection); var page = pages[Find(pageId)];
        if (annotationPages.ContainsKey(pageId)) return false;
        if (inspection.Marks.IsDefault || inspection.Marks.Length > MaximumAnnotationsPerPage)
            throw new ArgumentException("Invalid annotation inspection.", nameof(inspection));
        var ordinals = new HashSet<int>(); var ids = new HashSet<Guid>();
        foreach (var mark in inspection.Marks)
        {
            ArgumentNullException.ThrowIfNull(mark); mark.Validate();
            if (mark.SourceOrdinal is not { } ordinal || ordinal >= MaximumAnnotationsPerPage || !ordinals.Add(ordinal) || !ids.Add(mark.Id) || mark.IsRemoved)
                throw new ArgumentException("Invalid source annotation identity.", nameof(inspection));
            ValidateNativeCoordinates(page, mark, requireInside: false);
        }
        var existing = ReferencedAnnotations().ToArray();
        var identities = existing.Select(mark => mark.Id).ToHashSet();
        if (inspection.Marks.Any(mark => identities.Contains(mark.Id))) throw new ArgumentException("Duplicate annotation identity.");
        ValidateAnnotationReservation(existing.Concat(inspection.Marks));
        var installed = new AnnotationPage(inspection.Marks, inspection.HasOpaqueContent);
        annotationPages.Add(pageId, installed); annotationSnapshot = annotationSnapshot.Add(pageId, installed.Snapshot(pageId)); revision++;
        return true;
    }

    /// <summary>Whether complete selected-page metadata is already retained; false is unloaded, never an empty result.</summary>
    public bool HasLoadedAnnotations(Guid pageId) => annotationPages.ContainsKey(pageId);

    /// <summary>Adds one explicitly authored marker/frame/text/note as one shared undo action.</summary>
    /// <remarks>Application supplies current-user group and rechecks current image/signatures before this call.
    /// Null SourceOrdinal means new content; callers cannot impersonate an original opaque/resource layer.</remarks>
    public bool AddAnnotation(Guid pageId, EditingAnnotation mark)
    {
        ArgumentNullException.ThrowIfNull(mark); mark.Validate(); var page = IncludedPage(pageId); var state = LoadedPage(pageId);
        if (mark.SourceOrdinal is not null || !mark.CanEdit || !mark.IsAuthoringKind || mark.IsRemoved || state.Marks.Count >= MaximumAnnotationsPerPage)
            throw new ArgumentException("Invalid new annotation.", nameof(mark));
        ValidateNativeCoordinates(page, mark, requireInside: true);
        // Capture the persisted layer position once; history reuses it and never recalculates during redo.
        if (mark.IndexLabel is null) mark = mark with { IndexLabel = EditingAnnotationOrder.Next(state.Marks) };
        var referenced = ReferencedAnnotations().ToArray();
        if (referenced.Any(value => value.Id == mark.Id)) throw new ArgumentException("Duplicate annotation identity.");
        ValidateAnnotationReservation(referenced.Append(mark));
        return Record([], format, [new(pageId, state.Marks.Count, null, mark)]);
    }

    /// <summary>Replaces a known layer's complete metadata atomically, including line width in undo/redo.</summary>
    /// <remarks>Stable source identity/kind/capability/removal state cannot be replaced by UI input. Unchanged
    /// off-page original bounds remain representable; moved/resized geometry must fit the source page.</remarks>
    public bool EditAnnotation(Guid pageId, EditingAnnotation replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement); replacement.Validate(); var page = IncludedPage(pageId); var state = LoadedPage(pageId);
        int index = FindAnnotation(state, replacement.Id); var previous = state.Marks[index];
        if (!previous.CanEdit || previous.IsRemoved || replacement.SourceOrdinal != previous.SourceOrdinal || replacement.Kind != previous.Kind ||
            replacement.CanEdit != previous.CanEdit || replacement.IsRemoved || replacement.IndexLabel != previous.IndexLabel)
            throw new ArgumentException("Source annotation cannot be replaced.", nameof(replacement));
        ValidateNativeCoordinates(page, replacement, requireInside: replacement.Bounds != previous.Bounds);
        if (replacement == previous) return false;
        ValidateAnnotationReservation(ReferencedAnnotations().Append(replacement));
        return Record([], format, [new(pageId, index, previous, replacement)]);
    }

    /// <summary>Explicitly soft-removes a captured batch as one action; view visibility is intentionally absent.</summary>
    /// <remarks>Opaque layers may only be removed through this explicit current-authorized intent, not through
    /// unsupported decoding, clipping or hidden groups. An opaque whole-page suffix is not a known mark ID.</remarks>
    public bool RemoveAnnotations(Guid pageId, IEnumerable<Guid> targets)
    {
        _ = IncludedPage(pageId); var state = LoadedPage(pageId); ArgumentNullException.ThrowIfNull(targets);
        var selected = targets.Take(MaximumAnnotationsPerPage + 1).ToArray();
        if (selected.Length > MaximumAnnotationsPerPage || selected.Distinct().Count() != selected.Length)
            throw new ArgumentException("Invalid annotation selection.", nameof(targets));
        var indices = state.Marks.Select((mark, index) => (mark.Id, index)).ToDictionary(value => value.Id, value => value.index);
        var changes = ImmutableArray.CreateBuilder<AnnotationChange>();
        foreach (var id in selected)
        {
            if (!indices.TryGetValue(id, out int index)) throw new ArgumentException("Unknown annotation.", nameof(targets));
            var previous = state.Marks[index];
            if (!previous.IsRemoved) changes.Add(new(pageId, index, previous, previous with { IsRemoved = true }));
        }
        return Record([], format, changes.ToImmutable());
    }

    /// <summary>Sets explicit annotation output for selected included pages as one undoable action.</summary>
    public bool SetAnnotationOutput(IEnumerable<Guid> targets, EditingAnnotationOutput output)
    {
        if (!Enum.IsDefined(output)) throw new ArgumentOutOfRangeException(nameof(output));
        return ChangePages(targets, page => page with { AnnotationOutput = output }, includedOnly: true);
    }
    /// <summary>Sets explicit DB-stamp output intent; no row/signature is created or deleted by this metadata operation.</summary>
    public bool SetStampOutput(IEnumerable<Guid> targets, EditingStampOutput output)
    {
        if (!Enum.IsDefined(output)) throw new ArgumentOutOfRangeException(nameof(output));
        return ChangePages(targets, page => page with { StampOutput = output }, includedOnly: true);
    }

    /// <summary>Retains both branch identities/text reservations, so later undo/redo cannot exceed a newly hydrated graph's budget.</summary>
    private IEnumerable<EditingAnnotation> ReferencedAnnotations() => annotationPages.Values.SelectMany(state => state.Marks)
        .Concat(undo.Concat(redo).SelectMany(action => action.AnnotationChanges).SelectMany(change =>
            change.Before is null ? new[] { change.After } : new[] { change.Before, change.After }));

    /// <summary>Reserves each identity's largest reachable string state; shared strings are not repeatedly copied into history.</summary>
    private static void ValidateAnnotationReservation(IEnumerable<EditingAnnotation> source)
    {
        var maximum = new Dictionary<Guid, int>(); long characters = 0;
        foreach (var mark in source)
        {
            int before = maximum.GetValueOrDefault(mark.Id), after = Math.Max(before, mark.Characters);
            if (!maximum.ContainsKey(mark.Id) && maximum.Count >= MaximumRetainedAnnotations)
                throw new ArgumentException("Annotation identity capacity exceeded.");
            maximum[mark.Id] = after; characters += after - before;
            if (characters > MaximumAnnotationCharacters) throw new ArgumentException("Annotation text capacity exceeded.");
        }
    }
    /// <summary>Checks source units once; unchanged original off-page geometry is retained, never silently clipped.</summary>
    private static void ValidateNativeCoordinates(EditingPage page, EditingAnnotation mark, bool requireInside)
    {
        if (mark.Bounds is not { } bounds) return;
        if (page.Geometry.Space == EditingCoordinateSpace.Pixels &&
            (bounds.X != Math.Truncate(bounds.X) || bounds.Y != Math.Truncate(bounds.Y) ||
             bounds.Width != Math.Truncate(bounds.Width) || bounds.Height != Math.Truncate(bounds.Height)) ||
            requireInside && !page.Geometry.AllowsCrop(bounds)) throw new ArgumentException("Invalid source annotation bounds.");
    }
    /// <summary>Rejects editing a soft-deleted page before creating a delta.</summary>
    private EditingPage IncludedPage(Guid id) => pages[Find(id)] is { IsIncluded: true } page ? page :
        throw new ArgumentException("Excluded editing page.", nameof(id));
    /// <summary>Unloaded is a required inspection step, never an inferred empty annotation collection.</summary>
    private AnnotationPage LoadedPage(Guid id) => annotationPages.TryGetValue(id, out var page) ? page :
        throw new ArgumentException("Annotation page is not inspected.", nameof(id));
    /// <summary>Resolves one stable mark identity within a previously inspected page.</summary>
    private static int FindAnnotation(AnnotationPage state, Guid id)
    {
        int index = state.Marks.FindIndex(mark => mark.Id == id);
        return index >= 0 ? index : throw new ArgumentException("Unknown annotation.", nameof(id));
    }
    /// <summary>After clearing redo, releases only undone-import metadata absent from the current page snapshot.</summary>
    private void PruneAnnotationPages()
    {
        if (annotationPages.Count == 0) return;
        foreach (var id in annotationPages.Keys.Where(id => !annotationSnapshot.ContainsKey(id)).ToArray()) annotationPages.Remove(id);
    }
    /// <summary>Exposes only current pages; metadata of undone imports remains private for possible redo.</summary>
    private ImmutableDictionary<Guid, EditingPageAnnotations> AnnotationSnapshots() => annotationSnapshot;
    /// <summary>Single-consumer live metadata; immutable per-page snapshots are reused until its own mutation.</summary>
    private sealed class AnnotationPage(ImmutableArray<EditingAnnotation> source, bool opaque)
    {
        internal readonly List<EditingAnnotation> Marks = source.ToList();
        private EditingPageAnnotations? snapshot;
        internal void Invalidate() => snapshot = null;
        internal EditingPageAnnotations Snapshot(Guid id) => snapshot ??= new(id, Marks.ToImmutableArray(), opaque,
            Marks.Count != source.Length || !Marks.SequenceEqual(source));
    }
}
