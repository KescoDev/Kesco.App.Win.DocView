using System.Collections.Immutable;
using System.Globalization;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Application;

/// <summary>Последовательная двухфазная операция дискового вывода; владеет источниками и точными квитанциями элементов, а не путями и пикселями.</summary>
/// <remarks>Use one instance per output owner to reject concurrent submissions without a queue. Failures with
/// known outcomes allow later items; an unknown commit or publisher protocol violation stops release. There is
/// no rollback, automatic retry, SQL/audit write, logging of content, renderer or dependency on B13 internals.
/// All ports must stop under cancellation/their finite native timeout: this workflow awaits ownership completion
/// rather than abandoning background tasks. It cannot forcibly stop a nonconforming adapter.</remarks>
public sealed partial class DiskOutputWorkflow : IAsyncDisposable
{
    private readonly IDiskOutputArtifactSource artifacts;
    private readonly IDiskOutputPublisher publisher;
    private readonly IDiskOutputReleaseFacts facts;
    private readonly TimeSpan operationTimeout;
    private readonly TimeSpan cleanupTimeout;
    private readonly ILogger<DiskOutputWorkflow> logger;
    private Guid lastOperationId;

    /// <summary>Настраивает действительно асинхронные интерфейсы и конечные сроки очистки всего набора и отдельных источников.</summary>
    public DiskOutputWorkflow(IDiskOutputArtifactSource artifacts, IDiskOutputPublisher publisher,
        IDiskOutputReleaseFacts facts, TimeSpan? operationTimeout = null, TimeSpan? cleanupTimeout = null,
        ILogger<DiskOutputWorkflow>? logger = null)
    {
        this.artifacts = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
        this.publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        this.facts = facts ?? throw new ArgumentNullException(nameof(facts));
        this.logger = logger ?? NullLogger<DiskOutputWorkflow>.Instance;
        this.operationTimeout = operationTimeout ?? TimeSpan.FromMinutes(2);
        this.cleanupTimeout = cleanupTimeout ?? TimeSpan.FromSeconds(15);
        if (this.operationTimeout <= TimeSpan.Zero || this.operationTimeout > TimeSpan.FromHours(24) ||
            this.cleanupTimeout <= TimeSpan.Zero || this.cleanupTimeout > TimeSpan.FromMinutes(1))
            throw new ArgumentOutOfRangeException(nameof(operationTimeout), "Invalid disk workflow deadline.");
    }

    /// <summary>Возвращает результат каждого запланированного элемента; подтверждённая публикация сохраняется при поздней отмене и ошибке очистки.</summary>
    /// <param name="request">Validated Download plan and destination registration, with a unique attempt identity.</param>
    /// <param name="cancellationToken">Caller lifetime; cancellation is reported per item after owned leases are released.</param>
    /// <returns>Exact ordered receipts/refusals including unattempted items; never a batch-wide success shortcut.</returns>
    public async Task<DiskOutputBatchResult> ExecuteAsync(DiskOutputRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var correlation = DiagnosticOperationScope.Begin(logger, request.OperationId);
        var admission = EnterBatch();
        if (admission != DiskOutputIssue.None)
        {
            try { DiskOutputDiagnosticEvents.Refused(logger, request.OperationId, admission); } catch { }
            return AllUnattempted(request, DiskOutputStatus.Skipped, admission);
        }
        lastOperationId = request.OperationId;
        var batchWatch = Stopwatch.StartNew();
        try { DiskOutputDiagnosticEvents.Started(logger, request.OperationId, request.CollisionIntent, request.Plan.Items.Length); } catch { }
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            deadline.CancelAfter(operationTimeout);
            var results = ImmutableArray.CreateBuilder<DiskOutputItemResult>(request.Plan.Items.Length);
            var publicationIds = new HashSet<Guid>();
            var stop = false;
            foreach (var item in request.Plan.Items)
            {
                DiskOutputItemResult result;
                bool attempted = false;
                if (stop)
                    result = Unattempted(item, DiskOutputStatus.Skipped, DiskOutputIssue.NotAttempted);
                else if (deadline.IsCancellationRequested)
                    result = Unattempted(item, CancellationIssue(cancellationToken) == DiskOutputIssue.Cancelled ? DiskOutputStatus.Cancelled : DiskOutputStatus.Failed,
                        CancellationIssue(cancellationToken));
                else
                {
                    attempted = true;
                    result = await ExecuteItemAsync(new(request, item), deadline.Token, cancellationToken).ConfigureAwait(false);
                }
                if (!attempted)
                    try
                    {
                        DiskOutputDiagnosticEvents.ItemEnded(logger, request.OperationId, item.ReviewedFacts.ItemId,
                        result.Publication.Status, result.Publication.Issue, result.Cleanup, false, 0);
                    }
                    catch { }
                if (result.Publication.File is { } file && !publicationIds.Add(file.PublicationId))
                    result = result with { WorkflowIssue = DiskOutputIssue.ProtocolViolation };
                results.Add(result);
                stop |= result.Publication.Status == DiskOutputStatus.Unknown ||
                    (result.Publication.Status == DiskOutputStatus.Cancelled && !deadline.IsCancellationRequested) ||
                    result.WorkflowIssue == DiskOutputIssue.ProtocolViolation ||
                    result.Publication.Issue == DiskOutputIssue.ProtocolViolation ||
                    result.Cleanup is DiskOutputCleanupStatus.Failed or DiskOutputCleanupStatus.TimedOut;
            }
            return new(request.OperationId, results.MoveToImmutable());
        }
        finally
        {
            try { DiskOutputDiagnosticEvents.Ended(logger, request.OperationId, request.Plan.Items.Length, batchWatch.ElapsedMilliseconds); } catch { }
            ExitOperation();
        }
    }

    private async Task<DiskOutputItemResult> ExecuteItemAsync(DiskOutputPreparationRequest preparation,
        CancellationToken operationToken, CancellationToken callerToken)
    {
        IDiskOutputArtifactLease? artifact = null;
        IDiskOutputDestinationLease? destination = null;
        var enteredPublication = false;
        var step = DiskOutputDiagnosticStep.SourceAcquire;
        var watch = Stopwatch.StartNew();
        var cleanup = DiskOutputCleanupStatus.NotRequired;
        var workflowIssue = DiskOutputIssue.None;
        long preparedLength = 0;
        DiskPublicationOutcome outcome;
        try
        {
            outcome = await PrepareAndPublishAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            outcome = enteredPublication ? Unknown(DiskOutputIssue.PublicationUnconfirmed) :
                Failure(operationToken.IsCancellationRequested ? CancellationIssue(callerToken) : DiskOutputIssue.DependencyFailure);
        }
        catch (Exception error)
        {
            try
            {
                DiskOutputDiagnosticEvents.Failed(logger, preparation.Request.OperationId, preparation.Item.ReviewedFacts.ItemId,
                step, error.GetType().Name, error);
            }
            catch { }
            outcome = enteredPublication ? Unknown(DiskOutputIssue.PublicationUnconfirmed) : Failure(DiskOutputIssue.DependencyFailure);
        }
        finally
        {
            if (destination is not null)
            {
                cleanup = await ReleaseAsync(destination.ReleaseAsync, preparation.Item.ReviewedFacts.ItemId,
                    DiskOutputDiagnosticStep.DestinationCleanup).ConfigureAwait(false);
                if (cleanup != DiskOutputCleanupStatus.Released) RetainDestination(destination);
            }
            if (artifact is not null)
            {
                var artifactCleanup = await ReleaseAsync(artifact.ReleaseAsync, preparation.Item.ReviewedFacts.ItemId,
                    DiskOutputDiagnosticStep.SourceCleanup).ConfigureAwait(false);
                if (artifactCleanup != DiskOutputCleanupStatus.Released) RetainArtifact(artifact);
                cleanup = CombineCleanup(cleanup, artifactCleanup);
            }
        }
        try
        {
            DiskOutputDiagnosticEvents.ItemEnded(logger, preparation.Request.OperationId, preparation.Item.ReviewedFacts.ItemId,
            outcome.Status, workflowIssue != DiskOutputIssue.None ? workflowIssue : outcome.Issue, cleanup,
            enteredPublication, watch.ElapsedMilliseconds);
        }
        catch { }
        return new(preparation.Item.ReviewedFacts.ItemId, outcome, cleanup, workflowIssue);

        async Task<DiskPublicationOutcome> PrepareAndPublishAsync()
        {
            operationToken.ThrowIfCancellationRequested();
            LogStage(DiskOutputDiagnosticStep.SourceAcquire);
            var acquired = await artifacts.AcquireAsync(preparation, operationToken).ConfigureAwait(false);
            if (acquired is null)
                return Failure(DiskOutputIssue.ProtocolViolation);
            artifact = acquired.Lease;
            if (artifact is null)
                return Failure(acquired.Issue);
            var artifactIssue = CheckArtifact(preparation, artifact);
            if (artifactIssue != DiskOutputIssue.None)
                return Failure(artifactIssue);
            preparedLength = artifact.Length;
            operationToken.ThrowIfCancellationRequested();
            LogStage(DiskOutputDiagnosticStep.DestinationPrepare);
            var prepared = await publisher.PrepareAsync(preparation, operationToken).ConfigureAwait(false);
            if (prepared is null)
                return Failure(DiskOutputIssue.ProtocolViolation);
            destination = prepared.Lease;
            if (destination is null)
                return Failure(prepared.Issue);
            if (destination.Preparation != preparation)
                return Failure(DiskOutputIssue.ProtocolViolation);
            operationToken.ThrowIfCancellationRequested();
            var guard = new ReleaseGuard(facts, preparation.Item, operationToken, logger, preparation.Request.OperationId);
            enteredPublication = true;
            LogStage(DiskOutputDiagnosticStep.Publication);
            var published = await destination.PublishAsync(artifact, guard, operationToken).ConfigureAwait(false);
            if (published is null)
                return Unknown(DiskOutputIssue.ProtocolViolation);
            if (published.Status == DiskOutputStatus.Skipped &&
                (preparation.Request.CollisionIntent != DiskOutputCollisionIntent.Skip || published.Issue != DiskOutputIssue.ExistingFileSkipped))
                return Failure(DiskOutputIssue.ProtocolViolation);
            if (published.Status == DiskOutputStatus.Cancelled && preparation.Request.CollisionIntent != DiskOutputCollisionIntent.Cancel &&
                !callerToken.IsCancellationRequested && !lifetime.IsCancellationRequested)
                return Failure(operationToken.IsCancellationRequested ? DiskOutputIssue.TimedOut : DiskOutputIssue.ProtocolViolation);
            if (published.Status == DiskOutputStatus.Published)
            {
                if (!MatchesReceipt(preparation, preparedLength, published.File!))
                    return Unknown(DiskOutputIssue.ProtocolViolation);
                // Сохраняем фактический подтверждённый файл, даже если неисправный адаптер пропустил окончательную проверку.
                if (!guard.Allowed)
                    workflowIssue = DiskOutputIssue.ProtocolViolation;
            }
            return published;
        }
        void LogStage(DiskOutputDiagnosticStep value)
        {
            step = value;
            try { DiskOutputDiagnosticEvents.Stage(logger, preparation.Request.OperationId, preparation.Item.ReviewedFacts.ItemId, value); } catch { }
        }
    }

    private static DiskOutputIssue CheckArtifact(DiskOutputPreparationRequest preparation, IDiskOutputArtifactLease artifact)
    {
        if (artifact.Preparation != preparation || artifact.Length <= 0)
            return DiskOutputIssue.ProtocolViolation;
        if (preparation.Item.ReviewedFacts.Source is ArchiveOutputSource archive)
        {
            var admission = artifact.ArchivePreparation;
            if (admission is null || admission.DocumentId != archive.DocumentId || admission.ImageId != archive.ImageId ||
                admission.LogDownloadId <= 0)
                return DiskOutputIssue.AuditAdmissionMissing;
        }
        else if (artifact.ArchivePreparation is not null)
            return DiskOutputIssue.InvalidPreparation;
        return DiskOutputIssue.None;
    }

    private static bool MatchesReceipt(DiskOutputPreparationRequest preparation, long length, DiskPublishedFile receipt)
    {
        if (receipt.OperationId != preparation.Request.OperationId || receipt.ItemId != preparation.Item.ReviewedFacts.ItemId ||
            receipt.Destination != preparation.Request.Destination || receipt.PublicationId == Guid.Empty || receipt.Length != length)
            return false;
        var item = preparation.Item;
        var name = receipt.LogicalFileName;
        if (name == item.LogicalFileName)
            return true;
        var prefix = item.LogicalBaseName + "_copy_";
        var suffix = "." + item.Extension;
        if (name is null || name.Length <= prefix.Length + suffix.Length || name.Length > prefix.Length + 10 + suffix.Length ||
            !name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(suffix, StringComparison.Ordinal))
            return false;
        var number = name.AsSpan(prefix.Length, name.Length - prefix.Length - suffix.Length);
        return !number.IsEmpty && number[0] != '0' &&
            int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index > 0;
    }

    private async ValueTask<DiskOutputCleanupStatus> ReleaseAsync(Func<CancellationToken, ValueTask> release,
        Guid itemId, DiskOutputDiagnosticStep step)
    {
        using var deadline = new CancellationTokenSource(cleanupTimeout);
        try
        {
            await release(deadline.Token).ConfigureAwait(false);
            return deadline.IsCancellationRequested ? DiskOutputCleanupStatus.TimedOut : DiskOutputCleanupStatus.Released;
        }
        catch (Exception error)
        {
            try { DiskOutputDiagnosticEvents.Failed(logger, lastOperationId, itemId, step, error.GetType().Name, error); } catch { }
            return deadline.IsCancellationRequested ? DiskOutputCleanupStatus.TimedOut : DiskOutputCleanupStatus.Failed;
        }
    }

    private static DiskOutputCleanupStatus CombineCleanup(DiskOutputCleanupStatus first, DiskOutputCleanupStatus second) =>
        first == DiskOutputCleanupStatus.TimedOut || second == DiskOutputCleanupStatus.TimedOut ? DiskOutputCleanupStatus.TimedOut :
        first == DiskOutputCleanupStatus.Failed || second == DiskOutputCleanupStatus.Failed ? DiskOutputCleanupStatus.Failed : second;

    private static DiskPublicationOutcome Failure(DiskOutputIssue issue) => DiskPublicationOutcome.WithoutPublication(
        issue == DiskOutputIssue.Cancelled ? DiskOutputStatus.Cancelled : DiskOutputStatus.Failed, issue);
    private static DiskPublicationOutcome Unknown(DiskOutputIssue issue) =>
        DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Unknown, issue);
    private static DiskOutputItemResult Unattempted(OutputPlanItem item, DiskOutputStatus status, DiskOutputIssue issue) =>
        new(item.ReviewedFacts.ItemId, DiskPublicationOutcome.WithoutPublication(status, issue), DiskOutputCleanupStatus.NotRequired);
    private static DiskOutputBatchResult AllUnattempted(DiskOutputRequest request, DiskOutputStatus status, DiskOutputIssue issue) =>
        new(request.OperationId, request.Plan.Items.Select(item => Unattempted(item, status, issue)).ToImmutableArray());

    private sealed class ReleaseGuard(IDiskOutputReleaseFacts facts, OutputPlanItem item, CancellationToken operationToken,
        ILogger logger, Guid operationId)
        : IDiskOutputReleaseGuard
    {
        internal bool Allowed { get; private set; }

        public async ValueTask<DiskOutputIssue> ReviewAsync(CancellationToken cancellationToken)
        {
            Allowed = false;
            try { DiskOutputDiagnosticEvents.Stage(logger, operationId, item.ReviewedFacts.ItemId, DiskOutputDiagnosticStep.FinalRights); } catch { }
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(operationToken, cancellationToken);
            linked.Token.ThrowIfCancellationRequested();
            var read = await facts.ReadAsync(item, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            var issue = read is null ? DiskOutputIssue.FactsUnavailable : read.Status switch
            {
                OutputFactsReadStatus.Completed when !read.Facts.IsDefault && read.Facts.Length == 1 =>
                    DiskOutputReleaseReview.Check(item, read.Facts[0]),
                OutputFactsReadStatus.TimedOut => DiskOutputIssue.TimedOut,
                _ => DiskOutputIssue.FactsUnavailable
            };
            Allowed = issue == DiskOutputIssue.None;
            try { DiskOutputDiagnosticEvents.Rights(logger, operationId, item.ReviewedFacts.ItemId, issue); } catch { }
            return issue;
        }
    }
}
