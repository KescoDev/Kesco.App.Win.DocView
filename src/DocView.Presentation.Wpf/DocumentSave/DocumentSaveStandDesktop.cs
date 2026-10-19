using System.ComponentModel;
using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Платформенное подключение явного закрытого стенда сохранения приложения; службы реальной БД не создаются.</summary>
/// <remarks>The portable root owns each request. This adapter owns common editor host/runtime and modeless
/// child windows, retaining refused drafts and durable evidence. Calls/events use the owning Dispatcher;
/// private roots and synthetic fixture facts are composition values, not WPF input event business logic.</remarks>
internal sealed partial class DocumentSaveStandDesktop(Window owner, bool unc, ILoggerFactory logging, bool recoveryDemo = false) : IDocumentSaveStandInteraction
{
    private StandDocumentSaveRuntime? runtime;
    private DocumentEditingHostService? host;
    private DocumentEditorWindow? faxEditor;
    private readonly List<DocumentSaveWindow> saveWindows = [];
    private readonly List<DocumentEditorViewModel> pendingEditors = [];
    private bool stopping, disposed;
    private DocumentSaveResult? saveObservation;
    /// <inheritdoc />
    public DocumentSaveResult? SaveObservation => saveObservation;
    /// <inheritdoc />
    public bool IsAvailable => runtime is { IsOperational: true } && host is not null && !stopping;
    /// <inheritdoc />
    public bool CanSaveFax => IsAvailable && faxEditor is { ViewModel.CanEdit: true };
    /// <inheritdoc />
    public event EventHandler? Changed;
    private static readonly LookupEntry[] Types = [new(1, "Тестовый договор"), new(2, "Тестовый акт")];
    private static readonly LookupEntry[] Persons = [new(1, "Тестовый отправитель"), new(2, "Тестовый получатель")];
    private static readonly LookupEntry[] Storages = [new(1, "Тестовое хранилище оригиналов")];
    private static readonly Guid FaxSourceId = Guid.Parse("d478a7e5-54e0-44e2-ae96-ea61d12251aa");
    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (stopping || disposed) throw new ObjectDisposedException(nameof(DocumentSaveStandDesktop));
        if (IsAvailable) return;
        var scope = subsetScope ?? recoveryScope ?? (unc ? "4bdf1b321dbd431590f773451d6fe893" : "407d7f1cba8946a8a685785c77464c2e");
        var temporary = Path.GetTempPath();
        capturedOptions ??= new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "Editing", "SaveGui", scope),
            unc ? PrivateArchiveStageProtocol.StandUncRoot : PrivateArchiveStageProtocol.StandLocalRoot,
            1, 1, new(true, [new(1, true, false, [7]), new(2, true, false, [])], [1, 2], [1]) { AnnotationAuthorName = "Тестовый сотрудник" },
            Path.Combine(temporary, "docview-save-simulator-" + scope), Path.Combine(temporary, "docview-save-journal-" + scope),
            Path.Combine(temporary, "docview-save-artifacts-" + scope))
        { Fault = recoveryDemo || subsetResponseLoss != SubsetResponseLoss.None || renditionResponseLoss || workflowResponseLoss != WorkflowResponseLoss.None ? LoseOneResponseAsync : null };
        var opened = await StandDocumentSaveRuntime.OpenAsync(capturedOptions, logging, token);
        try
        {
            host = CreateEditingHost(opened);
            runtime = opened;
        }
        catch { await opened.DisposeAsync(); throw; }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Создаёт владельца представления только при работоспособной среде, включая восстановление после раннего отказа закрытия.</summary>
    private DocumentEditingHostService CreateEditingHost(StandDocumentSaveRuntime current) =>
        new(current.EditingOwners, new EditingDraftInteraction(owner.Dispatcher, review =>
            faxEditor is { IsVisible: true } editor && review.Acquisition is not null ? editor :
            savedEditor is { IsVisible: true } archived && review.Key == archived.ViewModel.ArchiveKey ? archived : owner),
            logging.CreateLogger<DocumentEditingHostService>(), current.AcquisitionEditingOwners);

    /// <summary>Владеет общей проверкой сохранения до фактического завершения HWND и команд; вывод и отправка принадлежат Application.</summary>
    private async Task<DocumentSaveResult?> ShowSaveAsync(AcquiredFaxDocumentSaveSource? acquisition, EditorAcquisitionSaveIntent? editing, CancellationToken token,
        EditorArchiveSaveIntent? archiveEditing = null, Action<DocumentSaveResult?>? observeResult = null)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!IsAvailable) throw new ObjectDisposedException(nameof(DocumentSaveStandDesktop));
        var current = runtime ?? throw new InvalidOperationException("Standalone runtime is unavailable.");
        if (saveWindows.Count >= 8) throw new DocumentContentException("Достигнут предел окон сохранения.");
        DocumentSaveWindow? window = null;
        var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? throw new InvalidOperationException("Save view is unavailable."), current.Artifacts.RegisterImport);
        var input = new DocumentPropertyDraft(new(1, "", "", null, false, ""), false, false, []);
        var services = new DocumentSaveDialogServices(current.CreationTypes, MessageRequired: acquisition is not null) { AcquiredFaxSource = acquisition };
        var model = new DocumentSaveViewModel(current.CreationReview, current.Saves, interaction, current.Context.ActorId, 1, current.Context,
            DocumentSaveBackend.SimulatorArchive, input, services, logging.CreateLogger<DocumentSaveViewModel>(), editingSource: archiveEditing, acquisitionEditingSource: editing);
        try
        {
            window = new(model, logging, Types, Persons, Storages) { Owner = owner }; saveWindows.Add(window);
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            if (model.Result?.IsComplete == true) await RefreshCommittedContentAsync(model.Result, token);
            return model.Result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && model.Result is not null)
        { return model.Result; }
        finally
        {
            // Фиксируем фактическое наблюдение до возможной ошибки завершения HWND или модели представления, препятствующей возврату вызывающему.
            try { if (model.Result is { } actual) saveObservation = actual; observeResult?.Invoke(model.Result); }
            catch (Exception error) { try { logging.CreateLogger<DocumentSaveStandDesktop>().LogWarning("Save result notification failed with {ExceptionType}", error.GetType().Name); } catch { } }
            if (window is not null)
            {
                await window.CloseOwnedAsync(); saveWindows.Remove(window);
            }
            else await model.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public async Task<bool> OpenFaxAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!IsAvailable) throw new ObjectDisposedException(nameof(DocumentSaveStandDesktop));
        if (faxEditor is { ViewModel.IsClosed: false } existing)
        {
            if (!existing.IsVisible) throw new DocumentContentException("Редактор не открыт. Завершите его закрытие.");
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal; existing.Activate(); return true;
        }
        var current = runtime!;
        var fax = new DocumentSaveFax(1001, true);
        var source = await current.Boundary.ReadFaxSourceAsync(current.Context, fax, token);
        if (source is null)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            var path = CancellableEditorFilePicker.Select(owner, request.Token, "Тестовый факс TIF/PDF");
            if (path is null) return false;
            var facts = new DocumentFaxSaveFacts(current.Context, current.Context.ActorId, fax, 1, new DateTime(2026, 10, 5, 12, 0, 0), null,
                "fixture@example.test", 1, Persons[0].Caption, 2, Persons[1].Caption);
            source = await current.FaxFixtures.RegisterAsync(FaxSourceId, facts, path, token);
        }
        if (pendingEditors.Count >= 8) throw new DocumentContentException("Завершите закрытие ранее открытых редакторов.");
        var lease = await host!.AcquireAcquisitionAsync(source, token);
        var model = new DocumentEditorViewModel(lease, logging.CreateLogger<DocumentEditorViewModel>());
        pendingEditors.Add(model);
        try
        {
            faxEditor = new(model, logging, null, current.Artifacts.RegisterImport,
                editor => new EditorAnnotationGroupsViewModel(editor, current.Boundary, logging.CreateLogger<EditorAnnotationGroupsViewModel>()),
                new WindowsPhysicalDisplayReader(logging.CreateLogger<WindowsPhysicalDisplayReader>()))
            { Owner = owner };
            model.PropertyChanged += FaxChanged;
            faxEditor.Closed += (_, _) => { model.PropertyChanged -= FaxChanged; Changed?.Invoke(this, EventArgs.Empty); };
            faxEditor.Show(); pendingEditors.Remove(model);
        }
        catch
        {
            // Созданное окно сохраняет фактические модель и поверхность для наблюдаемого корнем закрытия, даже если Show завершился ошибкой.
            if (faxEditor?.ViewModel == model) pendingEditors.Remove(model);
            else { await model.DisposeAsync(); pendingEditors.Remove(model); }
            throw;
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }
    /// <inheritdoc />
    public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        RequireWriteAdmission();
        if (!CanSaveFax) throw new DocumentContentException("Входной черновик недоступен для сохранения.");
        var capture = faxEditor!.ViewModel.CaptureAcquisitionSave();
        return ShowSaveAsync(capture.Source.Acquisition, capture, token);
    }

    /// <inheritdoc />
    public Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested(); RequireWriteAdmission();
        return ShowSaveAsync(null, null, token);
    }
    /// <summary>Защищает прямые платформенные входы и переносимые команды; удержанные подтверждения не заменяются ради обхода восстановления.</summary>
    private void RequireWriteAdmission()
    {
        if (!DocumentSaveStandViewModel.IsResolvedObservation(saveObservation) || HasPendingRemainder || deletionObservation is { IsComplete: false })
            throw new InvalidOperationException("Resolve the originating save and retained remainder before another write.");
    }
    private void FaxChanged(object? sender, PropertyChangedEventArgs args) => Changed?.Invoke(this, EventArgs.Empty);
    /// <inheritdoc />
    public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        return host is null ? Task.FromResult(new EditingHostDecision(true)) : host.PrepareShutdownAsync(token);
    }
    /// <summary>Завершает фактические дочерние представления до зависимостей владельца и среды; неуспешное завершение можно наблюдать повторно.</summary>
    public async ValueTask DisposeAsync()
    {
        owner.Dispatcher.VerifyAccess(); if (disposed) return; stopping = true; Changed?.Invoke(this, EventArgs.Empty);
        await DrainRuntimeAsync();
        disposed = true;
    }
}
