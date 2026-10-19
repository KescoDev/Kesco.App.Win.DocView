using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Закрытая классификация уже завершённого чтения сведений; не содержит исключения поставщика и исходного сообщения.</summary>
public enum OutputFactsReadStatus
{
    /// <summary>Владелец завершил текущее наблюдение; предметная модель всё ещё проверяет точный состав и актуальность.</summary>
    Completed,
    /// <summary>Владелец не смог установить текущие сведения; старые снимки не дают разрешения планировать операцию.</summary>
    Unavailable,
    /// <summary>Истёк срок ввода-вывода владельца; повторная попытка и успешное пустое наблюдение не подразумеваются.</summary>
    TimedOut
}

/// <summary>Неизменный результат завершённого ввода-вывода от будущего владельца источника, без нового интерфейса чтения или поставщика.</summary>
/// <remarks>Actual reads, their finite deadline, concurrency and artifact lifetime belong to the integrator.
/// User cancellation must propagate as cancellation, not be translated into Unavailable or TimedOut.
/// A failed read cannot carry partial current rows. This value has no output/audit/settings side effect.</remarks>
public sealed class OutputFactsReadResult
{
    private OutputFactsReadResult(OutputFactsReadStatus status, ImmutableArray<OutputItemFacts> facts)
    { Status = status; Facts = facts; }

    /// <summary>Отличает завершённые наблюдения от ошибок зависимости и истечения срока.</summary>
    public OutputFactsReadStatus Status { get; }
    /// <summary>Точные текущие строки при завершении; пустые строки ошибочного чтения не подтверждают полномочия.</summary>
    public ImmutableArray<OutputItemFacts> Facts { get; }

    /// <summary>Фиксирует завершённые наблюдения; неверный, неинициализированный и пустой состав дополнительно проверяет предметная модель.</summary>
    public static OutputFactsReadResult Completed(ImmutableArray<OutputItemFacts> facts) => new(OutputFactsReadStatus.Completed, facts);
    /// <summary>Представляет ошибку чтения сведений без сообщений поставщика и подстановки запасных прав.</summary>
    public static OutputFactsReadResult Unavailable() => new(OutputFactsReadStatus.Unavailable, []);
    /// <summary>Представляет истечение срока чтения сведений, не добавляя автоматических повторов.</summary>
    public static OutputFactsReadResult TimedOut() => new(OutputFactsReadStatus.TimedOut, []);
}

/// <summary>Минимальная синхронная проверка неизменных исходных данных и завершённых свежих наблюдений в слое приложения.</summary>
/// <remarks>The future B14 owner invokes this after genuine facts I/O, and rechecks again before release.
/// Calls can overlap: all state is local/immutable and no resource, queue or external effect is owned here.
/// No Task.Run or asynchronous reader is fabricated for this bounded CPU-only projection. No input content
/// or refusal details are logged. Duplicate transport submission must be serialized by the release owner.</remarks>
public static class OutputPlanReview
{
    /// <summary>Сохраняет типизированные отказы предметной модели по вводу, правам и актуальности; непрочитанные текущие сведения требуют проверки.</summary>
    /// <param name="selection">Exact immutable UI capture; never replaced with a newly read editor snapshot.</param>
    /// <param name="factsRead">Completed source-owner I/O outcome; failures cannot reuse captured authorization.</param>
    /// <param name="cancellationToken">Caller cancellation, checked before computation and before returning its result.</param>
    /// <returns>A detached plan/refusal; even Valid is not permission for an external effect.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested; no plan/output effect is published by this method.</exception>
    public static OutputPlanResult Review(OutputSelection selection, OutputFactsReadResult factsRead,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (factsRead is null)
            return OutputPlanResult.Refuse(OutputPlanStatus.InvalidSelection, OutputPlanIssue.InvalidShape);
        var result = OutputPlanBuilder.Build(selection,
            factsRead.Status == OutputFactsReadStatus.Completed ? factsRead.Facts : default);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
}
