using System.ComponentModel;
using System.Runtime.CompilerServices;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Переносимый владелец MVVM одного веб-поиска или черновика, независимый от встроенного механизма и внешнего HTTP-браузера.</summary>
/// <remarks>The desktop draft calls RunAsync with trusted context and an adapter that returns an owned View lease.
/// Its terminal result applies once only while that draft generation remains current. Edit/close calls Invalidate;
/// a late HTTP/stdio reply cannot modify a subsequent draft. Runtime work is serialized by LatestOperation.
/// Presentation context is captured for state/apply/View disposal; caller awaits every task. Broker remains borrowed.</remarks>
public sealed class WebSelectionViewModel(WebSelectionBroker broker) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation operation = new();
    private WebSelectionSession? current;
    private bool busy, closed, hasError;
    private WebSelectionState? outcome;
    private string status = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Истина при открытии текущего черновика или ожидании конечного веб-выбора.</summary>
    public bool IsBusy { get => busy; private set => Set(ref busy, value); }
    /// <summary>Безопасное видимое состояние ожидания, отмены, истечения срока или ошибки без диагностики страницы и транспорта.</summary>
    public string Status { get => status; private set => Set(ref status, value); }
    /// <summary>Истина после ошибки адаптера или проверки, чтобы владелец черновика мог сообщить о ней, а не считать отменой.</summary>
    public bool HasError { get => hasError; private set => Set(ref hasError, value); }
    /// <summary>Последний конечный результат Application или null до завершения либо после ошибки адаптера.</summary>
    public WebSelectionState? Outcome { get => outcome; private set => Set(ref outcome, value); }
    /// <summary>Открывает принадлежащую адаптеру форму выбора, затем применяет разрешённый конечный выбор к зафиксированному текущему черновику.</summary>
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
    /// <summary>Немедленно делает текущий черновик и сеанс недействительными; ни один канал обратных вызовов не может сохранить прежнее намерение.</summary>
    public void Invalidate() { operation.Cancel(); current?.Cancel(); Status = "Выбор отменён."; }
    /// <summary>Отменяет и дожидается принадлежащего модели процесса и View до закрытия владельца черновика; не освобождает общего посредника.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; Invalidate(); await operation.DisposeAsync(); PropertyChanged = null; }
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; PropertyChanged?.Invoke(this, new(name)); }
}
