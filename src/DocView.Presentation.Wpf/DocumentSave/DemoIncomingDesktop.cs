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

/// <summary>Техническое подключение реального входящего представления и сохранения в явном закрытом демонстрационном архиве.</summary>
/// <remarks>Creates no native SQL identity or device capability. The view owns this lazy source/runtime through
/// its ordinary cancellation/drain contract; capture dialogs remain owned until actual close. File operations
/// and save decisions are delegated to existing Infrastructure/Application owners.</remarks>
internal sealed class DemoIncomingDesktop(Window parent, ILoggerFactory logging) : IIncomingFileSource, IAcquisitionSaveConsumer, IIncomingPreviewRenderer, IDeliveryAttemptStore
{
    private const int ActorId = 1;
    private const DocumentSaveBackend Backend = DocumentSaveBackend.SimulatorArchive;
    private readonly object sync = new();
    private readonly CancellationTokenSource lifetime = new();
    private Task? opening;
    private StandDocumentSaveRuntime? runtime;
    private DirectoryIncomingFileSource? source;
    private SingleFileAcquisitionSaveConsumer? consumer;
    private IncomingFilesWindow? window;
    private DocumentSaveWindow? captureWindow;
    private DocumentSaveRecoveryWindow? recoveryWindow;
    private ProcessDocumentSaveJournal? journal;
    private FileDeliveryAttemptStore? attempts;
    private readonly SemaphoreSlim recoveryGate = new(1, 1);
    private bool closing;

    internal IncomingFilesWindow CreateWindow()
    {
        window = AcquisitionFeatureFactory.Create(parent, this, ActorId, AcquisitionMode.NewDocument, null, this,
            this, this);
        window.Title = "Тестовый режим — приём файлов в частный архив";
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

    /// <summary>Владеет ограниченным отложенным запуском вне Dispatcher, сохраняя частичные ресурсы для повторной попытки закрытия.</summary>
    private async Task InitializeAsync()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromMinutes(1));
        var configured = PersistentDemoIncomingScope.Open();
        string scope = configured.Scope.ToString("N"), temporary = Path.GetTempPath();
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), Path.Combine(temporary, "docview-save-archive-" + scope), ActorId, 1,
            new(true, [new(1, true, false, [])], [1, 2], [1]), Path.Combine(temporary, "docview-save-simulator-" + scope),
            Path.Combine(temporary, "docview-save-journal-" + scope), Path.Combine(temporary, "docview-save-artifacts-" + scope))
        { Fault = Environment.GetEnvironmentVariable("DOCVIEW_DEMO_INCOMING_LOSE_REPLY") == "true" ? LoseReplyAsync : null };
        runtime = await StandDocumentSaveRuntime.OpenAsync(options, logging, deadline.Token).ConfigureAwait(false);
        journal = new(options.WorkerExecutable, logging.CreateLogger<ProcessDocumentSaveJournal>(), options.JournalRoot);
        attempts = new(configured.DeliveryRoot);
        string directory = Environment.GetEnvironmentVariable("DOCVIEW_DEMO_INCOMING_DIRECTORY") ?? @"C:\docView_migration\TestArchive\v1\0000";
        source = new DirectoryIncomingFileSource(directory, IncomingFolderKind.SystemFolder, Guid.NewGuid());
        consumer = new(runtime.Artifacts, runtime.Saves, ActorId, Backend,
            (request, held, token) => parent.Dispatcher.InvokeAsync(() => ReviewAsync(request, held, token)).Task.Unwrap());
    }

    private static Task LoseReplyAsync(StandSaveFaultPoint point, Guid operation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (point == StandSaveFaultPoint.CatalogPublished) throw new IOException("Explicit private demo reply-loss fixture.");
        return Task.CompletedTask;
    }

    private async Task<DocumentSaveRequest?> ReviewAsync(AcquisitionRequest request, LocalDocumentSaveSource held, CancellationToken token)
    {
        parent.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        var current = runtime ?? throw new InvalidOperationException("Incoming save runtime unavailable.");
        var interaction = new DocumentSaveInteraction(parent.Dispatcher,
            () => captureWindow ?? throw new InvalidOperationException("Requisites view unavailable."), current.Artifacts.RegisterImport);
        var format = request.Files.All(file => NativeSourceFormat.FromPath(file.RelativeName) == "TIF") ? EditingOutputFormat.Tiff : EditingOutputFormat.Pdf;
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
    {
        await EnsureAsync(token).ConfigureAwait(false);
        await ReviewPendingAsync(token).ConfigureAwait(false);
        return await source!.ListAsync(continuation, token).ConfigureAwait(false);
    }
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

    /// <inheritdoc />
    /// <remarks>The workflow reads this before its lazy query starts. This binds the configured
    /// actor/backend without initialization, IO or a synchronous wait, including after restart.</remarks>
    public string RecoveryAuthority => $"b13:{(int)Backend}:{ActorId}";

    /// <inheritdoc />
    public async ValueTask<DeliveryReconciliation> ReconcileWithEvidenceAsync(AcquisitionRequest request, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await consumer!.ReconcileWithEvidenceAsync(request, token).ConfigureAwait(false); }

    async ValueTask<DeliveryAttempt?> IDeliveryAttemptStore.ReadAsync(Guid id, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await attempts!.ReadAsync(id, token).ConfigureAwait(false); }
    async ValueTask<bool> IDeliveryAttemptStore.CreateAsync(DeliveryAttempt attempt, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await attempts!.CreateAsync(attempt, token).ConfigureAwait(false); }
    async ValueTask<bool> IDeliveryAttemptStore.ReplaceAsync(DeliveryAttempt expected, DeliveryAttempt updated, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await attempts!.ReplaceAsync(expected, updated, token).ConfigureAwait(false); }

    /// <summary>Находит исходные защищённые записи до предоставления новых источников; регистрацию и сохранение не повторяет.</summary>
    private async Task ReviewPendingAsync(CancellationToken token)
    {
        await recoveryGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var pending = await journal!.ReadPendingAsync(16, token).ConfigureAwait(false);
            foreach (var entry in pending)
            {
                if (entry.Backend != Backend || entry.ActorId != ActorId)
                    throw new DeliveryRefusalException(DeliveryIssue.Denied);
                var capture = ProtectedAcquisitionCapture.Recover(entry);
                var observed = await runtime!.Saves.RecoverAcquisitionAsync(capture, entry.Backend, token).ConfigureAwait(false);
                if (Resolved(observed)) continue;
                observed = await parent.Dispatcher.InvokeAsync(() => ReviewRecoveryAsync(observed, token)).Task.Unwrap().ConfigureAwait(false);
                if (!Resolved(observed)) throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
            }
        }
        finally { recoveryGate.Release(); }
        static bool Resolved(DocumentSaveResult result) => !result.CleanupRequired &&
            (result.IsComplete || result.Outcome is DocumentSaveOutcome.NotStarted or DocumentSaveOutcome.Rejected);
    }

    private async Task<DocumentSaveResult> ReviewRecoveryAsync(DocumentSaveResult original, CancellationToken token)
    {
        var model = new DocumentSaveCompletionViewModel(original.OperationId, runtime!.Saves,
            new DocumentSaveCompletionInteraction(parent.Dispatcher, () => recoveryWindow ?? window ?? parent),
            logging.CreateLogger<DocumentSaveCompletionViewModel>(), original);
        try
        {
            recoveryWindow = new(model, logging) { Owner = window ?? parent, Title = "Проверка предыдущего приёма файлов" };
            await OwnedWindowRequest.ObserveAsync(recoveryWindow, recoveryWindow.ShowAsync(), token);
            return model.HasCurrentResult && model.Result is { } result ? result : original;
        }
        finally
        {
            if (recoveryWindow is { } owned) { await owned.CloseOwnedAsync(); recoveryWindow = null; }
            else await model.DisposeAsync();
        }
    }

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
        if (started is not null) try { await started.ConfigureAwait(false); } catch { /* Частично созданные владельцы ниже всё равно должны дождаться завершения. */ }
        if (captureWindow is { } capture)
        {
            await parent.Dispatcher.InvokeAsync(capture.CloseOwnedAsync).Task.Unwrap().ConfigureAwait(false);
            captureWindow = null;
        }
        if (recoveryWindow is { } recovery)
        {
            await parent.Dispatcher.InvokeAsync(recovery.CloseOwnedAsync).Task.Unwrap().ConfigureAwait(false);
            recoveryWindow = null;
        }
        if (source is not null) await source.DisposeAsync().ConfigureAwait(false);
        if (runtime is not null) await runtime.DisposeAsync().ConfigureAwait(false);
    }
}
