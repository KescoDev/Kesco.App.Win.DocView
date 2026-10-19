using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

public sealed partial class DocumentContentCatalog
{
    private readonly object displaySync = new();
    private readonly Dictionary<(DocumentReadContext Context, DocumentImageMetadata Image), DisplayLoad> displayLoads = [];
    private readonly List<Task> retiringPreparations = [];
    private bool displayClosed;
    public const int MaximumDisplayImages = MaximumVariants;
    public const long MaximumDisplayArtworkBytes = 128L * 1024 * 1024;
    public const int MaximumDisplayRotationRows = DocumentEditingState.MaximumPages * 4;

    /// <summary>Явный допуск к загрузке изображения. Одновременные потребители ожидают единый полный снимок метаданных и оформления.</summary>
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
        // Запускаем вне блокировки: поставщики могут завершиться синхронно.
        if(create) { entry.Preparation = PrepareDisplayCoreAsync(context, expected, entry); entry.Started.TrySetResult(); }
        // WaitAsync возвращает уже завершённую задачу без проверки отмены.
        token.ThrowIfCancellationRequested();
        return entry.Completion.Task.WaitAsync(token);
    }

    private async Task PrepareDisplayCoreAsync(DocumentReadContext context, DocumentImageMetadata image, DisplayLoad entry)
    {
        ThumbnailImageLoad? loaded = null;
        // Намерение страницы отменяет только собственное ожидание. Общая подготовка принадлежит сеансу изображения.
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
        // Ошибки сохраняются до явной перезагрузки. Выбор страницы не повторяет ввод-вывод.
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

    /// <summary>Вызывается только при фактическом обновлении, уведомлении, изменении или отзыве доступа; обычный фокус и выбор страницы не вызывают его.</summary>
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
