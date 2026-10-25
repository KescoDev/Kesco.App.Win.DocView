using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

public sealed partial class DocumentContentCatalog
{
    private readonly object displaySync = new();
    private readonly Dictionary<(DocumentReadContext Context, DocumentImageMetadata Image), DisplayLoad> displayLoads = [];
    private readonly List<Task> retiringPreparations = [];
    private bool displayClosed;
    private readonly Dictionary<(DocumentReadContext Context, DocumentImageMetadata Image), int> displayConsumers = [];
    /// <summary>Retains the selected image independently of the document/window lease; no source IO occurs here.</summary>
    public IDisposable RetainDisplayImage(DocumentReadContext context, DocumentImageMetadata image)
    {
        lock (displaySync)
        {
            ObjectDisposedException.ThrowIf(displayClosed, this);
            var key = (context, image); displayConsumers[key] = displayConsumers.GetValueOrDefault(key) + 1;
        }
        return new DisplayConsumer(this, context, image);
    }
    private void ReleaseDisplayImage(DocumentReadContext context, DocumentImageMetadata image)
    {
        DisplayLoad? retired = null;
        lock (displaySync)
        {
            var key = (context, image);
            if (!displayConsumers.TryGetValue(key, out int count)) return;
            if (count > 1) { displayConsumers[key] = count - 1; return; }
            displayConsumers.Remove(key);
            if (displayLoads.Remove(key, out retired))
            {
                retiringPreparations.RemoveAll(task => task.IsCompleted);
                retiringPreparations.Add(DrainPreparationAsync(retired));
            }
        }
        // Only the retired entry is canceled. A concurrent new selection owns a new generation.
        if (retired is not null) CancelDisplay(retired);
    }
    private sealed class DisplayConsumer(DocumentContentCatalog owner, DocumentReadContext context, DocumentImageMetadata image) : IDisposable
    {
        private int released;
        public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) owner.ReleaseDisplayImage(context, image); }
    }
    public const int MaximumDisplayImages = MaximumVariants;
    public const long MaximumDisplayArtworkBytes = 128L * 1024 * 1024;
    public const int MaximumDisplayRotationRows = DocumentEditingState.MaximumPages * 4;

    /// <summary>Borrows only an already admitted exact source generation, without creating a load or reading metadata/files.</summary>
    public bool TryGetCurrentThumbnailImage(DocumentReadContext context, DocumentImageMetadata image, out ThumbnailImageLoad? loaded)
    {
        lock (displaySync)
        {
            if (!displayClosed && displayLoads.TryGetValue((context, image), out var entry) &&
                entry.Completion.Task.IsCompletedSuccessfully && entry.Completion.Task.Result.IsCurrent)
            { loaded = entry.Completion.Task.Result; return true; }
        }
        loaded = null; return false;
    }

    /// <summary>Lends an existing source admission's completion, including in-flight work; never starts a read or creates an entry.</summary>
    public bool TryGetCurrentThumbnailPreparation(DocumentReadContext context, DocumentImageMetadata image, out Task<ThumbnailImageLoad>? preparation)
    {
        lock (displaySync)
        {
            if (!displayClosed && displayLoads.TryGetValue((context, image), out var entry) &&
                (!entry.Completion.Task.IsCompletedSuccessfully || entry.Completion.Task.Result.IsCurrent))
            { preparation = entry.Completion.Task; return true; }
        }
        preparation = null; return false;
    }

    /// <summary>Explicit image-load admission. Concurrent consumers await one complete metadata/artwork snapshot.</summary>
    public Task<ThumbnailImageLoad> PrepareThumbnailsAsync(DocumentReadContext context, DocumentImageMetadata expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        DisplayLoad entry; bool create = false;
        lock(displaySync) {
            ObjectDisposedException.ThrowIf(displayClosed,this);
            var key = (context, expected);
            if(!displayLoads.TryGetValue(key, out entry!)) {
                if(displayLoads.Count >= MaximumDisplayImages) throw new DocumentContentException("Слишком много одновременно открытых изображений. Закройте одно из окон.");
                entry = new(); displayLoads.Add(key, entry); create = true;
            }
        }
        // Start outside the lock: providers may complete synchronously.
        if(create) { entry.Preparation = PrepareDisplayCoreAsync(context, expected, entry); entry.Started.TrySetResult(); }
        // WaitAsync returns an already completed task without checking cancellation.
        token.ThrowIfCancellationRequested();
        return entry.Completion.Task.WaitAsync(token);
    }

    private async Task PrepareDisplayCoreAsync(DocumentReadContext context, DocumentImageMetadata image, DisplayLoad entry)
    {
        ThumbnailImageLoad? loaded = null;
        // A page intent cancels only its own wait. The shared preparation belongs to the image session.
        var token = entry.Cancellation.Token;
        try {
            loaded = await LoadDisplaySourceAsync(context, image, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            lock(displaySync) {
                if(!displayLoads.TryGetValue((context,image), out var current) || !ReferenceEquals(current,entry)) throw new OperationCanceledException(token);
                long bytes = displayLoads.Values.Where(x => x.Completion.Task.IsCompletedSuccessfully).Sum(x => x.Completion.Task.Result.Overlays?.EncodedBytes ?? 0);
                long rotations = displayLoads.Values.Where(x=>x.Completion.Task.IsCompletedSuccessfully).Sum(x=>(long)x.Completion.Task.Result.Rotations.Count);
                if(loaded.Rotations.Count > MaximumDisplayRotationRows - rotations) throw new DocumentContentException("Display rotations exceed the session metadata budget.");
                if((loaded.Overlays?.EncodedBytes ?? 0) > MaximumDisplayArtworkBytes - bytes) throw new DocumentContentException("Ресурсы штампов превышают бюджет просмотра. Закройте другое изображение.");
                entry.Completion.TrySetResult(loaded);
            }
        } catch(OperationCanceledException) { loaded?.Invalidate(); entry.Completion.TrySetCanceled(token.IsCancellationRequested ? token : new CancellationToken(true)); }
        catch(Exception error) { loaded?.Invalidate(); entry.Completion.TrySetException(error); _ = entry.Completion.Task.Exception; }
        // Faults are retained until an explicit reload. Page selection never retries IO.
    }

    public int DisplayPageCount(DocumentReadContext context, DocumentImageMetadata image)
    {
        lock (displaySync) return displayLoads.TryGetValue((context, image), out var entry) && entry.Completion.Task.IsCompletedSuccessfully
            ? entry.Completion.Task.Result.DisplayPageCount : image.Pages;
    }

    private ThumbnailImageLoad PreparedDisplay(DocumentReadContext context, DocumentImageMetadata image)
    {
        lock(displaySync) {
            if(displayLoads.TryGetValue((context,image), out var entry) && entry.Completion.Task.IsCompletedSuccessfully) {
                var loaded = entry.Completion.Task.Result;
                loaded.Lifetime.ThrowIfCancellationRequested(); return loaded;
            }
        }
        throw new DocumentContentException("Изображение ещё не подготовлено. Дождитесь загрузки или явно обновите документ.");
    }

    /// <summary>Only actual refresh/notification/mutation/revocation calls this; never ordinary focus or page selection.</summary>
    public void InvalidateDisplay(DocumentReadContext context, int documentId, string reason, int? imageId = null)
    {
        if(string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Explicit invalidation reason required.",nameof(reason));
        DisplayLoad[] retired;
        lock(displaySync) {
            var keys = displayLoads.Keys.Where(x => x.Context == context && x.Image.DocumentId == documentId && (imageId is null || x.Image.ImageId == imageId)).ToArray();
            retired = keys.Select(x => displayLoads[x]).ToArray(); foreach(var key in keys) displayLoads.Remove(key);
            retiringPreparations.RemoveAll(x => x.IsCompleted);
            foreach(var entry in retired) retiringPreparations.Add(DrainPreparationAsync(entry));
        }
        foreach(var entry in retired) CancelDisplay(entry);
        fullPages?.Remove(context,documentId);
        logger.LogInformation("Display snapshot invalidated: {Reason}; images {ImageCount}",reason,retired.Length);
    }
    private static async Task DrainPreparationAsync(DisplayLoad entry)
    {
        await entry.Started.Task.ConfigureAwait(false); await entry.Preparation.ConfigureAwait(false);
        await entry.CancellationIssued.Task.ConfigureAwait(false); entry.Cancellation.Dispose();
    }
    private static void CancelDisplay(DisplayLoad entry)
    {
        try { entry.Cancellation.Cancel(); if(entry.Completion.Task.IsCompletedSuccessfully) entry.Completion.Task.Result.Invalidate(); }
        finally { entry.CancellationIssued.TrySetResult(); }
    }
    public async ValueTask ReleaseDisplayAsync()
    {
        DisplayLoad[] current; Task[] retired;
        lock(displaySync) { displayClosed = true; current = displayLoads.Values.ToArray(); displayLoads.Clear(); retired = retiringPreparations.ToArray(); retiringPreparations.Clear(); }
        foreach(var entry in current) CancelDisplay(entry);
        await Task.WhenAll(retired.Concat(current.Select(DrainPreparationAsync))).ConfigureAwait(false);
    }
    private sealed class DisplayLoad
    {
        internal CancellationTokenSource Cancellation { get; } = new();
        internal Task Preparation { get; set; } = Task.CompletedTask;
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource CancellationIssued { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<ThumbnailImageLoad> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
