using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Собственный непрозрачный выбор локального источника и начальная подсказка вывода; имя файла не попадает в независимое состояние представления.</summary>
/// <remarks>The dialog retains Registration until preparation consumes it or the submitted action actually ends.
/// Disposing it before admission could unregister the source. Disposal never deletes the user's original file.</remarks>
public sealed record DocumentSavePickedSource(IEditingImportRegistration Registration, EditingOutputFormat SuggestedFormat)
{
    /// <summary>Исключает детали реализации регистрации из случайной диагностики записи.</summary>
    public override string ToString() => nameof(DocumentSavePickedSource);
}

/// <summary>Собственные порты взаимодействия рабочего стола для выбора AddDBDoc исходной системы и явных предупреждений создания.</summary>
/// <remarks>WPF/Avalonia adapters own their child dialogs, honor caller cancellation/deadlines and return only
/// after actual close. No file decoding, SQL or save synchronization belongs in these UI interactions.</remarks>
public interface IDocumentSaveInteraction
{
    /// <summary>Возвращает один зарегистрированный выбор пользователя либо null после явной отмены; вызывающий владеет регистрацией.</summary>
    Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token);
    /// <summary>Подтверждает именно зафиксированный список предупреждений; false и отмена не разрешают сохранение.</summary>
    Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token);
}

/// <summary>Наблюдаемые стадии диалога нового документа; отправка с неизвестным исходом выделена в состояние только с действиями восстановления.</summary>
public enum DocumentSaveDialogState
{
    /// <summary>Бездействующий исходный ввод допускает правку; проверка и отправка не выполняются.</summary>
    Editing,
    /// <summary>Диалог загружает исходные настройки, шаблон и текущие значения по умолчанию типа.</summary>
    LoadingDefaults,
    /// <summary>Читаются исходные метаданные Similar для проверяемого кандидата создания.</summary>
    FindingSimilar,
    /// <summary>Один собственный отменяемый диалог выбора ожидает явный локальный источник.</summary>
    ChoosingSource,
    /// <summary>Проверяются текущие сведения о создании и нормализованный кандидат.</summary>
    Reviewing,
    /// <summary>Только этот зафиксированный список предупреждений ожидает явного принятия.</summary>
    Confirming,
    /// <summary>Единственное принятое действие координатора владеет подготовкой и возможной отправкой.</summary>
    Saving,
    /// <summary>Неизвестный или частичный результат; ввод и новая отправка блокируются, доступно точное восстановление.</summary>
    ReconciliationRequired,
    /// <summary>Читаются известные наблюдения операции без повторного выполнения.</summary>
    Recovering,
    /// <summary>Подтверждены ожидаемый механизм, физическое содержимое и все обязательные шаги.</summary>
    Completed,
    /// <summary>Отмена владельца и ожидание завершения команд и регистраций источника завершены.</summary>
    Closed,
    /// <summary>Реквизиты зафиксированы для внешнего владельца получения документов; диалог не отправлял сохранение файла.</summary>
    Captured
}
