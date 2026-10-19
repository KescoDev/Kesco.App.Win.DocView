using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Связывает существующее представление факсов с фактическими сохранением и связью в явно закрытом демонстрационном архиве.</summary>
/// <remarks>No native fax identity or server is inferred. The feature owns its runtime and dialogs until actual
/// close. A retained operation is reconciled through the original B13 journal, never submitted again.</remarks>
internal sealed class DemoFaxDesktop(Window parent, ILoggerFactory logging)
{
    private readonly FaxSummary row = new(1001, 1, FaxDirection.Incoming, 0, false, false, false,
        new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero), "Тестовый факс", "fixture.tif",
        "Тестовый отправитель", "Тестовый получатель", Guid.NewGuid(), new(true, false, true, false, false));
    private SimulatedFaxWorkspace? workspace;
    private StandDocumentSaveRuntime? runtime;
    private DeliveryCoordinator? delivery;
    private FaxWindow? window;
    private DocumentSaveWindow? reviewWindow;
    private DocumentSaveRecoveryWindow? recoveryWindow;
    private AcquiredFaxDocumentSaveSource? source;
    private DocumentSaveResult? observation;

    internal FaxWindow CreateWindow()
    {
        workspace = new(1, [row], new SimulatedDeliveryEndpoint());
        delivery = new(new SimulatedDeliveryAttemptStore());
        // Те же представление и модель, что у фабрики; дополнительная композиция также владеет средой сохранения.
        var model = new FaxViewModel(new(workspace, workspace, delivery), new(1, 1, FaxDirection.Incoming, false), save: SaveAsync);
        window = new(model, ReleaseAsync) { Owner = parent, Title = "Тестовый режим — факс и сохранение в частный архив" };
        return window;
    }

    private async Task<DocumentSaveResult> SaveAsync(FaxSummary captured, CancellationToken token)
    {
        parent.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (captured.Id != row.Id || captured.Direction != row.Direction || workspace is null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (observation is not null) return await RecoverAsync(token);
        if (runtime is null)
        {
            string scope = Guid.NewGuid().ToString("N"), temporary = Path.GetTempPath();
            var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"),
                Path.Combine(temporary, "docview-editing-" + scope), Path.Combine(temporary, "docview-save-archive-" + scope), 1, 1,
                new(true, [new(1, true, false, [])], [1, 2], [1]), Path.Combine(temporary, "docview-save-simulator-" + scope),
                Path.Combine(temporary, "docview-save-journal-" + scope), Path.Combine(temporary, "docview-save-artifacts-" + scope));
            runtime = await StandDocumentSaveRuntime.OpenAsync(options, logging, token);
        }
        var current = runtime;
        if (source is null)
        {
            string? path = CancellableEditorFilePicker.Select(window ?? parent, token, "Тестовый факс TIF/PDF");
            if (path is null) return Cancelled();
            var facts = new DocumentFaxSaveFacts(current.Context, 1, new(row.Id, true), 1,
                row.TransferEnded.UtcDateTime, null, "fixture@example.invalid", 1, row.Sender, 2, row.Recipient);
            source = await current.FaxFixtures.RegisterAsync(Guid.NewGuid(), facts, path, token);
        }
        Guid operation = Guid.NewGuid();
        var services = new DocumentSaveDialogServices(current.CreationTypes, MessageRequired: true)
        { AcquiredFaxSource = source, CaptureFaxOperationId = operation };
        var interaction = new DocumentSaveInteraction(parent.Dispatcher,
            () => reviewWindow ?? throw new InvalidOperationException("Fax requisites view unavailable."), current.Artifacts.RegisterImport);
        var model = new DocumentSaveViewModel(current.CreationReview, current.Saves, interaction, 1, 1, current.Context,
            DocumentSaveBackend.SimulatorArchive, new(new(1, "", "", null, false, ""), false, false, []), services,
            logging.CreateLogger<DocumentSaveViewModel>());
        DocumentSaveRequest? request;
        try
        {
            reviewWindow = new(model, logging, [new(1, "Тестовый документ")],
                [new(1, row.Sender), new(2, row.Recipient)], [new(1, "Тестовое хранилище")])
            { Owner = window ?? parent, Title = "Тестовый режим — реквизиты факса" };
            await OwnedWindowRequest.ObserveAsync(reviewWindow, reviewWindow.ShowAsync(), token);
            request = model.CapturedRequest;
        }
        finally
        {
            if (reviewWindow is { } owned) { await owned.CloseOwnedAsync(); reviewWindow = null; }
            else await model.DisposeAsync();
        }
        if (request is null) return Cancelled();
        // Закрепляем идентификатор перед любым ожидаемым допуском и отправкой. Даже исключение или потеря результата не могут
        // позволить второму щелчку создать другую операцию или вызвать второе сохранение.
        observation = new(operation, DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.Accepted,
            null, request.Required, DocumentSaveRequiredSteps.None, DocumentSaveIssue.ReconciliationRequired, [])
        { Backend = DocumentSaveBackend.SimulatorArchive };
        observation = await new FaxSaveWorkflow(workspace, current.Saves).SaveAsync(request, token);
        if (observation.CleanupRequired) return await RecoverAsync(token);
        MarkObservedAssociation();
        return observation;
    }

    private async Task<DocumentSaveResult> RecoverAsync(CancellationToken token)
    {
        var current = runtime ?? throw new InvalidOperationException("Fax save owner unavailable.");
        var original = observation ?? throw new InvalidOperationException("Fax save observation unavailable.");
        var model = new DocumentSaveCompletionViewModel(original.OperationId, current.Saves,
            new DocumentSaveCompletionInteraction(parent.Dispatcher, () => recoveryWindow ?? window ?? parent),
            logging.CreateLogger<DocumentSaveCompletionViewModel>(), original);
        try
        {
            recoveryWindow = new(model, logging) { Owner = window ?? parent };
            await OwnedWindowRequest.ObserveAsync(recoveryWindow, recoveryWindow.ShowAsync(), token);
            if (model.HasCurrentResult && model.Result is { } result) observation = result;
        }
        finally
        {
            if (model.HasCurrentResult && model.Result is { } result) observation = result;
            if (recoveryWindow is { } owned) { await owned.CloseOwnedAsync(); recoveryWindow = null; }
            else await model.DisposeAsync();
        }
        MarkObservedAssociation();
        if (observation!.CleanupRequired) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        return observation;
    }

    private void MarkObservedAssociation()
    {
        if (observation is { IsComplete: true, CleanupRequired: false } &&
            (observation.Completed & DocumentSaveRequiredSteps.FaxAssociation) != 0)
            workspace!.Replace(row with { Saved = true, Version = Guid.NewGuid() });
    }

    private static DocumentSaveResult Cancelled() => new(Guid.NewGuid(), DocumentSaveOutcome.NotStarted,
        DocumentSavePhase.Accepted, null, DocumentSaveRequiredSteps.None, DocumentSaveRequiredSteps.None,
        DocumentSaveIssue.Cancelled, [])
    { Backend = DocumentSaveBackend.SimulatorArchive };

    private async ValueTask ReleaseAsync()
    {
        if (reviewWindow is { } review) { await review.CloseOwnedAsync(); reviewWindow = null; }
        if (recoveryWindow is { } recovery) { await recovery.CloseOwnedAsync(); recoveryWindow = null; }
        if (delivery is not null) await delivery.DisposeAsync();
        if (runtime is not null) await runtime.DisposeAsync();
    }
}
