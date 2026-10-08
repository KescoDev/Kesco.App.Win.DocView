namespace DocView.Application;

/// <summary>Original single-image LogPrint prerequisite, never a Download audit or physical-print receipt.</summary>
public interface IPrintBusinessAudit
{
    /// <summary>Records only original image/computer/printer/reason columns before actual submission.</summary>
    ValueTask<int> CreateAsync(int imageId, string computerName, string printer, string reason, CancellationToken token);
}
