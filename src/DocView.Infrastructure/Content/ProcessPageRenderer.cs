using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Sealed private-source decode outcome; no native codec text or filenames.</summary>
internal sealed class PrivatePageDecodeFailureException(string code) : Exception("Private page decoding refused.")
{ internal string Code { get; } = code; }

/// <summary>Owns one persistent decoder process and serializes its length-prefixed stdio protocol asynchronously.</summary>
/// <remarks>
/// Used by DocumentPreview. One in-flight request, a 20-second deadline, at most 16 MiB pixel response and
/// a 512 MiB Windows job. Required cancellation/invalid transport kills only the owned process.
/// Explicit immutable background demand may drain a validated reply within 50 ms after supersession;
/// its result is discarded while a synchronized worker remains available to the next foreground page.
/// No file reads or codec calls happen on the WPF thread. Composition root disposes after presentation closes.
/// The optional archive codepage is captured once by startup configuration, shared with editing, and never
/// inferred or changed during this renderer/cache lifetime. Null leaves unknown Wang text opaque.
/// </remarks>
public sealed partial class ProcessPageRenderer(string executable, ILogger<ProcessPageRenderer> logger, int? sourceCodePage = null, IManagementDiagnostics? management = null,
    IPageCountMismatchOutbox? mismatchOutbox = null, TimeProvider? notificationTimeProvider = null, SourceSnapshotBudget? sourceBudget = null,
    string? sourceAdmissionExecutable = null) : IImagePageRenderer, IImagePageCacheValidator, IImageRegionRenderer, IThumbnailImagePageRenderer, IBackgroundImagePageRenderer
{
    // Protects the request/response pairing and process lifecycle from overlapping callers.
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly int? annotationCodePage = sourceCodePage is null or > 0 ? sourceCodePage : throw new ArgumentException("Invalid archive encoding profile.", nameof(sourceCodePage));
    private Process? process;
    private DecoderJob? job;
    private bool disposed;
    private int forceCpu;
    private bool processUsesCpu;
    private volatile bool terminationUnconfirmed;
    private readonly IPageCountMismatchOutbox mismatchNotifications = mismatchOutbox ?? FilePageCountMismatchOutbox.CreateRegistryConnected(logger);
    private readonly SemaphoreSlim notificationGate = new(1, 1);
    private readonly TimeProvider notificationClock = notificationTimeProvider ?? TimeProvider.System;
    private DateTimeOffset notificationRetryAfter;
    private readonly object observedCountsSync = new();
    private readonly Dictionary<(Guid Generation, Guid Copy, long? Bytes, int DatabasePages), (int Pages, long? Bytes)> observedCounts = [];
    private sealed class ArchivePageCountMismatch(PageRequest request, long actual, bool size = false) : Exception
    { internal PageRequest Request { get; } = request; internal long Actual { get; } = actual; internal bool Size { get; } = size; }

    /// <summary>Signals a completed transport teardown eligible for one read-only CPU recovery attempt.</summary>
    private sealed class PreviewTransportFailureException : Exception { }

    /// <inheritdoc />
    public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken cancellationToken)
        => RenderRegionCoreAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, null, cancellationToken);

    /// <inheritdoc />
    public Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        => RenderRegionCoreAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, null, token, PageRenderPurpose.Thumbnail);

    /// <inheritdoc />
    public Task<PageFrame> RenderRegionAsync(DocumentImage image, int pageIndex, int width, int height, int quarterTurns,
        PageRenderRegion region, CancellationToken token)
        => RenderRegionCoreAsync(image, pageIndex, width, height, quarterTurns, region, token);

    /// <inheritdoc />
    public Task<PageFrame> RenderBackgroundThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight,
        int quarterTurns, CancellationToken supersession, CancellationToken required)
        => RenderRegionCoreAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, null, required, PageRenderPurpose.Thumbnail, supersession);

    /// <inheritdoc />
    public Task<PageFrame> RenderBackgroundRegionAsync(DocumentImage image, int pageIndex, int width, int height,
        int quarterTurns, PageRenderRegion region, CancellationToken supersession, CancellationToken required)
        => RenderRegionCoreAsync(image, pageIndex, width, height, quarterTurns, region, required, PageRenderPurpose.Page, supersession);

    private Task<PageFrame> RenderRegionCoreAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns,
        PageRenderRegion? region, CancellationToken cancellationToken, PageRenderPurpose purpose = PageRenderPurpose.Page, CancellationToken supersession = default)
    {
        if (image.ReadOrigin is DocView.Domain.SimulatorDocumentContext)
            throw new PreviewException("Для документа стенда требуется отдельный просмотрщик сохранённых файлов.");
        var requests = image.ArchiveRoots.Take(16).Select(root => new PageRequest(ArchiveImagePath.Resolve(root, image.ImageId, image.Format),
            pageIndex, maxWidth, maxHeight, quarterTurns, image.DeclaredBytes, image.Format, image.DeclaredPages, Region: region, SourceCodePage: annotationCodePage, Purpose: purpose)).ToArray();
        return RenderArchiveCompatibleAsync(requests, image, cancellationToken, supersession);
    }

    private async Task<PageFrame> RenderArchiveCompatibleAsync(PageRequest[] requests, DocumentImage image, CancellationToken token, CancellationToken supersession = default)
    {
        using var display = CancellationTokenSource.CreateLinkedTokenSource(token, image.SourceLifetime);
        using var demand = CancellationTokenSource.CreateLinkedTokenSource(display.Token, supersession);
        token = demand.Token;
        SourceSnapshot? snapshot = image.Format is "TIF" or "TIFF" or "PDF" ? await GetSourceSnapshotAsync(image, requests, token).ConfigureAwait(false) : null;
        using var sourceUse = snapshot is null ? null : BorrowSnapshot(snapshot, token);
        if (snapshot is not null) requests = requests.Where(request => request.FilePath == snapshot.Path).ToArray();
        // Database bookkeeping is not replica identity. Decode the complete admitted bytes;
        // only the observed page count is corrected, within this immutable source generation.
        (PageRequest Request, int Pages)? rangeCorrection = null;
        PageRequest[] correctedRequests;
        lock (observedCountsSync)
        {
            correctedRequests = requests.Select(request =>
            {
                if (!observedCounts.TryGetValue((image.SourceGeneration, CopyIdentity(request.FilePath), request.ExpectedBytes, request.ExpectedPages), out var count))
                    return request with { ExpectedBytes = snapshot?.Bytes ?? request.ExpectedBytes };
                if (snapshot is not null && request.PageIndex >= count.Pages) rangeCorrection = (request, count.Pages);
                return request with { ExpectedPages = count.Pages, ExpectedBytes = snapshot?.Bytes ?? count.Bytes };
            }).ToArray();
        }
        if (rangeCorrection is { } correction)
        {
            token.ThrowIfCancellationRequested();
            await NotifyMismatchAsync(new(image.ImageId, image.DeclaredPages, correction.Pages,
                image.DeclaredBytes, CopyIdentity(correction.Request.FilePath), snapshot!.Bytes), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            throw new ArchivePageRangeCorrectionException(correction.Pages);
        }
        bool discovered = false;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var frame = await RenderWithFallbackAsync(correctedRequests, image.ImageId, display.Token, snapshot, supersession).ConfigureAwait(false);
                token.ThrowIfCancellationRequested(); image.SourceLifetime.ThrowIfCancellationRequested();
                if (snapshot is not null) frame = frame with { SourceGeneration = snapshot.Generation };
                var corrected = discovered ? correctedRequests.Single() : correctedRequests.FirstOrDefault(
                    request => CopyIdentity(request.FilePath) == frame.SourceEvidence?.CopyId);
                if (corrected is null) return frame;
                long actualBytes = corrected.ExpectedBytes ?? frame.SourceEvidence?.Stamp.Bytes ?? 0;
                if (!discovered && frame.PageCount == image.DeclaredPages &&
                    (image.DeclaredBytes is null || image.DeclaredBytes == actualBytes)) return frame;
                var copyId = CopyIdentity(corrected.FilePath);
                lock (observedCountsSync)
                {
                    if (observedCounts.Count >= 128) observedCounts.Clear();
                    observedCounts[(image.SourceGeneration, copyId, image.DeclaredBytes, image.DeclaredPages)] = (frame.PageCount, actualBytes);
                }
                await NotifyMismatchAsync(new(image.ImageId, image.DeclaredPages, frame.PageCount,
                    image.DeclaredBytes, copyId, actualBytes), token).ConfigureAwait(false);
                return frame;
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                token.ThrowIfCancellationRequested(); throw;
            }
            catch (ArchivePageCountMismatch mismatch)
            {
                discovered = true;
                correctedRequests = [mismatch.Size ? mismatch.Request with { ExpectedBytes = mismatch.Actual }
                    : mismatch.Request with { ExpectedPages = checked((int)mismatch.Actual) }];
                if (!mismatch.Size && snapshot is not null && mismatch.Request.PageIndex >= mismatch.Actual)
                {
                    int actualPages = checked((int)mismatch.Actual);
                    var copyId = CopyIdentity(mismatch.Request.FilePath);
                    lock (observedCountsSync)
                    {
                        if (observedCounts.Count >= 128) observedCounts.Clear();
                        observedCounts[(image.SourceGeneration, copyId, image.DeclaredBytes, image.DeclaredPages)] = (actualPages, snapshot.Bytes);
                    }
                    await NotifyMismatchAsync(new(image.ImageId, image.DeclaredPages, actualPages,
                        image.DeclaredBytes, copyId, snapshot.Bytes), token).ConfigureAwait(false);
                    // The caller must choose the corrected page so rotation, overlays, cache and UI
                    // all use its real identity. Never label a clamped frame as the requested page.
                    throw new ArchivePageRangeCorrectionException(actualPages);
                }
            }
        }
        throw new PreviewException("Метаданные файла изменяются во время открытия. Повторите загрузку.");
    }

    internal async Task NotifyMismatchAsync(PageCountMismatchNotice notice, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        await notificationGate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            // A failed storage location is shared by all pages/images in this renderer.
            // Retry only on later demand, never once per thumbnail or in a background loop.
            if (notificationClock.GetUtcNow() < notificationRetryAfter) return;
            try
            {
                await mismatchNotifications.EnqueueAsync(notice, linked.Token).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Cancellation wins even if the interrupted filesystem operation reports IO failure.
                linked.Token.ThrowIfCancellationRequested();
                notificationRetryAfter = notificationClock.GetUtcNow().AddMinutes(1);
                logger.LogError(new EventId(2119, "ArchiveMetadataNotificationWriteFailed"),
                    "Archive metadata notification was not persisted; displaying recovered image {ImageId}. Failure {ExceptionType}; next demand may retry after {RetryAfter}",
                    notice.ImageId, error.GetType().Name, notificationRetryAfter);
                return;
            }
            notificationRetryAfter = default;
            logger.LogWarning(new EventId(2117, "ArchiveMetadataNotificationAccepted"),
                "Archive metadata notification accepted by pending connector or legacy duplicate suppression; not sent: image {ImageId}, expected pages {Expected}, actual pages {Actual}, expected bytes {Bytes}, actual bytes {ActualBytes}, copy {CopyId}",
                notice.ImageId, notice.DatabasePages, notice.ActualPages, notice.Bytes, notice.ActualBytes, notice.CopyId);
        }
        finally { notificationGate.Release(); }
    }

    /// <summary>Infrastructure-only immutable private-source path; caller owns the artifact read and fresh authority.</summary>
    internal Task<PageFrame> RenderPrivateAsync(PageRequest request, CancellationToken token)
    {
        PageProtocol.Validate(request);
        if (request.ProbeOnly || request.ExpectedBytes is null || request.ExpectedPages <= 0 || request.ExpectedFormat is null)
            throw new ArgumentException("Sealed private source facts are required.");
        return RenderWithFallbackAsync([request], 0, token);
    }

    private async Task<PageFrame> RenderWithFallbackAsync(PageRequest[] requests, int imageId, CancellationToken cancellationToken, SourceSnapshot? snapshot = null, CancellationToken supersession = default)
    {
        bool mayRetry = Volatile.Read(ref forceCpu) == 0 &&
            !string.Equals(Environment.GetEnvironmentVariable("DOCVIEW_RENDER_BACKEND"), "cpu", StringComparison.OrdinalIgnoreCase);
        try { return await ManagementOperationSpan.RunAsync(management, "PageDisplay", "WorkerRoundtrip", () => RenderCoreAsync(requests, imageId, cancellationToken, snapshot, supersession)).ConfigureAwait(false); }
        catch (PreviewTransportFailureException)
        {
            cancellationToken.ThrowIfCancellationRequested(); lifetime.Token.ThrowIfCancellationRequested(); supersession.ThrowIfCancellationRequested();
            if (!mayRetry) throw new PreviewException("Рабочий процесс просмотра завершился с ошибкой. Повторите открытие документа.");
            Interlocked.Exchange(ref forceCpu, 1);
            logger.LogWarning("Preview worker transport failed; retrying once on CPU");
            try { return await ManagementOperationSpan.RunAsync(management, "PageDisplay", "WorkerRoundtrip", () => RenderCoreAsync(requests, imageId, cancellationToken, snapshot, supersession)).ConfigureAwait(false); }
            catch (PreviewTransportFailureException) { throw new PreviewException("Не удалось отобразить страницу даже без аппаратного ускорения."); }
        }
    }

    /// <summary>Owns one finite attempt and its serialized worker; a transport failure fully tears it down before retry.</summary>
    private async Task<PageFrame> RenderCoreAsync(PageRequest[] requests, int imageId, CancellationToken cancellationToken, SourceSnapshot? snapshot = null, CancellationToken supersession = default)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var required = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token, deadline.Token);
        bool drainAllowed = snapshot is not null && requests.All(request => request.Purpose == PageRenderPurpose.Thumbnail || request.Region is not null);
        using var cancellation = new BackgroundReplyDrain(required.Token, supersession, drainAllowed);
        var requestToken = cancellation.RequestToken;
        bool acquired = false, validatedReply = false, transportTouched = false;
        string purpose = requests.FirstOrDefault()?.Region is not null ? "ROI" : requests.FirstOrDefault()?.Purpose.ToString() ?? "Unknown";
        var watch = Stopwatch.StartNew();
        double gateMs = 0;
        try
        {
            await gate.WaitAsync(requestToken).ConfigureAwait(false); acquired = true;
            gateMs = watch.Elapsed.TotalMilliseconds;
            required.Token.ThrowIfCancellationRequested(); supersession.ThrowIfCancellationRequested(); requestToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(disposed, this);
            if (Volatile.Read(ref forceCpu) != 0 && process is not null && !processUsesCpu) await StopAsync().ConfigureAwait(false);
            foreach (var originalRequest in requests)
            {
                var request = originalRequest;
                using var commandScope = logger.BeginScope(new Dictionary<string, object?> { ["CommandId"] = Guid.NewGuid().ToString("N") });
                using var sourceScope = logger.BeginScope(new Dictionary<string, object?> { ["CopyId"] = CopyIdentity(request.FilePath) });
                required.Token.ThrowIfCancellationRequested(); supersession.ThrowIfCancellationRequested(); requestToken.ThrowIfCancellationRequested();
                PageProtocol.Validate(request);
                long transportAt = Stopwatch.GetTimestamp();
                EnsureStarted();
                required.Token.ThrowIfCancellationRequested(); supersession.ThrowIfCancellationRequested(); requestToken.ThrowIfCancellationRequested();
                if (snapshot is not null) transportTouched = true; // Duplicated remote handles require teardown even before send.
                var transportRequest = snapshot is null ? request : request with
                {
                    Snapshot = snapshot.DuplicateInto(process!),
                    // An old worker must not be able to reopen the archive path before its missing acknowledgement is detected.
                    FilePath = "docview-memory://" + snapshot.Generation.ToString("N") + "/" + Path.GetFileName(request.FilePath)
                };
                double startAndDuplicateMs = Stopwatch.GetElapsedTime(transportAt).TotalMilliseconds;
                if (snapshot is not null && logger.IsEnabled(LogLevel.Trace))
                    logger.LogTrace("Decoder snapshot transferred: image {ImageId}, generation {SourceGeneration}, worker {WorkerId}", imageId, snapshot.Generation, process!.Id);
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(transportRequest);
                if (json.Length > PageProtocol.MaxHeaderBytes) throw new InvalidDataException("Oversized decoder request.");
                byte[] prefix = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
                var input = process!.StandardInput.BaseStream; var output = process.StandardOutput.BaseStream;
                transportTouched = true; // A canceled write may have transferred only part of the request.
                await input.WriteAsync(prefix, requestToken).ConfigureAwait(false); await input.WriteAsync(json, requestToken).ConfigureAwait(false);
                await input.FlushAsync(requestToken).ConfigureAwait(false);
                cancellation.RequestFlushed();
                var transportToken = cancellation.TransportToken;
                long sentAt = Stopwatch.GetTimestamp();
                logger.LogDebug(new EventId(2101, "PageRequestSent"), "Decoder request sent: image {ImageId}, page {PageIndex}", imageId, request.PageIndex);
                await output.ReadExactlyAsync(prefix, transportToken).ConfigureAwait(false);
                int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
                if (length is < 1 or > PageProtocol.MaxHeaderBytes) throw new InvalidDataException("Invalid decoder response.");
                json = new byte[length]; await output.ReadExactlyAsync(json, transportToken).ConfigureAwait(false);
                var reply = JsonSerializer.Deserialize<PageReply>(json) ?? throw new InvalidDataException("Missing decoder header.");
                double headerMs = Stopwatch.GetElapsedTime(sentAt).TotalMilliseconds;
                if (snapshot is not null && reply.SourceGeneration != snapshot.Generation)
                {
                    await StopAsync().ConfigureAwait(false);
                    throw new PreviewException("Рабочий процесс не поддерживает снимки исходника в памяти. Обновите комплект DocView и перезапустите приложение.");
                }
                PreviewAccelerationLogging.Write(logger, reply.Acceleration);
                if (reply.Error is not null) { TiffDiagnosticLogging.Write(logger, reply.TiffDiagnostics, true); TiffDiagnosticLogging.Failure(logger, reply.Failure); }
                if (reply.Error is not null)
                {
                    TiffDiagnosticLogging.BinaryIdentity(logger, executable);
                    if (reply.ByteCount != 0 || reply.StampView is not null || reply.SourceGeometry is not null || reply.PdfDiagnostics is not null || reply.HasMissingRasterBlocks) throw new InvalidDataException("Invalid error frame.");
                    reply.Failure?.Validate();
                    logger.LogWarning(new EventId(2111, "PageFailureBackend"), "Decoder refusal backend {Backend}, HRESULT {HResult}",
                        reply.Failure?.Backend ?? "Unknown", reply.Failure?.HResult);
                    string workerHash;
                    try { using var binary = File.OpenRead(executable); workerHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(binary)); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { workerHash = "Unavailable"; }
                    logger.LogWarning(new EventId(2110, "PageDecodeRefused"),
                        "Decoder refused: image {ImageId}, page {PageIndex}, worker {WorkerId}, binary {DiagnosticFingerprint}, error {Outcome}, stage {Stage}, reason {Reason}, feature {Feature}, expected {Expected}, actual {Actual}, mark {MarkOrdinal}, kind {MarkKind}, codepage {CodePage}, orientation {Orientation}, bits {BitsPerSample}, compression {Compression}, expected format {ExpectedFormat}, actual format {ActualFormat}, requested bytes {Bytes}, requested pages {Pages}",
                        imageId, request.PageIndex, process!.Id, workerHash, reply.Error,
                        reply.Failure?.Stage ?? "LegacyWorker", reply.Failure?.Reason ?? "ReasonNotProvided", reply.Failure?.Feature,
                        reply.Failure?.Expected, reply.Failure?.Actual, reply.Failure?.MarkOrdinal, reply.Failure?.MarkKind,
                        reply.Failure?.CodePage, reply.Failure?.Orientation, reply.Failure?.BitsPerSample, reply.Failure?.Compression,
                        reply.Failure?.ExpectedFormat, reply.Failure?.ActualFormat, request.ExpectedBytes, request.ExpectedPages);
                    // Also closes unconsumed transferred handles if a mismatched decoder assembly rejected the request.
                    if (snapshot is not null) await StopAsync().ConfigureAwait(false);
                    if (imageId == 0) throw new PrivatePageDecodeFailureException(reply.Error is "MissingFile" or "AccessDenied" or "UnsupportedContent" or
                        "Unsupported" or "PageRange" or "IntegrityViolation" ? reply.Error : "DecodeFailed");
                    if (imageId > 0 && reply.Error == "IntegrityViolation" &&
                        reply.Failure is { Stage: "SourceMetadata", Reason: "PageCountMismatch", Actual: > 0 and <= 32768 } mismatch &&
                        mismatch.Expected == request.ExpectedPages && request.ExpectedPages > 0)
                        throw new ArchivePageCountMismatch(request, checked((int)mismatch.Actual.Value));
                    if (snapshot is null && imageId > 0 && reply.Error == "IntegrityViolation" &&
                        reply.Failure is { Stage: "SourceMetadata", Reason: "ByteLengthMismatch", Actual: > 0 } size &&
                        size.Expected == request.ExpectedBytes && request.ExpectedBytes is > 0)
                        throw new ArchivePageCountMismatch(request, size.Actual.Value, size: true);
                    if (reply.Error == "MissingFile") continue;
                    if (request.Purpose == PageRenderPurpose.Thumbnail)
                        throw new ThumbnailRenderException(reply.Error, reply.Failure, "Не удалось загрузить миниатюры. Обновите документ и проверьте архивную копию.");
                    throw new PreviewException(reply.Error switch
                    {
                        "IntegrityViolation" => "Файл изображения не соответствует его данным в БД. Обновите документ и проверьте архивную копию.",
                        "UnsupportedContent" => "Изображение содержит аннотации TIFF или формы PDF, просмотр которых ещё не реализован. Используйте исходный DocView.",
                        "Unsupported" => "Формат или размер блока изображения пока не поддерживается.",
                        "PageRange" => "Страница больше недоступна. Откройте документ заново.",
                        "AccessDenied" => "Нет доступа к файлу изображения.",
                        _ => "Не удалось прочитать страницу: файл повреждён, защищён паролем или имеет неподдерживаемые данные."
                    });
                }
                if (reply.Failure is not null) throw new InvalidDataException("Successful page response contains failure metadata.");
                if (reply.Purpose != request.Purpose) throw new InvalidDataException("Decoder layer policy acknowledgement mismatch.");
                if (reply.Width is < 1 or > PageProtocol.MaxDimension || reply.Height is < 1 or > PageProtocol.MaxDimension ||
                    (long)reply.Width * reply.Height > PageProtocol.MaxPixels || reply.Width > request.MaxWidth || reply.Height > request.MaxHeight ||
                    reply.ByteCount != (long)reply.Width * reply.Height * 4 || reply.PageCount <= request.PageIndex ||
                    request.ExpectedPages > 0 && reply.PageCount != request.ExpectedPages)
                    throw new InvalidDataException("Unbounded decoder frame.");
                reply.StampView?.Validate();
                reply.SourceGeometry?.Validate();
                if (reply.HasMissingRasterBlocks && NativeSourceFormat.FromPath(request.FilePath) != "TIF") throw new InvalidDataException("Invalid raster recovery warning.");
                if (reply.SourceGeometry is { } geometry && (geometry.PageIndex != request.PageIndex || geometry.QuarterTurns != request.QuarterTurns ||
                    geometry.Space != (request.ExpectedFormat == "PDF" ? "PdfPoints" : "Pixels")))
                    throw new InvalidDataException("Source geometry does not match rendered page.");
                if (reply.StampView is { } stampView && (stampView.PageIndex != request.PageIndex || stampView.QuarterTurns != request.QuarterTurns))
                    throw new InvalidDataException("Stamp source geometry does not match rendered page.");
                long pixelsAt = Stopwatch.GetTimestamp();
                byte[] pixels = new byte[reply.ByteCount]; await output.ReadExactlyAsync(pixels, transportToken).ConfigureAwait(false);
                required.Token.ThrowIfCancellationRequested();
                logger.LogDebug("Decoder transport timing: image {ImageId}, page {PageIndex}, purpose {Purpose}, generation {SourceGeneration}, worker {WorkerId}, gate {GateMs} ms, start and duplicate {SourceDuplicateMs} ms, send {SendMs} ms, header {HeaderMs} ms, pixels {PixelsMs} ms, total {TotalMs} ms",
                    imageId, request.PageIndex, request.Region is null ? request.Purpose.ToString() : "ROI", snapshot?.Generation, process.Id,
                    gateMs, startAndDuplicateMs, Stopwatch.GetElapsedTime(transportAt, sentAt).TotalMilliseconds - startAndDuplicateMs,
                    headerMs, Stopwatch.GetElapsedTime(pixelsAt).TotalMilliseconds, watch.Elapsed.TotalMilliseconds);
                logger.LogInformation("Page decoded: image {ImageId}, page {PageIndex}, {Width}x{Height}, codec {CodecMs} ms, total {ElapsedMs} ms",
                    imageId, request.PageIndex, reply.Width, reply.Height, reply.DecodeMilliseconds, watch.ElapsedMilliseconds);
                TiffDiagnosticLogging.Write(logger, reply.TiffDiagnostics);
                TiffDiagnosticLogging.ReceivedFrame(logger, reply, pixels);
                if (reply.PdfDiagnostics is { } pdf)
                {
                    pdf.Validate();
                    LogPdfSourceTiming(imageId, request, snapshot?.Generation ?? Guid.Empty, pdf);
                    logger.LogDebug("PDF page pipeline image {ImageId}, page {PageIndex}, purpose {Purpose}, document opens {DocumentOpens}, document open {DocumentOpenMs} ms, page open {PageOpenMs} ms, raster {RasterMs} ms",
                        imageId, request.PageIndex, request.Purpose, pdf.DocumentOpens, pdf.DocumentOpenMilliseconds, pdf.PageOpenMilliseconds, pdf.RasterMilliseconds);
                }
                validatedReply = true;
                required.Token.ThrowIfCancellationRequested(); supersession.ThrowIfCancellationRequested(); requestToken.ThrowIfCancellationRequested();
                return new(reply.PageCount, reply.Width, reply.Height, pixels, reply.DecodeMilliseconds,
                    reply.SourceStamp is { IsValid: true } stamp ? new(CopyIdentity(request.FilePath), stamp) : null, reply.StampView)
                { SourceGeometry = reply.SourceGeometry, Purpose = reply.Purpose, PdfDiagnostics = reply.PdfDiagnostics, HasMissingRasterBlocks = reply.HasMissingRasterBlocks };
            }
            throw new PreviewException("Файл изображения отсутствует в доступных копиях архива.");
        }
        catch (OperationCanceledException error) when (requestToken.IsCancellationRequested || supersession.IsCancellationRequested || cancellation.DrainCanceled)
        {
            logger.LogDebug("Decoder request cancelled: image {ImageId}, generation {SourceGeneration}, purpose {Purpose}, gate acquired {GateAcquired}, gate {GateMs} ms, elapsed {ElapsedMs} ms",
                imageId, snapshot?.Generation, purpose, acquired, acquired ? gateMs : watch.Elapsed.TotalMilliseconds, watch.Elapsed.TotalMilliseconds);
            bool obsoleteOnly = drainAllowed && acquired && supersession.IsCancellationRequested && !required.IsCancellationRequested;
            bool keptBeforeDispatch = obsoleteOnly && !transportTouched;
            bool keptAfterDrain = obsoleteOnly && validatedReply && !cancellation.DrainCanceled;
            if (keptBeforeDispatch)
                logger.LogDebug("Obsolete background request canceled before dispatch: image {ImageId}, purpose {Purpose}, worker {WorkerId}", imageId, purpose, process?.Id);
            else if (keptAfterDrain)
                logger.LogDebug("Obsolete background reply drained: image {ImageId}, purpose {Purpose}, generation {SourceGeneration}, worker {WorkerId}, grace limit {GraceMs} ms, elapsed {ElapsedMs} ms",
                    imageId, purpose, snapshot?.Generation, process?.Id, BackgroundReplyDrain.MaximumGrace.TotalMilliseconds, watch.Elapsed.TotalMilliseconds);
            else if (acquired) await StopAfterFailureAsync(error).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested || lifetime.IsCancellationRequested) throw;
            if (supersession.IsCancellationRequested) throw new OperationCanceledException(supersession);
            if (!acquired) throw new PreviewException("Рабочий процесс просмотра занят. Повторите открытие страницы.");
            throw new PreviewTransportFailureException();
        }
        catch (PrivatePageDecodeFailureException) { throw; }
        catch (ArchivePageCountMismatch) { throw; }
        catch (ThumbnailRenderException) { throw; }
        catch (PreviewException) { throw; }
        catch (Exception error)
        {
            if (acquired) await StopAfterFailureAsync(error).ConfigureAwait(false);
            logger.LogError(error, "Decoder transport failed: {ExceptionType}", error.GetType().Name);
            if (error is IOException) throw new PreviewTransportFailureException();
            throw new PreviewException("Рабочий процесс просмотра завершился с ошибкой. Повторите открытие документа.");
        }
        finally { if (acquired) gate.Release(); }
    }

    /// <summary>Probes the same physical copy before a full-page cache hit; no page raster or whole-file hash is produced.</summary>
    /// <remarks>One bounded request uses the existing private worker under the same serialized gate/20-second
    /// deadline. Missing/changed/unknown evidence causes a miss. Invalid framing/access/timeout remains an
    /// observed failure; the method never silently lends stale pixels. Copy identity is an opaque path digest,
    /// not a filesystem path, authorization grant or cryptographic content checksum.</remarks>
    public async Task<bool> IsSourceCurrentAsync(DocumentImage image, PageFrame cached, CancellationToken cancellationToken)
    {
        if (image.ReadOrigin is DocView.Domain.SimulatorDocumentContext) return false;
        if (image.Format is "TIF" or "TIFF" or "PDF") return await IsSnapshotCurrentAsync(image, cached, cancellationToken).ConfigureAwait(false);
        if (cached.SourceEvidence is not { CopyId: var copy, Stamp: { IsValid: true } expected } || copy == Guid.Empty) return false;
        string? path = image.ArchiveRoots.Take(16).Select(root => ArchiveImagePath.Resolve(root, image.ImageId, image.Format))
            .FirstOrDefault(candidate => CopyIdentity(candidate) == copy);
        if (path is null) return false;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token, deadline.Token);
        bool acquired = false;
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); acquired = true; ObjectDisposedException.ThrowIf(disposed, this);
            var request = new PageRequest(path, 0, 1, 1, ExpectedBytes: expected.Bytes, ExpectedFormat: image.Format,
                ExpectedPages: cached.PageCount, ProbeOnly: true); PageProtocol.Validate(request); EnsureStarted();
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(request);
            if (json.Length > PageProtocol.MaxHeaderBytes) throw new InvalidDataException("Unbounded cache probe.");
            byte[] prefix = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
            var input = process!.StandardInput.BaseStream; var output = process.StandardOutput.BaseStream;
            await input.WriteAsync(prefix, linked.Token).ConfigureAwait(false); await input.WriteAsync(json, linked.Token).ConfigureAwait(false);
            await input.FlushAsync(linked.Token).ConfigureAwait(false); await output.ReadExactlyAsync(prefix, linked.Token).ConfigureAwait(false);
            int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > PageProtocol.MaxHeaderBytes) throw new InvalidDataException("Invalid cache probe reply.");
            json = new byte[length]; await output.ReadExactlyAsync(json, linked.Token).ConfigureAwait(false);
            var reply = JsonSerializer.Deserialize<PageReply>(json) ?? throw new InvalidDataException("Missing cache probe reply.");
            if (reply.PageCount != 0 || reply.Width != 0 || reply.Height != 0 || reply.ByteCount != 0 || reply.DecodeMilliseconds != 0 || reply.StampView is not null || reply.SourceGeometry is not null || reply.PdfDiagnostics is not null || reply.HasMissingRasterBlocks)
                throw new InvalidDataException("Cache probe returned an unexpected pixel frame.");
            if (reply.Error == "MissingFile") return false;
            if (reply.Error is not null) throw new PreviewException("Не удалось проверить исходный файл перед повторным просмотром. Обновите документ.");
            linked.Token.ThrowIfCancellationRequested();
            bool same = reply.SourceStamp is { IsValid: true } stamp && stamp == expected;
            logger.LogDebug("Full-page cache source validated: image {ImageId}, match {Matches}", image.ImageId, same); return same;
        }
        catch (OperationCanceledException error) when (linked.IsCancellationRequested)
        {
            if (acquired) await StopAfterFailureAsync(error).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested || lifetime.IsCancellationRequested) throw;
            throw new PreviewException("Проверка исходного файла превысила время ожидания.");
        }
        catch (PreviewException) { throw; }
        catch (Exception error)
        {
            if (acquired) await StopAfterFailureAsync(error).ConfigureAwait(false);
            logger.LogWarning("Full-page cache source probe failed with {ExceptionType}", error.GetType().Name);
            throw new PreviewException("Не удалось проверить кэш страницы. Повторите открытие документа.");
        }
        finally { if (acquired) gate.Release(); }
    }
    /// <summary>Stable opaque copy identity; no filenames are exposed in rendition evidence or logs.</summary>
    private static Guid CopyIdentity(string path)
    {
        string normalized = Path.GetFullPath(path); if (OperatingSystem.IsWindows()) normalized = normalized.ToUpperInvariant();
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized)); return new(hash.AsSpan(0, 16));
    }
    /// <summary>Creates the owned process and assigns resource/lifetime limits before any filename is sent.</summary>
    private void EnsureStarted()
    {
        if (terminationUnconfirmed) throw new IOException("Owned decoder exit remains unconfirmed.");
        if (process is not null && !process.HasExited) return;
        job?.Dispose(); process?.Dispose(); job = null; process = null;
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        processUsesCpu = Volatile.Read(ref forceCpu) != 0 ||
            string.Equals(Environment.GetEnvironmentVariable("DOCVIEW_RENDER_BACKEND"), "cpu", StringComparison.OrdinalIgnoreCase);
        if (processUsesCpu) start.Environment["DOCVIEW_RENDER_BACKEND"] = "cpu";
        start.ArgumentList.Add("--stdio");
        process = Process.Start(start) ?? throw new InvalidOperationException("Decoder did not start.");
        job = new DecoderJob(process);
        logger.LogDebug("Decoder worker started: {ProcessId}", process.Id);
    }

    /// <summary>Closes the job and observes child exit without masking the original request error; caller holds the request gate.</summary>
    /// <summary>Preserves the original request outcome; uncertain cleanup retains ownership and blocks restart.</summary>
    private async Task StopAfterFailureAsync(Exception original)
    {
        try { await StopAsync().ConfigureAwait(false); }
        catch (IOException cleanup)
        {
            original.Data["DecoderCleanupFailureType"] = cleanup.GetType().Name;
            original.Data["DecoderCleanupFailure"] = cleanup;
            try { logger.LogWarning(cleanup, "Decoder cleanup remains unconfirmed after {OriginalFailureType}: {CleanupFailureType}",
                original.GetType().Name, cleanup.GetType().Name); } catch { }
        }
    }
    private async Task StopAsync()
    {
        if (process is null) return;
        bool killOnClose = job is not null;
        job?.Dispose(); job = null;
        try { if (!killOnClose && !process.HasExited) process.Kill(entireProcessTree: true); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            try { logger.LogWarning("Decoder cleanup failed: {ExceptionType}", error.GetType().Name); } catch { }
            if (!process.HasExited) { terminationUnconfirmed = true; throw new IOException("Owned decoder exit remains unconfirmed.", error); }
        }
        if (!process.HasExited) { terminationUnconfirmed = true; throw new IOException("Owned decoder exit remains unconfirmed."); }
        var stopped = process;
        lock (sourceCleanupSync)
        {
            terminationUnconfirmed = false; ReleaseDeferredSources(stopped); process = null;
        }
        stopped.Dispose();
    }

    /// <summary>Cancels any request, observes its exit and closes the owned process; no worker survives window shutdown.</summary>
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel(); await gate.WaitAsync().ConfigureAwait(false);
        try { if (!disposed) { await StopAsync().ConfigureAwait(false); disposed = true; } }
        finally { gate.Release(); }
        await ReleaseSourceSnapshotsAsync().ConfigureAwait(false);
        if (mismatchOutbox is null && mismatchNotifications is IAsyncDisposable owned)
            await owned.DisposeAsync().ConfigureAwait(false);
    }
}
