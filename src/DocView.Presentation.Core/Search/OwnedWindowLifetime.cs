using System.Runtime.ExceptionServices;

namespace DocView.Presentation.Core;

/// <summary>Наблюдает фактическое закрытие и завершение операций одного собственного окна, восстанавливает вызывающего даже при ошибке.</summary>
/// <remarks>All ports run on the presentation context. The completion port includes actual Closed and drain.
/// Normal user close and owner close join one observation; no second resource disposal or write is started.
/// Release receives the sticky reconciliation requirement before a read-only refresh, and update runs on every outcome.</remarks>
public sealed class OwnedWindowLifetime(Func<Task> completion, Func<Task> close,
    Func<bool> requiresRefresh, Action<bool> release, Func<Task> refresh, Action update)
{
    private Task? observation, closeTask;
    private Exception? closeFailure;

    /// <summary>Один сохранённый исход, включая освобождение, сверку и восстановление состояния вызывающего.</summary>
    public Task Completion => observation ??= ObserveAsync();

    /// <summary>Сохраняемое намерение обновления переживает ошибку очистки или чтения сверки.</summary>
    public bool RequiresRefresh { get; private set; }

    /// <summary>Однократно запрашивает собственное закрытие и возвращает то же наблюдение, что и для обычного закрытия пользователем.</summary>
    public Task CloseAsync()
    {
        var observed = Completion;
        closeTask ??= CloseCoreAsync();
        return observed;
    }

    private async Task CloseCoreAsync()
    {
        try { await close(); }
        catch (Exception error) { closeFailure = error; }
    }

    private async Task ObserveAsync()
    {
        var failures = new List<Exception>();
        void Record(Exception error)
        {
            // И завершение, и закрытие могут выявить одну ошибку завершения; наблюдаем её как один исход.
            if (!failures.Any(previous => ReferenceEquals(previous, error))) failures.Add(error);
        }
        try { await completion(); } catch (Exception error) { Record(error); }
        await (closeTask ??= CloseCoreAsync());
        if (closeFailure is { } failure) Record(failure);
        try { RequiresRefresh |= requiresRefresh(); } catch (Exception error) { Record(error); }
        try { release(RequiresRefresh); } catch (Exception error) { Record(error); }
        try { if (RequiresRefresh) await refresh(); }
        catch (Exception error) { Record(error); }
        finally { try { update(); } catch (Exception error) { Record(error); } }
        if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1) throw new AggregateException(failures);
    }
}
