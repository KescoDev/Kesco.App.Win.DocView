using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Реальный изолированный обработчик XPS и очереди печати одного настроенного оператора и очереди без автоматической второй отправки.</summary>
/// <remarks>Activation requires B's published no-retry DIV and a native Print producer. A simulator/local-download
/// preparation cannot implement the raster contract accidentally. Job lookup is by original intent title; disappearance
/// from the queue is Unknown, not proof of printing or permission to send again.</remarks>
public sealed class IsolatedWindowsPrintAdapter(NativePrintProcess process, int actorId, string printer,
    bool nativeSubmissionEnabled = false, UdcPrintCapture? udc = null) : IPrintAdapter, IPrinterCatalog, IAsyncDisposable
{
    private readonly ConcurrentDictionary<int, Guid> observed = new();
    private readonly SemaphoreSlim preparationGate = new(1, 1);
    private RasterFiles? retainedFiles;
    private bool closed;

    /// <summary>Проверяет настроенный реальный профиль UDC без изменения общих настроек принтера, профиля и обратного вызова.</summary>
    public async ValueTask<UdcProfileSnapshot> ReadUdcProfileAsync(CancellationToken token)
    {
        var result = await process.ExecuteAsync(new("udc-profile", printer), token).ConfigureAwait(false);
        return result.Issue == DeliveryIssue.None && result.UdcProfile?.IsValid() == true ? result.UdcProfile :
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
    }

    /// <inheritdoc />
    public async ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token)
    {
        var result = await process.ExecuteAsync(new("list"), token).ConfigureAwait(false);
        if (result.Issue != DeliveryIssue.None || result.Printers is null || result.Printers.Length > 128 ||
            result.Printers.Any(x => x is not { Length: > 0 and <= 512 })) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return result.Printers.Where(x => x == printer).ToImmutableArray();
    }

    /// <inheritdoc />
    public async ValueTask<PrintSurface> ReadSurfaceAsync(string selectedPrinter, PrintOrientation orientation, CancellationToken token)
    {
        if (selectedPrinter != printer || orientation is not (PrintOrientation.Portrait or PrintOrientation.Landscape))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var result = await process.ExecuteAsync(new("surface", printer, Orientation: orientation), token).ConfigureAwait(false);
        if (result.Issue != DeliveryIssue.None || result.Surface?.IsValid() != true)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return result.Surface;
    }

    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token)
    {
        var request = preparation.Request;
        if (!nativeSubmissionEnabled || preparation is not IPreparedRasterPrint raster)
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
        if (!request.IsValid() || request.ActorId != actorId || request.Printer != printer
            || (udc is null ? request.Form is not null : !udc.Matches(request)))
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
        if (!await preparationGate.WaitAsync(0, token).ConfigureAwait(false))
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Busy);
        try
        {
            if (closed) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
            if (retainedFiles is not null) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.CleanupFailed);
            DeliveryReceipt receipt;
            try { receipt = await SubmitCoreAsync().ConfigureAwait(false); }
            // SubmitCore содержит весь участок отправки с неопределённым исходом. Эти ошибки предшествуют команде отправки.
            catch (DeliveryRefusalException refusal)
            { receipt = new(request.IntentId, DeliveryState.NotStarted, refusal.Issue); }
            catch (OperationCanceledException)
            { receipt = new(request.IntentId, DeliveryState.NotStarted, token.IsCancellationRequested ? DeliveryIssue.Cancelled : DeliveryIssue.TimedOut); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { receipt = new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable); }
            return await ReleaseFilesAsync().ConfigureAwait(false) ? receipt : receipt with { Issue = DeliveryIssue.CleanupFailed };
        }
        finally { preparationGate.Release(); }

        async ValueTask<DeliveryReceipt> SubmitCoreAsync()
        {
            if (udc is not null && !UdcCallbackInspector.MatchesLegacyProfile(await ReadUdcProfileAsync(token).ConfigureAwait(false), udc.CallbackExecutable))
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            var surface = await ReadSurfaceAsync(printer, request.Orientation == PrintOrientation.Auto ? PrintOrientation.Portrait : request.Orientation, token).ConfigureAwait(false);
            var landscape = request.Orientation == PrintOrientation.Auto ? await ReadSurfaceAsync(printer, PrintOrientation.Landscape, token).ConfigureAwait(false) : null;
            var files = await CaptureAsync(raster, surface, landscape, token).ConfigureAwait(false);
            var command = Command("submit", request, surface, files.Directory, raster.OrderedPageIds.Length) with
            { LandscapeSurface = landscape, UdcJobName = UdcTitle() };
            try
            {
                var result = await process.ExecuteAsync(command, token).ConfigureAwait(false);
                if (result.Issue == DeliveryIssue.SourceChanged) return new(request.IntentId, DeliveryState.NotStarted, result.Issue);
                if (result.Issue == DeliveryIssue.None && result.Observed && result.JobId > 0)
                {
                    Remember(result.JobId, request.IntentId);
                    return new(request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, result.JobId.ToString(CultureInfo.InvariantCulture));
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException) { }
            return new(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        }
    }

    /// <summary>Подготавливает фактический XPS без печати по тому же пути растра и компоновки, что Submit, для проверок точности и экспортируемого просмотра.</summary>
    /// <remarks>Does not itself grant Print authority; caller must pass a live native Print preparation and captured printer surface.</remarks>
    public async ValueTask PrepareXpsAsync(IPreparedRasterPrint preparation, PrintSurface surface, Stream destination, CancellationToken token,
        PrintSurface? landscapeSurface = null)
    {
        if (preparation.Request.ActorId != actorId || preparation.Request.Printer != printer || !surface.IsValid() || !destination.CanWrite)
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (!await preparationGate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try
        {
            if (closed || retainedFiles is not null) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            var files = await CaptureAsync(preparation, surface, landscapeSurface, token).ConfigureAwait(false);
            var result = await process.ExecuteAsync(Command("render", preparation.Request, surface, files.Directory,
                preparation.OrderedPageIds.Length) with
            { LandscapeSurface = landscapeSurface }, token).ConfigureAwait(false);
            if (result.Issue != DeliveryIssue.None)
            {
                var refusal = new DeliveryRefusalException(result.Issue);
                refusal.Data["NativePrintStage"] = result.FailureStage;
                refusal.Data["NativePrintHResult"] = result.FailureHResult;
                throw refusal;
            }
            await using var input = new FileStream(Path.Combine(files.Directory, "output.xps"), FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (input.Length > 512L * 1024 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            await input.CopyToAsync(destination, token).ConfigureAwait(false);
        }
        finally
        {
            try { if (!await ReleaseFilesAsync().ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); }
            finally { preparationGate.Release(); }
        }
    }

    /// <summary>Повторяет только освобождение временных файлов адаптера. Подтверждённое задание повторно не отправляется.</summary>
    public async ValueTask<bool> RetryCleanupAsync(CancellationToken token)
    {
        await preparationGate.WaitAsync(token).ConfigureAwait(false);
        try { return await ReleaseFilesAsync().ConfigureAwait(false); }
        finally { preparationGate.Release(); }
    }

    private async ValueTask<bool> ReleaseFilesAsync()
    {
        if (retainedFiles is null) return true;
        try { await retainedFiles.DisposeAsync().ConfigureAwait(false); retainedFiles = null; return true; }
        catch { return false; }
    }

    /// <summary>Сборка зависимостей сначала завершает координатор доставки, затем ожидает очистку промежуточного хранения. Ошибку можно явно повторить.</summary>
    public async ValueTask DisposeAsync()
    {
        await preparationGate.WaitAsync().ConfigureAwait(false);
        try { closed = true; if (!await ReleaseFilesAsync().ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); }
        finally { preparationGate.Release(); }
    }

    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actor, CancellationToken token)
    {
        if (actor != actorId || intentId == Guid.Empty || udc is not null && udc.IntentId != intentId) return new(intentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
        var result = await process.ExecuteAsync(new("status", printer, intentId, actor, UdcJobName: UdcTitle()), token).ConfigureAwait(false);
        if (result.Issue == DeliveryIssue.None && result.Observed && result.JobId > 0)
        {
            Remember(result.JobId, intentId);
            return new(intentId, DeliveryState.Accepted, DeliveryIssue.None, result.JobId.ToString(CultureInfo.InvariantCulture));
        }
        return new(intentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
    }

    /// <inheritdoc />
    public async ValueTask<bool> CancelAsync(string jobId, CancellationToken token)
    {
        if (!int.TryParse(jobId, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || !observed.TryGetValue(id, out var intent)) return false;
        var result = await process.ExecuteAsync(new("cancel", printer, intent, actorId, JobId: id, UdcJobName: UdcTitle()), token).ConfigureAwait(false);
        return result.Issue == DeliveryIssue.None && result.JobId == id && result.CancelRequested;
    }

    private string? UdcTitle() => udc is null ? null : Path.GetFileNameWithoutExtension(UdcPendingJob.CreateFileName(udc.IntentId, udc.DocumentId, udc.PrintedFormId));

    private void Remember(int job, Guid intent)
    {
        // Здесь ограничено только удобство отмены; устойчивая сверка всегда использует зафиксированный заголовок намерения.
        if (observed.Count < 256 || observed.ContainsKey(job)) observed[job] = intent;
    }
    private static NativePrintCommand Command(string operation, PrintRequest request, PrintSurface surface, string directory, int pages) =>
        new(operation, request.Printer, request.IntentId, request.ActorId, request.Orientation, request.Copies, request.Scale,
            request.Margins, surface, directory, pages);

    private async ValueTask<RasterFiles> CaptureAsync(IPreparedRasterPrint preparation, PrintSurface surface, PrintSurface? landscape, CancellationToken token)
    {
        if (!preparation.Request.IsValid() || preparation.OrderedPageIds.IsDefaultOrEmpty || preparation.OrderedPageIds.Length > 10000 ||
            preparation.OrderedPageIds.Any(x => x == Guid.Empty) || preparation.OrderedPageIds.Distinct().Count() != preparation.OrderedPageIds.Length)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (preparation.Request.Orientation == PrintOrientation.Auto && landscape?.IsValid() != true)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var selected = preparation.Request.Selection.Items.Where(x => x.IsSelected).SelectMany(item =>
            (item.Editing?.Pages ?? []).Where(page => page.IsIncluded && (item.PageChoice == OutputPageChoice.All ||
                item.PageChoice == OutputPageChoice.Selected && item.SelectedPageIds.Contains(page.Id) ||
                item.PageChoice == OutputPageChoice.Fragment && item.Fragment?.PageId == page.Id))
                .Select(page => (Item: item, Page: page))).ToArray();
        if (!selected.Select(x => x.Page.Id).SequenceEqual(preparation.OrderedPageIds))
            throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        var files = retainedFiles = new RasterFiles();
        try
        {
            long total = 0;
            for (int index = 0; index < preparation.OrderedPageIds.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var capture = selected[index];
                var crop = capture.Item.PageChoice == OutputPageChoice.Fragment
                    ? capture.Page.Crop.Intersect(capture.Item.Fragment!.Rectangle) : capture.Page.Crop;
                var geometry = capture.Page.Transform.OutputGeometry(capture.Page.Geometry, crop);
                if (geometry.DpiX is null || geometry.DpiY is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                double expectedWidth = geometry.Width / geometry.DpiX.Value * 25.4, expectedHeight = geometry.Height / geometry.DpiY.Value * 25.4;
                var target = preparation.Request.Orientation == PrintOrientation.Auto && expectedWidth > expectedHeight ? landscape! : surface;
                var page = await preparation.RenderAsync(index, target.DpiX, target.DpiY, token).ConfigureAwait(false);
                if (page.PageId != preparation.OrderedPageIds[index] || page.Frame is null || page.Frame.Width <= 0 || page.Frame.Height <= 0 ||
                    page.Frame.Pixels is null || (long)page.Frame.Width * page.Frame.Height * 4 != page.Frame.Pixels.LongLength ||
                    page.Frame.Pixels.Length > 64 * 1024 * 1024 || !double.IsFinite(page.WidthMillimetres) || !double.IsFinite(page.HeightMillimetres) ||
                    page.WidthMillimetres is <= 0 or > 5080 || page.HeightMillimetres is <= 0 or > 5080)
                    throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed);
                if (Math.Abs(page.WidthMillimetres - expectedWidth) > .001 || Math.Abs(page.HeightMillimetres - expectedHeight) > .001)
                    throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                total += page.Frame.Pixels.LongLength;
                if (total > 512L * 1024 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
                string path = Path.Combine(files.Directory, index.ToString(CultureInfo.InvariantCulture) + ".raster");
                await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
                {
                    using var header = new MemoryStream();
                    using (var writer = new BinaryWriter(header, System.Text.Encoding.UTF8, true))
                    { writer.Write(0x44565031); writer.Write(page.Frame.Width); writer.Write(page.Frame.Height); writer.Write(page.WidthMillimetres); writer.Write(page.HeightMillimetres); }
                    await output.WriteAsync(header.ToArray(), token).ConfigureAwait(false);
                    await output.WriteAsync(page.Frame.Pixels, token).ConfigureAwait(false);
                }
                files.Hold(path);
            }
            return files;
        }
        catch { await ReleaseFilesAsync().ConfigureAwait(false); throw; }
    }

    private sealed class RasterFiles : IAsyncDisposable
    {
        private readonly List<FileStream> holds = [];
        public string Directory { get; } = Path.Combine(Path.GetTempPath(), "docview-print-" + Guid.NewGuid().ToString("N"));
        public RasterFiles()
        {
            if (Directory.StartsWith("\\\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(Directory)!).DriveType != DriveType.Fixed)
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            System.IO.Directory.CreateDirectory(Directory);
        }
        public void Hold(string path) => holds.Add(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        public ValueTask DisposeAsync()
        {
            foreach (var hold in holds) hold.Dispose(); holds.Clear();
            // Без рекурсивной очистки: удалять можно только этот частный ограниченный набор растровых файлов и XPS.
            foreach (string file in System.IO.Directory.EnumerateFiles(Directory))
            {
                if (Path.GetFileName(file) != "output.xps" && (Path.GetExtension(file) != ".raster" ||
                    !int.TryParse(Path.GetFileNameWithoutExtension(file), NumberStyles.None, CultureInfo.InvariantCulture, out int index) || index is < 0 or >= 10000))
                    throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
                File.Delete(file);
            }
            System.IO.Directory.Delete(Directory, false);
            return ValueTask.CompletedTask;
        }
    }
}
