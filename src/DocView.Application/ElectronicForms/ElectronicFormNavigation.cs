using DocView.Domain;

namespace DocView.Application;

/// <summary>Authorized electronic-data existence and type-specific navigation template; never the form's contents.</summary>
public sealed record ElectronicFormMetadata(int DocumentId,int TypeId,bool HasElectronicData,bool HasImages,string UrlTemplate);

/// <summary>Exact-origin read of electronic form metadata, independent of browser controls and web transport.</summary>
public interface IElectronicFormReader
{
    /// <summary>Returns null after origin/document revocation; an empty template is a configured-capability issue, not an empty image.</summary>
    Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context,int documentId,CancellationToken token);
}

/// <summary>Typed browser navigation intent built from trusted document metadata and owned presentation state.</summary>
/// <remarks>No form saving or document signing is authorized by this request. Ports perform their independent business checks.</remarks>
public sealed record ElectronicFormNavigation(ElectronicFormMetadata Metadata,Guid Subscription,bool IsMainWindow,
    bool ShowWebPanel,Uri? SettingsFallback,IReadOnlySet<string> AllowedOrigins)
{
    /// <summary>Only an authorized document reader can grant its database template's exact origin; never grants fallback origins.</summary>
    public bool AuthorizeDocumentTypeOrigin { get; init; }
}

/// <summary>Pure navigation adapter replacing legacy query-string replacement; it performs no network or UI work.</summary>
public interface IElectronicFormNavigationPolicy
{
    /// <summary>Creates an allowed HTTP(S) form URL or rejects unavailable/unsafe configuration before browser startup.</summary>
    Uri Resolve(ElectronicFormNavigation navigation);
}
