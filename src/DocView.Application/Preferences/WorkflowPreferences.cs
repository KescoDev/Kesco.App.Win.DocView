namespace DocView.Application;

/// <summary>Остальные исходные настройки операций оператора; null в периоде обновления означает исходное служебное значение без присваивания.</summary>
public sealed record WorkflowPreferences(bool BarcodeMultipleDocuments = true, bool PersonalMailingListsFirst = true,
    bool ShowNews = false, byte? FolderRefreshMinutes = null, string PersonPrinter = "")
{
    /// <summary>Ограничивает исходное имя принтера; не устанавливает устройство и не предоставляет доступ.</summary>
    public void Validate() { if (PersonPrinter is null || PersonPrinter.Length > 512 || PersonPrinter.Any(char.IsControl)) throw new InvalidDataException("Invalid printer preference."); }
}

/// <summary>Только существующее представление настроек; потребители управляют сроками, повторным чтением после неопределённой записи и временем жизни.</summary>
public interface IWorkflowPreferenceStore
{
    /// <summary>Читает существующую строку подтверждённого оператора без запуска исходного инициализатора.</summary>
    Task<WorkflowPreferences> ReadAsync(CancellationToken token);
    /// <summary>Одно явное обновление изменённых полей; null в FolderRefreshMinutes не присваивает значение полю.</summary>
    Task<bool> SaveAsync(WorkflowPreferences original, WorkflowPreferences next, CancellationToken token);
}

/// <summary>Необязательный источник, доступный через существующее явное подключение реального или демонстрационного хранилища языка.</summary>
public interface IOperatorWorkflowPreferences
{
    /// <summary>Источник без подстановки реальной реализации; само получение интерфейса не запускает операцию.</summary>
    IWorkflowPreferenceStore WorkflowPreferences { get; }
}
