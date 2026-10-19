using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Ограниченная статистика завершённых операций по измеренной длительности без суммирования параллельных интервалов.</summary>
public sealed class OperationStatistics(TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Queue<(OperationObservation Value, long Stamp)> window = new();
    /// <summary>Монотонный интервал наблюдения, независимый от перевода системных часов.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(15);
    /// <summary>Записывает только окончательные наблюдения.</summary>
    public void Add(OperationObservation value)
    {
        Prune(); if (value.Outcome == OperationOutcome.Active || value.Elapsed < TimeSpan.Zero || window.Any(x => x.Value.OperationId == value.OperationId)) return;
        window.Enqueue((value, clock.GetTimestamp())); while (window.Count > 1024) window.Dequeue();
    }
    /// <summary>Сбрасывает только окно измерений этого наблюдателя.</summary>
    public void Reset() => window.Clear();
    /// <summary>Среднее, максимум и 95-й процентиль по операции; отсутствие входных данных обозначается явно.</summary>
    public IReadOnlyList<(string Operation, int Count, double MeanMs, double MaxMs, double P95Ms)> Read()
    {
        Prune(); return window.Select(x => x.Value).GroupBy(x => x.Operation).Select(group =>
        {
            double[] durations = group.Select(x => x.Elapsed.TotalMilliseconds).Order().ToArray();
            return (group.Key, durations.Length, durations.Average(), durations[^1], durations[(int)Math.Ceiling(durations.Length * .95) - 1]);
        }).ToArray();
    }
    /// <summary>Число окончательных исходов в том же ограниченном интервале, включая отмену и превышение времени ожидания.</summary>
    public IReadOnlyList<(string Operation, int Success, int Error, int Cancelled, int Timeout)> Outcomes()
    {
        Prune(); return window.Select(x => x.Value).GroupBy(x => x.Operation).Select(group =>
            (group.Key, group.Count(x => x.Outcome == OperationOutcome.Success), group.Count(x => x.Outcome == OperationOutcome.Error),
                group.Count(x => x.Outcome == OperationOutcome.Cancelled), group.Count(x => x.Outcome == OperationOutcome.Timeout))).ToArray();
    }
    private void Prune()
    { while (window.TryPeek(out var entry) && clock.GetElapsedTime(entry.Stamp) > Interval) window.Dequeue(); }
}
