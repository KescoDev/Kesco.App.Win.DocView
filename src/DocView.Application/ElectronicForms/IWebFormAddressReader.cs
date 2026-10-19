namespace DocView.Application;

/// <summary>Исходные ключи URLsDALC в базе документов.</summary>
public enum WebFormAddressKind { ElectronicForm = 11, PersonSelector = 21, EmployeeSelector = 22, EmployeeProfile = 60 }

/// <summary>Читает фактический URI формы из исходной таблицы БД, не открывая страницу.</summary>
public interface IWebFormAddressReader
{
    /// <summary>Отсутствующие строки остаются недоступными; адрес рабочей среды не выдумывается.</summary>
    Task<Uri?> ReadAsync(WebFormAddressKind kind, CancellationToken token);
}
