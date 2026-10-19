namespace DocView.Application;

/// <summary>Ранее допустимый тип каталога больше не существует; отличается от повреждённой иерархии и ошибки поставщика.</summary>
/// <remarks>Navigation may try a captured ancestor under unchanged filters. Other access/cancellation failures
/// must remain errors and must not be converted into a broader archive context.</remarks>
public sealed class CatalogPathUnavailableException : Exception
{
    /// <summary>Создаёт безопасный результат отсутствия пути без текста SQL и названий из БД.</summary>
    public CatalogPathUnavailableException() : base("The catalog type no longer exists.") { }
}
