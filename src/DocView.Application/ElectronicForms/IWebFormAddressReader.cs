namespace DocView.Application;

/// <summary>Original URLsDALC keys in the documents database.</summary>
public enum WebFormAddressKind { ElectronicForm = 11, PersonSelector = 21, EmployeeSelector = 22, EmployeeProfile = 60 }

/// <summary>Reads the actual form URI from the original database table, without opening the page.</summary>
public interface IWebFormAddressReader
{
    /// <summary>Missing rows remain unavailable; no production address is invented.</summary>
    Task<Uri?> ReadAsync(WebFormAddressKind kind, CancellationToken token);
}
