using DocView.Domain;

namespace DocView.Application;

/// <summary>Справочник исторических критериев сотрудников, намеренно отделённый от допустимых получателей сообщений.</summary>
/// <remarks>EmployeeListSearchForm includes source states below 5. Its selected-code name reads do not impose
/// an active-only filter. All calls are read-only, bounded and cancellable; no external HTML service is assumed.</remarks>
public interface ISearchEmployeeReader
{
    /// <summary>Выдаёт страницу совпадений исходного выражения имени с сохранением буквальной пунктуации.</summary>
    Task<LookupPage> ReadSearchEmployeesAsync(EmployeeSearch search, PageRequest page, CancellationToken token);
    /// <summary>Разрешает не более 100 видимых выбранных идентификаторов; отсутствующих сотрудников пропускает, не выдумывая и не заменяя их.</summary>
    Task<IReadOnlyList<LookupEntry>> ReadSearchEmployeeNamesAsync(IReadOnlyList<int> ids, CancellationToken token);
}
