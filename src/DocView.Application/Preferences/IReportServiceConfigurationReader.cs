namespace DocView.Application;

/// <summary>Original Documents URL configuration; no network probe or default endpoint is implied.</summary>
public interface IReportServiceConfigurationReader
{
    /// <summary>Reads the original ReportingServiceURL value, independently of a print-template row.</summary>
    Task<string?> ReadReportingServiceUrlAsync(CancellationToken token);
}
