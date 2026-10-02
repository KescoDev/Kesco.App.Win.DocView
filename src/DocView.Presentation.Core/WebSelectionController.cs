using System.ComponentModel;
using System.Runtime.CompilerServices;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Portable MVVM owner for one web lookup/draft, independent of the embedded engine or external HTTP browser.</summary>
/// <remarks>The desktop draft calls RunAsync with trusted context and an adapter that returns an owned View lease.
/// Its terminal result applies once only while that draft generation remains current. Edit/close calls Invalidate;
/// a late HTTP/stdio reply cannot modify a subsequent draft. Runtime work is serialized by LatestOperation.
/// Presentation context is captured for state/apply/View disposal; caller awaits every task. Broker remains borrowed.</remarks>
public sealed class WebSelectionController(WebSelectionBroker broker) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation operation = new();
    private WebSelectionSession? current;
    private bool busy, closed, hasError;
    private WebSelectionState? outcome;
    private string status = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>True while the current draft is opening or waiting for a finite web selection.</summary>
    public bool IsBusy { get => busy; private set => Set(ref busy, value); }
    /// <summary>Safe visible pending/cancel/expiry/error state, without page/transport diagnostics.</summary>
    public string Status { get => status; private set => Set(ref status, value); }
    /// <summary>True after an adapter/validation failure, so the owning draft can report it instead of treating it as Cancel.</summary>
    public bool HasError { get => hasError; private set => Set(ref hasError, value); }
    /// <summary>Last terminal Application outcome, or null before completion/after an adapter failure.</summary>
    public WebSelectionState? Outcome { get => outcome; private set => Set(ref outcome, value); }
    /// <summary>Opens an adapter-owned selector then applies an authorized terminal selection to the captured current draft.</summary>
    /// <param name="context">Trusted draft revision/lookup/document authority captured by the desktop owner.</param>
    /// <param name="open">Creates and returns an owned view/endpoint lease. It must clean partial creation on failure.</param>
    /// <param name="apply">Synchronous draft update only; database saves remain their separate use case.</param>
    /// <param name="token">Owning draft cancellation; propagates through view startup and finite session wait.</param>
    public Task RunAsync(WebSelectionContext context, Func<WebSelectionSession, CancellationToken, Task<IAsyncDisposable>> open,
        Action<IReadOnlyList<int>> apply, CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(closed, this);
        HasError = false; Outcome = null;
        return operation.RunAsync(async ct =>
        {
            await using var session = broker.Create(context); current = session;
            Status = "Ожидание выбора на веб-странице…";
            try
            {
                await using var view = await open(session, ct);
                return await session.WaitAsync(ct);
            }
            finally { if (ReferenceEquals(current, session)) current = null; }
        }, result =>
        {
            Outcome = result.State;
            if (result.State == WebSelectionState.Completed) { apply(result.Ids.ToArray()); Status = "Выбор принят."; }
            else Status = result.State == WebSelectionState.Expired ? "Время ожидания выбора истекло." : "Выбор отменён.";
        }, _ => { HasError = true; Status = "Не удалось получить выбор с веб-страницы."; }, value => IsBusy = value, token);
    }
    /// <summary>Invalidates the current draft/session immediately; no callback channel may keep the old intent alive.</summary>
    public void Invalidate() { operation.Cancel(); current?.Cancel(); Status = "Выбор отменён."; }
    /// <summary>Cancels and drains the owned workflow/View before the draft owner closes; does not dispose the shared broker.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; Invalidate(); await operation.DisposeAsync(); PropertyChanged = null; }
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; PropertyChanged?.Invoke(this, new(name)); }
}
