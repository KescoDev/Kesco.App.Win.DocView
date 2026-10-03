using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Tests;

/// <summary>B11 source business contracts: readonly preservation, explicit warnings, retained person roles and full revisions.</summary>
public sealed class DocumentPropertyRulesTests
{
    internal static readonly DateTime Audit = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
    internal static readonly DateOnly Today = new(2026, 10, 3);
    internal static DocumentPropertySnapshot Snapshot(int type = 10) => new(1, 1, new(type, "Title", "AB-123", Today, false, "Description"),
        Today.ToDateTime(new(12, 34)), 1, 1, Audit, Audit,
        [new(1, 11, 0, 1, Audit, false), new(2, 12, 0, 1, Audit, false)], [], false, true, 0, DocumentPropertyFields.All);
    internal static DocumentPropertyDraft Draft(DocumentPropertySnapshot snapshot) => new(snapshot.Values, snapshot.Values.Name.Length > 0,
        snapshot.Values.Number.Length == 0, snapshot.Persons.Where(x => x.Position == 0 && !x.SignatureProtected).Select(x => x.PersonId).Distinct().ToImmutableArray());
    internal static DocumentPropertySignature Signature(byte kind) => new(30, 10, 1, 1, Audit, kind, null, null, null, null, null, null);
    internal static DocumentPropertyFacts Facts(int type = 10) => new(type, true, false, true);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(100)]
    public void OrdinarySignaturesLockRequisitesButRetainDescriptionAndPersons(byte kind)
    {
        var original = Snapshot() with { Signatures = [Signature(kind)] };
        Assert.Equal(DocumentPropertyFields.Description | DocumentPropertyFields.Persons, DocumentPropertyRules.EditableFields(original, Facts()));
        var unchanged = DocumentPropertyRules.Review(original, Draft(original), Facts(), Today);
        Assert.True(unchanged.IsValid); Assert.Equal(original.Values, unchanged.Candidate);
        var forged = Draft(original) with { Values = original.Values with { Name = "", Number = "", Date = null, Protected = true, TypeId = 20 }, UseCustomName = false };
        var invalid = DocumentPropertyRules.Review(original, forged, Facts(20), Today);
        Assert.Contains(DocumentPropertyIssue.ReadOnlyChanged, invalid.Errors); Assert.Equal(original.Values.Name, invalid.Candidate.Name);
    }

    [Fact]
    public void InternalMarkRetainsServerTypeNumberDateLocksAndAllowsNameProtection()
    {
        var original = Snapshot() with { Signatures = [Signature(101)] };
        Assert.Equal(DocumentPropertyFields.Name | DocumentPropertyFields.Protection | DocumentPropertyFields.Description | DocumentPropertyFields.Persons,
            DocumentPropertyRules.EditableFields(original, Facts()));
        var draft = Draft(original) with { Values = original.Values with { Name = "Changed", Protected = true } };
        Assert.True(DocumentPropertyRules.Review(original, draft, Facts(), Today).IsValid);
        Assert.Contains(DocumentPropertyIssue.ReadOnlyChanged, DocumentPropertyRules.Review(original, draft with { NoNumber = true }, Facts(), Today).Errors);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void ElectronicDataLocksTypeAndOnlyAutomaticModeTwoLocksNumber(int mode, bool numberEditable)
    {
        var original = Snapshot() with { HasElectronicData = true, AutoNumberMode = mode };
        var fields = DocumentPropertyRules.EditableFields(original, Facts());
        Assert.False(fields.HasFlag(DocumentPropertyFields.Type)); Assert.Equal(numberEditable, fields.HasFlag(DocumentPropertyFields.Number));
        Assert.True(fields.HasFlag(DocumentPropertyFields.Date));
    }

    [Theory]
    [InlineData(100, 50, 500, true)]
    [InlineData(101, 50, 500, false)]
    [InlineData(100, 51, 500, false)]
    [InlineData(100, 50, 501, false)]
    public void PersistedFieldLimitsAreInclusiveAndSourceDraftIsNotMutated(int name, int number, int description, bool valid)
    {
        var original = Snapshot(); var draft = Draft(original) with { Values = original.Values with { Name = new('x', name), Number = new('1', number), Description = new('x', description) } };
        var result = DocumentPropertyRules.Review(original, draft, Facts(), Today);
        Assert.Equal(valid, result.IsValid); Assert.Equal(name, draft.Values.Name.Length);
    }

    [Theory]
    [InlineData(1753, true)]
    [InlineData(1752, false)]
    [InlineData(1, false)]
    public void DateRespectsExistingSqlDatetimeRange(int year, bool valid)
    {
        var original = Snapshot(); var draft = Draft(original) with { Values = original.Values with { Date = new(year, 1, 1) } };
        Assert.Equal(valid, DocumentPropertyRules.Review(original, draft, Facts(), Today).IsValid);
        Assert.True(DocumentPropertyRules.Review(original, draft with { Values = draft.Values with { Date = null } }, Facts(), Today).IsValid);
    }

    [Theory]
    [InlineData("", DocumentPropertyIssue.MissingNumber)]
    [InlineData("Letters", DocumentPropertyIssue.NumberWithoutDigits)]
    public void NumberWarningsRequireExplicitDecisionAndNoNumberIsDifferentInput(string number, DocumentPropertyIssue expected)
    {
        var original = Snapshot(); var draft = Draft(original) with { Values = original.Values with { Number = number }, NoNumber = false };
        Assert.Contains(expected, DocumentPropertyRules.Review(original, draft, Facts(), Today).Confirmations);
        var acceptedNoNumber = DocumentPropertyRules.Review(original, draft with { NoNumber = true }, Facts(), Today);
        Assert.Equal("", acceptedNoNumber.Candidate.Number); Assert.DoesNotContain(expected, acceptedNoNumber.Confirmations); Assert.Equal(number, draft.Values.Number);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void UnchangedFutureDateSuppressesWarningOnlyForCurrentLastEditor(bool currentEditor, bool warning)
    {
        var original = Snapshot() with { Values = Snapshot().Values with { Date = Today.AddDays(1) }, PersistedDate = Today.AddDays(1).ToDateTime(new(12, 34)), ModifiedBy = currentEditor ? 1 : 2 };
        Assert.Equal(warning, DocumentPropertyRules.Review(original, Draft(original), Facts(), Today).Confirmations.Contains(DocumentPropertyIssue.FutureDate));
        var changed = Draft(original) with { Values = original.Values with { Date = Today.AddDays(2) } };
        Assert.Contains(DocumentPropertyIssue.FutureDate, DocumentPropertyRules.Review(original, changed, Facts(), Today).Confirmations);
    }

    [Fact]
    public void DerivedAndSignatureProtectedPersonsCannotBeReenteredAsEditableSelections()
    {
        var original = Snapshot() with { Persons = [new(1, 11, 0, 1, Audit, false), new(2, 12, 2, 1, Audit, false), new(3, 13, 0, 1, Audit, true)] };
        var draft = Draft(original) with { EditablePersonIds = [] };
        var retained = DocumentPropertyRules.Review(original, draft, Facts(), Today);
        Assert.True(retained.IsValid); Assert.DoesNotContain(DocumentPropertyIssue.MissingPersons, retained.Errors);
        foreach (int id in new[] { 12, 13 })
            Assert.Contains(DocumentPropertyIssue.InvalidPersons, DocumentPropertyRules.Review(original, draft with { EditablePersonIds = [id] }, Facts(), Today).Errors);
    }

    [Fact]
    public void EmptyMalformedDuplicateAndUnauthorizedPersonSelectionsAreNotWrites()
    {
        var original = Snapshot(); var draft = Draft(original);
        Assert.Contains(DocumentPropertyIssue.MissingPersons, DocumentPropertyRules.Review(original, draft with { EditablePersonIds = [] }, Facts(), Today).Errors);
        foreach (var ids in new ImmutableArray<int>[] { default, [0], [-1], [11, 11] })
            Assert.Contains(DocumentPropertyIssue.InvalidPersons, DocumentPropertyRules.Review(original, draft with { EditablePersonIds = ids }, Facts(), Today).Errors);
        Assert.Contains(DocumentPropertyIssue.InvalidPersons, DocumentPropertyRules.Review(original, draft, Facts() with { PersonsAuthorized = false }, Today).Errors);
    }

    [Fact]
    public void PassportSinglePersonExceptionExistsOnlyInChangedPropertyBranch()
    {
        var original = Snapshot(2167) with { Persons = [new(1, 11, 0, 1, Audit, false)] };
        Assert.Contains(DocumentPropertyIssue.SinglePerson, DocumentPropertyRules.Review(original, Draft(original), Facts(2167), Today).Confirmations);
        var changed = Draft(original) with { Values = original.Values with { Description = "Changed" } };
        Assert.DoesNotContain(DocumentPropertyIssue.SinglePerson, DocumentPropertyRules.Review(original, changed, Facts(2167), Today).Confirmations);
        Assert.Contains(DocumentPropertyIssue.CountryMismatch, DocumentPropertyRules.Review(original, changed, Facts(2167) with { CountryConfirmationRequired = true }, Today).Confirmations);
    }

    [Fact]
    public void TypeFactsReadonlyOriginAndPersonChangesAreIndependentlyValidated()
    {
        var original = Snapshot() with { AllowedFields = DocumentPropertyFields.None }; var draft = Draft(original);
        Assert.True(DocumentPropertyRules.Review(original, draft, Facts(), Today).IsValid);
        Assert.Contains(DocumentPropertyIssue.ReadOnlyChanged, DocumentPropertyRules.Review(original, draft with { EditablePersonIds = [11] }, Facts(), Today).Errors);
        Assert.Contains(DocumentPropertyIssue.InvalidType, DocumentPropertyRules.Review(original, draft, Facts(20), Today).Errors);
    }

    [Fact]
    public void RevisionComparesRawDatesAuditPersonsAndSignatureGeometryNotArrayIdentity()
    {
        var original = Snapshot() with { Signatures = [Signature(101)] };
        Assert.True(original.HasSameRevision(original with { Persons = original.Persons.ToArray().ToImmutableArray(), Signatures = original.Signatures.ToArray().ToImmutableArray() }));
        Assert.False(original.HasSameRevision(original with { PersistedDate = original.PersistedDate!.Value.AddSeconds(1) }));
        Assert.False(original.HasSameRevision(original with { Persons = [original.Persons[0] with { Position = 2 }, original.Persons[1]] }));
        Assert.False(original.HasSameRevision(original with { Signatures = [original.Signatures[0] with { X = 5 }] }));
        Assert.False(original.HasSameRevision(original with { AllowedFields = DocumentPropertyFields.None }));
    }
}
