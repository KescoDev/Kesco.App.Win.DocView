namespace DocView.Domain;

/// <summary>Legacy search meaning of a signature/stamp record, separate from content completion classification.</summary>
public enum SignatureSearchKind
{
    /// <summary>Any signature type, including stamps and restriction marks, as used by form-signature search.</summary>
    Any,
    /// <summary>Any type except the type-101 restriction mark.</summary>
    ExceptRestriction,
    /// <summary>Document-level type-1 completion signature.</summary>
    Completion,
    /// <summary>Image-level type-2 annulment, optionally combined with document completion.</summary>
    Annulment,
    /// <summary>Type-100 record filtered by stamp identity rather than author.</summary>
    Stamp,
    /// <summary>Type-101 restriction mark filtered by actual author only.</summary>
    Restriction,
    /// <summary>Legacy independent negative annulment rule, with optional form fallback.</summary>
    NotAnnulled,
    /// <summary>At least one authorized image without its own type-101 mark (DIV-027).</summary>
    UnrestrictedImage
}

/// <summary>Which image-reference scope a general signature predicate accepts.</summary>
public enum SignatureSearchScope
{
    /// <summary>Both document and image signatures.</summary>
    Any,
    /// <summary>Only non-null image references.</summary>
    Image,
    /// <summary>Only null image references.</summary>
    Document
}

/// <summary>Bounded B08 signature predicate preserving author/substitution, stamp identity and legacy quantification.</summary>
/// <remarks>Application search passes this to its neutral persistence port. Most employee AND searches allow
/// different signatures; completion/annulment groups require all selected authors on one signature row.
/// Negative list searches negate the positive aggregate, preserving legacy inverted list conjunction.
/// Integrity violations remain visible and are reported independently by the found-set workflow.</remarks>
public sealed class SignatureSearchCriterion : DocumentCriterion
{
    /// <summary>Business selection of records or independent negative rule.</summary>
    public SignatureSearchKind Kind { get; }
    /// <summary>Image/document reference scope for general signature searches.</summary>
    public SignatureSearchScope Scope { get; }
    /// <summary>True requires a matching aggregate; false negates it.</summary>
    public bool Exists { get; }
    /// <summary>Optional employee or stamp identities, copied and deduplicated.</summary>
    public IReadOnlyList<int> Ids { get; }
    /// <summary>Require every selected identity rather than any.</summary>
    public bool RequireAll { get; }
    /// <summary>Optional signature date; omission differs from a missing-date predicate.</summary>
    public DocumentDateCriterion? Date { get; }
    /// <summary>Preserves the legacy Image.NoSign main-image-pointer prerequisite.</summary>
    public bool RequireMainImage { get; }
    /// <summary>Includes the legacy electronic-form completion branch in annulment/not-annulled search.</summary>
    public bool IncludeFormCompletion { get; }
    /// <summary>All selected actors must match the same actual/represented author row rather than separate signatures.</summary>
    public bool OneSignature { get; }

    /// <summary>Captures immutable bounded inputs without SQL, WPF or native signature resources.</summary>
    public SignatureSearchCriterion(SignatureSearchKind kind, SignatureSearchScope scope = SignatureSearchScope.Any,
        bool exists = true, IReadOnlyList<int>? ids = null, bool requireAll = false, DocumentDateCriterion? date = null,
        bool requireMainImage = false, bool includeFormCompletion = false, bool oneSignature = false)
    {
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(scope)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (kind is SignatureSearchKind.NotAnnulled or SignatureSearchKind.UnrestrictedImage &&
            (!exists || ids is { Count: > 0 } || date is not null)) throw new ArgumentException("Independent signature rule has no list/date negation.");
        Kind = kind; Scope = scope; Exists = exists;
        Ids = ids is { Count: > 0 } ? new DocumentIdsCriterion(ids).Ids : Array.Empty<int>();
        RequireAll = requireAll; Date = date; RequireMainImage = requireMainImage;
        IncludeFormCompletion = includeFormCompletion; OneSignature = oneSignature;
    }
}
