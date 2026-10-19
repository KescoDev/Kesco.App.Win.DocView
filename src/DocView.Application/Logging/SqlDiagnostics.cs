using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DocView.Application;

/// <summary>Фаза границы, выбранная исполнителем SQL; добровольная отмена не является превышением времени.</summary>
public enum SqlDiagnosticKind
{
    /// <summary>Ошибка открытия соединения.</summary>
    Connection,
    /// <summary>Ошибка команды или процедуры.</summary>
    Execution,
    /// <summary>Истёк срок соединения или команды.</summary>
    Timeout
}

/// <summary>Постоянное имя операции от исполнителя, без текста SQL, параметров и значений соединения.</summary>
public sealed record SqlDiagnostic(string DatabaseKey, SqlDiagnosticKind Kind, string Operation, string CommandType,
    int Number, int State, int Severity, string ProviderType, int HResult, string Reason)
{
    /// <inheritdoc />
    public override string ToString() => $"SqlDiagnostic({DatabaseKey}, {Kind}, {Number})";
}
/// <summary>Отделённый снимок с защищёнными секретами после допуска сеанса; отпечаток содержит только хеш.</summary>
public sealed record AdmittedSqlDiagnostic(SqlDiagnostic Diagnostic, long Suppressed, string Fingerprint)
{
    /// <inheritdoc />
    public override string ToString() => $"AdmittedSqlDiagnostic({Diagnostic.DatabaseKey}, {Diagnostic.Kind})";
}
/// <summary>Общий интерфейс исполнителя SQL; исходные исключение и результат остаются его ответственностью.</summary>
public interface ISqlDiagnosticPublisher
{
    /// <summary>True при допуске, false при подавлении или остановке; операцию БД не повторяет.</summary>
    bool Publish(SqlDiagnostic diagnostic);
}
/// <summary>Ошибка поставщика из замкнутого набора уже принадлежит допуску SQL текущего запуска, включая подавленный дубликат.</summary>
public interface ISqlDiagnosticFailure
{
    /// <summary>Внешнее журналирование ошибки не должно обходить допуск SQL; исходные исключение и результат не меняются.</summary>
    bool SqlDiagnosticPublished { get; }
}
/// <summary>Управляемая подписка интерфейса; отключённые уведомления не запрещают запись журнала.</summary>
public interface ISqlDiagnosticNotifications
{
    /// <summary>Обработчики ставят ограниченную доставку в очередь без синхронного ожидания интерфейса.</summary>
    event Action<AdmittedSqlDiagnostic>? Notification;
}

/// <summary>Один потокобезопасный допуск текущего запуска перед журналами и интерфейсом; без таймера, повтора и вытеснения активных ключей.</summary>
public sealed class SqlDiagnosticSession : ISqlDiagnosticPublisher, ISqlDiagnosticNotifications, IDisposable
{
    private sealed class Entry(long timestamp) { public long Timestamp = timestamp; public long Suppressed; }
    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
    private readonly TimeProvider time;
    private readonly Action<AdmittedSqlDiagnostic> log;
    private readonly Func<string, string> protect;
    private readonly bool showNotifications;
    private readonly bool readable;
    private readonly int capacity;
    private bool closed;
    private long saturated, deliveryFailures;
    /// <summary>Новые отпечатки отклоняются, пока ограниченный кэш содержит только активные ключи.</summary>
    public long SaturatedCount { get { lock (gate) return saturated; } }
    /// <summary>Наблюдаемые ошибки приёмника и представления; не заменяют исходную ошибку SQL.</summary>
    public long DeliveryFailureCount { get { lock (gate) return deliveryFailures; } }
    /// <inheritdoc />
    public event Action<AdmittedSqlDiagnostic>? Notification;
    /// <summary>Управляет монотонным допуском одного запуска; protect удаляет секреты до вычисления хеша и хранения.</summary>
    public SqlDiagnosticSession(Action<AdmittedSqlDiagnostic> log, Func<string, string> protect, bool showNotifications = true,
        TimeProvider? clock = null, int capacity = 4096, bool disableAnonymization = true)
    {
        ArgumentNullException.ThrowIfNull(log); ArgumentNullException.ThrowIfNull(protect);
        if (capacity is < 1 or > 8192) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.log = log; this.protect = protect; this.showNotifications = showNotifications; readable = disableAnonymization; time = clock ?? TimeProvider.System; this.capacity = capacity;
    }
    /// <inheritdoc />
    public bool Publish(SqlDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (diagnostic.DatabaseKey is not ("DS_user" or "DS_doc" or "DS_person" or "DS_buh") || !Enum.IsDefined(diagnostic.Kind) ||
            !Stable(diagnostic.Operation) || !Stable(diagnostic.CommandType) || !Stable(diagnostic.ProviderType))
            throw new ArgumentException("Invalid SQL diagnostic contract.");
        string protectedReason = protect(diagnostic.Reason);
        if (protectedReason.Length > 8192) protectedReason = protectedReason[..8192];
        var safe = diagnostic with { Reason = protectedReason };
        string reason = Regex.Replace(safe.Reason.Trim(), @"\s+", " ", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", safe.DatabaseKey,
            safe.Kind, safe.Operation, safe.CommandType, safe.Number, safe.State, safe.Severity, safe.ProviderType, safe.HResult, reason))));
        // Обратные вызовы последовательны относительно закрытия и приёма; должны только ставить работу в очередь, не вызывая интерфейс синхронно.
        lock (gate)
        {
            if (closed) return false;
            // Файл фиксирует каждую фактическую публикацию. Пауза применяется только к уведомлению человека.
            try { log(new(readable ? safe : safe with { Reason = "[REDACTED]" }, 0, fingerprint)); }
            catch { deliveryFailures++; }
            long now = time.GetTimestamp(), suppressed = 0;
            if (entries.TryGetValue(fingerprint, out var entry))
            {
                if (time.GetElapsedTime(entry.Timestamp, now) < TimeSpan.FromSeconds(30)) { entry.Suppressed++; return false; }
                suppressed = entry.Suppressed; entry.Suppressed = 0; entry.Timestamp = now;
            }
            else
            {
                if (entries.Count >= capacity)
                {
                    foreach (string expired in entries.Where(pair => time.GetElapsedTime(pair.Value.Timestamp, now) >= TimeSpan.FromSeconds(30)).Select(pair => pair.Key).ToArray()) entries.Remove(expired);
                    if (entries.Count >= capacity) { saturated++; return false; }
                }
                entries.Add(fingerprint, new(now));
            }
            var admitted = new AdmittedSqlDiagnostic(readable ? safe : safe with { Reason = "[REDACTED]" }, suppressed, fingerprint);
            if (showNotifications && Notification is { } notify)
                foreach (Action<AdmittedSqlDiagnostic> handler in notify.GetInvocationList())
                    try { handler(admitted); } catch { deliveryFailures++; }
            return true;
        }
    }
    private static bool Stable(string? value) => value is { Length: >= 1 and <= 160 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-');
    /// <summary>Останавливает новую доставку, очищает состояние запуска и отключает подписчиков.</summary>
    public void Dispose() { lock (gate) { closed = true; entries.Clear(); Notification = null; } }
}
