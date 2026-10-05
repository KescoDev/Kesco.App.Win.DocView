using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentEditingOwnerRegistry
{
    // Protects absence of the exact image's draft while deletion is awaited; admissions use the same registry gate.
    private readonly Dictionary<int, TaskCompletionSource> archiveMutationReservations = [];

    /// <summary>Reserves an owner-free image for B13 deletion; an active/opening/retiring draft requires explicit user closure first.</summary>
    /// <remarks>Used by the root's DocumentImageDeletionService(DIV-127). No source read, implicit discard or
    /// dependency await holds the gate. At most eight reservations; shutdown observes release before disposing
    /// the registry. Caller owns/disposes the returned lease only after the provider has observed its outcome.</remarks>
    internal async Task<IAsyncDisposable> ReserveImageDeletionAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        request.Validate(); var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || Volatile.Read(ref closing) != 0 || owners.ContainsKey(request.ImageId) ||
                archiveMutationReservations.ContainsKey(request.ImageId) || stampReservations.ContainsKey(request.ImageId) ||
                uncertainStamps.ContainsKey(request.ImageId) || savePreparations.ContainsKey(request.ImageId) ||
                archiveMutationReservations.Count >= MaximumOwners)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            archiveMutationReservations.Add(request.ImageId, completion);
        }
        finally { gate.Release(); }
        return new ImageDeletionReservation(this, request.ImageId, completion);
    }

    /// <summary>Releases only the exact reservation and completes its shutdown observation after leaving the registry gate.</summary>
    private async Task ReleaseImageDeletionAsync(int imageId, TaskCompletionSource completion)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!archiveMutationReservations.TryGetValue(imageId, out var current) || !ReferenceEquals(current, completion))
                throw new InvalidOperationException("Image deletion reservation identity changed.");
            archiveMutationReservations.Remove(imageId);
        }
        finally { gate.Release(); completion.TrySetResult(); }
    }

    /// <summary>One idempotent release observation; registry owns the marker, deletion workflow owns this lease.</summary>
    private sealed class ImageDeletionReservation(DocumentEditingOwnerRegistry owner, int imageId, TaskCompletionSource marker) : IAsyncDisposable
    {
        // Guards publication of the release task before any async callback may reenter disposal.
        private readonly object sync = new();
        private Task? release;
        public ValueTask DisposeAsync()
        {
            TaskCompletionSource completion;
            lock (sync)
            {
                if (release is not null) return new(release);
                completion = new(TaskCreationOptions.RunContinuationsAsynchronously); release = completion.Task;
            }
            _ = ObserveAsync(completion); return new(release);
        }
        private async Task ObserveAsync(TaskCompletionSource completion)
        {
            try { await owner.ReleaseImageDeletionAsync(imageId, marker).ConfigureAwait(false); completion.TrySetResult(); }
            catch (Exception error) { completion.TrySetException(error); }
        }
    }
}
