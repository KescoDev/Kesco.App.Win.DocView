using System.ComponentModel;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Lazy independent-copy preview; owns its sealed copy only after the desktop acknowledges transfer.</summary>
/// <remarks>The remainder host constructs this on its presentation context and awaits the first real
/// rendered page before accepting ownership. One command renders one bounded current page; no thumbnail
/// prefetch/full-page cache. Close cancels and joins every request before releasing an accepted copy.
/// A failed lease disposal retains ownership and permits a later explicit close retry.</remarks>
public sealed class DocumentDetachedCopyViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentDetachedCopy copy;
    private readonly ILogger logger;
    private CancellationTokenSource? active;
    private Task? shutdown;
    private bool closing, ownsCopy, disposed;

    /// <summary>Borrows one newly prepared copy; constructing state does not render or transfer its lifetime.</summary>
    public DocumentDetachedCopyViewModel(DocumentDetachedCopy copy, ILogger<DocumentDetachedCopyViewModel> logger)
    {
        this.copy = copy ?? throw new ArgumentNullException(nameof(copy));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        LoadCommand = new((_, ct) => RenderAsync(0, ct), logger, _ => !closing && !IsBusy && Frame is null);
        SelectCommand = new((page, ct) => RenderAsync((int)page! - 1, ct), logger,
            page => !closing && !IsBusy && page is int number && number >= 1 && number <= PageCount);
        LoadCommand.PropertyChanged += CommandChanged; SelectCommand.PropertyChanged += CommandChanged;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Inspected metadata count; no pixels are loaded by enumeration.</summary>
    public int PageCount => copy.PageCount;
    /// <summary>One-based successfully displayed page, zero before the initial rendition.</summary>
    public int PageNumber { get; private set; }
    /// <summary>Current immutable bounded display buffer, released on close; never source bytes or a file lease.</summary>
    public PageFrame? Frame { get; private set; }
    /// <summary>Real first render readiness required by the platform transfer handshake.</summary>
    public bool IsReady => Frame is not null && !closing;
    /// <summary>Observed render work freezes page admission.</summary>
    public bool IsBusy => LoadCommand.IsRunning || SelectCommand.IsRunning;
    /// <summary>Concise rendition/error state without source paths or dependency exception text.</summary>
    public string Status { get; private set; } = "Загрузка копии…";
    /// <summary>Owned first-page readiness task; host must await its actual completion.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Loads only the selected one-based page through the existing isolated native renderer.</summary>
    public AsyncUiCommand SelectCommand { get; }

    /// <summary>Commits ownership synchronously after actual visible-window and rendition readiness.</summary>
    public void AcceptOwnership()
    {
        if (!IsReady || ownsCopy || disposed) throw new InvalidOperationException("Copy transfer is not ready.");
        ownsCopy = true;
    }
    /// <summary>Renders one bounded page while borrowing the sealed lease; command cancellation is observed before publishing pixels.</summary>
    private async Task RenderAsync(int page, CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token); active = request;
        try
        {
            var frame = await copy.RenderAsync(page, 1600, 1600, request.Token);
            request.Token.ThrowIfCancellationRequested();
            Frame = frame; PageNumber = page + 1; Status = $"Страница {PageNumber} из {PageCount}";
        }
        catch (OperationCanceledException) { Status = "Загрузка отменена."; }
        catch (Exception error)
        { Failure(error); Status = "Не удалось загрузить страницу. Повторите выбор."; }
        finally { active = null; Changed(); }
    }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    private void Changed()
    { LoadCommand.NotifyCanExecuteChanged(); SelectCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }
    private void Failure(Exception error)
    { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Independent copy preview failed with {ExceptionType}", error.GetType().Name); } catch { } }

    /// <summary>Stops admission, joins renditions, then disposes only an actually transferred sealed-copy lease.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null && !shutdown.IsFaulted) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shutdown = completion.Task; _ = DrainAsync(completion); return new(shutdown);
    }
    /// <summary>Publishes one retryable shutdown receipt after render consumers stop; failed native disposal keeps the accepted owner.</summary>
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true;
            try { active?.Cancel(); } catch (Exception error) { Failure(error); }
            await Task.WhenAll(LoadCommand.DisposeAsync().AsTask(), SelectCommand.DisposeAsync().AsTask());
            Frame = null;
            if (ownsCopy) { await copy.DisposeAsync(); ownsCopy = false; }
            LoadCommand.PropertyChanged -= CommandChanged; SelectCommand.PropertyChanged -= CommandChanged;
            disposed = true; Changed(); completion.TrySetResult();
        }
        catch (Exception error) { Failure(error); completion.TrySetException(error); }
    }
}
