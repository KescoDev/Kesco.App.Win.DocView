namespace DocView.Domain;

/// <summary>Directory sections of legacy SelectTypeDialog; these are independent of archive document filters.</summary>
public enum DocumentTypeLookupSection
{
    /// <summary>Every localized named document type.</summary>
    All,
    /// <summary>Immediate children of a selected type, without recursive expansion.</summary>
    Children,
    /// <summary>Other children of the same unnamed synonym parent.</summary>
    Similar
}

/// <summary>Explicit detached result of the type chooser; selecting it does not authorize document access.</summary>
/// <param name="Entry">Positive directory identity and its observed localized caption.</param>
/// <param name="Descendants">Include descendants when the search executes against the authoritative directory.</param>
/// <param name="Similar">Include the catalog's similar types at search execution.</param>
public sealed record DocumentTypeLookupChoice(LookupEntry Entry,bool Descendants,bool Similar);
