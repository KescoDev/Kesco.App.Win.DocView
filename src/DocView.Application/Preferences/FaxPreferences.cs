namespace DocView.Application;

/// <summary>Исходные фильтры факсов подтверждённого оператора; значения по умолчанию существуют только в памяти.</summary>
public sealed record FaxPreferences(bool IncomingUnsavedOnly = true, bool OutgoingUnsavedOnly = false);

/// <summary>Только два исходных поля представления; без инициализации, повторов и подстановки реального источника.</summary>
public interface IFaxPreferenceStore
{
    /// <summary>Читает существующую строку подтверждённого оператора; отсутствие сопоставления является ошибкой.</summary>
    Task<FaxPreferences> ReadAsync(CancellationToken token);
    /// <summary>Подтверждает обновление одного изменённого поля; возвращает false при отсутствии существующего сопоставления.</summary>
    Task<bool> SaveAsync(FaxPreferences original, FaxPreferences next, CancellationToken token);
}

/// <summary>Необязательное подключение существующего владельца языка и источника для интеграции факсов.</summary>
public interface IOperatorFaxPreferences
{
    /// <summary>Реальный либо явно демонстрационный источник, без подмены одного другим при ошибке.</summary>
    IFaxPreferenceStore FaxPreferences { get; }
}
