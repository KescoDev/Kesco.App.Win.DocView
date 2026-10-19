using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Captured one-document checked settings; confirmation never substitutes newer targets/revision.</summary>
public sealed record EditorOutputOptionsIntent(long Revision, ImmutableArray<Guid> Pages, EditingOutputOptions Options);

/// <summary>Portable legacy Apply-to-pages hookup, separate from native preparation and archive save.</summary>
public sealed partial class DocumentEditorViewModel
{
    /// <summary>Commits one captured batch as one page/format undo action through the observed owner queue.</summary>
    public AsyncUiCommand ApplyOutputOptionsCommand { get; private set; } = null!;

    private void InitializeOutputOptionsCommand()
    {
        ApplyOutputOptionsCommand = Command(parameter =>
        {
            var intent = (EditorOutputOptionsIntent)parameter!;
            return new ApplyEditingOutputOptions(intent.Pages, intent.Revision, intent.Options);
        }, parameter => parameter is EditorOutputOptionsIntent intent && intent.Options is { HasChoices: true } &&
            !intent.Pages.IsDefault && State?.Graph.Revision == intent.Revision &&
            IsCurrentOutputOptionsRevision(intent.Revision) &&
            intent.Pages.Length <= DocumentEditingState.MaximumPages &&
            (intent.Options.HasPageChoices ? intent.Pages.Length > 0 : true));
    }

    /// <summary>Captures selected or all included IDs once before the local Apply dialog opens.</summary>
    /// <remarks>Only format needs no page list. Selected excluded rows are not silently discarded; Domain refuses
    /// them atomically. The dialog changes only Options on this immutable capture; OK must not recapture IDs/revision.
    /// This model stores no cross-document/UI path and grants no authority from its snapshot.</remarks>
    public EditorOutputOptionsIntent CaptureOutputOptions(EditingOutputOptions options, bool allIncludedPages)
    {
        ArgumentNullException.ThrowIfNull(options); options.Validate();
        if (!CanEdit || State is not { } state || projection is not { } current || !IsCurrentOutputOptionsRevision(state.Graph.Revision))
            throw new InvalidOperationException("Output settings scope is unavailable.");
        var targets = !options.HasPageChoices ? ImmutableArray<Guid>.Empty : allIncludedPages ? current.Included : Selected();
        if (options.HasPageChoices && targets.IsEmpty) throw new InvalidOperationException("No output settings pages selected.");
        return new(state.Graph.Revision, targets, options);
    }
    /// <summary>Rejects late projection immediately, before an older displayed settings dialog can become an enabled action.</summary>
    private bool IsCurrentOutputOptionsRevision(long revision)
    {
        if (IsClosed || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested) return false;
        var current = view.Subscription.Current;
        return !current.IsClosed && current.State.Availability == DocumentEditingAvailability.Available && current.State.Graph.Revision == revision;
    }
    /// <summary>Immediate projected/publication identity check for a captured menu scope; this never grants DB authority.</summary>
    /// <remarks>The platform View uses this to disable a stale open menu before invoking existing owner-checked commands.</remarks>
    public bool IsRevisionCurrent(long revision) => State?.Graph.Revision == revision && IsCurrentOutputOptionsRevision(revision);
}
