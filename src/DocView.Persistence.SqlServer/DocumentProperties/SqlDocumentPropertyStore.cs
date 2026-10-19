using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Сохранение свойств точного источника; только DataAccess владеет соединениями, чтением, транзакциями и диагностикой SQL.</summary>
/// <remarks>SQL2008R2 syntax and original vwДокументы/vwЛицаДокументов write targets. Full-revision/rights checks are
/// read-only preflights, followed by separate original autocommit commands and independent receipts under the central SQL timeout.
/// Server triggers own normalization/audit/rights. Partial effects are retained in safe exceptions; no outer
/// transaction, set-based person insertion or retry. Production SQL2008R2 runtime remains a separate gate.</remarks>
public sealed class SqlDocumentPropertyStore(INonTransactionalDatabaseExecutor database) : IDocumentPropertyStore
{
    /// <inheritdoc />
    public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
    {
        var values = Parameters(context, documentId, out var prelude, out var filter);
        var rows = await database.QueryAsync<PropertyRow>("Properties.Read", DocumentPropertySql.Actor + prelude +
            """
                DECLARE @PropertyOutcome int = 1;
                """ + DocumentPropertySql.Snapshot(context, filter), values, token).ConfigureAwait(false);
        return Snapshot(rows, documentId);
    }

    /// <inheritdoc />
    public async Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token)
    {
        ValidateSelection(draft.EditablePersonIds);
        var values = Parameters(context, documentId, out var prelude, out var filter);
        values["NewType"] = draft.Values.TypeId; values["PersonsXml"] = Selection(draft.EditablePersonIds);
        var rows = await database.QueryAsync<FactRow>("Properties.Facts", DocumentPropertySql.Actor + prelude + $$"""
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = @DocumentId
                AND ({{filter}}))
            RETURN;
            """ + DocumentPropertySql.Selections + """
                SELECT ISNULL (t.КодТипаДокумента, 0) AS TypeId,
                CONVERT (bit, CASE WHEN t.NameExist = 1 THEN 1
                    ELSE 0
                    END) AS HasCustomName,
                @Country AS CountryConfirmationRequired,
                @PersonsAuthorized AS PersonsAuthorized
                FROM (
                    SELECT 1 AS Anchor) a
                LEFT
                JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = @NewType;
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
        var candidate = review.Validation.Candidate;
        var current = await ReadAsync(context, original.DocumentId, token).ConfigureAwait(false);
        if (current is null || current.ActorId != original.ActorId || current.AllowedFields != DocumentPropertyFields.All)
            return new(DocumentPropertyWriteOutcome.Denied);
        if (!original.HasSameRevision(current)) return new(DocumentPropertyWriteOutcome.Conflict, current);
        var facts = await ReadFactsAsync(context, original.DocumentId, review.Draft, token).ConfigureAwait(false);
        if (facts is null) return new(DocumentPropertyWriteOutcome.Denied);
        var validation = DocumentPropertyRules.Review(current, review.Draft, facts, DateOnly.FromDateTime(DateTime.Today));
        if (facts != review.Facts || !validation.IsValid || validation.Candidate != candidate)
            return new(DocumentPropertyWriteOutcome.ReviewRequired, current);
        bool metadataChanged = candidate != current.Values;
        var selected = review.Draft.EditablePersonIds;
        bool personsChanged = !current.Persons.Where(person => person.Position == 0 && !person.SignatureProtected)
            .Select(person => person.PersonId).ToHashSet().SetEquals(selected);
        if (personsChanged && selected.IsEmpty && current.Persons.Any(person => person.Position == 0 && person.SignatureProtected))
            return new(DocumentPropertyWriteOutcome.ReviewRequired, current);
        if (!metadataChanged && !personsChanged) return new(DocumentPropertyWriteOutcome.Unchanged, current);
        var confirmed = DocumentPropertyConfirmedSteps.None; bool dispatched = false;
        var receiptOrigin = ReceiptOrigin(context, original.DocumentId);
        try
        {
            if (metadataChanged)
            {
                token.ThrowIfCancellationRequested();
                DateTime? newDate = candidate.Date == original.Values.Date ? original.PersistedDate : candidate.Date?.ToDateTime(TimeOnly.MinValue);
                var values = new Dictionary<string, object?>
                {
                    ["DocID"] = original.DocumentId,
                    ["TypeID"] = candidate.TypeId,
                    ["Name"] = candidate.Name,
                    ["Number"] = candidate.Number,
                    ["Protected"] = candidate.Protected ? (byte)1 : (byte)0,
                    ["Descr"] = candidate.Description
                };
                if (newDate is { } date) values["Date"] = date;
                string sql = $$"""
                    UPDATE vwДокументы SET КодТипаДокумента = @TypeID,
                    НазваниеДокумента = @Name,
                    НомерДокумента = @Number,
                    ДатаДокумента = {{(newDate is null ? "NULL" : "@Date")}},
                    Защищен = @Protected,
                    Описание = @Descr
                    WHERE КодДокумента = @DocID;
                    SELECT 1 AS Responded;
                    """;
                dispatched = true;
                RequireResponse(await database.ExecuteNonAtomicAsync<WriteResponse>("Properties.Metadata", sql, values, token).ConfigureAwait(false));
                var after = await ObserveAsync(receiptOrigin, original.DocumentId, original.ActorId, "Properties.Metadata.Receipt").ConfigureAwait(false);
                // Исходная процедура вставки и обновления нормализует только пробелы SQL в сохраняемом номере.
                string number = candidate.TypeId is 2140 or 2144 ? candidate.Number.Replace(" ", "", StringComparison.Ordinal) : candidate.Number;
                var normalized = candidate with { Number = number.Trim(' ') };
                if (after.Values != normalized || after.PersistedDate != newDate ||
                    !current.Persons.SequenceEqual(after.Persons) || !current.Signatures.SequenceEqual(after.Signatures))
                    throw new InvalidDataException("Metadata receipt does not match the original action.");
                current = after; confirmed |= DocumentPropertyConfirmedSteps.Metadata;
            }
            if (personsChanged)
            {
                token.ThrowIfCancellationRequested();
                var latest = await ReadAsync(receiptOrigin, original.DocumentId, token).ConfigureAwait(false);
                if (latest is null || !current.HasSameRevision(latest)) throw new InvalidDataException("Intermediate property authority changed.");
                var command = DocumentPersonSql.Build(original.DocumentId, selected);
                dispatched = true;
                RequireResponse(await database.ExecuteNonAtomicAsync<WriteResponse>("Properties.Persons", command.Sql, command.Values, token).ConfigureAwait(false));
                var after = await ObserveAsync(receiptOrigin, original.DocumentId, original.ActorId, "Properties.Persons.Receipt").ConfigureAwait(false);
                if (!SameMetadata(current, after) || !current.Signatures.SequenceEqual(after.Signatures) ||
                    selected.Any(id => !after.Persons.Any(person => person.PersonId == id)) ||
                    after.Persons.Any(person => person.Position == 0 && !person.SignatureProtected && !selected.Contains(person.PersonId)) ||
                    current.Persons.Where(person => person.Position != 0 || person.SignatureProtected).Any(person => !after.Persons.Contains(person)))
                    throw new InvalidDataException("Persons receipt does not match the original action.");
                current = after; confirmed |= DocumentPropertyConfirmedSteps.Persons;
            }
            return new(DocumentPropertyWriteOutcome.Saved, current);
        }
        catch (DocumentPropertyException) { throw; }
        catch (Exception error) when (dispatched)
        {
            string reference = error is DatabaseFailureException failure ? failure.OperationId.ToString("N") : Guid.NewGuid().ToString("N");
            throw new DocumentPropertyException(reference, true, confirmed);
        }
    }

    /// <summary>Наблюдает нормальное исходное завершение независимо от поздней отмены вызывающей стороны; исходный ответ записи не является достоверным подтверждением.</summary>
    private async Task<DocumentPropertySnapshot> ObserveAsync(DocumentReadContext origin, int id, int actorId, string operation)
    {
        // Независимое подтверждение SQL использует срок ожидания исполнителя, переживая позднюю отмену вызывающего.
        var values = Parameters(origin, id, out var prelude, out var filter);
        var rows = await database.QueryAsync<PropertyRow>(operation, DocumentPropertySql.Actor + prelude +
            """
                DECLARE @PropertyOutcome int = 1;
                """ + DocumentPropertySql.Snapshot(origin, filter), values, CancellationToken.None).ConfigureAwait(false);
        var after = Snapshot(rows, id);
        return after is not null && after.ActorId == actorId && after.AllowedFields == DocumentPropertyFields.All ? after :
            throw new InvalidDataException("Original property operation lacks an authorized receipt.");
    }

    /// <summary>Действие может изменить фильтры навигации; Work и Shared не получают расширенных полномочий квитанции.</summary>
    private static DocumentReadContext ReceiptOrigin(DocumentReadContext origin, int id) => origin switch
    { CatalogDocumentContext or SearchResultsContext => new DocumentNodeContext(id), _ => origin };

    /// <summary>Триггеры лиц управляют своими строками; метаданные документа и сведения подписей должны остаться неизменными.</summary>
    private static bool SameMetadata(DocumentPropertySnapshot before, DocumentPropertySnapshot after) =>
        before.Values == after.Values && before.PersistedDate == after.PersistedDate && before.SavedBy == after.SavedBy &&
        before.SavedAt == after.SavedAt && before.ModifiedBy == after.ModifiedBy && before.ModifiedAt == after.ModifiedAt &&
        before.HasElectronicData == after.HasElectronicData && before.HasCustomName == after.HasCustomName && before.AutoNumberMode == after.AutoNumberMode;

    /// <summary>Только полный нормальный ответ каждого исходного оператора разрешает независимое наблюдение квитанции.</summary>
    private static void RequireResponse(IReadOnlyList<WriteResponse> rows)
    { if (rows.Count != 1 || rows[0].Responded != 1) throw new InvalidDataException("Missing original property response."); }

    private sealed record WriteResponse(int Responded);

    /// <summary>Общее вспомогательное средство поставщиков для параметров чтения точного источника; результат не содержит соединения и транзакции.</summary>
    internal static Dictionary<string, object?> Parameters(DocumentReadContext context, int documentId, out string prelude, out string filter)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        var values = new Dictionary<string, object?> { ["DocumentId"] = documentId };
        (prelude, filter) = DocumentReadSql.For(context, values); return values;
    }

    /// <summary>Связывает полные исходные версии метаданных, лиц и подписей для условных наборов свойств и подписей.</summary>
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

    /// <summary>Читает ограниченный XML поставщика с запрещёнными DTD; строки отделены от освобождённых ресурсов SQL.</summary>
    internal static ImmutableArray<T> Parse<T>(string xml, string root, string item, int maximum, Func<XElement, T> map)
    {
        using var input = new StringReader(xml);
        using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2_097_152 });
        var document = XDocument.Load(reader); if (document.Root?.Name != root) throw new InvalidDataException("Invalid property snapshot XML.");
        var elements = document.Root.Elements(item).Take(maximum + 1).ToArray();
        if (elements.Length > maximum) throw new InvalidDataException("Property snapshot exceeds the editor limit.");
        return elements.Select(map).ToImmutableArray();
    }

    /// <summary>Создаёт отделённые строки чтения свойств и подписей; полные хранилища используют это же ограниченное сопоставление версии.</summary>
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
    /// <summary>Контракт SQL-представления, используемый также представлением подписей; не выходит из сборки поставщика.</summary>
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
