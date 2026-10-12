using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Explicit copy request completion; Available means reauthorized destination membership, not verified file pixels.</summary>
public enum ArchiveCopyWaitOutcome
{
    /// <summary>Destination membership exists; the next decoder call must still validate the physical file.</summary>
    Available,
    /// <summary>The stand/production replication capability is disabled or unavailable.</summary>
    Unsupported,
    /// <summary>Source/image/destination permission was refused.</summary>
    Denied,
    /// <summary>No authoritative completion arrived before the finite deadline; never automatically resubmit.</summary>
    TimedOut
}

/// <summary>Requests one archive copy and awaits notifications plus authoritative reads, without polling or implicit replication on open.</summary>
/// <remarks>Portable preview invokes this with a trusted configured destination and captured exact image revision.
/// Borrowed ports own provider transactions. Subscription begins before requesting to retain racing events; one
/// request is issued, including after an uncertain failure. Capacity sixteen, default thirty-second cooperative
/// deadline, caller cancellation propagates; no Dispatcher is captured. A timeout does not retract a queued copy.
/// Physical format/identity is validated by the subsequent DocumentContentCatalog renderer, not by membership alone.</remarks>
public sealed class ArchiveCopyWorkflow(IDocumentContentReader reader,IArchiveLocationProvider locations,IArchiveCopyRequester requester,
    ArchiveCopyEvents events,ILogger<ArchiveCopyWorkflow> logger,TimeSpan? timeout=null)
{
    private readonly TimeSpan deadline=Valid(timeout??TimeSpan.FromSeconds(30));
    private static TimeSpan Valid(TimeSpan value)=>value>TimeSpan.Zero&&value<=TimeSpan.FromMinutes(2)?value:throw new ArgumentOutOfRangeException(nameof(value));
    /// <summary>Revalidates source, issues at most one request and reports a guarded membership result; never writes schema or changes selected content.</summary>
    public async Task<ArchiveCopyWaitOutcome> RequestAsync(DocumentReadContext context,DocumentImageMetadata expected,int destinationArchiveId,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(context);ArgumentNullException.ThrowIfNull(expected);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(destinationArchiveId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expected.DocumentId);ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expected.ImageId);
        token.ThrowIfCancellationRequested();using var limit=new DocView.Application.DatabaseAwareDeadline(deadline);
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,limit.Token);
        using var subscription=events.Subscribe(context,expected.DocumentId,expected.ImageId);
        var started=Stopwatch.StartNew();var operation=Guid.NewGuid();string outcome="Failed";
        using var scope=logger.BeginScope(new Dictionary<string,object>{{"OperationId",operation},{"Operation","Archive.Copy"},
            {"DocumentId",expected.DocumentId},{"ImageId",expected.ImageId},{"Provider",requester.GetType().Name}});
        logger.LogInformation("Archive copy {OperationId} started for document {DocumentId} image {ImageId}",operation,expected.DocumentId,expected.ImageId);
        try
        {
            await RevalidateAsync(linked.Token).ConfigureAwait(false);
            var request=await requester.RequestAsync(context,expected.DocumentId,expected.ImageId,destinationArchiveId,linked.Token).ConfigureAwait(false);
            if(request==ArchiveCopyOutcome.Unsupported)return Finish(ArchiveCopyWaitOutcome.Unsupported);
            if(request==ArchiveCopyOutcome.Denied)return Finish(ArchiveCopyWaitOutcome.Denied);
            if(request is not (ArchiveCopyOutcome.Available or ArchiveCopyOutcome.Queued))throw new InvalidDataException("Unknown archive copy outcome.");
            while(true)
            {
                linked.Token.ThrowIfCancellationRequested();await RevalidateAsync(linked.Token).ConfigureAwait(false);
                var copies=await locations.ReadAsync(context,expected.DocumentId,expected.ImageId,linked.Token).ConfigureAwait(false);
                if(copies is null)return Finish(ArchiveCopyWaitOutcome.Denied);
                if(copies.Count>DocumentContentCatalog.MaximumCopies||copies.Any(x=>x.ArchiveId<=0)||copies.Select(x=>x.ArchiveId).Distinct().Count()!=copies.Count)
                    throw new InvalidDataException("Invalid archive copy metadata.");
                if(copies.Any(x=>x.ArchiveId==destinationArchiveId))return Finish(ArchiveCopyWaitOutcome.Available);
                await subscription.WaitAsync(linked.Token).ConfigureAwait(false);
            }
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){outcome="Cancelled";throw;}
        catch(OperationCanceledException)when(limit.IsCancellationRequested){return Finish(ArchiveCopyWaitOutcome.TimedOut);}
        catch(Exception error){logger.LogError(error,"Archive copy operation failed");throw;}
        finally{logger.LogInformation("Archive copy {OperationId} ended: {Outcome} in {ElapsedMs} ms",operation,outcome,started.ElapsedMilliseconds);}
        ArchiveCopyWaitOutcome Finish(ArchiveCopyWaitOutcome value)
        {
            outcome=value.ToString();if(value!=ArchiveCopyWaitOutcome.Available)logger.LogWarning("Archive copy unavailable: {Outcome}",value);return value;
        }
        async Task RevalidateAsync(CancellationToken ct)
        {
            var current=await reader.ReadPageAsync(context,expected.DocumentId,expected.ImageId,0,ct).ConfigureAwait(false);
            if(current is null)throw new DocumentContentException("Доступ к исходному изображению отозван.");
            if(current.Image!=expected)throw new DocumentContentException("Исходное изображение изменилось. Обновите документ перед запросом копии.");
        }
    }
}
