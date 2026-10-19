namespace DocView.Application;

/// <summary>Исходный ChangesURL из URLsDALC базы документов, код 2, без выдуманного запасного адреса.</summary>
public interface IStartupNewsReader
{
    /// <summary>Читает настроенный прежний адрес; переход имеет отдельную явную проверку источника.</summary>
    Task<string?> ReadChangesAddressAsync(CancellationToken token);
}
