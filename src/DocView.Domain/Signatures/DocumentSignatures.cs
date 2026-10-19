using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Persisted signature meanings; values are the original server contract, not UI button order.</summary>
public enum DocumentSignatureKind : byte
{
    /// <summary>Ordinary approval, valid for an image or electronic form.</summary>
    Primary = 0,
    /// <summary>Completed work on an electronic form; never an image signature.</summary>
    Final = 1,
    /// <summary>Annulment of a specific image; never a document-wide form operation.</summary>
    Annul = 2,
    /// <summary>Image stamp with an authorized stamp definition and page geometry.</summary>
    Stamp = 100,
    /// <summary>Image mark for internal use with its original actor-only removal policy.</summary>
    Internal = 101
}

/// <summary>Captured signing target; image ID null means the actual electronic form, never an invented image.</summary>
public sealed record DocumentSignatureScope(DocumentReadContext Origin, int DocumentId, int? ImageId);

/// <summary>Persisted approval or creator/editor display row returned by the original signature presentation contract.</summary>
/// <remarks>IDs -1/0 are audit rows, Kind null, never removable or history entries. Personal captions are display-only
/// and must not enter operational logs. Actual revision/geometry is in the property baseline.</remarks>
public sealed record DocumentSignatureRow(int Id, int ActorId, int EmployeeForId, DateTime At,
    DocumentSignatureKind? Kind, string Caption, string ActorCaption, string EmployeeForCaption, bool CanRemove);

/// <summary>Authorized signer/substitute choice; identity never replaces the authenticated actual actor.</summary>
public sealed record DocumentSignatureEmployee(int Id, string Caption);

/// <summary>One immutable exact-origin signing review, including provider-owned opaque content/transaction revisions.</summary>
/// <remarks>Opaque revisions are concurrency tokens only; never display, deserialize in UI or log them. Provider
/// compares full content/confirmation-transaction values before dispatch, not only timestamps; it does not promise atomic CAS. Electronic content
/// and image metadata remain distinct. Financial count includes only rows that this form confirms (DIV-073).</remarks>
public sealed record DocumentSignatureSnapshot(DocumentSignatureScope Scope, DocumentPropertySnapshot Properties,
    string ContentRevision, string FinancialRevision, int ConfirmationTransactionCount,
    ImmutableArray<DocumentSignatureRow> Rows, ImmutableArray<DocumentSignatureEmployee> Employees, short AddCapability)
{
    /// <summary>Determines whether the original procedure permits this semantic action on this exact content scope.</summary>
    public bool CanAdd(DocumentSignatureKind kind) => Properties.AllowedFields == DocumentPropertyFields.All &&
        !Properties.Signatures.IsDefault && Properties.Signatures.Length < 4096 && kind switch
        {
            DocumentSignatureKind.Primary => AddCapability is 0 or 1 or 2,
            DocumentSignatureKind.Final => Scope.ImageId is null && AddCapability == 1,
            DocumentSignatureKind.Annul => Scope.ImageId is not null && AddCapability == 2,
            // Original stamp adapter enforces its own definition/geometry permission in B12 and in server triggers.
            DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal => Scope.ImageId is not null,
            _ => false
        };

    /// <summary>Compares business/capability revisions while excluding translated employee/display captions.</summary>
    public bool HasSameRevision(DocumentSignatureSnapshot other) => Scope == other.Scope && Properties.HasSameRevision(other.Properties) &&
        ContentRevision == other.ContentRevision && FinancialRevision == other.FinancialRevision &&
        ConfirmationTransactionCount == other.ConfirmationTransactionCount && AddCapability == other.AddCapability &&
        !Rows.IsDefault && !other.Rows.IsDefault && Rows.Select(x => (x.Id, x.ActorId, x.EmployeeForId, x.At, x.Kind, x.CanRemove))
            .SequenceEqual(other.Rows.Select(x => (x.Id, x.ActorId, x.EmployeeForId, x.At, x.Kind, x.CanRemove))) &&
        !Employees.IsDefault && !other.Employees.IsDefault && Employees.Select(x => x.Id).SequenceEqual(other.Employees.Select(x => x.Id));
}

/// <summary>Geometry for an image stamp/internal mark; coordinates follow original image page/zoom semantics, not WPF pixels.</summary>
public sealed record DocumentSignatureGeometry(int? StampId, int Page, int X, int Y, int Zoom, int Rotation);

/// <summary>Captured signer/options; no trusted server timestamp or actual-actor override is accepted.</summary>
public sealed record DocumentSignatureIntent(DocumentSignatureKind Kind, int EmployeeForId, bool SendMessage,
    bool RemoveFromWork, DocumentSignatureGeometry? Geometry = null);

/// <summary>Pure input checks used before calling the guarded signature port; final restrictions remain server-owned.</summary>
public static class DocumentSignatureRules
{
    /// <summary>Validates ordinary/form/image kinds, current substitute membership and optional original stamp geometry.</summary>
    public static bool CanAdd(DocumentSignatureSnapshot snapshot, DocumentSignatureIntent intent)
    {
        if (!Enum.IsDefined(intent.Kind) || !snapshot.CanAdd(intent.Kind) || snapshot.Employees.IsDefault ||
            !snapshot.Employees.Any(x => x.Id == intent.EmployeeForId)) return false;
        // Source chooser offers sign-and-remove only for the actual actor, not its substitute buttons.
        if (intent.RemoveFromWork && intent.EmployeeForId != snapshot.Properties.ActorId) return false;
        if (intent.Kind is not (DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal)) return intent.Geometry is null;
        // Source accepts signed coordinates/angles; stamp insertion chooses its actual angle on the server.
        // B12 rendering clips/transforms geometry without introducing a different persisted-coordinate contract.
        return intent.Geometry is { } g && g.Page > 0 && g.Zoom > 0 &&
            (intent.Kind == DocumentSignatureKind.Stamp ? g.StampId is > 0 : g.StampId is null);
    }

    /// <summary>Allows a captured real removable row; financial removal is explicit and valid only for a final form signature.</summary>
    public static bool CanRemove(DocumentSignatureSnapshot snapshot, int signatureId, bool removeConfirmationTransactions)
    {
        var row = snapshot.Rows.IsDefault ? null : snapshot.Rows.SingleOrDefault(x => x.Id == signatureId);
        if (snapshot.Properties.AllowedFields != DocumentPropertyFields.All || signatureId <= 0 || row?.CanRemove != true) return false;
        bool finalForm = snapshot.Scope.ImageId is null && row.Kind == DocumentSignatureKind.Final;
        if (removeConfirmationTransactions && !finalForm) return false;
        return !finalForm || snapshot.ConfirmationTransactionCount == 0 || removeConfirmationTransactions;
    }
}
