using System.Diagnostics;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Selected stamp decoding under the same global preview admission and worker lifetime as draft pages.</summary>
public sealed partial class ProcessEditingArtifactProvider
{
    /// <inheritdoc />
    /// <remarks>An owned pool task keeps synchronous process startup off the caller's UI thread. Native work
    /// remains isolated, not a wrapped in-process codec. No artifact/file registration is needed for borrowed
    /// encoded bytes. Shutdown cancels and drains renderingGate; callers observe every returned task.</remarks>
    public Task<StampBitmap> DecodeStampAsync(ReadOnlyMemory<byte> encoded, bool internalMark, CancellationToken token)
    {
        StampBitmapProtocol.Validate(new(StampBitmapProtocol.Version, encoded.Length, internalMark));
        ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
        token.ThrowIfCancellationRequested();
        if (Interlocked.Increment(ref admittedRenders) > 9)
        {
            Interlocked.Decrement(ref admittedRenders);
            return Task.FromException<StampBitmap>(new DocumentContentException("Очередь обработки изображений заполнена. Повторите загрузку штампа."));
        }
        return Task.Run(async () =>
        {
            bool acquired = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, limit.Token);
            using var scope = logger.BeginScope(new Dictionary<string, object>
            { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "Stamp.Decode" });
            try
            {
                await renderingGate.WaitAsync(linked.Token).ConfigureAwait(false); acquired = true;
                ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
                var result = await worker.DecodeStampAsync(encoded, internalMark, linked.Token).ConfigureAwait(false);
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
                    ? "Формат или физическое разрешение рисунка штампа пока не поддерживаются."
                    : "Не удалось прочитать рисунок штампа.");
            }
            catch (Exception error)
            {
                logger.LogWarning("Stamp decoding failed with {ExceptionType}", error.GetType().Name);
                throw new DocumentContentException("Не удалось обработать рисунок штампа.");
            }
            finally
            {
                if (acquired) renderingGate.Release(); Interlocked.Decrement(ref admittedRenders);
                logger.LogInformation("Stamp decoding ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds);
            }
        });
    }
}
