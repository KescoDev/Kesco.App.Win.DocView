using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>B11 exact-origin property persistence; DataAccess alone owns connections, readers, transactions and SQL diagnostics.</summary>
/// <remarks>SQL2008R2 syntax, original writable views/triggers and server audit. A write uses one serializable batch
/// inside the executor's transaction, compares full baseline, rechecks type/country/selection facts and returns canonical
/// post-trigger state. No implicit retry. Production SQL2008R2 runtime and complete B11 acceptance are pending.</remarks>
public sealed class SqlDocumentPropertyStore(ITransactionalDatabaseExecutor database) : IDocumentPropertyStore
{
    /// <inheritdoc />
    public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
    {
        var values = Parameters(context, documentId, out var prelude, out var filter);
        var rows = await database.QueryAsync<PropertyRow>("Properties.Read", DocumentPropertySql.Actor + prelude +
            "DECLARE @PropertyOutcome int=1;" + DocumentPropertySql.Snapshot(context, filter), values, token).ConfigureAwait(false);
        return Snapshot(rows, documentId);
    }

    /// <inheritdoc />
    public async Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token)
    {
        ValidateSelection(draft.EditablePersonIds);
        var values = Parameters(context, documentId, out var prelude, out var filter);
        values["NewType"] = draft.Values.TypeId; values["PersonsXml"] = Selection(draft.EditablePersonIds);
        var rows = await database.QueryAsync<FactRow>("Properties.Facts", DocumentPropertySql.Actor + prelude + $"""
            IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) RETURN;
            """ + DocumentPropertySql.Selections + """
            SELECT ISNULL(t.КодТипаДокумента,0) AS TypeId,CONVERT(bit,CASE WHEN t.NameExist=1 THEN 1 ELSE 0 END) AS HasCustomName,
              @Country AS CountryConfirmationRequired,@PersonsAuthorized AS PersonsAuthorized
            FROM(SELECT 1 AS Anchor) a LEFT JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента=@NewType;
            """, values, token).ConfigureAwait(false);
        var row = rows.SingleOrDefault();
        return row is null ? null : new(row.TypeId, row.HasCustomName, row.CountryConfirmationRequired, row.PersonsAuthorized);
    }

    /// <inheritdoc />
    public async Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token)
    {
        if (context != review.Context || review.Original.AllowedFields != DocumentPropertyFields.All || !review.Validation.IsValid)
            return new(DocumentPropertyWriteOutcome.Denied);
        ValidateSelection(review.Draft.EditablePersonIds);
        var original = review.Original;
        if (original.Persons.IsDefault || original.Persons.Length > 1024 || original.Signatures.IsDefault || original.Signatures.Length > 4096)
            throw new ArgumentException("Invalid property baseline.", nameof(review));
        var values = Parameters(context, original.DocumentId, out var prelude, out var filter);
        AddExpected(values, original);
        var candidate = review.Validation.Candidate;
        DateTime? newDate = candidate.Date == original.Values.Date ? original.PersistedDate : candidate.Date?.ToDateTime(TimeOnly.MinValue);
        Put(values, "New", candidate, newDate);
        values["PersonsXml"] = Selection(review.Draft.EditablePersonIds);
        values["ExpectedHasName"] = review.Facts.HasCustomName; values["ExpectedCountry"] = review.Facts.CountryConfirmationRequired;
        var sql = "SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;" + DocumentPropertySql.Actor + DocumentPropertySql.WriteLocks + DocumentPropertySql.AuthorityLocks(context) + prelude + $"""
            IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) RETURN;
            IF ({DocumentPropertySql.Allowed(context)})<>127 RETURN;
            DECLARE @PropertyOutcome int=0;
            """ + DocumentPropertySql.Compare + $"""
            IF @PropertyOutcome=2 BEGIN {DocumentPropertySql.Snapshot(context, filter)} RETURN; END;
            """ + DocumentPropertySql.Selections + $"""
            IF @PersonsAuthorized=0 OR NOT EXISTS(SELECT 1 FROM @Selected) OR
              NOT EXISTS(SELECT 1 FROM dbo.ТипыДокументов WHERE КодТипаДокумента=@NewType AND
                CASE WHEN NameExist=1 THEN 1 ELSE 0 END=@ExpectedHasName) OR @Country<>@ExpectedCountry
              BEGIN SET @PropertyOutcome=4; {DocumentPropertySql.Snapshot(context, filter)} RETURN; END;
            """ + DocumentPropertySql.ReadonlyGuard + $"""
            IF @PropertyOutcome=3 BEGIN {DocumentPropertySql.Snapshot(context, filter)} RETURN; END;
            """ + DocumentPropertySql.Write + DocumentPropertySql.Snapshot(context, filter, receipt: true);
        IReadOnlyList<PropertyRow> rows;
        try { rows = await database.WriteAsync<PropertyRow>("Properties.Save", sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentPropertyException(error.OperationId.ToString(), error.CommitOutcomeUnknown); }
        if (rows.Count == 0) return new(DocumentPropertyWriteOutcome.Denied);
        var snapshot = Snapshot(rows, original.DocumentId)!;
        if (!Enum.IsDefined(typeof(DocumentPropertyWriteOutcome), rows[0].Outcome)) throw new InvalidDataException("Invalid property outcome.");
        return new((DocumentPropertyWriteOutcome)rows[0].Outcome, snapshot);
    }

    /// <summary>Shared B11 provider helper for exact-origin read parameters; returned values contain no connection/transaction.</summary>
    internal static Dictionary<string, object?> Parameters(DocumentReadContext context, int documentId, out string prelude, out string filter)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        var values = new Dictionary<string, object?> { ["DocumentId"] = documentId };
        (prelude, filter) = DocumentReadSql.For(context, values); return values;
    }

    /// <summary>Binds complete original metadata/person/signature revisions for property and signature conditional batches.</summary>
    internal static void AddExpected(Dictionary<string, object?> values, DocumentPropertySnapshot original)
    {
        Put(values, "Expected", original.Values, original.PersistedDate);
        values["ExpectedActor"] = original.ActorId; values["ExpectedSavedBy"] = original.SavedBy; values["ExpectedSavedAt"] = original.SavedAt;
        values["ExpectedModifiedBy"] = original.ModifiedBy; values["ExpectedModifiedAt"] = original.ModifiedAt;
        values["ExpectedData"] = original.HasElectronicData; values["ExpectedAutoNumber"] = original.AutoNumberMode;
        values["ExpectedOriginalHasName"] = original.HasCustomName;
        values["ExpectedPersonsXml"] = Persons(original.Persons); values["ExpectedSignaturesXml"] = Signatures(original.Signatures);
    }

    private static void Put(Dictionary<string, object?> values, string prefix, DocumentPropertyValues fields, DateTime? date)
    {
        if (fields.TypeId <= 0 || fields.Name is null || fields.Number is null || fields.Description is null ||
            fields.Name.Length > 100 || fields.Number.Length > 50 || fields.Description.Length > 500 || date?.Year < 1753)
            throw new ArgumentException("Invalid persisted property values.", nameof(fields));
        values[prefix + "Type"] = fields.TypeId; values[prefix + "Name"] = fields.Name; values[prefix + "Number"] = fields.Number;
        values[prefix + "Date"] = date; values[prefix + "Protection"] = fields.Protected; values[prefix + "Description"] = fields.Description;
    }

    private static void ValidateSelection(ImmutableArray<int> people)
    {
        if (people.IsDefault || people.Length > 1024 || people.Any(x => x <= 0) || people.Distinct().Count() != people.Length)
            throw new ArgumentException("Invalid property person selection.", nameof(people));
    }

    private static string Selection(ImmutableArray<int> people) => new XElement("Persons", people.Select(x =>
        new XElement("P", new XAttribute("Id", x)))).ToString(SaveOptions.DisableFormatting);

    private static string Persons(ImmutableArray<DocumentPropertyPerson> people) => new XElement("Persons", people.Select(x =>
        new XElement("P", new XAttribute("Id", x.Id), new XAttribute("PersonId", x.PersonId), new XAttribute("Position", x.Position),
            new XAttribute("ModifiedBy", x.ModifiedBy), new XAttribute("ModifiedAt", Stamp(x.ModifiedAt))))).ToString(SaveOptions.DisableFormatting);

    private static string Signatures(ImmutableArray<DocumentPropertySignature> signatures) => new XElement("Signatures", signatures.Select(x =>
        new XElement("S", new XAttribute("Id", x.Id), Attribute("ImageId", x.ImageId), new XAttribute("ActorId", x.ActorId),
            new XAttribute("EmployeeForId", x.EmployeeForId), new XAttribute("SignedAt", Stamp(x.SignedAt)), new XAttribute("Kind", x.Kind),
            Attribute("StampId", x.StampId), Attribute("Page", x.Page), Attribute("X", x.X), Attribute("Y", x.Y),
            Attribute("Zoom", x.Zoom), Attribute("Rotation", x.Rotation)))).ToString(SaveOptions.DisableFormatting);

    private static XAttribute? Attribute(string name, int? value) => value is { } number ? new(name, number) : null;
    private static string Stamp(DateTime value) => value.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture);

    /// <summary>Reads bounded provider-generated XML with prohibited DTDs; rows remain detached from disposed SQL resources.</summary>
    internal static ImmutableArray<T> Parse<T>(string xml, string root, string item, int maximum, Func<XElement, T> map)
    {
        using var input = new StringReader(xml);
        using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2_097_152 });
        var document = XDocument.Load(reader); if (document.Root?.Name != root) throw new InvalidDataException("Invalid property snapshot XML.");
        var elements = document.Root.Elements(item).Take(maximum + 1).ToArray();
        if (elements.Length > maximum) throw new InvalidDataException("Property snapshot exceeds the editor limit.");
        return elements.Select(map).ToImmutableArray();
    }

    /// <summary>Materializes detached property/signature read rows; complete stage stores share this exact bounded revision mapping.</summary>
    internal static DocumentPropertySnapshot? Snapshot(IReadOnlyList<PropertyRow> rows, int documentId)
    {
        if (rows.Count == 0) return null;
        if (rows.Count != 1 || rows[0].DocumentId != documentId) throw new InvalidDataException("Invalid property snapshot scope.");
        var r = rows[0];
        var people = Parse(r.PersonsXml, "Persons", "P", 1024, x => new DocumentPropertyPerson((int)x.Attribute("Id")!,
            (int)x.Attribute("PersonId")!, (byte)(int)x.Attribute("Position")!, (int)x.Attribute("ModifiedBy")!,
            (DateTime)x.Attribute("ModifiedAt")!, (int)x.Attribute("SignatureProtected")! == 1));
        var signatures = Parse(r.SignaturesXml, "Signatures", "S", 4096, x => new DocumentPropertySignature((int)x.Attribute("Id")!,
            (int?)x.Attribute("ImageId"), (int)x.Attribute("ActorId")!, (int)x.Attribute("EmployeeForId")!, (DateTime)x.Attribute("SignedAt")!,
            (byte)(int)x.Attribute("Kind")!, (int?)x.Attribute("StampId"), (int?)x.Attribute("Page"), (int?)x.Attribute("X"),
            (int?)x.Attribute("Y"), (int?)x.Attribute("Zoom"), (int?)x.Attribute("Rotation")));
        return new(r.DocumentId, r.ActorId, new(r.TypeId, r.Name, r.Number,
            r.PersistedDate is { } date ? DateOnly.FromDateTime(date) : null, r.Protected, r.Description), r.PersistedDate,
            r.SavedBy, r.ModifiedBy, r.ModifiedAt, r.SavedAt, people, signatures, r.HasElectronicData, r.HasCustomName, r.AutoNumberMode, (DocumentPropertyFields)r.AllowedFields);
    }

    private sealed record FactRow(int TypeId, bool HasCustomName, bool CountryConfirmationRequired, bool PersonsAuthorized);
    /// <summary>SQL projection contract reused by the B11 signature projection; never leaves the provider assembly.</summary>
    internal class PropertyRow
    {
        public int Outcome { get; set; }
        public int DocumentId { get; set; }
        public int ActorId { get; set; }
        public int TypeId { get; set; }
        public string Name { get; set; } = "";
        public string Number { get; set; } = "";
        public DateTime? PersistedDate { get; set; }
        public bool Protected { get; set; }
        public string Description { get; set; } = "";
        public int SavedBy { get; set; }
        public DateTime SavedAt { get; set; }
        public int ModifiedBy { get; set; }
        public DateTime ModifiedAt { get; set; }
        public bool HasElectronicData { get; set; }
        public bool HasCustomName { get; set; }
        public int AutoNumberMode { get; set; }
        public int AllowedFields { get; set; }
        public string PersonsXml { get; set; } = "";
        public string SignaturesXml { get; set; } = "";
    }
}
