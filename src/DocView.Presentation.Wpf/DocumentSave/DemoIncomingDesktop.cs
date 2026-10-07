using System.Collections.Immutable;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Technical composition of the real incoming view and B13 in an explicit private demo archive.</summary>
/// <remarks>Creates no native SQL identity or device capability. The view owns this lazy source/runtime through
/// its ordinary cancellation/drain contract; capture dialogs remain owned until actual close. File operations
/// and save decisions are delegated to existing Infrastructure/Application owners.</remarks>
internal sealed class DemoIncomingDesktop(Window parent, ILoggerFactory logging) : IIncomingFileSource, IAcquisitionSaveConsumer, IIncomingPreviewRenderer
{
    private readonly object sync = new();
    private readonly CancellationTokenSource lifetime = new();
    private Task? opening;
    private StandDocumentSaveRuntime? runtime;
    private DirectoryIncomingFileSource? source;
    private SingleFileAcquisitionSaveConsumer? consumer;
    private IncomingFilesWindow? window;
    private DocumentSaveWindow? captureWindow;
    private bool closing;

    internal IncomingFilesWindow CreateWindow()
    {
        window = AcquisitionFeatureFactory.Create(parent, this, 1, AcquisitionMode.NewDocument, null, this,
            new SimulatedDeliveryAttemptStore(), this);
        window.Title = "Тестовый режим — приём одного файла в частный архив";
        return window;
    }

    private Task EnsureAsync(CancellationToken token)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            return (opening ??= Task.Run(InitializeAsync)).WaitAsync(token);
        }
    }

    /// <summary>Owns finite lazy startup away from Dispatcher, retaining partial resources for close retry.</summary>
    private async Task InitializeAsync()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromMinutes(1));
        string scope = Guid.NewGuid().ToString("N"), temporary = Path.GetTempPath();
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), Path.Combine(temporary, "docview-save-archive-" + scope), 1, 1,
            new(true, [new(1, true, false, [])], [1, 2], [1]), Path.Combine(temporary, "docview-save-simulator-" + scope),
            Path.Combine(temporary, "docview-save-journal-" + scope), Path.Combine(temporary, "docview-save-artifacts-" + scope));
        runtime = await StandDocumentSaveRuntime.OpenAsync(options, logging, deadline.Token).ConfigureAwait(false);
        string directory = Environment.GetEnvironmentVariable("DOCVIEW_DEMO_INCOMING_DIRECTORY") ?? @"C:\docView_migration\TestArchive\v1\0000";
        source = new DirectoryIncomingFileSource(directory, IncomingFolderKind.SystemFolder, Guid.NewGuid());
        consumer = new(runtime.Artifacts, runtime.Saves, 1, DocumentSaveBackend.SimulatorArchive,
            (request, held, token) => parent.Dispatcher.InvokeAsync(() => ReviewAsync(request, held, token)).Task.Unwrap());
    }

    private async Task<DocumentSaveRequest?> ReviewAsync(AcquisitionRequest request, LocalDocumentSaveSource held, CancellationToken token)
    {
        parent.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        var current = runtime ?? throw new InvalidOperationException("Incoming save runtime unavailable.");
        var interaction = new DocumentSaveInteraction(parent.Dispatcher,
            () => captureWindow ?? throw new InvalidOperationException("Requisites view unavailable."), current.Artifacts.RegisterImport);
        var format = NativeSourceFormat.FromPath(request.Files[0].RelativeName) == "PDF" ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff;
        var services = new DocumentSaveDialogServices(current.CreationTypes) { CaptureSource = new(request.IntentId, held, format) };
        var model = new DocumentSaveViewModel(current.CreationReview, current.Saves, interaction, 1, 1, current.Context,
            DocumentSaveBackend.SimulatorArchive, new(new(1, "", "", null, false, ""), false, false, []), services,
            logging.CreateLogger<DocumentSaveViewModel>());
        try
        {
            captureWindow = new(model, logging, [new(1, "Тестовый документ")],
                [new(1, "Тестовый отправитель"), new(2, "Тестовый получатель")], [new(1, "Тестовое хранилище")])
            { Owner = window ?? parent, Title = "Тестовый режим — реквизиты входящего файла" };
            await OwnedWindowRequest.ObserveAsync(captureWindow, captureWindow.ShowAsync(), token);
            return model.CapturedRequest;
        }
        finally
        {
            if (captureWindow is { } owned) { await owned.CloseOwnedAsync(); captureWindow = null; }
            else await model.DisposeAsync();
        }
    }

    public async ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await source!.ListAsync(continuation, token).ConfigureAwait(false); }
    public async ValueTask<IncomingFile?> FindAsync(string name, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await source!.FindAsync(name, token).ConfigureAwait(false); }
    public async ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await source!.OpenReadyAsync(file, token).ConfigureAwait(false); }
    public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); await foreach (var change in source!.ChangesAsync(token).ConfigureAwait(false)) yield return change; }
    public async ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await consumer!.ImportAsync(request, sources, token).ConfigureAwait(false); }
    public async ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await consumer!.ReconcileAsync(request, token).ConfigureAwait(false); }

    public async ValueTask<PageFrame> RenderAsync(IIncomingFileRead held, int pageIndex, CancellationToken token)
    {
        await EnsureAsync(token).ConfigureAwait(false);
        if (held.Content is not FileStream stream || NativeSourceFormat.FromPath(held.File.RelativeName) is not { } format)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        using var registration = runtime!.Artifacts.RegisterHeldImport(stream, format);
        await using var artifact = await runtime.Artifacts.OpenImportAsync(registration.Selection, token).ConfigureAwait(false);
        if (pageIndex < 0 || pageIndex >= artifact.NativePages.Length) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var geometry = artifact.NativePages[pageIndex];
        var page = new EditingPage(Guid.NewGuid(), artifact.Id, pageIndex, geometry, new(0), geometry.Bounds);
        return await runtime.Artifacts.RenderAsync(artifact, page, null, new(), 600, 600, token).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        Task? started; lock (sync) { closing = true; started = opening; }
        await lifetime.CancelAsync().ConfigureAwait(false);
        if (started is not null) try { await started.ConfigureAwait(false); } catch { /* Partial owners below must still drain. */ }
        if (captureWindow is { } capture)
        {
            await parent.Dispatcher.InvokeAsync(capture.CloseOwnedAsync).Task.Unwrap().ConfigureAwait(false);
            captureWindow = null;
        }
        if (source is not null) await source.DisposeAsync().ConfigureAwait(false);
        if (runtime is not null) await runtime.DisposeAsync().ConfigureAwait(false);
    }
}
