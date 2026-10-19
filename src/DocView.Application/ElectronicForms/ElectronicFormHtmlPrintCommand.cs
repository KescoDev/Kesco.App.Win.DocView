using DocView.Domain;

namespace DocView.Application;

/// <summary>Source-backed HTML print URL/explicit orientation contract. Auto requires original orientation probe in an approved renderer.</summary>
public sealed record ElectronicFormHtmlPrintCommand(int DocumentId, int FormId, Uri BaseUrl, Uri FullUrl, PrintOrientation Orientation)
{
    /// <summary>URLs may contain private query data and must never enter incidental diagnostics.</summary>
    public override string ToString() => nameof(ElectronicFormHtmlPrintCommand);
}
