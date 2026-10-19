using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Полная квитанция неизменной копии и метаданные формата, закрыто удерживаемые адаптером артефактов.</summary>
internal sealed record PreparedEditingSource(long Bytes, string Format, string Sha256, ImmutableArray<NativeEditingPage> Pages)
{
    internal string? ReleaseMark { get; init; }
}

/// <summary>Постоянная закрытая ошибка только для различения отсутствующей архивной копии и повреждённого либо неподдерживаемого содержимого.</summary>
internal sealed class SourcePreparationFailureException : Exception
{
    internal string Code { get; }
    internal NativeOutputRefusal? OutputRefusal { get; }
    internal SourcePreparationFailureException(string code, int? fileFailureHResult = null, NativeOutputRefusal? outputRefusal = null) : base("Source preparation failed.")
    { Code = code; OutputRefusal = outputRefusal; if (fileFailureHResult is { } observed) HResult = observed; }
}

/// <summary>Постоянная ограниченная ошибка просмотра без текста кодека и имени закрытого источника.</summary>
internal sealed class EditingPageRenderFailureException(string code) : Exception("Editing preview failed.")
{
    internal string Code { get; } = code;
}

/// <summary>Однократное владение процессом и стандартными потоками для подготовки источника и ограниченной очистки закрытого файла.</summary>
/// <remarks>Native/filesystem work stays inside a job-limited process. Every task is returned to its artifact
/// provider, no detached readers/retries. Stdout is bounded framed JSON; filenames travel only in private stdin.
/// Cancellation/deadline closes the owned job, kills only this process tree and observes its exit within five seconds.</remarks>
internal sealed partial class EditingWorkerTransport(string executable, ILogger logger)
{
    private readonly ProcessPageRenderer previewSession = new(executable, new PreviewSessionLogger(logger));
    /// <summary>Дожидается сеанса отрисовки поставщика; рабочие процессы подготовки и вывода сохраняют однократную границу.</summary>
    internal ValueTask DisposeRenderSessionAsync() => previewSession.DisposeAsync();
    private async Task<PageFrame> RenderOriginalSessionAsync(PageRequest request, CancellationToken token)
    {
        try { return await previewSession.RenderPrivateAsync(request, token).ConfigureAwait(false); }
        catch (PrivatePageDecodeFailureException error) { throw new EditingPageRenderFailureException(error.Code); }
        catch (DocView.Application.PreviewException) { throw new EditingPageRenderFailureException("DecodeFailed"); }
    }
    private sealed class PreviewSessionLogger(ILogger inner) : ILogger<ProcessPageRenderer>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);
        public bool IsEnabled(LogLevel level) => inner.IsEnabled(level);
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format)
            => inner.Log(level, id, state, error, format);
    }
    // A transport fault disables optional GPU initialization for subsequent workers owned here.
    private int forceCpu;
    /// <summary>Отрисовывает закрытую обрезку источника через наблюдаемый рабочий процесс; вызывающая сторона сохраняет регистрацию чтения артефакта.</summary>
    internal Task<PageFrame> RenderAsync(PageRequest request, CancellationToken token)
    {
        PageProtocol.Validate(request);
        // Базовые миниатюры используют тот же ограниченный постоянный декодер, что и страницы просмотра. Запуск
        // нового процесса кодека для каждого малого кадра определял основную задержку прокрутки редактора.
        if (request.Purpose == PageRenderPurpose.Thumbnail)
            return RenderOriginalSessionAsync(request, token);
        string mode = request.Color is NativePixelColor.Grayscale or NativePixelColor.BlackWhite ? "--render-color-v2-stdio" : "--render-once-stdio";
        return RunPreviewWithFallbackAsync(() => RunAsync<PageFrame>(mode, request, (output, ct) => ReadRenderedFrameAsync(request, output, ct), TimeSpan.FromSeconds(30), token), token);
    }

    /// <summary>Разделяет строгую ограниченную проверку пикселей и ошибок между исходным просмотром и явным протоколом аннотаций.</summary>
    private async Task<PageFrame> ReadRenderedFrameAsync(PageRequest request, Stream output, CancellationToken ct)
    {
        var reply = await ReadAsync<PageReply>(output, PageProtocol.MaxHeaderBytes, ct).ConfigureAwait(false);
        PreviewAccelerationLogging.Write(logger, reply.Acceleration);
        TiffDiagnosticLogging.Write(logger, reply.TiffDiagnostics, reply.Error is not null);
        TiffDiagnosticLogging.Failure(logger, reply.Failure);
        if (reply.Error is not null)
        {
            TiffDiagnosticLogging.BinaryIdentity(logger, executable);
            if (reply.ByteCount != 0 || reply.Width != 0 || reply.Height != 0 || reply.PageCount != 0 || reply.DecodeMilliseconds != 0 || reply.StampView is not null || reply.SourceGeometry is not null || reply.PdfDiagnostics is not null || reply.HasMissingRasterBlocks ||
                reply.Error is not ("MissingFile" or "AccessDenied" or "UnsupportedContent" or "Unsupported" or "PageRange" or "IntegrityViolation" or "DecodeFailed"))
                throw new InvalidDataException("Malformed editing preview failure.");
            throw new EditingPageRenderFailureException(reply.Error);
        }
        if (reply.Width is < 1 or > PageProtocol.MaxDimension || reply.Height is < 1 or > PageProtocol.MaxDimension ||
            reply.Width > request.MaxWidth || reply.Height > request.MaxHeight || (long)reply.Width * reply.Height > PageProtocol.MaxPixels ||
            reply.ByteCount != (long)reply.Width * reply.Height * 4 || reply.PageCount <= request.PageIndex ||
            reply.PageCount != request.ExpectedPages || reply.DecodeMilliseconds < 0)
            throw new InvalidDataException("Unbounded/inconsistent editing preview.");
        if (reply.Purpose != request.Purpose) throw new InvalidDataException("Editing decoder layer policy acknowledgement mismatch.");
        reply.StampView?.Validate();
        if (reply.StampView is { } stampView && (stampView.PageIndex != request.PageIndex || stampView.QuarterTurns != request.QuarterTurns))
            throw new InvalidDataException("Stamp source geometry does not match rendered page.");
        byte[] pixels = new byte[reply.ByteCount]; await output.ReadExactlyAsync(pixels, ct).ConfigureAwait(false);
        reply.SourceGeometry?.Validate();
        if (reply.HasMissingRasterBlocks && NativeSourceFormat.FromPath(request.FilePath) != "TIF") throw new InvalidDataException("Invalid raster recovery warning.");
        reply.PdfDiagnostics?.Validate();
        if (reply.PdfDiagnostics is { } pdf)
            logger.LogDebug("Editing PDF codec phases: opens {PdfDocumentOpens}, document {PdfDocumentOpenMs} ms, page {PdfPageOpenMs} ms, raster {PdfRasterMs} ms, page {PageIndex}, purpose {RenderPurpose}",
                pdf.DocumentOpens, pdf.DocumentOpenMilliseconds, pdf.PageOpenMilliseconds, pdf.RasterMilliseconds, request.PageIndex, request.Purpose);
        if (reply.SourceGeometry is { } geometry && (geometry.PageIndex != request.PageIndex || geometry.QuarterTurns != request.QuarterTurns))
            throw new InvalidDataException("Mismatched source render geometry.");
        return new(reply.PageCount, reply.Width, reply.Height, pixels, reply.DecodeMilliseconds, StampView: reply.StampView)
        { SourceGeometry = reply.SourceGeometry, Purpose = reply.Purpose, PdfDiagnostics = reply.PdfDiagnostics, HasMissingRasterBlocks = reply.HasMissingRasterBlocks };
    }

    /// <summary>Потоково передаёт зафиксированное намерение просмотра и создания; старый рабочий процесс отклоняет отдельный режим, а не скрыто игнорирует изменения.</summary>
    internal Task<PageFrame> RenderAnnotationsAsync(AnnotationRenderPlan plan, CancellationToken token)
    {
        var begin = AnnotationRenderProtocol.Validate(plan);
        // Неизменённый All в точности соответствует существующему пути PageDecoder, включая исходные аннотации и цвет.
        // Повторно используем его собственный последовательный обработчик. Изменённые и отобранные слои сохраняют строгий потоковый одноразовый протокол.
        if (!begin.HasModifiedLayers && begin.Mode == "All")
        {
            try { logger.LogDebug("Editing preview uses {Mode}", "ProviderOwnedOriginalSession"); } catch { }
            return RenderOriginalSessionAsync(plan.Request, token);
        }
        return RunPreviewWithFallbackAsync(() => RunAsync("--render-annotations-v1-stdio", async (input, ct) =>
        {
            await WriteRequestAsync(input, new AnnotationRenderInput("Begin", Begin: begin), AnnotationRenderProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
            for (int index = 0; index < begin.GroupCount; index++)
                await WriteRequestAsync(input, new AnnotationRenderInput("Group", index, Group: plan.Groups[index]), AnnotationRenderProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
            for (int index = 0; index < begin.RemovedCount; index++)
                await WriteRequestAsync(input, new AnnotationRenderInput("Remove", index, Removed: plan.Removed[index]), AnnotationRenderProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
            for (int index = 0; index < begin.EditCount; index++)
                await WriteRequestAsync(input, new AnnotationRenderInput("Edit", index, Edit: plan.Edits[index]), AnnotationRenderProtocol.MaximumEditBytes, ct).ConfigureAwait(false);
            await WriteRequestAsync(input, new AnnotationRenderInput("Finish"), AnnotationRenderProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
        }, (output, ct) => ReadRenderedFrameAsync(plan.Request, output, ct), TimeSpan.FromSeconds(30), token), token);
    }

    /// <summary>Однократно повторяет только воспроизводимый просмотр чтением после полного завершения рабочего процесса, без GPU.</summary>
    /// <remarks>Both attempts retain the caller's source lease and cancellation; each has its own 30-second
    /// process deadline. Structured content errors and caller cancellation are not transport failures. Native
    /// output/preparation/mutations never call this wrapper and therefore cannot be duplicated.</remarks>
    private async Task<PageFrame> RunPreviewWithFallbackAsync(Func<Task<PageFrame>> render, CancellationToken token)
    {
        bool mayRetry = Volatile.Read(ref forceCpu) == 0 &&
            !string.Equals(Environment.GetEnvironmentVariable("DOCVIEW_RENDER_BACKEND"), "cpu", StringComparison.OrdinalIgnoreCase);
        try { return await render().ConfigureAwait(false); }
        catch (Exception error) when (mayRetry && !token.IsCancellationRequested && error is IOException or TimeoutException)
        {
            Interlocked.Exchange(ref forceCpu, 1); token.ThrowIfCancellationRequested();
            logger.LogWarning("Preview worker transport failed; retrying once on CPU: {ExceptionType}", error.GetType().Name);
            return await render().ConfigureAwait(false);
        }
    }
    /// <summary>Получает ограниченные наборы метаданных и принимает копию только после полной квитанции и фактического нулевого выхода рабочего процесса.</summary>
    internal Task<PreparedEditingSource> PrepareAsync(SourcePreparationRequest request, CancellationToken token)
    {
        SourcePreparationProtocol.Validate(request);
        return RunAsync("--prepare-stdio", request, ReadPreparationAsync, TimeSpan.FromMinutes(2), token);
    }

    /// <summary>Удаляет только собственный закрытый файл по GUID; ошибка не удаляет запись владения поставщика.</summary>
    internal Task<bool> CleanupAsync(PrivateArtifactCleanupRequest request)
    {
        _ = PrivateArtifactCleanupProtocol.Resolve(request);
        return RunAsync("--delete-private-stdio", request, async (output, token) =>
        {
            var reply = await ReadAsync<PrivateArtifactCleanupReply>(output, SourcePreparationProtocol.MaximumRequestBytes, token).ConfigureAwait(false);
            if (reply.Version != 1 || reply.ArtifactId != request.ArtifactId || !WorkerFileFailure.IsValid(reply.FileFailureHResult) ||
                reply.Error is not (null or "CleanupFailed") || reply.Removed == (reply.Error is not null) || reply.Removed && reply.FileFailureHResult is not null)
                throw new InvalidDataException("Private cleanup was not confirmed.");
            if (reply.Error is not null)
            {
                var error = new IOException("Private cleanup was not confirmed.", reply.FileFailureHResult ?? unchecked((int)0x80131620));
                try
                {
                    logger.LogError(new EventId(2427, "OwnedArtifactCleanupFailure"), error,
                    "Owned artifact {ItemId} failed at {Step}", request.ArtifactId, "DeleteOwnedArtifact");
                }
                catch { }
                throw error;
            }
            return true;
        }, TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    /// <summary>Владеет процессом и заданием одного запроса, включая неудачный запуск, ошибку каналов и проверку конечного выхода.</summary>
    private Task<T> RunAsync<T>(string mode, object request, Func<Stream, CancellationToken, Task<T>> read,
        TimeSpan timeout, CancellationToken token) => RunAsync(mode, (input, ct) =>
            WriteRequestAsync(input, request, SourcePreparationProtocol.MaximumRequestBytes, ct), read, timeout, token);

    /// <summary>Владеет ограниченными асинхронными отправителем и получателем ответа; конец потока и фактический нулевой выход подтверждают результат.</summary>
    private async Task<T> RunAsync<T>(string mode, Func<Stream, CancellationToken, Task> write, Func<Stream, CancellationToken, Task<T>> read,
        TimeSpan timeout, CancellationToken token, Action<Process>? onStarted = null)
    {
        using var limit = new CancellationTokenSource(timeout); using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var process = new Process
        {
            StartInfo = new(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            }
        };
        process.StartInfo.ArgumentList.Add(mode); DecoderJob? job = null; bool started = false;
        if (Volatile.Read(ref forceCpu) != 0) process.StartInfo.Environment["DOCVIEW_RENDER_BACKEND"] = "cpu";
        try
        {
            linked.Token.ThrowIfCancellationRequested(); started = process.Start();
            if (!started) throw new InvalidOperationException("Editing worker did not start.");
            job = new(process);
            onStarted?.Invoke(process);
            await write(process.StandardInput.BaseStream, linked.Token).ConfigureAwait(false);
            await process.StandardInput.BaseStream.FlushAsync(linked.Token).ConfigureAwait(false);
            process.StandardInput.Close();
            var result = await read(process.StandardOutput.BaseStream, linked.Token).ConfigureAwait(false);
            byte[] trailing = new byte[1];
            if (await process.StandardOutput.BaseStream.ReadAsync(trailing, linked.Token).ConfigureAwait(false) != 0)
                throw new InvalidDataException("Unexpected trailing editing response.");
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new InvalidDataException("Editing worker exited without a confirmed result.");
            outcome = "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new TimeoutException("Editing worker deadline exceeded."); }
        catch (SourcePreparationFailureException error) { outcome = error.Code; throw; }
        catch (EditingPageRenderFailureException error) { outcome = error.Code; throw; }
        catch (AnnotationInspectionFailureException error) { outcome = error.Code; throw; }
        finally
        {
            job?.Dispose();
            if (started)
            {
                try
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
                { logger.LogWarning("Editing worker termination failed with {ExceptionType}", error.GetType().Name); }
            }
            // Наблюдение заимствует удерживаемый дескриптор неуправляемого процесса; не меняет подтверждение и ошибку запроса.
            try
            {
                if (started && logger.IsEnabled(LogLevel.Debug))
                {
                    var metrics = WindowsEditingWorkerMetrics.ReadExited(process);
                    RuntimeDiagnosticEvents.EditingWorkerResources(logger, mode, metrics is not null,
                        metrics?.PeakWorkingSetBytes ?? 0, metrics?.PeakCommittedBytes ?? 0, metrics?.CpuMs ?? 0);
                }
                logger.LogInformation("Editing worker {Mode} ended {Outcome} in {ElapsedMs} ms", mode, outcome, watch.ElapsedMilliseconds);
            }
            catch { /* Приёмники диагностики не должны подменять результат неуправляемого кода или его исходное исключение. */ }
        }
    }

    /// <summary>Записывает закрытый ограниченный пакет JSON; содержимое объектов и пути не попадают в диагностику.</summary>
    private static Task WriteRequestAsync(Stream input, object request, int maximum, CancellationToken token)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(request);
        return WriteRequestBytesAsync(input, json, maximum, token);
    }

    /// <summary>Формирует пакет ограниченного буфера вызывающей стороны; завершение наблюдается до повторного использования и освобождения байтов.</summary>
    private static async Task WriteRequestBytesAsync(Stream input, byte[] json, int maximum, CancellationToken token)
    {
        if (json.Length is < 1 || json.Length > maximum) throw new InvalidDataException("Oversized editing request.");
        byte[] prefix = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
        await input.WriteAsync(prefix, token).ConfigureAwait(false); await input.WriteAsync(json, token).ConfigureAwait(false);
    }

    /// <summary>Проверяет последовательные ограниченные метаданные страниц и отклоняет частичные, чрезмерные и противоречивые квитанции до передачи владения.</summary>
    private async Task<PreparedEditingSource> ReadPreparationAsync(Stream output, CancellationToken token)
    {
        var pages = ImmutableArray.CreateBuilder<NativeEditingPage>(); int count = 0; long bytes = 0; string? format = null;
        for (int message = 0; message <= (SourcePreparationProtocol.MaximumPages + SourcePreparationProtocol.BatchPages - 1) /
            SourcePreparationProtocol.BatchPages; message++)
        {
            var reply = await ReadAsync<SourcePreparationReply>(output, SourcePreparationProtocol.MaximumReplyBytes, token).ConfigureAwait(false);
            if (reply.Version != 1 || reply.Pages is null || !WorkerFileFailure.IsValid(reply.FileFailureHResult) ||
                reply.Kind != "Error" && reply.FileFailureHResult is not null ||
                reply.OutputRefusal is { } reason && (!Enum.IsDefined(reason) || reply.Kind != "Error" || reply.Error != "Unsupported"))
                throw new InvalidDataException("Invalid editing protocol version/array.");
            if (reply.Kind == "Error")
            {
                if (reply.PageCount != 0 || reply.Bytes != 0 || reply.Format != "" || reply.Pages.Length != 0 || reply.Sha256 is not null || reply.ReleaseMark is not null ||
                    reply.Error is not ("MissingFile" or "AccessDenied" or "IntegrityViolation" or "Unsupported" or "PreparationFailed"))
                    throw new InvalidDataException("Malformed preparation error.");
                throw new SourcePreparationFailureException(reply.Error, reply.FileFailureHResult, reply.OutputRefusal);
            }
            if (reply.PageCount is < 1 or > SourcePreparationProtocol.MaximumPages || reply.Bytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes ||
                !NativeSourceFormat.IsSupported(reply.Format) || NativeSourceFormat.IsRaster(reply.Format) && reply.PageCount != 1 || reply.Error is not null)
                throw new InvalidDataException("Unbounded preparation metadata.");
            if (count == 0) { count = reply.PageCount; bytes = reply.Bytes; format = reply.Format; pages.Capacity = count; }
            if (reply.PageCount != count || reply.Bytes != bytes || reply.Format != format) throw new InvalidDataException("Preparation metadata changed between batches.");
            if (reply.Kind == "Ready")
            {
                TiffDiagnosticLogging.Write(logger, reply.TiffDiagnostics);
                if (reply.Pages.Length != 0 || pages.Count != count || reply.Sha256 is null || reply.Sha256.Length != 64 ||
                    reply.Sha256.Any(value => !char.IsAsciiHexDigit(value))) throw new InvalidDataException("Incomplete preparation receipt.");
                if (reply.ReleaseMark is { } mark && (mark.Length > 64 || !mark.StartsWith("00714D50-", StringComparison.Ordinal) ||
                    mark.Any(c => c is < ' ' or > '~'))) throw new InvalidDataException("Invalid native mark receipt.");
                return new(bytes, format!, reply.Sha256, pages.ToImmutable()) { ReleaseMark = reply.ReleaseMark };
            }
            if (reply.Kind != "Pages" || reply.Sha256 is not null || reply.ReleaseMark is not null || reply.Pages.Length is < 1 or > SourcePreparationProtocol.BatchPages ||
                reply.Pages.Length != Math.Min(SourcePreparationProtocol.BatchPages, count - pages.Count))
                throw new InvalidDataException("Invalid preparation batch size/order.");
            foreach (var page in reply.Pages)
            {
                if (page is null || page.SourcePageIndex != pages.Count) throw new InvalidDataException("Invalid native page identity/order.");
                ValidatePage(page, format!); pages.Add(page);
            }
        }
        throw new InvalidDataException("Too many preparation replies.");
    }

    /// <summary>Отклоняет невозможную исходную и нормализованную геометрию; сведения формата остаются закрытыми у технического адаптера записи.</summary>
    private static void ValidatePage(NativeEditingPage page, string format)
    {
        if (NativeSourceFormat.IsRaster(format))
        {
            if (page.Raster is null) throw new InvalidDataException("Missing native raster facts.");
            page.Raster.Validate(page); return;
        }
        if (page.Raster is not null) throw new InvalidDataException("Unexpected native raster facts.");
        if (!double.IsFinite(page.Width) || !double.IsFinite(page.Height) || page.Width <= 0 || page.Height <= 0 ||
            page.DpiX is { } x && (!double.IsFinite(x) || x <= 0) || page.DpiY is { } y && (!double.IsFinite(y) || y <= 0))
            throw new InvalidDataException("Invalid normalized native geometry.");
        if (format == "TIF")
        {
            var tiff = page.Tiff;
            if (tiff is null || page.Pdf is not null || tiff.RawWidth is < 1 or > 200000 || tiff.RawHeight is < 1 or > 200000 ||
                tiff.Orientation is < 1 or > 8 || tiff.Unit is < 1 or > 3 ||
                page.Width != (tiff.Orientation >= 5 ? tiff.RawHeight : tiff.RawWidth) ||
                page.Height != (tiff.Orientation >= 5 ? tiff.RawWidth : tiff.RawHeight) ||
                tiff.XResolution is { } rawX && (!double.IsFinite(rawX) || rawX <= 0) ||
                tiff.YResolution is { } rawY && (!double.IsFinite(rawY) || rawY <= 0)) throw new InvalidDataException("Invalid native TIFF facts.");
            double? dpiX = tiff.Unit == 1 ? null : tiff.Unit == 3 ? tiff.XResolution * 2.54 : tiff.XResolution;
            double? dpiY = tiff.Unit == 1 ? null : tiff.Unit == 3 ? tiff.YResolution * 2.54 : tiff.YResolution;
            if (page.DpiX != (tiff.Orientation >= 5 ? dpiY : dpiX) || page.DpiY != (tiff.Orientation >= 5 ? dpiX : dpiY))
                throw new InvalidDataException("Inconsistent normalized TIFF density.");
        }
        else if (page.Tiff is not null || page.Pdf is null || page.Pdf.QuarterTurns is < 0 or > 3 || page.DpiX != 72 || page.DpiY != 72 ||
            !ValidBox(page.Pdf.EffectiveBox) || page.Pdf.MediaBox is { } media && !ValidBox(media, requirePositive: false) ||
            page.Pdf.CropBox is { } crop && !ValidBox(crop, requirePositive: false)) throw new InvalidDataException("Invalid native PDF facts.");
    }
    /// <summary>Проверяет исходные области от левого нижнего угла без смешения с координатами обрезки от левого верхнего.</summary>
    private static bool ValidBox(NativePdfBox box, bool requirePositive = true) => box is not null && double.IsFinite(box.Left) && double.IsFinite(box.Bottom) &&
        double.IsFinite(box.Right) && double.IsFinite(box.Top) && (!requirePositive || box.Right > box.Left && box.Top > box.Bottom);

    /// <summary>Читает ограниченный пакет JSON; неверная длина и конец потока не приводят к выделению буфера размером с источник.</summary>
    private static async Task<T> ReadAsync<T>(Stream input, int maximumBytes, CancellationToken token)
    {
        byte[] prefix = new byte[4]; await input.ReadExactlyAsync(prefix, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length < 1 || length > maximumBytes) throw new InvalidDataException("Unbounded editing reply.");
        byte[] json = new byte[length]; await input.ReadExactlyAsync(json, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(json) ?? throw new InvalidDataException("Missing editing reply.");
    }
}
