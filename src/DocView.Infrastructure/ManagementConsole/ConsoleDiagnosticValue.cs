namespace DocView.Infrastructure;

/// <summary>Отдельные ограниченные исходное и защищённое представления. Локальный файл использует свои правила; экспорт и почта — Protected.</summary>
public sealed record ConsoleDiagnosticValue(string Raw, string Protected)
{
    /// <summary>Только разрешённое форматирование текущей консоли видит это текстовое представление.</summary>
    public override string ToString() => Raw;
}
