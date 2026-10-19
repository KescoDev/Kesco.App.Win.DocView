using System.Diagnostics;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Декодирование и композиция штампов с тем же общим допуском просмотра и сроком рабочего процесса, что страницы черновика.</summary>
public sealed partial class ProcessEditingArtifactProvider
{
    /// <inheritdoc />
    /// <remarks>An owned pool task keeps synchronous process startup off the caller's UI thread. Native work
    /// remains isolated, not a wrapped in-process codec. No artifact/file registration is needed for borrowed
    /// encoded bytes. Shutdown cancels and drains renderingGate; callers observe every returned task.</remarks>
    public Task<StampBitmap> DecodeStampAsync(ReadOnlyMemory<byte> encoded, bool internalMark, CancellationToken token)
    {
        StampBitmapProtocol.Validate(new(StampBitmapProtocol.Version, encoded.Length, internalMark));
        return RunStampWorkAsync("Stamp.Decode", ct => worker.DecodeStampAsync(encoded, internalMark, ct), token);
    }

    /// <inheritdoc/>
    /// <remarks>Producer enumeration begins only after queue admission; no collection of all page bitmaps is retained.
    /// Caller owns immutable base pixels through completion. The new frame never receives base-only cache evidence.</remarks>
    public Task<PageFrame> ComposeStampsAsync(PageFrame frame, StampPageSpace page, AnnotationRasterTransform pageToFrame,
        int layerCount, IAsyncEnumerable<EncodedStampLayer> layers, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(frame); ArgumentNullException.ThrowIfNull(layers);
        var request = new StampCompositionRequest(StampCompositionProtocol.Version, frame.Width, frame.Height, frame.PageCount,
            layerCount, page, pageToFrame);
        StampCompositionProtocol.Validate(request);
        if (frame.Pixels is null || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4 || frame.DecodeMilliseconds < 0)
            throw new ArgumentException("Invalid immutable stamp base frame.", nameof(frame));
        return RunStampWorkAsync("Stamp.Compose", ct => worker.ComposeStampsAsync(frame, request, layers, ct), token);
    }

    /// <summary>Один общий ограниченный срок отправителя и рабочего процесса; завершение, отмена пользователя и срок отменяют очередь, отложенные чтения и закрытый процесс.</summary>
    private Task<T> RunStampWorkAsync<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
        token.ThrowIfCancellationRequested();
        if (Interlocked.Increment(ref admittedRenders) > 9)
        {
            Interlocked.Decrement(ref admittedRenders);
            return Task.FromException<T>(new DocumentContentException("Очередь обработки изображений заполнена. Повторите загрузку штампа."));
        }
        return Task.Run(async () =>
        {
            bool acquired = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, limit.Token);
            using var scope = logger.BeginScope(new Dictionary<string, object>
            { ["RequestId"] = Guid.NewGuid(), ["Operation"] = operation });
            try
            {
                await renderingGate.WaitAsync(linked.Token).ConfigureAwait(false); acquired = true;
                ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
                var result = await action(linked.Token).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested(); outcome = "Completed"; return result;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || lifetimeToken.IsCancellationRequested)
            { outcome = "Cancelled"; throw; }
            catch (OperationCanceledException) when (limit.IsCancellationRequested)
            { outcome = "TimedOut"; throw new DocumentContentException("Превышено время обработки рисунка штампа."); }
            catch (TimeoutException)
            { outcome = "TimedOut"; throw new DocumentContentException("Превышено время обработки рисунка штампа."); }
            catch (EditingPageRenderFailureException error)
            {
                outcome = error.Code; throw new DocumentContentException(error.Code == "UnsupportedContent"
                    ? "Формат или геометрия штампа пока не поддерживаются."
                    : "Не удалось обработать изображение штампа.");
            }
            catch (Exception error)
            {
                logger.LogWarning("Stamp processing failed with {ExceptionType}", error.GetType().Name);
                throw new DocumentContentException("Не удалось обработать рисунок штампа.");
            }
            finally
            {
                if (acquired) renderingGate.Release(); Interlocked.Decrement(ref admittedRenders);
                logger.LogInformation("Stamp processing ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds);
            }
        });
    }
}
