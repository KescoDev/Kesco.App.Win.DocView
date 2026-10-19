using System.ComponentModel;
using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Explicit result of the source duplicate-warning dialog; closing the dialog always cancels the save attempt.</summary>
public enum SimilarDocumentChoice
{
    /// <summary>Cancel without writing the draft or modifying found results.</summary>
    Cancel,
    /// <summary>Save the user's existing document after the normal remaining property confirmations.</summary>
    KeepOwn,
    /// <summary>Request the separate B13 merge workflow for a selected visible candidate; never merges automatically.</summary>
    Merge
}

/// <summary>Detached similarity dialog result; a target identity is valid only for an explicitly selected visible merge candidate.</summary>
public sealed record SimilarDocumentDecision(SimilarDocumentChoice Choice, int? TargetDocumentId = null);

/// <summary>Portable modal interaction seam; implementation owns its window and dismisses it on cancellation.</summary>
public interface IDocumentSimilarityInteraction
{
    /// <summary>Shows the already loaded source duplicate-warning list and returns a finite, explicit action.</summary>
    Task<SimilarDocumentDecision> ChooseAsync(SimilarDocumentsViewModel viewModel, CancellationToken token);
}

/// <summary>One immutable existing-document merge handoff; B13 must reauthorize/review before any mutation.</summary>
public sealed record DocumentPropertyMergeHandoff(DocumentPropertyReview Review, int TargetDocumentId);

/// <summary>Portable source SimilarDocs dialog state: bounded pages, three matching modes, explicit leave/merge/cancel.</summary>
/// <remarks>Created for a frozen property review. Calls run on the presentation context, with one owned cancellable read;
/// controls disable overlapping input rather than retaining unbounded old result sets. Mode/page replacement clears
/// selection. Owner awaits disposal before releasing the dialog/service; no timer, WPF or implicit save/merge.</remarks>
public sealed class SimilarDocumentsViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SimilarDocumentService service;
    private readonly CancellationTokenSource lifetime;
    private Task? disposal;
    private bool stopping;
    private readonly LatestOperation additionalPages = new();
    /// <summary>A bounded background portion is loading without replacing the visible candidates.</summary>
    public bool IsAppending { get; private set; }
    /// <summary>Captured existing-document input; no dialog control can mutate this review.</summary>
    public DocumentPropertyReview Review { get; }
    /// <summary>Current source matching mode; type-configured behavior is the initial choice.</summary>
    public SimilarDocumentMode Mode { get; private set; } = SimilarDocumentMode.TypeDefault;
    /// <summary>Current detached viewport, never the complete match set.</summary>
    public SimilarDocumentPage? Page { get; private set; }
    /// <summary>Zero-based source page offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Visible selection; cleared whenever a new page/mode starts loading.</summary>
    public int? SelectedDocumentId { get; private set; }
    /// <summary>Loading/error/revocation state used by the View without inspecting dependency exceptions.</summary>
    public string Status { get; private set; } = "Загрузка похожих документов…";
    /// <summary>Only a successful current load permits an explicit save-own/merge decision.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Owned command reads one captured mode/offset; duplicate invocations join its task.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Captures one review and links reads to the owning property's save-attempt lifetime; performs no I/O.</summary>
    public SimilarDocumentsViewModel(SimilarDocumentService service, DocumentPropertyReview review,
        ILogger logger, CancellationToken ownerToken)
    {
        this.service = service; Review = review; lifetime = CancellationTokenSource.CreateLinkedTokenSource(ownerToken);
        LoadCommand = new(async (parameter, token) =>
        {
            var request = parameter as SimilarDocumentViewport ?? new(Mode, 0);
            if (!Enum.IsDefined(request.Mode) || request.Offset < 0) throw new ArgumentException("Invalid similarity viewport.");
            additionalPages.Cancel();
            Mode = request.Mode; Offset = request.Offset; Page = null; SelectedDocumentId = null; Loaded = false;
            Status = "Загрузка похожих документов…"; Changed();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            try
            {
                var page = await this.service.ReadAsync(Review, Mode, new(Offset, 100), linked.Token);
                linked.Token.ThrowIfCancellationRequested(); Page = page; Loaded = page is not null;
                Status = page is null ? "Документ или права недоступны." : page.Items.IsEmpty ? "Похожие документы не найдены." : "";
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { Status = "Поиск похожих документов отменён."; }
            catch (SimilarDocumentCapacityException error) { Status = error.Message; }
            catch (Exception) { Status = "Не удалось получить похожие документы. Повторите загрузку."; throw; }
            finally { Changed(); }
        }, logger, _ => !stopping);
    }

    /// <summary>Extends the reviewed match list; a changed mode invalidates a late portion.</summary>
    public Task LoadMoreAsync()
    {
        if (stopping || IsAppending || LoadCommand.IsRunning || Page?.HasMore != true) return Task.CompletedTask;
        int next = checked(Offset + 100); var mode = Mode;
        return additionalPages.RunAsync(token => service.ReadAsync(Review, mode, new(next,100),token), page =>
        {
            if (page is null) { Page = null; Loaded = false; SelectedDocumentId = null; Status = "Документ или права недоступны."; }
            else { Page = page with { Items = Page!.Items.Concat(page.Items).DistinctBy(row=>row.DocumentId).ToImmutableArray() }; Offset = next; Status = ""; }
            Changed();
        }, _ => { Status = "Не удалось дочитать похожие документы. Повторите загрузку."; Changed(); },
            busy => { IsAppending = busy; Changed(); }, lifetime.Token);
    }

    /// <summary>Accepts selection only from a successfully loaded visible current page, never an arbitrary ID.</summary>
    public void Select(int? documentId)
    {
        if (stopping || LoadCommand.IsRunning || !Loaded) return;
        SelectedDocumentId = documentId is { } id && Page!.Items.Any(x => x.DocumentId == id) ? id : null; Changed();
    }
    /// <summary>Validates the interaction result before property saving or handing off to B13.</summary>
    public bool Accepts(SimilarDocumentDecision decision) => !stopping && !LoadCommand.IsRunning && Loaded && decision.Choice switch
    {
        SimilarDocumentChoice.Cancel or SimilarDocumentChoice.KeepOwn => decision.TargetDocumentId is null,
        SimilarDocumentChoice.Merge => decision.TargetDocumentId is { } id && SelectedDocumentId == id && Page!.Items.Any(x => x.DocumentId == id),
        _ => false
    };
    private void Changed() { if (!stopping) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Cancels its single pending read and joins command completion before the owner closes the dialog.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; lifetime.Cancel(); await LoadCommand.DisposeAsync(); await additionalPages.DisposeAsync(); lifetime.Dispose(); PropertyChanged = null; }
}

/// <summary>Bounded page intent carried by command parameters; mode changes normally request offset zero.</summary>
public sealed record SimilarDocumentViewport(SimilarDocumentMode Mode, int Offset);
