using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Captured dialog draft; later UI confirmation cannot substitute a newer page/revision silently.</summary>
public sealed record EditorAnnotationIntent(Guid Page, long Revision, EditingAnnotation Mark);
/// <summary>Captured native-space move/resize, separate from confirmation of a style/author change.</summary>
public sealed record EditorAnnotationMove(Guid Page, long Revision, Guid Mark, EditingRectangle Bounds);

/// <summary>Closed metadata-preparation result; readiness grants no archive, output or persistence authority.</summary>
public enum EditorMetadataPreparationStatus { Ready, Changed, Unavailable, Busy, Failed, TimedOut, Cancelled }

/// <summary>One actual source/page and its post-inspection revision, before any immutable release capture exists.</summary>
public sealed record EditorMetadataPreparation(EditorMetadataPreparationStatus Status, Guid DraftId, Guid Page,
    Guid ArtifactId, long Revision, EditingRequestOutcome? ReadOutcome = null)
{
    /// <summary>Required metadata is current; native output and release checks still apply separately.</summary>
    public bool IsReady => Status == EditorMetadataPreparationStatus.Ready;
    internal EditorMetadataPreparationScope? Scope { get; init; }
}

/// <summary>Read-only original metadata guard for one editor; it is not an output selection or release capture.</summary>
public sealed class EditorMetadataPreparationScope
{
    internal EditorMetadataPreparationScope(IDocumentEditingDraftOwner owner, DocumentEditingSnapshot graph, Guid page, Guid artifact,
        bool initialProjection, EditorMetadataPreparationStatus? refusal)
    { Owner = owner; Graph = graph; Page = page; ArtifactId = artifact; InitialProjection = initialProjection; Refusal = refusal; }
    internal IDocumentEditingDraftOwner Owner { get; }
    internal DocumentEditingSnapshot Graph { get; }
    internal bool InitialProjection { get; }
    internal EditorMetadataPreparationStatus? Refusal { get; }
    /// <summary>Original private draft, independent of display names.</summary>
    public Guid DraftId => Owner.DraftId;
    /// <summary>Original active page, including initial first-page projection.</summary>
    public Guid Page { get; }
    /// <summary>Original immutable source artifact.</summary>
    public Guid ArtifactId { get; }
    /// <summary>Original observed graph revision; own recognized hydration does not rewrite this guard.</summary>
    public long Revision => Graph.Revision;
}

/// <summary>Portable annotation commands and window-local selection/filter state; native decoding and authority stay behind Application.</summary>
public sealed partial class DocumentEditorViewModel
{
    /// <summary>Reads a complete document-wide catalog through the shared owner's serialized, authorized queue.</summary>
    /// <remarks>The detached groups dialog owns/awaits this task and cancels it before editor disposal. No new
    /// viewport demand or history is created. The current publication is checked again after state projection;
    /// delayed results cannot expose labels from a replaced/revoked draft. This method requires the view context.</remarks>
    public async Task<ImmutableHashSet<string>> ReadAnnotationGroupsAsync(long expectedRevision, CancellationToken token)
    {
        if (!IsRevisionCurrent(expectedRevision)) throw new DocumentContentException("Состояние редактора изменилось. Откройте список групп заново.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, view.DraftOwner.Lifetime);
        var result = await view.DraftOwner.ExecuteAsync(new ReadEditingAnnotationGroups(expectedRevision), linked.Token);
        if (result.State is not null) await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
        linked.Token.ThrowIfCancellationRequested();
        if (result.Outcome != EditingRequestOutcome.Unchanged || result.AnnotationGroups is null || !IsRevisionCurrent(expectedRevision))
            throw new DocumentContentException("Полный список групп заметок недоступен. Откройте диалог заново или повторите чтение.");
        return result.AnnotationGroups;
    }

    private Guid? selectedAnnotation;
    private EditingAnnotationView annotationView = new();
    private long annotationViewRevision;
    private bool inspectingAnnotations;
    private MetadataFlight? metadataFlight;
    private EditorMetadataPreparation? lastInspectionPreparation;
    private MetadataHydration? lastMetadataHydration;

    /// <summary>Current-authorized loaded metadata, or null when uninspected/stale/revoked/closed; private draft ownership remains intact.</summary>
    public EditingPageAnnotations? ActiveAnnotations
    {
        get
        {
            if (IsClosed || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
                ActivePage is not { } page || State is not { Availability: DocumentEditingAvailability.Available } state) return null;
            var current = view.Subscription.Current;
            if (current.IsClosed || current.State.Availability != DocumentEditingAvailability.Available || current.State.Graph.Revision != state.Graph.Revision)
                return null;
            return state.Graph.Annotations?.GetValueOrDefault(page.Id);
        }
    }
    /// <summary>Window-local filter, unrelated to persisted Keep/Burn/Remove or current permissions.</summary>
    public EditingAnnotationView AnnotationView => annotationView;
    /// <summary>Window-local invalidation identity even when a newly supplied filter is value-equal to the previous one.</summary>
    internal long AnnotationViewRevision => annotationViewRevision;
    /// <summary>Lazy metadata projection of visible layers; the View owns virtualization and eventual bounded appearance rendering.</summary>
    public IEnumerable<EditingAnnotation> VisibleAnnotations => EditingAnnotationOrder.BackToFront(
        ActiveAnnotations?.Marks ?? ImmutableArray<EditingAnnotation>.Empty).Where(annotationView.Includes);
    /// <summary>Selected visible retained mark; a hidden/deleted/other-page ID never becomes an edit capability.</summary>
    public EditingAnnotation? SelectedAnnotation => selectedAnnotation is { } id ?
        ActiveAnnotations?.Marks.FirstOrDefault(mark => mark.Id == id && annotationView.Includes(mark)) : null;
    /// <summary>Loads only the active included page's annotations through the observed owner queue.</summary>
    public AsyncUiCommand InspectAnnotationsCommand { get; private set; } = null!;
    /// <summary>Commits one captured marker/frame/text/note dialog, assigning the authenticated author in Application.</summary>
    public AsyncUiCommand AddAnnotationCommand { get; private set; } = null!;
    /// <summary>Commits one captured complete style dialog, including thickness/text/font in shared undo.</summary>
    public AsyncUiCommand EditAnnotationCommand { get; private set; } = null!;
    /// <summary>Applies one captured source-space move/resize without changing the old group label.</summary>
    public AsyncUiCommand MoveAnnotationCommand { get; private set; } = null!;
    /// <summary>Explicitly removes the selected visible known layer as one reversible user action.</summary>
    public AsyncUiCommand RemoveAnnotationCommand { get; private set; } = null!;
    /// <summary>Changes selected included pages' annotation output, without consulting view filters.</summary>
    public AsyncUiCommand AnnotationOutputCommand { get; private set; } = null!;
    /// <summary>Changes selected included pages' stamp Burn/Remove output intent; no DB stamp is fabricated.</summary>
    public AsyncUiCommand StampOutputCommand { get; private set; } = null!;

    /// <summary>Wires portable typed commands into the same command ownership, error observation and shutdown as page editing.</summary>
    private void InitializeAnnotationCommands()
    {
        InspectAnnotationsCommand = new AsyncUiCommand(async (_, token) =>
        {
            lastInspectionPreparation = null;
            var prepared = await PrepareActiveMetadataAsync(CaptureMetadataPreparationScope(), token, fromInspectionCommand: true);
            lastInspectionPreparation = prepared;
            status = prepared.IsReady ? "Сведения страницы загружены." : MetadataPreparationMessage(prepared.Status); Changed();
        }, logger, _ => CanEdit && ActivePage is { IsIncluded: true } && ActiveAnnotations is null);
        InspectAnnotationsCommand.PropertyChanged += CommandChanged; commands.Add(InspectAnnotationsCommand);
        AddAnnotationCommand = Command(parameter =>
        { var intent = (EditorAnnotationIntent)parameter!; return new AddEditingAnnotation(intent.Page, intent.Revision, intent.Mark); },
            parameter => parameter is EditorAnnotationIntent intent && IsCurrentAnnotationIntent(intent.Page, intent.Revision) &&
                intent.Mark is { CanEdit: true, SourceOrdinal: null, IsRemoved: false } && intent.Mark.IsAuthoringKind);
        EditAnnotationCommand = Command(parameter =>
        { var intent = (EditorAnnotationIntent)parameter!; return new EditEditingAnnotation(intent.Page, intent.Revision, intent.Mark); },
            parameter => parameter is EditorAnnotationIntent intent && IsCurrentAnnotationIntent(intent.Page, intent.Revision) &&
                SelectedAnnotation is { CanEdit: true } selected && selected.Id == intent.Mark?.Id);
        MoveAnnotationCommand = Command(parameter =>
        { var intent = (EditorAnnotationMove)parameter!; return new MoveEditingAnnotation(intent.Page, intent.Revision, intent.Mark, intent.Bounds); },
            parameter => parameter is EditorAnnotationMove intent && IsCurrentAnnotationIntent(intent.Page, intent.Revision) &&
                SelectedAnnotation is { CanEdit: true } selected && selected.Id == intent.Mark);
        RemoveAnnotationCommand = Command(_ => new RemoveEditingAnnotations(ActivePage!.Id, State!.Graph.Revision, [SelectedAnnotation!.Id]),
            _ => ActivePage is { IsIncluded: true } && SelectedAnnotation is not null);
        AnnotationOutputCommand = Command(parameter => new ChangeEditingAnnotationOutput(Selected(), (EditingAnnotationOutput)parameter!),
            parameter => HasIncludedSelection && parameter is EditingAnnotationOutput output && Enum.IsDefined(output));
        StampOutputCommand = Command(parameter => new ChangeEditingStampOutput(Selected(), (EditingStampOutput)parameter!),
            parameter => HasIncludedSelection && parameter is EditingStampOutput output && Enum.IsDefined(output));
    }

    /// <summary>Captures a new dialog draft in original native units; Cancel leaves this private value uncommitted.</summary>
    /// <remarks>View translates viewport selection through SelectionToSource first. Current author is never
    /// supplied by a UI string. Application/Domain validate actual bounds, encoding and current authority later.</remarks>
    public EditorAnnotationIntent CreateAnnotationIntent(EditingAnnotationKind kind, EditingRectangle sourceBounds,
        EditingAnnotationStyle style, string? text = null)
    {
        if (!CanEdit || ActivePage is not { IsIncluded: true } page || ActiveAnnotations is null || State is null)
            throw new InvalidOperationException("Annotation page is not ready.");
        var mark = new EditingAnnotation(Guid.NewGuid(), null, kind, sourceBounds, Style: style, Text: text, CanEdit: true);
        mark.Validate(); return new(page.Id, State.Graph.Revision, mark);
    }
    /// <summary>Captures the exact selected mark/revision for a style dialog; no source/shared state changes yet.</summary>
    public EditorAnnotationIntent CaptureSelectedAnnotation()
    {
        if (!CanEdit || ActivePage is not { IsIncluded: true } page || SelectedAnnotation is not { CanEdit: true } mark || State is null)
            throw new InvalidOperationException("Selected annotation is not editable.");
        return new(page.Id, State.Graph.Revision, mark);
    }
    /// <summary>Changes only this view's selected layer; uninspected/hidden/removed IDs leave the previous selection intact.</summary>
    public void SelectAnnotation(Guid? id)
    {
        if (IsClosed || resolving) return;
        if (id is { } selected && !VisibleAnnotations.Any(mark => mark.Id == selected))
            throw new ArgumentException("Annotation is not visible in this page.", nameof(id));
        selectedAnnotation = id; Changed();
    }
    /// <summary>Changes only this view's filter with bounded ordinal groups; hidden layers survive undo/output intact.</summary>
    public void SetAnnotationView(EditingAnnotationView value)
    {
        ArgumentNullException.ThrowIfNull(value);
        value.Validate();
        if (IsClosed || resolving) return;
        annotationView = value with { Groups = value.Groups?.WithComparer(StringComparer.Ordinal) };
        annotationViewRevision++; InvalidateRenderedPage();
        if (SelectedAnnotation is null) selectedAnnotation = null;
        Changed();
    }
    /// <summary>Applies a detached group's local view choice only if its original scope survived actual child closure.</summary>
    public bool TryApplyAnnotationView(EditorAnnotationViewIntent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (!IsRevisionCurrent(intent.Revision) || ActivePage?.Id != intent.Page) return false;
        SetAnnotationView(intent.View); return true;
    }
    /// <summary>A captured dialog may operate only on its current inspected included page/revision.</summary>
    internal bool IsCurrentAnnotationIntent(Guid page, long revision) => IsCurrentPageIntent(page, revision) && ActiveAnnotations is not null;

    /// <summary>Checks projected and immediate owner publication before passive viewport requests, without granting mutation authority.</summary>
    internal bool IsCurrentPageIntent(Guid page, long revision)
    {
        if (IsClosed || resolving || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
            ActivePage is not { IsIncluded: true } active || active.Id != page ||
            State is not { Availability: DocumentEditingAvailability.Available } state || state.Graph.Revision != revision) return false;
        var current = view.Subscription.Current;
        return !current.IsClosed && current.State.Availability == DocumentEditingAvailability.Available && current.State.Graph.Revision == revision;
    }

    /// <summary>One coordinator-owned lazy inspection before its active frame; cancellable through the same authorized owner queue.</summary>
    /// <remarks>Only EditorViewportLoadCoordinator calls this on the serialized presentation context and awaits it.
    /// Shared hydration advances revision without dirty. Its publication may cancel this captured viewport demand;
    /// the next demand uses the new revision. No independent decoder/task, timer or UI author lookup is introduced.</remarks>
    internal async Task<bool> LoadActiveAnnotationsAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Content");
        var prepared = await EnsureActiveMetadataReadyAsync(token);
        if (!prepared.IsReady) { status = MetadataPreparationMessage(prepared.Status); Changed(); }
        return prepared.IsReady;
    }

    /// <summary>Joins or performs the one owned active-page inspection before release captures its immutable graph.</summary>
    /// <remarks>Works without a visible viewport or frame. Cancellation detaches this waiter; the last waiter
    /// cancels and drains the actual read. A viewport cancellation cannot cancel another release waiter.
    /// Own metadata hydration may advance revision; another page/source/user change is refused, never recaptured.</remarks>
    public Task<EditorMetadataPreparation> EnsureActiveMetadataReadyAsync(CancellationToken token) => PrepareActiveMetadataAsync(CaptureMetadataPreparationScope(), token, false);

    /// <summary>Captures an original guard without IO or waiting, so a multi-image caller can guard every editor before its first await.</summary>
    public EditorMetadataPreparationScope CaptureMetadataPreparationScope()
    {
        var owner = view.DraftOwner; var publication = view.Subscription.Current; var graph = State?.Graph ?? publication.State.Graph;
        bool initial = projection is null;
        var page = ActivePage ?? (initial ? graph.Pages.FirstOrDefault(value => value.IsIncluded) : null);
        EditorMetadataPreparationStatus? refusal = IsClosed || resolving || lifetime.IsCancellationRequested || owner.Lifetime.IsCancellationRequested ||
            publication.IsClosed || publication.State.Availability != DocumentEditingAvailability.Available || page is not { IsIncluded: true }
            ? EditorMetadataPreparationStatus.Unavailable : null;
        if (refusal is null && (running || commands.Any(command => !ReferenceEquals(command, InspectAnnotationsCommand) && command.IsRunning))) refusal = EditorMetadataPreparationStatus.Busy;
        return new(owner, graph, page?.Id ?? Guid.Empty, page?.ArtifactId ?? Guid.Empty, initial, refusal);
    }

    /// <summary>Prepares exactly the caller's original guard; another page/source/user revision cannot become a later baseline.</summary>
    public Task<EditorMetadataPreparation> EnsureActiveMetadataReadyAsync(EditorMetadataPreparationScope scope, CancellationToken token) => PrepareActiveMetadataAsync(scope, token, false);

    private async Task<EditorMetadataPreparation> PrepareActiveMetadataAsync(EditorMetadataPreparationScope scope, CancellationToken token, bool fromInspectionCommand)
    {
        ArgumentNullException.ThrowIfNull(scope);
        token.ThrowIfCancellationRequested();
        EditorMetadataPreparation Refuse(EditorMetadataPreparationStatus kind) => new(kind, scope.DraftId, scope.Page, scope.ArtifactId, scope.Revision) { Scope = scope };
        if (scope.Refusal is { } entryRefusal) return Refuse(entryRefusal);
        if (!MetadataOriginalScopeCurrent(scope, allowPendingHydration: true)) return Refuse(EditorMetadataPreparationStatus.Changed);
        if (!fromInspectionCommand && InspectAnnotationsCommand.IsRunning)
        {
            await InspectAnnotationsCommand.ExecutionTask.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            if (lastInspectionPreparation is { } observed)
                return observed.IsReady && (!MetadataOriginalScopeCurrent(scope, false) || !MetadataScopeCurrent(observed))
                    ? Refuse(EditorMetadataPreparationStatus.Changed) : observed with { Scope = scope };
            return Refuse(EditorMetadataPreparationStatus.Failed);
        }
        await pendingProjection.WaitAsync(token);
        if (!MetadataOriginalScopeCurrent(scope, allowPendingHydration: true)) return Refuse(EditorMetadataPreparationStatus.Changed);
        var owner = view.DraftOwner;
        var page = ActivePage;
        var state = State;
        if (IsClosed || resolving || lifetime.IsCancellationRequested || owner.Lifetime.IsCancellationRequested ||
            page is not { IsIncluded: true } || state?.Availability != DocumentEditingAvailability.Available)
            return Refuse(EditorMetadataPreparationStatus.Unavailable);
        if (running || commands.Any(command => !ReferenceEquals(command, InspectAnnotationsCommand) && command.IsRunning))
            return Refuse(EditorMetadataPreparationStatus.Busy);
        MetadataFlight flight;
        if (metadataFlight is { } existing)
        {
            if (!ReferenceEquals(existing.Owner, owner) || existing.Page.Id != page.Id || existing.Page.ArtifactId != page.ArtifactId)
                return Refuse(EditorMetadataPreparationStatus.Changed);
            flight = existing; flight.Waiters++;
        }
        else
        {
            if (!IsCurrentPageIntent(page.Id, state.Graph.Revision)) return Refuse(EditorMetadataPreparationStatus.Changed);
            if (ActiveAnnotations is not null) return new(EditorMetadataPreparationStatus.Ready, owner.DraftId, page.Id, page.ArtifactId, state.Graph.Revision) { Scope = scope };
            flight = new(owner, page, state.Graph, CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, owner.Lifetime));
            flight.Waiters = 1; metadataFlight = flight; inspectingAnnotations = true;
            _ = ReadMetadataFlightAsync(flight);
        }
        try
        {
            var prepared = await flight.Completion.Task.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            if (prepared.IsReady && (!MetadataOriginalScopeCurrent(scope, false) || !MetadataScopeCurrent(prepared))) return Refuse(EditorMetadataPreparationStatus.Changed);
            return prepared with { Scope = scope };
        }
        finally
        {
            flight.Waiters--;
            if (flight.Waiters == 0 && !flight.Completion.Task.IsCompleted)
            {
                try { flight.Cancellation.Cancel(); } catch (ObjectDisposedException) { /* Completion publication may already be in its final callback. */ }
                // The last cancelled caller still observes actual worker/request completion before returning.
                await flight.Completion.Task;
            }
        }
    }

    /// <summary>Checks the immediate owner publication again before capture; no read, revision rewrite or authorization occurs.</summary>
    public bool IsMetadataPreparationCurrent(EditorMetadataPreparation prepared) => prepared.IsReady && prepared.Scope is { } scope &&
        !IsBusy && !IsCommandRunning && MetadataOriginalScopeCurrent(scope, false) && MetadataScopeCurrent(prepared);

    private bool MetadataOriginalScopeCurrent(EditorMetadataPreparationScope scope, bool allowPendingHydration)
    {
        if (!ReferenceEquals(view.DraftOwner, scope.Owner) || IsClosed || resolving || lifetime.IsCancellationRequested || scope.Owner.Lifetime.IsCancellationRequested) return false;
        if (ActivePage is { } page ? page.Id != scope.Page || page.ArtifactId != scope.ArtifactId : !scope.InitialProjection || projection is not null) return false;
        var current = view.Subscription.Current;
        if (current.IsClosed || current.State.Availability != DocumentEditingAvailability.Available) return false;
        if (ReferenceEquals(current.State.Graph, scope.Graph)) return true;
        if (!OnlyRequestedMetadataAdded(scope.Graph, current.State.Graph, scope.Page)) return false;
        if (lastMetadataHydration is { } read && ReferenceEquals(read.Owner, scope.Owner) && ReferenceEquals(read.Before, scope.Graph) &&
            ReferenceEquals(read.After, current.State.Graph) && read.Page == scope.Page) return true;
        return allowPendingHydration && metadataFlight is { } pending && ReferenceEquals(pending.Owner, scope.Owner) &&
            ReferenceEquals(pending.Graph, scope.Graph) && pending.Page.Id == scope.Page;
    }

    private bool MetadataScopeCurrent(EditorMetadataPreparation prepared) => !IsClosed && !resolving &&
        !lifetime.IsCancellationRequested && !view.DraftOwner.Lifetime.IsCancellationRequested && view.DraftOwner.DraftId == prepared.DraftId &&
        ActivePage is { IsIncluded: true } page && page.Id == prepared.Page && page.ArtifactId == prepared.ArtifactId &&
        IsCurrentPageIntent(page.Id, prepared.Revision) && ActiveAnnotations is not null;

    private async Task ReadMetadataFlightAsync(MetadataFlight flight)
    {
        var prepared = new EditorMetadataPreparation(EditorMetadataPreparationStatus.Failed, flight.Owner.DraftId,
            flight.Page.Id, flight.Page.ArtifactId, flight.Graph.Revision);
        try
        {
            Changed();
            var result = await flight.Owner.ExecuteAsync(new ReadEditingAnnotations(flight.Page.Id, flight.Graph.Revision), flight.Cancellation.Token);
            if ((result.Outcome is EditingRequestOutcome.Applied or EditingRequestOutcome.Unchanged) && result.State is { } hydration &&
                OnlyRequestedMetadataAdded(flight.Graph, hydration.Graph, flight.Page.Id))
                lastMetadataHydration = new(flight.Owner, flight.Graph, hydration.Graph, flight.Page.Id);
            if (result.State is not null && !IsClosed)
                await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
            var kind = result.Outcome switch
            {
                EditingRequestOutcome.Cancelled => EditorMetadataPreparationStatus.Cancelled,
                EditingRequestOutcome.TimedOut => EditorMetadataPreparationStatus.TimedOut,
                EditingRequestOutcome.Busy => EditorMetadataPreparationStatus.Busy,
                EditingRequestOutcome.Unavailable or EditingRequestOutcome.Closed => EditorMetadataPreparationStatus.Unavailable,
                EditingRequestOutcome.Applied or EditingRequestOutcome.Unchanged => EditorMetadataPreparationStatus.Changed,
                _ => EditorMetadataPreparationStatus.Failed
            };
            if (!ReferenceEquals(view.DraftOwner, flight.Owner) || IsClosed || flight.Owner.Lifetime.IsCancellationRequested)
                kind = EditorMetadataPreparationStatus.Unavailable;
            else if ((result.Outcome is EditingRequestOutcome.Applied or EditingRequestOutcome.Unchanged) &&
                result.State is { Availability: DocumentEditingAvailability.Available } returned &&
                OnlyRequestedMetadataAdded(flight.Graph, returned.Graph, flight.Page.Id) &&
                ActivePage is { } currentPage && currentPage.Id == flight.Page.Id && currentPage.ArtifactId == flight.Page.ArtifactId &&
                IsCurrentPageIntent(flight.Page.Id, returned.Graph.Revision) && ActiveAnnotations is not null)
                kind = EditorMetadataPreparationStatus.Ready;
            prepared = prepared with { Status = kind, Revision = result.State?.Graph.Revision ?? flight.Graph.Revision, ReadOutcome = result.Outcome };
        }
        catch (OperationCanceledException) { prepared = prepared with { Status = flight.Owner.Lifetime.IsCancellationRequested || IsClosed ? EditorMetadataPreparationStatus.Unavailable : EditorMetadataPreparationStatus.Cancelled }; }
        catch (Exception failure)
        {
            try { logger.LogWarning("Editor metadata preparation failed with {ExceptionType}", failure.GetType().Name); } catch { }
        }
        finally
        {
            if (ReferenceEquals(metadataFlight, flight)) inspectingAnnotations = false;
            try { Changed(); } catch { /* A view callback cannot orphan the owned metadata completion. */ }
            flight.Cancellation.Dispose();
            flight.Completion.TrySetResult(prepared);
            if (ReferenceEquals(metadataFlight, flight)) metadataFlight = null;
        }
    }

    private static bool OnlyRequestedMetadataAdded(DocumentEditingSnapshot before, DocumentEditingSnapshot after, Guid page)
    {
        if (after.Revision != before.Revision + 1 || before.Format != after.Format || before.IsDirty != after.IsDirty ||
            before.CanUndo != after.CanUndo || before.CanRedo != after.CanRedo || before.HistoryTruncated != after.HistoryTruncated ||
            !before.Pages.SequenceEqual(after.Pages)) return false;
        var original = before.Annotations ?? ImmutableDictionary<Guid, EditingPageAnnotations>.Empty;
        var current = after.Annotations ?? ImmutableDictionary<Guid, EditingPageAnnotations>.Empty;
        return !original.ContainsKey(page) && current.ContainsKey(page) && current.Count == original.Count + 1 &&
            original.All(entry => current.TryGetValue(entry.Key, out var retained) && retained == entry.Value);
    }

    private async Task StopMetadataPreparationAsync()
    {
        if (metadataFlight is not { } flight) return;
        try { flight.Cancellation.Cancel(); }
        catch (ObjectDisposedException) when (flight.Completion.Task.IsCompleted) { }
        finally { await flight.Completion.Task; }
    }

    internal static string MetadataPreparationMessage(EditorMetadataPreparationStatus kind) => kind switch
    {
        EditorMetadataPreparationStatus.Changed => "Страница или редакция изображения изменилась. Проверьте выбранные изображения.",
        EditorMetadataPreparationStatus.Unavailable => "Изображение недоступно для подготовки.",
        EditorMetadataPreparationStatus.Busy => "Дождитесь завершения действия редактора.",
        EditorMetadataPreparationStatus.TimedOut => "Подготовка изображения превысила время ожидания.",
        EditorMetadataPreparationStatus.Cancelled => "Подготовка изображения отменена. Проверьте выбор.",
        _ => "Не удалось прочитать сведения изображения."
    };

    private sealed class MetadataFlight(IDocumentEditingDraftOwner owner, EditingPage page, DocumentEditingSnapshot graph, CancellationTokenSource cancellation)
    {
        internal IDocumentEditingDraftOwner Owner { get; } = owner;
        internal EditingPage Page { get; } = page;
        internal DocumentEditingSnapshot Graph { get; } = graph;
        internal CancellationTokenSource Cancellation { get; } = cancellation;
        internal TaskCompletionSource<EditorMetadataPreparation> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Waiters;
    }
    private sealed record MetadataHydration(IDocumentEditingDraftOwner Owner, DocumentEditingSnapshot Before, DocumentEditingSnapshot After, Guid Page);
}
