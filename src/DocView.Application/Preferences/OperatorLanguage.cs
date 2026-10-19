using System.Globalization;

namespace DocView.Application;

/// <summary>Язык, предлагаемый прежним каталогом языков сотрудников; название является серверными данными.</summary>
public sealed record OperatorLanguageOption(string Code, string Caption);

/// <summary>Совместимая с источником граница языка в области SID подтверждённого оператора.</summary>
/// <remarks>Reads do not write defaults. Save changes only the original employee-language field;
/// a failed/unknown outcome must be reread, never automatically retried. Owners await every operation.</remarks>
public interface IOperatorLanguageStore
{
    /// <summary>Читает разрешённый каталог без перевода его названий.</summary>
    Task<IReadOnlyList<OperatorLanguageOption>> ReadOptionsAsync(CancellationToken token);
    /// <summary>Читает текущий язык сотрудника; null означает отсутствие сопоставления SID, а не запись значения по умолчанию.</summary>
    Task<string?> ReadAsync(CancellationToken token);
    /// <summary>Выполняет одно явное исходное обновление; false означает отсутствие изменённых строк сотрудников.</summary>
    Task<bool> SaveAsync(string code, CancellationToken token);
}

/// <summary>Поддерживаемые культуры интерфейса, отдельные от запасного названия SQL и неизменных форматов передачи.</summary>
public static class OperatorLanguage
{
    /// <summary>Распознаёт RU, EN и ET без принудительного преобразования неизвестных значений источника.</summary>
    public static bool IsSupported(string? code) => code is "ru" or "en" or "et";
    /// <summary>Возвращает явную культуру форматирования и интерфейса; общее значение процесса по умолчанию не меняет.</summary>
    public static CultureInfo Culture(string code) => CultureInfo.GetCultureInfo(code switch
    {
        "ru" => "ru-RU", "en" => "en-GB", "et" => "et-EE",
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    });
}
