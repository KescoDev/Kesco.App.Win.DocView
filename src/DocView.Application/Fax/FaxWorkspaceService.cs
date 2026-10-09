using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Authorized original fax list/mutations boundary; native mapping must retain legacy SQL targets and side effects.</summary>
public interface IFaxWorkspaceStore
{
    /// <summary>Lazy exact-direction/unsaved page under current operator rights.</summary>
    ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token);
    /// <summary>Reads the exact captured fax and rights, never a current UI row or invented archive ID.</summary>
    ValueTask<FaxSummary?> ReadAsync(int actorId, int faxId, CancellationToken token);
    /// <summary>Rechecks rights/version immediately before its one legacy mutation and returns actual/unknown evidence.</summary>
    ValueTask<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token);
    /// <summary>One original SetField batch UPDATE; unsupported providers refuse without per-row fallback writes.</summary>
    ValueTask<DeliveryReceipt> SetReadBatchAsync(FaxReadBatch batch, CancellationToken token) =>
        ValueTask.FromResult(new DeliveryReceipt(batch.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable));
}
/// <summary>Late-file locator for authorized folder/fax identity; no arbitrary path fallback.</summary>
public interface IFaxFileLocator
{
    /// <summary>Returns an owned exact file read or unavailable while SQL/file arrival is out of order.</summary>
    ValueTask<IIncomingFileRead?> OpenAsync(int actorId, FaxSummary fax, CancellationToken token);
}

/// <summary>Dedicated lazy fax list, incoming properties/spam/read and private intent duplicate protection.</summary>
public sealed class FaxWorkspaceService(IFaxWorkspaceStore store, IFaxFileLocator files, DeliveryCoordinator delivery)
{
    /// <summary>Captures one incoming-folder read/unread batch, rechecks every row and never retries an unknown write.</summary>
    public Task<DeliveryReceipt> SetReadBatchAsync(FaxReadBatch batch, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (!batch.IsValid()) return Task.FromResult(new DeliveryReceipt(batch.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        string fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(batch)));
        return delivery.SendAsync(batch.IntentId, fingerprint, PrepareAsync, (_, cancellation) => store.SetReadBatchAsync(batch, cancellation), token);
        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            foreach (var target in batch.Targets)
            {
                var row = await store.ReadAsync(batch.ActorId, target.Id, cancellation).ConfigureAwait(false);
                if (row is null || !ValidRow(row) || !row.Rights.Read || !row.Rights.EditIncoming || row.Direction != FaxDirection.Incoming || row.FolderId != batch.FolderId)
                    throw new DeliveryRefusalException(DeliveryIssue.Denied);
                if (row.Id != target.Id || row.Version != target.Version) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            }
            return new MutationAdmission();
        }
    }
    /// <summary>Loads one bounded page; retains late-file rows rather than silently dropping authorized faxes.</summary>
    public async ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token)
    {
        if (request is null || !request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var page = await store.ListAsync(request, deadline.Token).ConfigureAwait(false);
        if (page is null || page.Items.IsDefault || page.Items.Length > 100 ||
            page.Items.Any(x => !ValidRow(x) || x.FolderId != request.FolderId || x.Direction != request.Direction ||
                !x.Rights.Read || request.UnsavedOnly && x.Saved) || page.Items.Select(x => x.Id).Distinct().Count() != page.Items.Length)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return page;
    }

    /// <summary>Rechecks the captured ID/version before resolving a late file; caller owns a returned read hold.</summary>
    public async ValueTask<IIncomingFileRead?> OpenAsync(int actorId, int faxId, Guid version, CancellationToken token)
    {
        if (actorId <= 0 || faxId <= 0 || version == Guid.Empty) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var row = await store.ReadAsync(actorId, faxId, deadline.Token).ConfigureAwait(false);
        if (row is null || !ValidRow(row) || !row.Rights.Read) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (row.Id != faxId || row.Version != version) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        return await files.OpenAsync(actorId, row, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Mutates only a captured eligible incoming row; replays return the original intent receipt.</summary>
    public Task<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(mutation);
        if (mutation.IntentId == Guid.Empty || mutation.ActorId <= 0 || mutation.FaxId <= 0 || mutation.Version == Guid.Empty ||
            !Enum.IsDefined(mutation.Kind) || mutation.Description is not { Length: <= 4000 })
            return Task.FromResult(new DeliveryReceipt(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(mutation)));
        return delivery.SendAsync(mutation.IntentId, fingerprint, PrepareAsync,
            (_, cancellation) => store.MutateAsync(mutation, cancellation), token);

        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            var row = await store.ReadAsync(mutation.ActorId, mutation.FaxId, cancellation).ConfigureAwait(false);
            if (row is null || !ValidRow(row) || !row.Rights.Read || !row.Rights.EditIncoming || row.Direction != FaxDirection.Incoming)
                throw new DeliveryRefusalException(DeliveryIssue.Denied);
            if (row.Id != mutation.FaxId || row.Version != mutation.Version) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            return new MutationAdmission();
        }
    }
    private static bool ValidRow(FaxSummary row) => row is not null && row.Id > 0 && row.FolderId > 0 &&
        Enum.IsDefined(row.Direction) && row.Version != Guid.Empty && row.Rights is not null &&
        row.Description is { Length: <= 4000 } && row.FileName is { Length: > 0 and <= 255 } &&
        row.FileName.IndexOfAny(['/', '\\', ':', '\0']) < 0 && row.Sender is { Length: <= 1024 } && row.Recipient is { Length: <= 1024 };
    private sealed class MutationAdmission : IPreparedDelivery
    { public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask; }
}
