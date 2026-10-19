using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>View-owned browser/variant interaction for AddEForm; no browser object enters portable state.</summary>
public interface IElectronicFormEditorInteraction
{
    /// <summary>Selects the actual electronic variant through the normal B10 content workflow.</summary>
    Task SelectExistingAsync(int documentId, CancellationToken token);
    /// <summary>Displays an already resolved allowed server editor; implementation owns Chromium/navigation resources.</summary>
    Task ShowEditorAsync(Uri address, CancellationToken token);
    /// <summary>Refreshes persisted document variants after explicit database observation, never from a page-loaded guess.</summary>
    Task RefreshContentAsync(int documentId, CancellationToken token);
    /// <summary>Clears the owned editor and observes its bounded browser shutdown; does not undo server-side saves.</summary>
    Task ClearAsync(CancellationToken token);
}

/// <summary>B11 existing-document electronic editor state, keeping page opening and persisted-data observation separate.</summary>
/// <remarks>One observed command at a time, explicit origin/ID, no fabricated metadata write, automatic work placement,
/// guessed history or URL-derived document identity. A loaded page does not mean a saved form. Production editor URLs
/// remain configuration gates; the same Chromium adapter serves real and explicitly marked test transport pages.
/// Called on presentation context. Owner awaits disposal; server-side cancellation cannot promise rollback.</remarks>
public sealed class ElectronicFormEditorViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly ElectronicFormEditorService service;
    private readonly IElectronicFormEditorInteraction interaction;
    private readonly DocumentReadContext context;
    private readonly int documentId;
    private readonly bool mainWindow, showWebPanel;
    private readonly Guid subscription;
    private readonly Uri? fallback;
    private readonly IReadOnlySet<string> origins;
    private readonly AsyncUiCommand[] commands;
    private readonly ILogger logger;
    private Task? disposal;
    private bool stopping, busy;
    private Uri? acceptedAddress;
    /// <summary>Safe operation status; addresses and form contents never become diagnostics.</summary>
    public string Status { get; private set; } = "";
    /// <summary>An allowed external editor has opened; this alone is not evidence of stored electronic data.</summary>
    public bool EditorOpened { get; private set; }
    /// <summary>Only a fresh authorized database read can confirm persisted data.</summary>
    public bool PersistedFormObserved { get; private set; }
    /// <summary>Actual completed route, never inferred from window visibility.</summary>
    public ElectronicFormRouteResult LastRouteResult { get; private set; } = new(ElectronicFormRouteState.Pending);
    /// <summary>Selects an existing form or launches the configured server editor; never inserts placeholder form data.</summary>
    public AsyncUiCommand OpenCommand { get; }
    /// <summary>Explicit response to save/notification input: re-read the fixed document and refresh real content if data exists.</summary>
    public AsyncUiCommand ObserveSavedCommand { get; }
    /// <summary>Rechecks an already owned route without replacing an unchanged browser or repeating Save.</summary>
    public AsyncUiCommand RecheckRouteCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Captures configuration and document identity; no I/O or browser starts until OpenCommand.</summary>
    public ElectronicFormEditorViewModel(ElectronicFormEditorService service, IElectronicFormEditorInteraction interaction,
        DocumentReadContext context, int documentId, bool mainWindow, bool showWebPanel, Guid subscription,
        Uri? fallback, IReadOnlySet<string> origins, ILogger<ElectronicFormEditorViewModel> logger)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        this.service = service; this.interaction = interaction; this.context = context; this.documentId = documentId;
        this.mainWindow = mainWindow; this.showWebPanel = showWebPanel; this.subscription = subscription; this.fallback = fallback;
        this.origins = new HashSet<string>(origins, StringComparer.Ordinal); this.logger = logger;
        OpenCommand = new((_, token) => OpenAsync(token), logger, _ => !stopping && !busy, Failed);
        ObserveSavedCommand = new((_, token) => ObserveAsync(token), logger, _ => !stopping && !busy, Failed);
        RecheckRouteCommand = new((_, token) => RecheckAsync(token), logger, _ => !stopping && !busy, Failed);
        commands = [OpenCommand, ObserveSavedCommand, RecheckRouteCommand];
    }
    private async Task OpenAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        busy = true; LastRouteResult = new(ElectronicFormRouteState.Pending); PersistedFormObserved = false;
        Status = "Получение электронной формы…"; Changed();
        try
        {
            var plan = await service.PrepareAsync(context, documentId, mainWindow, showWebPanel, subscription, fallback, origins, token);
            token.ThrowIfCancellationRequested();
            switch (plan.Action)
            {
                case ElectronicFormEditorAction.SelectExisting:
                    await interaction.SelectExistingAsync(documentId, token); token.ThrowIfCancellationRequested();
                    PersistedFormObserved = true; LastRouteResult = new(ElectronicFormRouteState.SelectedPersisted); Status = "Электронная форма открыта."; break;
                case ElectronicFormEditorAction.LaunchEditor:
                    PersistedFormObserved = false; await interaction.ShowEditorAsync(plan.Address!, token); EditorOpened = true;
                    token.ThrowIfCancellationRequested(); LastRouteResult = new(ElectronicFormRouteState.EditorOpened);
                    acceptedAddress = plan.Address;
                    Status = "Редактор электронной формы открыт. Сохранение выполняется в форме."; break;
                case ElectronicFormEditorAction.Conflict: LastRouteResult = new(ElectronicFormRouteState.Conflict); Status = "Документ изменился. Обновите данные перед открытием формы."; break;
                case ElectronicFormEditorAction.Denied:
                    PersistedFormObserved = EditorOpened = false; LastRouteResult = new(ElectronicFormRouteState.Denied);
                    await interaction.ClearAsync(token); Status = "Документ или права недоступны."; break;
                default: throw new InvalidDataException("Unknown electronic editor action.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); Status = "Открытие формы отменено."; }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); Status = error.Message; }
        finally { busy = false; Changed(); }
    }
    private async Task RecheckAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        busy = true; LastRouteResult = new(ElectronicFormRouteState.Pending); Changed();
        try
        {
            var plan = await service.PrepareAsync(context, documentId, mainWindow, showWebPanel, subscription, fallback, origins, token);
            token.ThrowIfCancellationRequested();
            if (plan.Action == ElectronicFormEditorAction.SelectExisting)
            {
                await interaction.SelectExistingAsync(documentId, token); token.ThrowIfCancellationRequested();
                PersistedFormObserved = true; LastRouteResult = new(ElectronicFormRouteState.SelectedPersisted);
            }
            else if (plan.Action == ElectronicFormEditorAction.LaunchEditor && EditorOpened && acceptedAddress is not null &&
                string.Equals(plan.Address?.OriginalString, acceptedAddress.OriginalString, StringComparison.Ordinal))
                LastRouteResult = new(ElectronicFormRouteState.EditorOpened);
            else
            {
                LastRouteResult = new(plan.Action == ElectronicFormEditorAction.Denied ? ElectronicFormRouteState.Denied : ElectronicFormRouteState.Conflict);
                EditorOpened = false; await interaction.ClearAsync(token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); Status = error.Message; }
        finally { busy = false; Changed(); }
    }
    private async Task ObserveAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        busy = true; Status = "Проверка сохранения электронной формы…"; Changed();
        try
        {
            var metadata = await service.ObserveSavedAsync(context, documentId, token); token.ThrowIfCancellationRequested();
            PersistedFormObserved = metadata?.HasElectronicData == true;
            if (metadata is null) { EditorOpened = false; await interaction.ClearAsync(token); Status = "Документ или права недоступны."; }
            else if (!PersistedFormObserved) Status = "Сохранённая электронная форма пока отсутствует.";
            else { await interaction.RefreshContentAsync(documentId, token); Status = "Сохранённая электронная форма загружена."; }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Status = "Обновление формы отменено."; }
        catch (DocumentContentException error) { Status = error.Message; }
        finally { busy = false; Changed(); }
    }
    private void Failed() { if (!stopping) { busy = false; LastRouteResult = new(ElectronicFormRouteState.Failed); Status = "Не удалось завершить открытие или обновление формы."; Changed(); } }
    /// <summary>Owned display reports a late native failure; opening remains distinct from server persistence.</summary>
    public void NotifyEditorFailure() { if (!stopping) { EditorOpened = false; LastRouteResult = new(ElectronicFormRouteState.Failed); Status = "Редактор электронной формы недоступен."; Changed(); } }
    private void Changed() { if (!stopping) { PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged(); } }
    /// <summary>Cancels/joins commands, then clears the borrowed browser adapter with a finite shutdown deadline.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask()));
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await interaction.ClearAsync(deadline.Token); }
        catch (Exception error) { logger.LogWarning("Electronic editor shutdown failed: {ExceptionType}", error.GetType().Name); }
        PropertyChanged = null;
    }
}
