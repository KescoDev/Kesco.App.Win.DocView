namespace DocView.Application;

/// <summary>Исходные настройки сообщений оператора; поля БД со значением null используют прежние значения по умолчанию только в памяти.</summary>
public sealed record MessagePreferences(bool NotifyMessage = true, int ReadTimeout = 5000,
    bool DeleteConfirm = true, bool GotoNext = true, bool MessageOnEndSign = true, byte ReadOnEndWork = 2)
{
    /// <summary>Проверяет исходный трёхпозиционный выбор завершения работы; неположительное время отключает автоматическое прочтение.</summary>
    public void Validate() { if (ReadOnEndWork > 2) throw new ArgumentOutOfRangeException(nameof(ReadOnEndWork)); }
}

/// <summary>Граница исходного представления оператора; без начальных значений, дополнительных полей и автоматических повторов.</summary>
public interface IMessagePreferenceStore
{
    /// <summary>Читает существующую строку подтверждённого оператора; отсутствие сопоставления — ошибка, а не повод сохранить значения по умолчанию.</summary>
    Task<MessagePreferences> ReadAsync(CancellationToken token);
    /// <summary>Однократно записывает явно изменённые исходные поля; false означает отсутствие изменённой существующей строки.</summary>
    Task<bool> SaveAsync(MessagePreferences original, MessagePreferences next, CancellationToken token);
}

/// <summary>Необязательное типизированное подключение общих настроек через существующий источник языка оператора.</summary>
public interface IOperatorMessagePreferences
{
    /// <summary>Та же явная граница реального и демонстрационного источников, что у хранилища языка, без резервной подмены.</summary>
    IMessagePreferenceStore MessagePreferences { get; }
}
