using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Tests.DocumentOutput;

/// <summary>Synthetic captures built through the real planner, never reflection/internal-constructor bypass.</summary>
internal static class OutputFixtures
{
    internal static readonly OutputRights All = new(true, true, true);
    internal static OutputSelectionItem Local(string name = "sample", string extension = "bin")
    {
        var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FreeFile),
            Guid.NewGuid(), 0, true, All, All);
        return new(facts, true, new(name, null, true, name, true, 0, extension), OutputContentKind.OriginalFile, null, [], OutputPageChoice.All, []);
    }
    internal static OutputSelectionItem Paged(bool archive = false)
    {
        var id = Guid.NewGuid();
        var geometry = new EditingPageGeometry(600, 800, 72, 72, EditingCoordinateSpace.PdfPoints);
        ImmutableArray<EditingPage> pages = [new(Guid.NewGuid(), id, 2, geometry, new(1), geometry.Bounds),
            new(Guid.NewGuid(), id, 0, geometry, new(0), geometry.Bounds), new(Guid.NewGuid(), id, 1, geometry, new(0), geometry.Bounds)];
        var local = Local();
        var facts = local.CapturedFacts with { Source = archive ? new ArchiveOutputSource(123, 456) : local.CapturedFacts.Source, EditingRevision = 7 };
        return local with
        {
            CapturedFacts = facts,
            ContentKind = OutputContentKind.Paged,
            Editing = new(7, pages, EditingOutputFormat.Pdf, true, true, false, false),
            Artifacts = [new(id, 3)]
        };
    }
    internal static OutputSelection Selection(params OutputSelectionItem[] items) => new(OutputTransport.Download, " fixture reason ", [.. items]);
    internal static OutputPlan Plan(params OutputSelectionItem[] items)
    {
        var result = OutputPlanBuilder.Build(Selection(items), [.. items.Where(item => item.IsSelected).Select(item => item.CapturedFacts)]);
        Assert.Equal(OutputPlanStatus.Valid, result.Status);
        return result.Plan!;
    }
    internal static DiskOutputRequest Request(int count = 1) => new(Guid.NewGuid(),
        Plan([.. Enumerable.Range(0, count).Select(_ => Local())]), new(Guid.NewGuid()));
    internal static DiskPublicationOutcome Failed(DiskOutputIssue issue) => DiskPublicationOutcome.WithoutPublication(
        issue == DiskOutputIssue.Cancelled ? DiskOutputStatus.Cancelled : DiskOutputStatus.Failed, issue);
    internal static DiskPublishedFile File(DiskOutputPreparationRequest prep, long length, Guid? publication = null) =>
        new(prep.Request.OperationId, prep.Item.ReviewedFacts.ItemId, prep.Request.Destination,
            publication ?? Guid.NewGuid(), prep.Item.LogicalFileName, length);
    internal static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}

internal sealed class FakeArtifact(DiskOutputPreparationRequest preparation) : IDiskOutputArtifactLease
{
    public DiskOutputPreparationRequest Preparation { get; set; } = preparation;
    public long Length { get; set; } = 17;
    // Fixture admission only: these integers never represent an executed SQL audit.
    public DiskArchivePreparation? ArchivePreparation { get; set; } = preparation.Item.ReviewedFacts.Source is ArchiveOutputSource archive ? new(archive.DocumentId, archive.ImageId, 99) : null;
    internal Func<CancellationToken, ValueTask>? Release;
    internal int Releases;
    internal bool CleanupTokenCancelled;
    public async ValueTask ReleaseAsync(CancellationToken token)
    { Releases++; CleanupTokenCancelled |= token.IsCancellationRequested; if (Release is not null) await Release(token); }
}

internal sealed class FakeArtifacts : IDiskOutputArtifactSource
{
    internal Func<DiskOutputPreparationRequest, CancellationToken, ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>>>? Acquire;
    internal List<FakeArtifact> Leases { get; } = [];
    internal int Calls;
    public ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>> AcquireAsync(DiskOutputPreparationRequest prep, CancellationToken token)
    {
        Calls++;
        if (Acquire is not null) return Acquire(prep, token);
        var lease = new FakeArtifact(prep); Leases.Add(lease);
        return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease));
    }
}

internal sealed class FakeFacts : IDiskOutputReleaseFacts
{
    internal Func<OutputPlanItem, CancellationToken, ValueTask<OutputFactsReadResult>>? Read;
    internal int Calls;
    public ValueTask<OutputFactsReadResult> ReadAsync(OutputPlanItem item, CancellationToken token)
    { Calls++; return Read?.Invoke(item, token) ?? ValueTask.FromResult(OutputFactsReadResult.Completed([item.ReviewedFacts])); }
}

internal sealed class FakeDestination(DiskOutputPreparationRequest preparation) : IDiskOutputDestinationLease
{
    public DiskOutputPreparationRequest Preparation { get; set; } = preparation;
    internal Func<IDiskOutputArtifactLease, IDiskOutputReleaseGuard, CancellationToken, ValueTask<DiskPublicationOutcome>>? Publish;
    internal Func<CancellationToken, ValueTask>? Release;
    internal int Publishes;
    internal int Releases;
    public async ValueTask<DiskPublicationOutcome> PublishAsync(IDiskOutputArtifactLease artifact, IDiskOutputReleaseGuard guard, CancellationToken token)
    {
        Publishes++;
        if (Publish is not null) return await Publish(artifact, guard, token);
        var issue = await guard.ReviewAsync(token);
        if (issue != DiskOutputIssue.None) return OutputFixtures.Failed(issue);
        if (token.IsCancellationRequested) return OutputFixtures.Failed(DiskOutputIssue.Cancelled);
        return DiskPublicationOutcome.Published(OutputFixtures.File(Preparation, artifact.Length));
    }
    public async ValueTask ReleaseAsync(CancellationToken token)
    { Releases++; if (Release is not null) await Release(token); }
}

internal sealed class FakePublisher : IDiskOutputPublisher
{
    internal Func<DiskOutputPreparationRequest, CancellationToken, ValueTask<DiskOutputPreparation<IDiskOutputDestinationLease>>>? Prepare;
    internal Action<FakeDestination>? Configure;
    internal List<FakeDestination> Leases { get; } = [];
    internal int Calls;
    public ValueTask<DiskOutputPreparation<IDiskOutputDestinationLease>> PrepareAsync(DiskOutputPreparationRequest prep, CancellationToken token)
    {
        Calls++;
        if (Prepare is not null) return Prepare(prep, token);
        var lease = new FakeDestination(prep); Configure?.Invoke(lease); Leases.Add(lease);
        return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Completed(lease));
    }
}
