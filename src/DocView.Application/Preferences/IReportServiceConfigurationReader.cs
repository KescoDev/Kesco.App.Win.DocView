namespace DocView.Application;

/// <summary>Исходная конфигурация URL базы документов; не подразумевает сетевую проверку и адрес по умолчанию.</summary>
public interface IReportServiceConfigurationReader
{
    /// <summary>Читает исходное значение ReportingServiceURL независимо от строки шаблона печати.</summary>
    Task<string?> ReadReportingServiceUrlAsync(CancellationToken token);
}
