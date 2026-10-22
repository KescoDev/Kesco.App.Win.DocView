using System.Collections.Immutable;
using System.Globalization;

namespace DocView.Domain;

/// <summary>Pure bounded validation of an exact output capture against supplied current observations.</summary>
/// <remarks>Future Application review calls this after facts I/O. It preserves the captured attachment order
/// and projects page membership in edit order. It never drops a denied selected item, reads a file,
/// repairs a raw name, renders, audits, or authorizes actual release. Work is linear in retained metadata.</remarks>
public static class OutputPlanBuilder
{
    /// <summary>Creates only an explicitly confirmed body-only Email plan; Disk and image-release rights are unaffected.</summary>
    public static OutputPlanResult BuildConfirmedBodyOnlyEmail(OutputSelection selection) =>
        selection is { Transport: OutputTransport.Email, RawReason: not null } && !selection.Items.IsDefault &&
        selection.Items.Length <= MaximumItems && selection.Items.All(x => x is { IsSelected: false })
            ? OutputPlanResult.Success(new(OutputTransport.Email, selection.RawReason, []))
            : OutputPlanResult.Refuse(OutputPlanStatus.InvalidSelection, OutputPlanIssue.InvalidShape);
    /// <summary>Technical draft image/document slot reservation, not a legacy business maximum.</summary>
    public const int MaximumItems = 10000;
    /// <summary>Aggregate page/inspection/selected-ID reservation, shared with the existing editing graph.</summary>
    public const int MaximumPages = DocumentEditingState.MaximumPages;
    /// <summary>Aggregate annotation reference reservation across the whole draft.</summary>
    public const int MaximumMarks = 100000;
    /// <summary>Technical per-string reservation; names are refused rather than truncated.</summary>
    public const int MaximumStringCharacters = DocumentEditingState.MaximumAnnotationTextCharacters;
    /// <summary>Aggregate retained string reservation, including existing annotation metadata.</summary>
    public const int MaximumCharacters = DocumentEditingState.MaximumAnnotationCharacters;

    /// <summary>Checks an optional logical base name without repairing or truncating it. Empty selects automatic naming;
    /// filesystem-specific restrictions still belong to the destination publisher.</summary>
    public static bool IsRequestedBaseNameValid(string? value) => value is not null &&
        value.Length <= MaximumStringCharacters && LogicalComponent(value, allowEmpty: true);

    /// <summary>Returns an immutable plan or one safe typed refusal, with no native/transport side effects.</summary>
    /// <param name="selection">Exact immutable draft, in current attachment order.</param>
    /// <param name="currentFacts">Exactly one completed current observation for each selected slot.</param>
    /// <returns>Valid metadata only when the entire selected set passes; partial admission needs a new reviewed selection.</returns>
    public static OutputPlanResult Build(OutputSelection selection, ImmutableArray<OutputItemFacts> currentFacts)
    {
        if (selection is null || !Enum.IsDefined(selection.Transport) || selection.Items.IsDefault ||
            selection.RawReason is null)
            return Invalid(OutputPlanIssue.InvalidShape);
        if (selection.Items.Length > MaximumItems) return Invalid(OutputPlanIssue.CapacityExceeded);
        if (selection.Items.IsEmpty) return Invalid(OutputPlanIssue.EmptyOutput);

        var budget = new Budget();
        var reasonIssue = budget.String(selection.RawReason);
        if (reasonIssue != OutputPlanIssue.None) return Invalid(reasonIssue);
        if (selection.Transport == OutputTransport.Download && selection.RawReason.Trim().Length < 2)
            return Invalid(OutputPlanIssue.ReasonRequired);

        var slots = new HashSet<Guid>();
        var archiveImages = new HashSet<int>();
        var localRegistrations = new HashSet<Guid>();
        var selected = new List<PreparedItem>();
        foreach (var item in selection.Items)
        {
            if (item is null || !ValidFacts(item.CapturedFacts) || item.Name is null ||
                !Enum.IsDefined(item.ContentKind) || !Enum.IsDefined(item.PageChoice) ||
                item.Artifacts.IsDefault || item.SelectedPageIds.IsDefault)
                return Invalid(OutputPlanIssue.InvalidShape);
            var id = item.CapturedFacts.ItemId;
            bool uniqueSource = item.CapturedFacts.Source switch
            {
                ArchiveOutputSource archive => archiveImages.Add(archive.ImageId),
                LocalOutputSource local => localRegistrations.Add(local.RegistrationId),
                _ => false
            };
            if (!slots.Add(id) || !uniqueSource)
                return Invalid(OutputPlanIssue.DuplicateIdentity, id);
            var nameIssue = ValidateName(item.Name, budget);
            if (nameIssue != OutputPlanIssue.None) return Invalid(nameIssue, id);

            var graphIssue = ProjectPages(item, budget, out var pages, out var annotations);
            if (graphIssue != OutputPlanIssue.None) return Invalid(graphIssue, id);
            if (!item.IsSelected) continue;
            if (item.PageChoice == OutputPageChoice.Fragment && selection.Transport != OutputTransport.Print)
                return OutputPlanResult.Refuse(OutputPlanStatus.UnsupportedCapability, OutputPlanIssue.DirectFragmentUnsupported, id);

            string basename = item.Name.UseAutomaticName || string.IsNullOrEmpty(item.Name.RawRequestedName)
                ? item.Name.AutomaticBaseName + (!item.Name.IsMainImage && item.Name.ImageIndex > 0
                    ? "_" + item.Name.ImageIndex.ToString(CultureInfo.InvariantCulture) : string.Empty)
                : item.Name.RawRequestedName;
            string extension = item.Editing?.Format.ToString() ?? item.Name.OriginalExtension;
            if (basename.Length > MaximumStringCharacters || !budget.Characters(basename.Length + extension.Length))
                return Invalid(OutputPlanIssue.CapacityExceeded, id);
            if (!LogicalComponent(basename, allowEmpty: false) || !LogicalComponent(extension, allowEmpty: true))
                return OutputPlanResult.Refuse(OutputPlanStatus.ReviewRequired, OutputPlanIssue.UnsafeLogicalName, id);
            selected.Add(new(item, basename, extension, pages, annotations));
        }
        if (selected.Count == 0) return Invalid(OutputPlanIssue.EmptyOutput);
        if (currentFacts.IsDefault)
            return OutputPlanResult.Refuse(OutputPlanStatus.ReviewRequired, OutputPlanIssue.FactsUnavailable);
        if (currentFacts.Length > MaximumItems) return Invalid(OutputPlanIssue.CapacityExceeded);
        if (currentFacts.Length != selected.Count)
            return OutputPlanResult.Refuse(OutputPlanStatus.ReviewRequired, OutputPlanIssue.FactsUnavailable);

        var observations = new Dictionary<Guid, OutputItemFacts>(currentFacts.Length);
        foreach (var facts in currentFacts)
        {
            if (!ValidFacts(facts)) return Invalid(OutputPlanIssue.InvalidShape);
            if (!observations.TryAdd(facts.ItemId, facts)) return Invalid(OutputPlanIssue.DuplicateIdentity, facts.ItemId);
        }
        int denied = 0;
        Guid? firstDenied = null, firstUnsupported = null;
        foreach (var prepared in selected)
        {
            var captured = prepared.Selection.CapturedFacts;
            if (!observations.TryGetValue(captured.ItemId, out var current))
                return OutputPlanResult.Refuse(OutputPlanStatus.ReviewRequired, OutputPlanIssue.FactsUnavailable, captured.ItemId);
            if (!captured.Available || !current.Available || current.Source != captured.Source ||
                current.ContentVersion != captured.ContentVersion || current.EditingRevision != captured.EditingRevision)
                return OutputPlanResult.Refuse(OutputPlanStatus.ReviewRequired, OutputPlanIssue.SourceChanged, captured.ItemId);
            if (!current.Rights.Allows(selection.Transport)) { denied++; firstDenied ??= captured.ItemId; }
            if (!current.SupportedTransports.Allows(selection.Transport)) firstUnsupported ??= captured.ItemId;
        }
        // Rights refusal takes precedence over adapter support, but never silently edits composition.
        if (denied > 0)
            return OutputPlanResult.Refuse(denied == selected.Count ? OutputPlanStatus.RightsDenied : OutputPlanStatus.ReviewRequired,
                denied == selected.Count ? OutputPlanIssue.TransportDenied : OutputPlanIssue.MixedRights, firstDenied);
        if (firstUnsupported is { } unsupported)
            return OutputPlanResult.Refuse(OutputPlanStatus.UnsupportedCapability, OutputPlanIssue.TransportUnsupported, unsupported);
        // Print also needs the captured view-group filter, copies and layout; this slice has no such contract.
        if (selection.Transport == OutputTransport.Print)
            return OutputPlanResult.Refuse(OutputPlanStatus.UnsupportedCapability, OutputPlanIssue.PrintContractRequired);

        var result = ImmutableArray.CreateBuilder<OutputPlanItem>(selected.Count);
        foreach (var prepared in selected)
            result.Add(new(prepared.Selection, observations[prepared.Selection.CapturedFacts.ItemId], prepared.Basename,
                prepared.Extension, prepared.Pages, prepared.Annotations));
        return OutputPlanResult.Success(new(selection.Transport, selection.RawReason, result.MoveToImmutable()));
    }

    private sealed record PreparedItem(OutputSelectionItem Selection, string Basename, string Extension,
        ImmutableArray<EditingPage> Pages, ImmutableDictionary<Guid, EditingPageAnnotations> Annotations);

    /// <summary>Checks real source identity and client version shape without claiming external freshness.</summary>
    private static bool ValidFacts(OutputItemFacts? facts) => facts is not null && facts.ItemId != Guid.Empty &&
        facts.ContentVersion != Guid.Empty && facts.EditingRevision >= 0 && facts.Source switch
        {
            ArchiveOutputSource archive => archive.DocumentId > 0 && archive.ImageId > 0,
            LocalOutputSource local => local.RegistrationId != Guid.Empty && Enum.IsDefined(local.Provenance),
            _ => false
        };

    private static OutputPlanResult Invalid(OutputPlanIssue issue, Guid? id = null) =>
        OutputPlanResult.Refuse(OutputPlanStatus.InvalidSelection, issue, id);

    /// <summary>Retains raw naming input unchanged while reserving its bounded metadata charge.</summary>
    private static OutputPlanIssue ValidateName(OutputNameSelection name, Budget budget)
    {
        if (name.RawDisplayName is null || name.AutomaticBaseName is null || name.OriginalExtension is null || name.ImageIndex < 0)
            return OutputPlanIssue.InvalidShape;
        foreach (string? value in new[] { name.RawDisplayName, name.RawRequestedName, name.AutomaticBaseName, name.OriginalExtension })
        {
            var issue = budget.String(value);
            if (issue != OutputPlanIssue.None) return issue;
        }
        return OutputPlanIssue.None;
    }

    /// <summary>Guards a logical single name component; concrete OS validity/collision rules remain outside Domain.</summary>
    private static bool LogicalComponent(string value, bool allowEmpty) => (allowEmpty || value.Length > 0) &&
        value is not ("." or "..") && value.IndexOfAny(['/', '\\', ':', '\0']) < 0;

    /// <summary>Validates the existing graph once and projects subset membership in current graph order.</summary>
    private static OutputPlanIssue ProjectPages(OutputSelectionItem item, Budget budget,
        out ImmutableArray<EditingPage> projected, out ImmutableDictionary<Guid, EditingPageAnnotations> annotations)
    {
        projected = [];
        annotations = ImmutableDictionary<Guid, EditingPageAnnotations>.Empty;
        if (item.ContentKind == OutputContentKind.OriginalFile)
            return item.CapturedFacts.Source is LocalOutputSource && item.Editing is null && item.Artifacts.IsEmpty &&
                item.SelectedPageIds.IsEmpty && item.PageChoice == OutputPageChoice.All && item.Fragment is null &&
                item.CapturedFacts.EditingRevision == 0 ? OutputPlanIssue.None : OutputPlanIssue.InvalidShape;
        if (item.Editing is not { } graph || graph.Pages.IsDefault || !Enum.IsDefined(graph.Format) ||
            graph.Revision < 0 || graph.Revision != item.CapturedFacts.EditingRevision)
            return OutputPlanIssue.InvalidShape;
        if (!budget.Pages(graph.Pages.Length, item.Artifacts.Length, item.SelectedPageIds.Length))
            return OutputPlanIssue.CapacityExceeded;
        var artifacts = new Dictionary<Guid, int>(item.Artifacts.Length);
        foreach (var artifact in item.Artifacts)
        {
            if (artifact is null || artifact.ArtifactId == Guid.Empty || artifact.PageCount is <= 0 or > MaximumPages)
                return OutputPlanIssue.InvalidPage;
            if (!artifacts.TryAdd(artifact.ArtifactId, artifact.PageCount)) return OutputPlanIssue.DuplicateIdentity;
        }
        var byId = new Dictionary<Guid, EditingPage>(graph.Pages.Length);
        foreach (var page in graph.Pages)
        {
            if (page is null) return OutputPlanIssue.InvalidPage;
            try { page.Validate(); } catch (ArgumentException) { return OutputPlanIssue.InvalidPage; }
            if (!byId.TryAdd(page.Id, page)) return OutputPlanIssue.DuplicateIdentity;
            if (!artifacts.TryGetValue(page.ArtifactId, out int count) || page.SourcePageIndex >= count)
                return OutputPlanIssue.InvalidPage;
        }
        var requested = new HashSet<Guid>();
        foreach (var id in item.SelectedPageIds)
        {
            if (id == Guid.Empty || !byId.TryGetValue(id, out var page) || !page.IsIncluded) return OutputPlanIssue.InvalidPage;
            if (!requested.Add(id)) return OutputPlanIssue.DuplicateIdentity;
        }
        switch (item.PageChoice)
        {
            case OutputPageChoice.All when requested.Count != 0 || item.Fragment is not null:
            case OutputPageChoice.Selected when item.Fragment is not null:
                return OutputPlanIssue.InvalidShape;
            case OutputPageChoice.Selected when requested.Count == 0:
                return OutputPlanIssue.EmptyOutput;
            case OutputPageChoice.Fragment:
                if (requested.Count != 0 || item.Fragment is not { } fragment || fragment.PageId == Guid.Empty ||
                    !byId.TryGetValue(fragment.PageId, out var fragmentPage) || !fragmentPage.IsIncluded ||
                    !fragmentPage.Geometry.AllowsCrop(fragment.Rectangle) || fragment.Rectangle.X < fragmentPage.Crop.X ||
                    fragment.Rectangle.Y < fragmentPage.Crop.Y || fragment.Rectangle.Right > fragmentPage.Crop.Right ||
                    fragment.Rectangle.Bottom > fragmentPage.Crop.Bottom)
                    return OutputPlanIssue.InvalidFragment;
                requested.Add(fragment.PageId);
                break;
        }
        var pages = ImmutableArray.CreateBuilder<EditingPage>();
        foreach (var page in graph.Pages)
            if (page.IsIncluded && (item.PageChoice == OutputPageChoice.All || requested.Contains(page.Id))) pages.Add(page);
        if (item.IsSelected && pages.Count == 0) return OutputPlanIssue.EmptyOutput;
        var projectedIds = pages.Select(page => page.Id).ToHashSet();
        var layers = ImmutableDictionary.CreateBuilder<Guid, EditingPageAnnotations>();
        if (graph.Annotations is { } capturedLayers)
        {
            if (capturedLayers.Count > graph.Pages.Length) return OutputPlanIssue.InvalidPage;
            foreach (var (key, state) in capturedLayers)
            {
                if (state is null || key != state.Page || !byId.ContainsKey(key) || state.Marks.IsDefault)
                    return OutputPlanIssue.InvalidPage;
                if (state.Marks.Length > DocumentEditingState.MaximumAnnotationsPerPage || !budget.Marks(state.Marks.Length))
                    return OutputPlanIssue.CapacityExceeded;
                var marks = new HashSet<Guid>();
                var ordinals = new HashSet<int>();
                foreach (var mark in state.Marks)
                {
                    if (mark is null) return OutputPlanIssue.InvalidPage;
                    try { mark.Validate(); } catch (ArgumentException) { return OutputPlanIssue.InvalidPage; }
                    if (!marks.Add(mark.Id) || mark.SourceOrdinal is { } ordinal &&
                        (ordinal >= DocumentEditingState.MaximumAnnotationsPerPage || !ordinals.Add(ordinal)))
                        return OutputPlanIssue.DuplicateIdentity;
                    if (!budget.Characters(mark.Characters)) return OutputPlanIssue.CapacityExceeded;
                }
                if (projectedIds.Contains(key)) layers.Add(key, state);
            }
        }
        projected = pages.ToImmutable(); annotations = layers.ToImmutable();
        return OutputPlanIssue.None;
    }

    /// <summary>Shared aggregate draft reservation; repeated snapshots still consume declared request capacity.</summary>
    private sealed class Budget
    {
        private long characters, pages, artifacts, selectedIds, marks;
        internal OutputPlanIssue String(string? value)
        {
            if (value is null) return OutputPlanIssue.None;
            if (value.Contains('\0')) return OutputPlanIssue.InvalidShape;
            return value.Length <= MaximumStringCharacters && Characters(value.Length)
                ? OutputPlanIssue.None : OutputPlanIssue.CapacityExceeded;
        }
        internal bool Characters(int count) => (characters += count) <= MaximumCharacters;
        internal bool Pages(int pageCount, int artifactCount, int idCount) =>
            (pages += pageCount) <= MaximumPages && (artifacts += artifactCount) <= MaximumPages &&
            (selectedIds += idCount) <= MaximumPages;
        internal bool Marks(int count) => (marks += count) <= MaximumMarks;
    }
}
