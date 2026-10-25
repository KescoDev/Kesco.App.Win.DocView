using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Chosen stored output, independent of the format of an imported client image.</summary>
public enum EditingOutputFormat
{
    /// <summary>Page-wise TIFF output; original raster fidelity/tags belong to the writer contract.</summary>
    Tiff,
    /// <summary>PDF output; preview rasterization never constitutes text/resource-preserving preparation.</summary>
    Pdf
}

/// <summary>Explicit page conversion intent, without encoding or silently changing native content.</summary>
public enum EditingColorMode
{
    /// <summary>Retain the inspected source representation.</summary>
    Preserve,
    /// <summary>User selected colour output.</summary>
    Color,
    /// <summary>User selected grayscale output.</summary>
    Grayscale,
    /// <summary>User selected black/white output.</summary>
    BlackWhite
}

/// <summary>One stable logical page referencing an owned immutable source artifact, never a bitmap or file path.</summary>
/// <remarks>Application owns the artifact lease. SourcePageIndex never changes when the user moves/excludes
/// a page. IsIncluded distinguishes soft deletion from physical removal during undo of an insertion.</remarks>
public sealed record EditingPage(Guid Id, Guid ArtifactId, int SourcePageIndex, EditingPageGeometry Geometry,
    EditingPageTransform Transform, EditingRectangle Crop, bool IsIncluded = true, EditingColorMode Color = EditingColorMode.Preserve,
    EditingAnnotationOutput AnnotationOutput = EditingAnnotationOutput.Keep, EditingStampOutput StampOutput = EditingStampOutput.Burn)
{
    /// <summary>Rejects corrupt inspection/restore data before it can enter the graph or history.</summary>
    public void Validate()
    {
        if (Id == Guid.Empty || ArtifactId == Guid.Empty || SourcePageIndex < 0 || !Enum.IsDefined(Color) ||
            !Enum.IsDefined(AnnotationOutput) || !Enum.IsDefined(StampOutput))
            throw new ArgumentException("Invalid editing page identity.");
        Geometry.Validate(); Transform.Validate();
        if (!Geometry.AllowsCrop(Crop)) throw new ArgumentException("Invalid source-space crop.");
    }
}

/// <summary>Detached current page graph/configuration for renderer/preparation requests; contains no resource ownership.</summary>
/// <remarks>Revision is an invalidation version, not a database revision or permission. Pages include excluded
/// pages in current order; output uses only IsIncluded rows. Array snapshots are never retained for each undo.</remarks>
public sealed record DocumentEditingSnapshot(long Revision, ImmutableArray<EditingPage> Pages, EditingOutputFormat Format,
    bool IsDirty, bool CanUndo, bool CanRedo, bool HistoryTruncated,
    ImmutableDictionary<Guid, EditingPageAnnotations>? Annotations = null);

/// <summary>Metadata-only page graph and bounded whole-action undo/redo used by the Application editing owner.</summary>
/// <remarks>Single-owner synchronous state: the Application queue serializes all calls and rechecks permissions.
/// Domain never reads files/SQL, starts tasks or disposes artifact leases. Pages are retained after soft deletion;
/// imported pages removed by undo remain referenced by redo until its branch is cleared. Source indices, crop
/// coordinates and density stay immutable unless changed by a typed operation. See DIV-081/082.</remarks>
public sealed partial class DocumentEditingState
{
    /// <summary>Technical materialization bound, checked before retaining a graph or importing more pages.</summary>
    public const int MaximumPages = 100000;
    /// <summary>Default retained actions; oldest actions are evicted without resetting the dirty checkpoint.</summary>
    public const int DefaultMaximumActions = 128;
    /// <summary>Default count of before/after page references retained by history, independent of bitmap sizes.</summary>
    public const int DefaultMaximumChangeEntries = 262144;

    private sealed record Change(int Index, EditingPage? Before, EditingPage After);
    private sealed record Action(ImmutableArray<Change> Changes, EditingOutputFormat BeforeFormat, EditingOutputFormat AfterFormat,
        long BeforeMarker, long AfterMarker, ImmutableArray<AnnotationChange> AnnotationChanges)
    {
        internal int Weight => Math.Max(1, Changes.Sum(x => x.Before is null ? 1 : 2) + AnnotationChanges.Sum(x => x.Before is null ? 1 : 2));
        internal long AnnotationCharacters => AnnotationChanges.Sum(x => (long)(x.Before?.Characters ?? 0) + x.After.Characters);
    }
    private readonly List<EditingPage> pages;
    private ImmutableArray<EditingPage> pageSnapshot;
    private readonly LinkedList<Action> undo = new(), redo = new();
    private readonly int maximumActions, maximumEntries;
    private int retainedEntries;
    private long revision, marker, nextMarker, savedMarker;
    private EditingOutputFormat format;
    private bool truncated;

    /// <summary>Starts a clean canonical graph; inspected sources and their leases remain owned by Application.</summary>
    /// <param name="source">Bounded initial canonical page order; at least one inspected page is required.</param>
    /// <param name="outputFormat">Initial stored output choice, independent of preview rotation.</param>
    /// <param name="maximumActions">Explicit per-session history count limit.</param>
    /// <param name="maximumChangeEntries">Capacity must accommodate one whole maximum-size page action.</param>
    public DocumentEditingState(IEnumerable<EditingPage> source, EditingOutputFormat outputFormat,
        int maximumActions = DefaultMaximumActions, int maximumChangeEntries = DefaultMaximumChangeEntries)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!Enum.IsDefined(outputFormat) || maximumActions < 1 || maximumActions > 4096 ||
            maximumChangeEntries < 2 * MaximumPages || maximumChangeEntries > 4 * DefaultMaximumChangeEntries)
            throw new ArgumentException("Invalid editor configuration.");
        pages = source.Take(MaximumPages + 1).ToList();
        if (pages.Count is 0 or > MaximumPages || pages.Any(x => x is null) || pages.Select(x => x.Id).Distinct().Count() != pages.Count)
            throw new ArgumentException("Invalid editing graph.", nameof(source));
        foreach (var page in pages) page.Validate();
        format = outputFormat; this.maximumActions = maximumActions; maximumEntries = maximumChangeEntries;
    }

    /// <summary>Whether current content differs by accepted actions from its saved checkpoint, even after history eviction.</summary>
    public bool IsDirty => marker != savedMarker;
    /// <summary>Opaque checkpoint from this graph; it contains no database or save authority.</summary>
    public sealed class Checkpoint
    {
        internal readonly DocumentEditingState Owner;
        internal readonly long Marker;
        private Checkpoint(DocumentEditingState owner, long marker) { Owner = owner; Marker = marker; }
        internal static Checkpoint Create(DocumentEditingState owner, long marker) => new(owner, marker);
    }
    /// <summary>Captures the current history position while an Application queue prepares immutable output.</summary>
    public Checkpoint CaptureCheckpoint() => Checkpoint.Create(this, marker);
    /// <summary>Records the actual saved history position while preserving later edits and both history branches.</summary>
    public void AdoptCheckpoint(Checkpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        if (!ReferenceEquals(checkpoint.Owner, this)) throw new ArgumentException("Checkpoint belongs to another graph.", nameof(checkpoint));
        savedMarker = checkpoint.Marker; revision++;
    }
    /// <summary>Records exactly the confirmed current graph without discarding its undo history or pages.</summary>
    public bool TryCheckpoint(long expectedRevision)
    {
        if (expectedRevision < 0 || revision != expectedRevision) return false;
        savedMarker = marker;
        revision++;
        return true;
    }
    /// <summary>Local invalidation version, read by the sole Application owner to reuse unchanged immutable snapshots.</summary>
    public long Revision => revision;
    /// <summary>Current ordered metadata snapshot, allocated only for an explicit consumer request.</summary>
    public DocumentEditingSnapshot Snapshot() => new(revision, PageSnapshot(), format, IsDirty, undo.Count > 0, redo.Count > 0, truncated,
        AnnotationSnapshots());

    /// <summary>Shares unchanged immutable page metadata across annotation/format revisions without repeated whole-graph copying.</summary>
    private ImmutableArray<EditingPage> PageSnapshot() => pageSnapshot.IsDefault ? pageSnapshot = pages.ToImmutableArray() : pageSnapshot;

    /// <summary>Rotates the given included pages as one action; zero/equivalent rotation is a no-op.</summary>
    public bool Rotate(IEnumerable<Guid> targets, int clockwiseQuarterTurns) => ChangePages(targets,
        page => page with { Transform = page.Transform.Rotate(clockwiseQuarterTurns) }, includedOnly: true);
    /// <summary>Flips original horizontal axes as one action; physical state is distinct from B10 view rotation.</summary>
    public bool FlipHorizontal(IEnumerable<Guid> targets) => ChangePages(targets,
        page => page with { Transform = page.Transform with { FlipX = !page.Transform.FlipX } }, includedOnly: true);
    /// <summary>Flips original vertical axes as one action.</summary>
    public bool FlipVertical(IEnumerable<Guid> targets) => ChangePages(targets,
        page => page with { Transform = page.Transform with { FlipY = !page.Transform.FlipY } }, includedOnly: true);
    /// <summary>Applies one positive fully bounded source crop; invalid input leaves graph and history untouched.</summary>
    public bool Crop(Guid target, EditingRectangle crop) => ChangePages([target], page =>
    {
        if (!page.Geometry.AllowsCrop(crop)) throw new ArgumentException("Crop lies outside the original page.", nameof(crop));
        return page with { Crop = crop };
    }, includedOnly: true);
    /// <summary>Restores the full original source extent without discarding rotation/colour changes.</summary>
    public bool Uncrop(IEnumerable<Guid> targets) => ChangePages(targets, page => page with { Crop = page.Geometry.Bounds }, includedOnly: true);
    /// <summary>Soft-deletes a batch, including the last page; a later output workflow rejects an empty included graph.</summary>
    public bool Delete(IEnumerable<Guid> targets) => ChangePages(targets, page => page with { IsIncluded = false });
    /// <summary>Restores retained soft-deleted pages in their current positions as one action.</summary>
    public bool Restore(IEnumerable<Guid> targets) => ChangePages(targets, page => page with { IsIncluded = true });
    /// <summary>Records selected page conversion intent; actual fidelity/format capabilities belong to preparation.</summary>
    public bool SetColor(IEnumerable<Guid> targets, EditingColorMode color)
    {
        if (!Enum.IsDefined(color)) throw new ArgumentOutOfRangeException(nameof(color));
        return ChangePages(targets, page => page with { Color = color }, includedOnly: true);
    }
    /// <summary>Changes the output choice as one undoable user action; it does not encode any file.</summary>
    public bool SetOutputFormat(EditingOutputFormat value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        return Record([], value);
    }
    /// <summary>Swaps one included page with its adjacent included neighbour, preserving excluded source positions.</summary>
    /// <returns>False when the chosen page has no neighbour in that direction.</returns>
    public bool Shift(Guid target, int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        int index = Find(target); if (!pages[index].IsIncluded) throw new ArgumentException("Excluded page cannot be shifted.", nameof(target));
        int other = index + direction;
        while (other >= 0 && other < pages.Count && !pages[other].IsIncluded) other += direction;
        if (other < 0 || other >= pages.Count) return false;
        return Record([new(index, pages[index], pages[other]), new(other, pages[other], pages[index])], format);
    }
    /// <summary>Inserts inspected source pages before an included target or appends them; imported resources remain borrowed.</summary>
    /// <remarks>All identities/geometry/capacity are validated before mutation. Undo removes only this insertion;
    /// redo restores its same source references. Application retains the artifacts while graph/history reference them.</remarks>
    public bool Insert(IEnumerable<EditingPage> source, Guid? before = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var added = source.Take(MaximumPages + 1).ToArray();
        if (added.Length == 0) return false;
        if (added.Length > MaximumPages - pages.Count) throw new ArgumentException("Editor page capacity exceeded.", nameof(source));
        var ids = pages.Select(x => x.Id).ToHashSet();
        foreach (var page in added)
        { if (page is null) throw new ArgumentException("Missing imported page.", nameof(source)); page.Validate(); if (!page.IsIncluded || !ids.Add(page.Id)) throw new ArgumentException("Invalid or duplicate imported page.", nameof(source)); }
        int index = before is { } target ? Find(target) : pages.Count;
        if (before.HasValue && !pages[index].IsIncluded) throw new ArgumentException("Insertion target is excluded.", nameof(before));
        return Record(added.Select((page, offset) => new Change(index + offset, null, page)).ToImmutableArray(), format);
    }

    /// <summary>Reverts one whole user action; a truncated oldest boundary never falsely clears dirty state.</summary>
    public bool Undo()
    {
        if (undo.Last is not { } last) return false;
        var action = last.Value; Apply(action, forward: false); undo.RemoveLast(); redo.AddLast(action);
        marker = action.BeforeMarker; revision++; return true;
    }
    /// <summary>Reapplies one exact action, including the same imported source identities.</summary>
    public bool Redo()
    {
        if (redo.Last is not { } last) return false;
        var action = last.Value; Apply(action, forward: true); redo.RemoveLast(); undo.AddLast(action);
        marker = action.AfterMarker; revision++; return true;
    }
    /// <summary>Enumerates every artifact still required by the graph or either history branch, including excluded pages.</summary>
    /// <remarks>Application compares this bounded set to its leases after operations/eviction. Domain does not dispose files.</remarks>
    public IReadOnlySet<Guid> ReferencedArtifacts() => pages.Select(x => x.ArtifactId).Concat(undo.Concat(redo).SelectMany(x =>
        x.Changes.SelectMany(change => change.Before is null ? new[] { change.After.ArtifactId } :
            new[] { change.Before.ArtifactId, change.After.ArtifactId }))).ToHashSet();

    /// <summary>Builds an entire batch before publishing it; invalid targets/crops never leave a partially modified graph.</summary>
    private bool ChangePages(IEnumerable<Guid> targets, Func<EditingPage, EditingPage> change, bool includedOnly = false,
        EditingOutputFormat? afterFormat = null)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var selected = targets.Take(MaximumPages + 1).ToArray();
        if (selected.Length > MaximumPages || selected.Distinct().Count() != selected.Length) throw new ArgumentException("Invalid page selection.", nameof(targets));
        var indices = pages.Select((page, index) => (page.Id, index)).ToDictionary(x => x.Id, x => x.index);
        var changes = ImmutableArray.CreateBuilder<Change>();
        foreach (var id in selected)
        {
            if (!indices.TryGetValue(id, out int index) || includedOnly && !pages[index].IsIncluded) throw new ArgumentException("Unknown or excluded editing page.", nameof(targets));
            var result = change(pages[index]); result.Validate();
            if (result != pages[index]) changes.Add(new(index, pages[index], result));
        }
        return Record(changes.ToImmutable(), afterFormat ?? format);
    }
    /// <summary>Registers one meaningful delta, resets redo and evicts only oldest history without changing graph/source ownership.</summary>
    private bool Record(ImmutableArray<Change> changes, EditingOutputFormat afterFormat, ImmutableArray<AnnotationChange> annotationChanges = default)
    {
        if (annotationChanges.IsDefault) annotationChanges = [];
        if (changes.IsEmpty && annotationChanges.IsEmpty && afterFormat == format) return false;
        var action = new Action(changes, format, afterFormat, marker, checked(nextMarker + 1), annotationChanges);
        if (action.AnnotationCharacters > MaximumAnnotationHistoryCharacters) throw new ArgumentException("Annotation history capacity exceeded.");
        bool retireAnnotationPages = redo.Any(item => item.Changes.Any(change => change.Before is null));
        Apply(action, forward: true); nextMarker = marker = action.AfterMarker; revision++;
        foreach (var discarded in redo) { retainedEntries -= discarded.Weight; retainedAnnotationCharacters -= discarded.AnnotationCharacters; }
        redo.Clear(); undo.AddLast(action); retainedEntries += action.Weight;
        retainedAnnotationCharacters += action.AnnotationCharacters;
        while (undo.Count > maximumActions || retainedEntries > maximumEntries || retainedAnnotationCharacters > MaximumAnnotationHistoryCharacters)
        {
            retainedEntries -= undo.First!.Value.Weight; retainedAnnotationCharacters -= undo.First.Value.AnnotationCharacters;
            undo.RemoveFirst(); truncated = true;
        }
        if (retireAnnotationPages) PruneAnnotationPages();
        return true;
    }
    /// <summary>Replays validated index deltas; inserts run forward and are physically removed in reverse index order.</summary>
    private void Apply(Action action, bool forward)
    {
        if (!action.Changes.IsEmpty) pageSnapshot = default;
        var changes = forward ? action.Changes : action.Changes.Reverse();
        foreach (var change in changes)
        {
            if (change.Before is null)
            {
                if (forward)
                {
                    pages.Insert(change.Index, change.After);
                    if (annotationPages.TryGetValue(change.After.Id, out var annotations))
                        annotationSnapshot = annotationSnapshot.SetItem(change.After.Id, annotations.Snapshot(change.After.Id));
                }
                else { pages.RemoveAt(change.Index); annotationSnapshot = annotationSnapshot.Remove(change.After.Id); }
            }
            else pages[change.Index] = forward ? change.After : change.Before;
        }
        foreach (var change in forward ? action.AnnotationChanges : action.AnnotationChanges.Reverse())
        {
            var state = annotationPages[change.Page];
            if (change.Before is null) { if (forward) state.Marks.Insert(change.Index, change.After); else state.Marks.RemoveAt(change.Index); }
            else state.Marks[change.Index] = forward ? change.After : change.Before;
            state.Invalidate();
        }
        foreach (var pageId in action.AnnotationChanges.Select(change => change.Page).Distinct())
            annotationSnapshot = annotationSnapshot.SetItem(pageId, annotationPages[pageId].Snapshot(pageId));
        format = forward ? action.AfterFormat : action.BeforeFormat;
    }
    /// <summary>Resolves a stable page identity; source page numbers are not editor identities.</summary>
    private int Find(Guid id)
    {
        int index = pages.FindIndex(x => x.Id == id);
        return index >= 0 ? index : throw new ArgumentException("Unknown editing page.", nameof(id));
    }
}
