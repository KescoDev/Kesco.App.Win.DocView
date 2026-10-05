using System.IO;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Exact-result recovery and same-scope runtime reopening for the explicit desktop stand.</summary>
internal sealed partial class DocumentSaveStandDesktop
{
    private readonly string? recoveryScope = recoveryDemo ? Guid.NewGuid().ToString("N") : null;
    private StandDocumentSaveRuntimeOptions? capturedOptions;
    private DocumentSaveRecoveryWindow? recoveryWindow;
    private int responseLost;

    /// <summary>Existing simulator seam loses one response after canonical publication; normal/native startup never installs it.</summary>
    private Task LoseOneResponseAsync(StandSaveFaultPoint point, Guid operationId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (point == StandSaveFaultPoint.CatalogPublished && Interlocked.Exchange(ref responseLost, 1) == 0)
            throw new IOException("Injected standalone lost response.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!IsAvailable || recoveryWindow is not null || original.OperationId == Guid.Empty || original.Backend != DocumentSaveBackend.SimulatorArchive)
            throw new InvalidOperationException("Exact standalone recovery is unavailable.");
        var current = runtime!;
        DocumentSaveRecoveryWindow? window = null;
        var interaction = new DocumentSaveCompletionInteraction(owner.Dispatcher, () => window ?? throw new InvalidOperationException("Recovery view unavailable."));
        var model = new DocumentSaveCompletionViewModel(original.OperationId, current.Saves, interaction,
            logging.CreateLogger<DocumentSaveCompletionViewModel>(), original);
        try
        {
            window = new(model, logging) { Owner = owner }; recoveryWindow = window;
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            return model.HasCurrentResult ? model.Result : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return model.HasCurrentResult ? model.Result : null; }
        finally
        {
            if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync();
            recoveryWindow = null;
        }
    }

    /// <inheritdoc />
    public async Task<bool> ReopenAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (disposed || capturedOptions is null) throw new InvalidOperationException("Original runtime options unavailable.");
        var decision = await PrepareShutdownAsync(token);
        if (!decision.Allowed) return false;
        stopping = true; Changed?.Invoke(this, EventArgs.Empty);
        await DrainRuntimeAsync();
        stopping = false;
        await InitializeAsync(token);
        return true;
    }

    /// <summary>Closes actual views and drains borrowed service users before their owners; failed disposal remains explicitly retryable.</summary>
    private async Task DrainRuntimeAsync()
    {
        if (recoveryWindow is not null) { await recoveryWindow.CloseOwnedAsync(); recoveryWindow = null; }
        foreach (var window in saveWindows.ToArray()) { await window.CloseOwnedAsync(); saveWindows.Remove(window); }
        if (faxEditor is not null) { await faxEditor.CloseOwnedAsync(); faxEditor = null; }
        foreach (var editor in pendingEditors.ToArray()) { await editor.DisposeAsync(); pendingEditors.Remove(editor); }
        if (host is not null) { await host.DisposeAsync(); host = null; }
        if (runtime is not null) { await runtime.DisposeAsync(); runtime = null; }
    }
}
