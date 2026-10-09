using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>The exact five source fn_ПечатныеФормы row fields, without invented version/language/image identity.</summary>
public sealed record ElectronicFormPrintTemplate(int FormId, string Name, string Url, byte PrintType, short PaperSize)
{
    /// <summary>Checks bounded source data; unsupported print type is a capability refusal, not a guessed renderer.</summary>
    public void Validate()
    {
        if (FormId <= 0 || Name is null || Name.Length > 100 || Url is not { Length: > 0 and <= 300 })
            throw new ArgumentException("Invalid original electronic-form print template.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(ElectronicFormPrintTemplate);
}

/// <summary>Actual visible document/electronic-data revision and returned source templates under the captured actor/origin.</summary>
public sealed record ElectronicFormPrintFacts(DocumentReadContext Origin, DocumentPropertySnapshot Document,
    DateTime DataModifiedAt, int DataModifiedBy, ImmutableArray<ElectronicFormPrintTemplate> Templates)
{
    /// <summary>Checks native source shape. Template membership/read authority authorizes original eform print independently of Email.</summary>
    public void Validate()
    {
        if (Origin is null or SimulatorDocumentContext || Document is null || Document.DocumentId <= 0 || Document.ActorId <= 0 ||
            !Document.HasElectronicData || DataModifiedAt.Year < 1753 || DataModifiedBy < 0 || Templates.IsDefault || Templates.Length > 64 ||
            Templates.Any(template => template is null) || Templates.Select(template => template.FormId).Distinct().Count() != Templates.Length)
            throw new ArgumentException("Invalid captured electronic-form print facts.");
        foreach (var template in Templates) template.Validate();
    }
    /// <summary>Compares real document/data revision and only the selected actual row; catalog ordering is not a server version.</summary>
    public bool Matches(ElectronicFormPrintFacts current, ElectronicFormPrintTemplate selected) => current is not null &&
        Origin == current.Origin && Document.HasSameRevision(current.Document) && DataModifiedAt == current.DataModifiedAt &&
        DataModifiedBy == current.DataModifiedBy && current.Templates.SingleOrDefault(template => template.FormId == selected.FormId) == selected;
    /// <inheritdoc />
    public override string ToString() => nameof(ElectronicFormPrintFacts);
}

/// <summary>Original current-user source reader; no printer, audit, file or external web side effect.</summary>
public interface IElectronicFormPrintFactsReader
{
    /// <summary>Null after disappearance/revocation or missing electronic data; empty catalog is a configured capability issue.</summary>
    Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext origin, int documentId, int actorId, CancellationToken token);
}

/// <summary>Bounded original Report2005 renderer command, detached from SQL/read-origin and document financial data.</summary>
/// <remarks>VersionFingerprint binds actual parent source metadata; it is not an invented database version column.</remarks>
public sealed record ElectronicFormReportCommand(Guid ScopeId, int DocumentId, int FormId, string VersionFingerprint,
    string ReportPath, string Endpoint, ImmutableArray<string> AllowedOrigins, string DateTimeParameter, short PaperSize)
{
    /// <summary>Validates the original logical report path and trusted explicit HTTP endpoint before any network/process work.</summary>
    public void Validate()
    {
        if (ScopeId == Guid.Empty || DocumentId <= 0 || FormId <= 0 || VersionFingerprint is not { Length: 64 } ||
            !VersionFingerprint.All(char.IsAsciiHexDigit) || ReportPath is not { Length: > 0 and <= 300 } || !ReportPath.StartsWith('/') ||
            ReportPath.Any(char.IsControl) || DateTimeParameter is not { Length: > 0 and <= 128 } || DateTimeParameter.Any(char.IsControl) ||
            AllowedOrigins.IsDefaultOrEmpty || AllowedOrigins.Length > 64 || AllowedOrigins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsolutePath != "/") ||
            !Uri.TryCreate(Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("http" or "https") ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || !AllowedOrigins.Any(origin =>
                string.Equals(new Uri(origin).GetLeftPart(UriPartial.Authority), endpoint.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Unavailable or untrusted original Report2005 contract.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(ElectronicFormReportCommand);
}

/// <summary>Actual owned renderer output, bound to source and held until all print borrows finish.</summary>
public interface IElectronicFormPrintArtifact : IAsyncDisposable
{
    /// <summary>Actual source template/document fingerprint echoed by the owned renderer.</summary>
    string VersionFingerprint { get; }
    /// <summary>Real local import registration of the produced private rendition; never an archive image ID.</summary>
    Guid RegistrationId { get; }
    /// <summary>Inspected immutable rendition owned by the existing artifact provider.</summary>
    IEditingArtifactLease Lease { get; }
    /// <summary>Actual native renderer's paper/margin observations. Null only for explicitly composed controlled ports.</summary>
    ElectronicFormRenderReceipt? RenderReceipt => null;
}

/// <summary>Typed real renderer adapter; unsupported HTML/absent report endpoint remains explicit before printing.</summary>
public interface IElectronicFormPrintRenderer
{
    /// <summary>Produces one actual owned rendition under the exact captured source; no printer/audit is touched.</summary>
    Task<IElectronicFormPrintArtifact> RenderAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, CancellationToken token);
}
