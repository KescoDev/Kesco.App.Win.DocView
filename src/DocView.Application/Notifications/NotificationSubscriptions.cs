using System.Net;
using System.Net.Sockets;

namespace DocView.Application;

/// <summary>Каноническая конечная точка IPv4 в исключительном владении приёмника уведомлений до окончания очистки подписки.</summary>
public sealed record NotificationEndpoint
{
    /// <summary>Числовой адрес исходного поля регистрации varchar(15); при сохранении DNS не используется.</summary>
    public string Address { get; }
    /// <summary>Привязанный порт приёмника; ноль не может быть опубликован как конечная точка.</summary>
    public int Port { get; }
    /// <summary>Проверяет существующий контракт хранения IPv4 до вызовов поставщика.</summary>
    public NotificationEndpoint(string address, int port)
    {
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork
            || ip.GetAddressBytes()[0] is 0 or >= 224 || ip.ToString() != address)
            throw new ArgumentException("A canonical unicast IPv4 address is required.", nameof(address));
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        Address = address; Port = port;
    }
}

/// <summary>Исходные условия: 11 — сотрудник, 12 — числовая папка факсов, 14 — документ.</summary>
public sealed record NotificationSubscription
{
    /// <summary>Конечная точка приёмника; вызывающая сторона удерживает привязку сокета до попытки RemoveAsync.</summary>
    public NotificationEndpoint Endpoint { get; }
    /// <summary>Исходное числовое условие маршрутизации; подписки репликации изображений остаются отдельной возможностью.</summary>
    public int Condition { get; }
    /// <summary>Реальный идентификатор сотрудника для 11, числовая папка факсов для 12, идентификатор документа для 14; сохранение перепроверяет полномочия.</summary>
    public int Parameter { get; }
    /// <summary>Фиксирует поддерживаемый неизменный запрос регистрации.</summary>
    public NotificationSubscription(NotificationEndpoint endpoint, int condition, int parameter)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (condition is not (11 or 12 or 14)) throw new ArgumentOutOfRangeException(nameof(condition));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parameter);
        Endpoint = endpoint; Condition = condition; Parameter = parameter;
    }
}

/// <summary>Текущий реальный оператор и явная возможность серверных уведомлений; имитатор сообщает собственную возможность.</summary>
public sealed record NotificationSubscriptionContext(int EmployeeId, bool HasSender);

/// <summary>Независимый от БД интерфейс регистрации; конкретные поставщики используют общую сборку выполнения.</summary>
public interface INotificationSubscriptionStore
{
    /// <summary>Читает подтверждённого реального оператора и доступность отправителя без регистрации; null означает отсутствие единственного оператора.</summary>
    Task<NotificationSubscriptionContext?> GetContextAsync(CancellationToken cancellationToken);
    /// <summary>Атомарно регистрирует или продлевает trust=3. NewSession однократно заменяет устаревшие сведения конечной точки; последующие вызовы обновляют или восстанавливают отсутствующую строку.</summary>
    /// <remarks>Insertion for condition 14 preserves the original document-usage trigger. Renewal does not count another opening.
    /// False means authorization was refused before writes. Exceptions may leave an unknown commit; do not repeat NewSession automatically.</remarks>
    Task<bool> EnsureAsync(NotificationSubscription subscription, bool newSession, CancellationToken cancellationToken);
    /// <summary>Удаляет только совпадающие конечную точку, условие и параметр даже после отзыва доступа к документу; все клиентские регистрации не удаляются.</summary>
    Task RemoveAsync(NotificationSubscription subscription, CancellationToken cancellationToken);
}

/// <summary>Сокет приёма под управлением владельца за независимым от транспорта интерфейсом; обработчики только ставят работу в очередь.</summary>
public interface INotificationReceiver : IAsyncDisposable
{
    /// <summary>Привязанная конечная точка для регистрации SQL; остаётся зарезервированной до освобождения.</summary>
    NotificationEndpoint Endpoint { get; }
    /// <summary>Выполняет один отменяемый цикл приёма. Владелец наблюдает задачу и не должен выполнять работу БД в publish.</summary>
    Task RunAsync(Action<DatabaseNotification> publish, CancellationToken cancellationToken);
}

/// <summary>Создаёт исключительные приёмники; сеансы приложения вызывают это в фоновой очереди, а не диспетчере WPF.</summary>
public interface INotificationReceiverFactory
{
    /// <summary>Передаёт вызывающей стороне владение привязанным приёмником. Исчерпание ресурсов и ошибки привязки наблюдаемы и не вызывают скрытых повторов.</summary>
    INotificationReceiver Create();
}

/// <summary>Безопасная ошибка подписки; учётные данные БД, SQL и сообщения драйвера не пересекают эту границу.</summary>
public sealed class NotificationSubscriptionException(string operationId) : Exception("Notification registration failed.")
{
    /// <summary>Идентификатор связи исходной операции БД, записанной в журнал.</summary>
    public string OperationId { get; } = operationId;
}
