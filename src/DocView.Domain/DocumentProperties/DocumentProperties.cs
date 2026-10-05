using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Independent document-property permissions; a readable origin does not by itself grant editing.</summary>
[Flags]
public enum DocumentPropertyFields
{
    /// <summary>No property mutation is allowed.</summary>
    None = 0,
    /// <summary>Document classification.</summary>
    Type = 1,
    /// <summary>Optional custom name distinct from the type caption.</summary>
    Name = 2,
    /// <summary>Document number and its presentation-only no-number choice.</summary>
    Number = 4,
    /// <summary>Nullable business date.</summary>
    Date = 8,
    /// <summary>Protection against inherited access through document links.</summary>
    Protection = 16,
    /// <summary>Free document description.</summary>
    Description = 32,
    /// <summary>Explicit position-zero person selections, preserving derived roles.</summary>
    Persons = 64,
    /// <summary>All fields, subsequently restricted by signature/data/type policy.</summary>
    All = Type | Name | Number | Date | Protection | Description | Persons
}

/// <summary>Persisted requisites used by property review/CAS; no UI checkbox or computed caption is stored here.</summary>
public sealed record DocumentPropertyValues(int TypeId, string Name, string Number, DateOnly? Date, bool Protected, string Description);

/// <summary>Original person-role revision; position-zero rows are editable while derived/signed facts remain provider protected.</summary>
public sealed record DocumentPropertyPerson(int Id, int PersonId, byte Position, int ModifiedBy, DateTime ModifiedAt, bool SignatureProtected);

/// <summary>Complete signature revision relevant to edit/person protection; geometry is retained for optimistic comparison only.</summary>
public sealed record DocumentPropertySignature(int Id, int? ImageId, int ActorId, int EmployeeForId, DateTime SignedAt,
    byte Kind, int? StampId, int? Page, int? X, int? Y, int? Zoom, int? Rotation);

/// <summary>Bounded immutable authorized edit baseline, including facts that can invalidate permission during review.</summary>
/// <remarks>Provider materializes this for the captured read origin. All arrays are immutable; full equality, not only
/// ModifiedAt, participates in concurrency control. Stores independently recheck it within their owning original
/// provider workflow; a separate read-only preflight does not promise atomic write authority.</remarks>
public sealed record DocumentPropertySnapshot(int DocumentId, int ActorId, DocumentPropertyValues Values,
    DateTime? PersistedDate, int SavedBy, int ModifiedBy, DateTime ModifiedAt, DateTime SavedAt,
    ImmutableArray<DocumentPropertyPerson> Persons, ImmutableArray<DocumentPropertySignature> Signatures,
    bool HasElectronicData, bool HasCustomName, int AutoNumberMode,
    DocumentPropertyFields AllowedFields)
{
    /// <summary>Any signature, including internal-use 101, invokes original server type/number/date restrictions.</summary>
    public bool HasAnySignature => !Signatures.IsDefaultOrEmpty;
    /// <summary>Legacy visual restrictions exclude internal-use 101 but include stamp 100.</summary>
    public bool HasNonInternalSignature => !Signatures.IsDefault && Signatures.Any(x => x.Kind != 101);
    /// <summary>Compares captured property, person and capability facts without relying on array-reference equality.</summary>
    public bool HasSameRevision(DocumentPropertySnapshot other) => DocumentId == other.DocumentId && ActorId == other.ActorId &&
        Values == other.Values && PersistedDate == other.PersistedDate && SavedBy == other.SavedBy &&
        ModifiedBy == other.ModifiedBy && ModifiedAt == other.ModifiedAt && SavedAt == other.SavedAt &&
        HasElectronicData == other.HasElectronicData && HasCustomName == other.HasCustomName && HasAnySignature == other.HasAnySignature &&
        HasNonInternalSignature == other.HasNonInternalSignature && AutoNumberMode == other.AutoNumberMode &&
        AllowedFields == other.AllowedFields && !Persons.IsDefault && !other.Persons.IsDefault && Persons.SequenceEqual(other.Persons) &&
        !Signatures.IsDefault && !other.Signatures.IsDefault && Signatures.SequenceEqual(other.Signatures);
}

/// <summary>Detached property input captured before asynchronous review; changes require a new review and new confirmations.</summary>
public sealed record DocumentPropertyDraft(DocumentPropertyValues Values, bool UseCustomName, bool NoNumber,
    ImmutableArray<int> EditablePersonIds);

/// <summary>Current type/country facts required by legacy confirmation policy, read for exactly this draft.</summary>
/// <remarks>Country confirmation preserves the source current-directory check rather than inferring residence from
/// translated captions or historical person labels. The provider must resolve these facts again before writing.</remarks>
public sealed record DocumentPropertyFacts(int TypeId, bool HasCustomName, bool CountryConfirmationRequired, bool PersonsAuthorized);

/// <summary>Named blocking errors and explicit confirmations from the property workflow.</summary>
public enum DocumentPropertyIssue
{
    /// <summary>Selected document type is absent or invalid.</summary>
    InvalidType,
    /// <summary>Name, number or description exceeds the persisted field limit.</summary>
    FieldTooLong,
    /// <summary>The date cannot be represented by the existing persistence contract.</summary>
    InvalidDate,
    /// <summary>A readonly field differs from its original value.</summary>
    ReadOnlyChanged,
    /// <summary>At least one person is required.</summary>
    MissingPersons,
    /// <summary>Person selections are malformed or contain a derived role.</summary>
    InvalidPersons,
    /// <summary>Explicitly confirm an omitted optional custom name.</summary>
    MissingCustomName,
    /// <summary>Explicitly confirm a future date.</summary>
    FutureDate,
    /// <summary>Choose no-number or return to editing; no implicit save follows cancellation.</summary>
    MissingNumber,
    /// <summary>Choose to keep a letter-only number, use no-number, or cancel.</summary>
    NumberWithoutDigits,
    /// <summary>Explicitly confirm the source single-person warning.</summary>
    SinglePerson,
    /// <summary>Explicitly confirm type/country mismatch.</summary>
    CountryMismatch,
    /// <summary>Explicitly confirm a missing business date in the new-document workflow.</summary>
    MissingDate
}

/// <summary>Pure review result; errors block all writes and confirmations authorize only its captured candidate.</summary>
public sealed record DocumentPropertyValidation(DocumentPropertyValues Candidate, ImmutableArray<DocumentPropertyIssue> Errors,
    ImmutableArray<DocumentPropertyIssue> Confirmations, DocumentPropertyFields EditableFields)
{
    /// <summary>True only when the draft satisfies all blocking rules; confirmations still need explicit acceptance.</summary>
    public bool IsValid => Errors.IsEmpty;
}

/// <summary>Legacy property preflight isolated from controls, SQL, external lookups and the system clock.</summary>
/// <remarks>Used by DocumentPropertyService review/save. Caller supplies current facts and local business day.
/// Original server triggers retain special number/stock/accounting rules and final authority. DIV-068/069 ensure
/// Cancel cannot write and readonly fields never become cleared values during visual reconstruction.</remarks>
public static class DocumentPropertyRules
{
    /// <summary>Restricts editable fields by persisted signature/data facts, independently of WPF control availability.</summary>
    public static DocumentPropertyFields EditableFields(DocumentPropertySnapshot snapshot, DocumentPropertyFacts facts)
    {
        var fields = snapshot.AllowedFields;
        if (snapshot.HasElectronicData || snapshot.HasAnySignature) fields &= ~DocumentPropertyFields.Type;
        if (snapshot.HasAnySignature) fields &= ~(DocumentPropertyFields.Number | DocumentPropertyFields.Date);
        if (snapshot.HasElectronicData && snapshot.AutoNumberMode == 2) fields &= ~DocumentPropertyFields.Number;
        if (snapshot.HasNonInternalSignature) fields &= ~(DocumentPropertyFields.Name | DocumentPropertyFields.Protection);
        if (!facts.HasCustomName) fields &= ~DocumentPropertyFields.Name;
        return fields;
    }

    /// <summary>Evaluates one captured draft without mutating it or consulting external state.</summary>
    public static DocumentPropertyValidation Review(DocumentPropertySnapshot original, DocumentPropertyDraft draft,
        DocumentPropertyFacts facts, DateOnly localToday)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(draft); ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(draft.Values.Name); ArgumentNullException.ThrowIfNull(draft.Values.Number);
        ArgumentNullException.ThrowIfNull(draft.Values.Description);
        var errors = ImmutableArray.CreateBuilder<DocumentPropertyIssue>(); var confirmations = ImmutableArray.CreateBuilder<DocumentPropertyIssue>();
        var before = original.Values; var input = draft.Values; var fields = EditableFields(original, facts);
        var independentFields = EditableFields(original, facts with { HasCustomName = true });
        bool Can(DocumentPropertyFields field) => (fields & field) == field;
        void Locked(DocumentPropertyFields field, bool changed) { if (!Can(field) && changed) errors.Add(DocumentPropertyIssue.ReadOnlyChanged); }
        bool namePermission = (independentFields & DocumentPropertyFields.Name) != 0;
        string name = namePermission ? facts.HasCustomName && draft.UseCustomName ? input.Name.Trim() : "" : before.Name;
        var candidate = input with { Name = name, Number = draft.NoNumber ? "" : input.Number };
        if (input.TypeId <= 0 || facts.TypeId != input.TypeId) errors.Add(DocumentPropertyIssue.InvalidType);
        if (candidate.Name.Length > 100 || candidate.Number.Length > 50 || candidate.Description.Length > 500) errors.Add(DocumentPropertyIssue.FieldTooLong);
        if (candidate.Date is { Year: < 1753 }) errors.Add(DocumentPropertyIssue.InvalidDate);
        Locked(DocumentPropertyFields.Type, candidate.TypeId != before.TypeId);
        if (!namePermission && (input.Name != before.Name || draft.UseCustomName != (before.Name.Length > 0)))
            errors.Add(DocumentPropertyIssue.ReadOnlyChanged);
        Locked(DocumentPropertyFields.Number, candidate.Number != before.Number);
        Locked(DocumentPropertyFields.Date, candidate.Date != before.Date);
        Locked(DocumentPropertyFields.Protection, candidate.Protected != before.Protected);
        Locked(DocumentPropertyFields.Description, candidate.Description != before.Description);
        if (draft.EditablePersonIds.IsDefault || draft.EditablePersonIds.Length > 1024 || draft.EditablePersonIds.Any(x => x <= 0) ||
            draft.EditablePersonIds.Distinct().Count() != draft.EditablePersonIds.Length || original.Persons.IsDefault || !facts.PersonsAuthorized)
            errors.Add(DocumentPropertyIssue.InvalidPersons);
        else
        {
            var derived = original.Persons.Where(x => x.Position != 0 || x.SignatureProtected).Select(x => x.PersonId).ToHashSet();
            if (draft.EditablePersonIds.Any(derived.Contains)) errors.Add(DocumentPropertyIssue.InvalidPersons);
            var previous = original.Persons.Where(x => x.Position == 0 && !derived.Contains(x.PersonId)).Select(x => x.PersonId).Distinct().ToHashSet();
            Locked(DocumentPropertyFields.Persons, !previous.SetEquals(draft.EditablePersonIds));
            int personCount = derived.Union(draft.EditablePersonIds).Count();
            if (original.Persons.Count(x => derived.Contains(x.PersonId)) + draft.EditablePersonIds.Length > 1024)
                errors.Add(DocumentPropertyIssue.InvalidPersons);
            if (personCount == 0) errors.Add(DocumentPropertyIssue.MissingPersons);
            // Preserve the source passport exception only in the changed-property branch.
            if (personCount == 1 && (candidate == before || candidate.TypeId != 2167)) confirmations.Add(DocumentPropertyIssue.SinglePerson);
        }
        if (Can(DocumentPropertyFields.Name) && facts.HasCustomName && candidate.Name.Length == 0 &&
            !(original.ModifiedBy == original.ActorId && input.TypeId == before.TypeId)) confirmations.Add(DocumentPropertyIssue.MissingCustomName);
        if (candidate.Date > localToday && !(original.ModifiedBy == original.ActorId && candidate.Date == before.Date))
            confirmations.Add(DocumentPropertyIssue.FutureDate);
        if (Can(DocumentPropertyFields.Number) && !draft.NoNumber && candidate.Number != before.Number)
        {
            if (candidate.Number.Length == 0) confirmations.Add(DocumentPropertyIssue.MissingNumber);
            else if (!candidate.Number.Any(char.IsDigit)) confirmations.Add(DocumentPropertyIssue.NumberWithoutDigits);
        }
        if (facts.CountryConfirmationRequired) confirmations.Add(DocumentPropertyIssue.CountryMismatch);
        return new(candidate, errors.Distinct().ToImmutableArray(), confirmations.Distinct().ToImmutableArray(), fields);
    }
}
