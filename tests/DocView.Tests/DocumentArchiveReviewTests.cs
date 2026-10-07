using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Review-only target, cancellation and freshness safety; no simulated master write is offered.</summary>
public sealed class DocumentArchiveReviewTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletionConfirmsExactTargetButNeverReportsMutationSuccess(bool accept)
    {
        var first = Facts(10); var ports = new Ports(first) { Accept = accept };
        await using var model = Model(DocumentArchiveReviewKind.DocumentDelete, first, null, ports);
        await model.ConfirmCommand.ExecuteAsync();
        Assert.Equal(accept ? DocumentArchiveReviewOutcome.CapabilityUnavailable : DocumentArchiveReviewOutcome.Cancelled, model.Outcome);
        Assert.Same(first, ports.ConfirmedTarget); Assert.Equal(DocumentArchiveReviewKind.DocumentDelete, ports.ConfirmedKind);
        Assert.Equal(accept ? 2 : 1, ports.Reads.Count); Assert.False(model.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("rights")]
    [InlineData("description")]
    [InlineData("second")]
    public async Task ConfirmedMergeRechecksBothExactTargetsAndRejectsChangedFacts(string change)
    {
        var first = Facts(10, electronic: true); var second = Facts(20, electronic: true);
        var ports = new Ports(first, second) { Accept = true };
        ports.OnConfirm = () =>
        {
            var target = change == "second" ? second : first;
            ports.Current[target.Properties.DocumentId] = target with
            {
                Properties = target.Properties with
                {
                    AllowedFields = change == "rights" ? DocumentPropertyFields.None : DocumentPropertyFields.All,
                    Values = target.Properties.Values with { Description = change == "rights" ? "" : "changed" }
                }
            };
        };
        await using var model = Model(DocumentArchiveReviewKind.Merge, first, second, ports);
        model.MergeChoice!.ChooseRemoved(20); await model.ConfirmCommand.ExecuteAsync();
        Assert.Equal(DocumentArchiveReviewOutcome.Conflict, model.Outcome);
        Assert.Equal(10, model.MergeChoice.Selection!.Plan.SurvivingDocumentId); Assert.Equal(20, model.MergeChoice.Selection.Plan.RemovedDocumentId);
        Assert.Contains(10, ports.Reads); Assert.Contains(20, ports.Reads); Assert.Equal(1, ports.Confirmations);
    }

    [Fact]
    public async Task MergeShowsSourceSurvivorAndAcceptedChoiceRemainsUnavailable()
    {
        var first = Facts(10); var second = Facts(20, electronic: true); var ports = new Ports(first, second) { Accept = true };
        await using var model = Model(DocumentArchiveReviewKind.Merge, first, second, ports);
        Assert.Equal(20, model.MergeChoice!.Candidate.SurvivingDocumentId); Assert.False(model.MergeChoice.Candidate.RequiresRemovedChoice);
        await model.ConfirmCommand.ExecuteAsync();
        Assert.Equal(DocumentArchiveReviewOutcome.CapabilityUnavailable, model.Outcome); Assert.NotNull(model.MergeChoice.Selection);
        Assert.Equal(new[] { 10, 20, 10, 20 }, ports.Reads.ToArray());
    }

    [Fact]
    public async Task MergeWarningNoRetainsChoiceAndPublishesNoAcceptedIntent()
    {
        var first = Facts(10, electronic: true); var second = Facts(20, electronic: true);
        var ports = new Ports(first, second) { Accept = false };
        await using var model = Model(DocumentArchiveReviewKind.Merge, first, second, ports);
        var original = model.MergeChoice!.Candidate; await model.ConfirmCommand.ExecuteAsync();
        Assert.Equal(DocumentArchiveReviewOutcome.Cancelled, model.Outcome); Assert.Null(model.MergeChoice.Selection);
        Assert.Equal(original, model.MergeChoice.Candidate); Assert.Equal(1, ports.Confirmations);
    }

    [Fact]
    public async Task TwoDescriptionsNeedExplicitChoiceBeforeTheUnavailableReview()
    {
        var first = Facts(10); first = first with { Properties = first.Properties with { Values = first.Properties.Values with { Description = "first" } } };
        var second = Facts(20); second = second with { Properties = second.Properties with { Values = second.Properties.Values with { Description = "second" } } };
        var ports = new Ports(first, second) { Accept = true };
        await using var model = Model(DocumentArchiveReviewKind.Merge, first, second, ports);
        Assert.False(model.ConfirmCommand.CanExecute(null)); Assert.Equal(DocumentArchiveMutationIssue.DescriptionRequired, model.MergeChoice!.Candidate.Issue);
        model.MergeChoice.ChooseDescription("chosen"); Assert.True(model.ConfirmCommand.CanExecute(null)); await model.ConfirmCommand.ExecuteAsync();
        Assert.Equal(DocumentArchiveReviewOutcome.CapabilityUnavailable, model.Outcome); Assert.Equal("chosen", model.MergeChoice.Selection!.Plan.Description);
        Assert.Equal("first", first.Properties.Values.Description); Assert.Equal("second", second.Properties.Values.Description);
    }

    [Fact]
    public async Task ElectronicDataAndPrintedImageDeletionAreDistinctAndAbsentDataCannotBeConfirmed()
    {
        var first = Facts(10); var ports = new Ports(first) { Accept = true };
        await using var model = Model(DocumentArchiveReviewKind.ElectronicFormDelete, first, null, ports);
        await model.ConfirmCommand.ExecuteAsync();
        Assert.Equal(DocumentArchiveReviewOutcome.CapabilityUnavailable, model.Outcome); Assert.Equal(0, ports.Confirmations);
    }

    [Fact]
    public async Task DeniedDeletionNeverOpensConfirmation()
    {
        var first = Facts(10); first = first with { Properties = first.Properties with { AllowedFields = DocumentPropertyFields.None } };
        var ports = new Ports(first) { Accept = true };
        await using var model = Model(DocumentArchiveReviewKind.DocumentDelete, first, null, ports);
        await model.ConfirmCommand.ExecuteAsync(); Assert.Equal(DocumentArchiveReviewOutcome.Denied, model.Outcome); Assert.Equal(0, ports.Confirmations);
    }

    [Fact]
    public async Task CloseCancelsAndJoinsActualPromptAndRetainsCapturedInputs()
    {
        var first = Facts(10); var ports = new Ports(first) { WaitForCancellation = true };
        var model = Model(DocumentArchiveReviewKind.DocumentDelete, first, null, ports);
        var command = model.ConfirmCommand.ExecuteAsync(); await ports.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await model.DisposeAsync(); await command;
        Assert.True(ports.PromptFinished); Assert.Equal(DocumentArchiveReviewOutcome.Cancelled, model.Outcome); Assert.Same(first, model.First);
    }

    private static DocumentArchiveReviewViewModel Model(DocumentArchiveReviewKind kind, DocumentMergeFacts first, DocumentMergeFacts? second, Ports ports) =>
        new(kind, first, second, ports, ports, NullLoggerFactory.Instance);
    private static DocumentMergeFacts Facts(int id, bool electronic = false)
    {
        var date = new DateTime(2026, 10, 5, 12, 0, 0, DateTimeKind.Utc);
        return new(new SimulatorDocumentContext(Guid.Parse("512b10c9-78ea-4f03-a664-96a53bce311f"), 1),
            new(id, 1, new(1, "fixture", "", new(2026, 10, 5), false, ""), date, 1, 1, date, date,
                [new(1, 1, 0, 1, date, false)], [], electronic, true, 0, DocumentPropertyFields.All), [], null);
    }
    private sealed class Ports(params DocumentMergeFacts[] facts) : IDocumentSaveTargetCatalog, IDocumentArchiveReviewInteraction
    {
        internal Dictionary<int, DocumentMergeFacts> Current { get; } = facts.ToDictionary(f => f.Properties.DocumentId);
        internal List<int> Reads { get; } = [];
        internal bool Accept, WaitForCancellation, PromptFinished;
        internal int Confirmations;
        internal Action? OnConfirm;
        internal DocumentMergeFacts? ConfirmedTarget;
        internal DocumentArchiveReviewKind? ConfirmedKind;
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<DocumentSaveTargetPage> ReadPageAsync(DocumentReadContext origin, int offset, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentMergeFacts?> ReadTargetAsync(DocumentReadContext origin, int documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Reads.Add(documentId); var current = Current[documentId]; Assert.Equal(origin, current.Origin); return Task.FromResult<DocumentMergeFacts?>(current); }
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token) => ConfirmAsync(token);
        public Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token)
        { ConfirmedKind = kind; ConfirmedTarget = target; return ConfirmAsync(token); }
        private async Task<bool> ConfirmAsync(CancellationToken token)
        {
            Confirmations++; Started.TrySetResult();
            try { if (WaitForCancellation) await Task.Delay(Timeout.InfiniteTimeSpan, token); OnConfirm?.Invoke(); return Accept; }
            finally { PromptFinished = true; }
        }
    }
}
