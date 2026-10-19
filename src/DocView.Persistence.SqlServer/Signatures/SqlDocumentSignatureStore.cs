using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Адаптер подписей с исходной процедурой возможностей, триггерами вставки и удаления и финансовым представлением записи.</summary>
/// <remarks>Read-only full revision/authority preflight, then original separate autocommit commands. No atomic CAS,
/// outer transaction, new column writes or retry. Original dynamic insert/GETUTCDATE/@@IDENTITY and ID-only delete
/// preserve source boundaries. Independent receipts use the central SQL timeout and retain normal late-cancel completion; financial-prefix
/// failures quarantine further writes instead of claiming rollback. SQL2008R2 runtime/production parity unverified.</remarks>
public sealed partial class SqlDocumentSignatureStore(INonTransactionalDatabaseExecutor database) : IDocumentSignatureStore, IDocumentStampPlacementStore
{
    /// <inheritdoc />
    public Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token) => ReadCoreAsync(scope, "Signature.Read", token);

    /// <summary>Использует то же разрешённое представление, различая время чтения и квитанции и внедрённые ошибки стенда.</summary>
    private async Task<DocumentSignatureSnapshot?> ReadCoreAsync(DocumentSignatureScope scope, string operation, CancellationToken token)
    {
        var values = Values(scope, out var prelude, out var filter);
        var sql = DocumentPropertySql.Actor + prelude + Guard(scope, filter) + Revisions + Display +
            """
                DECLARE @PropertyOutcome int = 1;
                """ + DocumentPropertySql.Snapshot(scope.Origin, filter, extraColumns: Columns);
        var rows = await Query<SnapshotRow>(operation, sql, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        return Snapshot(rows.Single(), scope);
    }

    /// <summary>Сопоставляет ограниченные разрешённые проверки и независимые квитанции без раскрытия данных версий поставщика.</summary>
    private static DocumentSignatureSnapshot Snapshot(SnapshotRow row, DocumentSignatureScope scope)
    {
        var properties = SqlDocumentPropertyStore.Snapshot([row], scope.DocumentId)!;
        var display = SqlDocumentPropertyStore.Parse(row.DisplayXml, "Rows", "R", 4098, x => new DocumentSignatureRow(
            (int)x.Attribute("Id")!, (int)x.Attribute("ActorId")!, (int)x.Attribute("EmployeeForId")!, (DateTime)x.Attribute("At")!,
            (int?)x.Attribute("Kind") is { } kind ? (DocumentSignatureKind)kind : null, (string?)x.Attribute("Caption") ?? "",
            (string?)x.Attribute("ActorCaption") ?? "", (string?)x.Attribute("EmployeeForCaption") ?? "", (int)x.Attribute("CanRemove")! != 0));
        var employees = SqlDocumentPropertyStore.Parse(row.EmployeesXml, "Employees", "E", 256,
            x => new DocumentSignatureEmployee((int)x.Attribute("Id")!, (string?)x.Attribute("Caption") ?? ""));
        return new(scope, properties, row.ContentRevision, row.FinancialRevision, row.FinancialCount, display, employees, row.AddCapability);
    }

    /// <inheritdoc />
    public Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token)
    {
        // Штампы требуют точных проверок выбранного изображения и страницы через отдельный порт размещения.
        if (intent.Kind is DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal || !DocumentSignatureRules.CanAdd(expected, intent))
            return Task.FromResult(new DocumentSignatureReceipt(DocumentSignatureOutcome.Denied));
        return Mutate(expected, intent, null, false, token);
    }

    /// <inheritdoc />
    public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int signatureId, bool removeConfirmationTransactions, CancellationToken token)
    {
        if (!DocumentSignatureRules.CanRemove(expected, signatureId, removeConfirmationTransactions))
            return Task.FromResult(new DocumentSignatureReceipt(DocumentSignatureOutcome.Denied));
        return Mutate(expected, null, signatureId, removeConfirmationTransactions, token);
    }

    /// <inheritdoc />
    public async Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token)
    {
        var values = Values(scope, out var prelude, out var filter); values["Kind"] = (byte)kind;
        var rows = await Query<string>("Signature.MessageText", DocumentPropertySql.Actor + prelude + $$"""
            SELECT TOP (2) CASE WHEN e.Язык = 'ru' THEN m.ТекстСообщения
            ELSE m.ТекстСообщенияEn
            END
            FROM dbo.vwДокументы d
            JOIN dbo.ТипыДокументовСообщенияПодписи m ON m.КодТипаДокумента = d.КодТипаДокумента
            AND m.ТипПодписи = @Kind
            AND m.КодСотрудника = 0
            JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = @PropertyActor
            WHERE d.КодДокумента = @DocumentId
            AND ({{filter}});
            """, values, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    }

    /// <summary>Предварительно проверяет полные зафиксированные сведения, однократно отправляет исходные независимые команды и наблюдает точные разрешённые последствия.</summary>
    /// <remarks>Producer owns the awaited task. Financial deletion precedes signature deletion and may survive its failure.
    /// Receipts use the central SQL timeout independently of late caller cancellation; preflight is not atomic authorization.</remarks>
    private async Task<DocumentSignatureReceipt> Mutate(DocumentSignatureSnapshot expected, DocumentSignatureIntent? intent,
        int? removedId, bool removeFinancial, CancellationToken token, DocumentStampWriteGuard? stampGuard = null)
    {
        var target = expected.Scope;
        var current = await ReadAsync(target, token).ConfigureAwait(false);
        if (current is null) return new(DocumentSignatureOutcome.Denied);
        if (!expected.HasSameRevision(current)) return new(DocumentSignatureOutcome.Conflict);
        if (stampGuard is not null)
        {
            var values = Values(target, out var prelude, out var filter);
            values["Kind"] = (byte)intent!.Kind; values["EmployeeFor"] = intent.EmployeeForId;
            values["StampId"] = intent.Geometry!.StampId; values["Page"] = intent.Geometry.Page;
            values["Zoom"] = intent.Geometry.Zoom; values["Rotation"] = intent.Geometry.Rotation;
            AddStampGuardValues(values, stampGuard);
            var guard = await Query<GuardRow>("Signature.StampPreflight", DocumentPropertySql.Actor + prelude +
                Guard(target, filter) + StampPlacementGuardSql + "SELECT 0 AS Outcome;", values, token).ConfigureAwait(false);
            if (guard.Count == 0) return new(DocumentSignatureOutcome.Denied);
            if (guard.Count != 1 || guard[0].Outcome is not (0 or 1)) throw new InvalidDataException("Invalid stamp preflight.");
            if (guard[0].Outcome == 1) return new(DocumentSignatureOutcome.Conflict);
        }
        int confirmedFinancial = 0; bool dispatched = false;
        try
        {
            if (removeFinancial)
            {
                token.ThrowIfCancellationRequested(); dispatched = true;
                var response = await database.ExecuteNonAtomicAsync<ResponseRow>("Signature.RemoveFinancial",
                    """
                        DELETE vwТранзакции
                        WHERE КодДокументаПодтверждения = @DocID;
                        SELECT 1 AS Responded;
                        """,
                    new Dictionary<string, object?> { ["DocID"] = target.DocumentId }, token).ConfigureAwait(false);
                RequireResponse(response);
                var financialReceipt = await ReadReceiptAsync(target, true).ConfigureAwait(false);
                if (financialReceipt is null || financialReceipt.ConfirmationTransactionCount != 0)
                    throw new InvalidDataException("Original financial deletion lacks a current authorized receipt.");
                confirmedFinancial = expected.ConfirmationTransactionCount;
                var adjusted = expected with { FinancialRevision = financialReceipt.FinancialRevision, ConfirmationTransactionCount = 0 };
                if (!adjusted.HasSameRevision(financialReceipt) || !DocumentSignatureRules.CanRemove(financialReceipt, removedId!.Value, false))
                    throw new InvalidDataException("Signature authority changed after original financial deletion.");
                var beforeSignature = await ReadAsync(target, token).ConfigureAwait(false);
                if (beforeSignature is null || !adjusted.HasSameRevision(beforeSignature))
                    throw new InvalidDataException("Signature review changed before the separate deletion.");
                // Поздняя отмена останавливает удаление подписи; не отменяет независимо подтверждённую финансовую начальную часть операции.
                token.ThrowIfCancellationRequested();
            }
            Dictionary<string, object?> parameters; string sql;
            if (intent is null)
            {
                parameters = new() { ["ID"] = removedId!.Value };
                sql = """
                    DELETE
                    FROM ПодписиДокументов
                    WHERE КодПодписиДокумента = @ID;
                    SELECT 1 AS Responded;
                    """;
            }
            else (sql, parameters) = OriginalInsert(expected, intent);
            token.ThrowIfCancellationRequested(); dispatched = true;
            var rows = await database.ExecuteNonAtomicAsync<ResponseRow>(intent is null ? "Signature.Remove" : "Signature.Add",
                sql, parameters, token).ConfigureAwait(false);
            int actualId;
            if (intent is null) { RequireResponse(rows); actualId = removedId!.Value; }
            else
            {
                decimal identity = rows.Count == 1 ? rows[0].Id ?? 0 : 0;
                if (identity <= 0 || identity > int.MaxValue || decimal.Truncate(identity) != identity)
                    throw new InvalidDataException("Original signature identity was not returned.");
                actualId = checked((int)identity);
            }
            var after = await ReadReceiptAsync(target).ConfigureAwait(false);
            if (after is null) throw new InvalidDataException("Original signature mutation lacks an authorized receipt.");
            DocumentPropertySignature actual;
            if (intent is null)
            {
                actual = expected.Properties.Signatures.Single(x => x.Id == actualId);
                if (!after.Properties.Signatures.SequenceEqual(expected.Properties.Signatures.Where(x => x.Id != actualId)))
                    throw new InvalidDataException("Original signature deletion was not confirmed.");
            }
            else
            {
                actual = after.Properties.Signatures.Single(x => x.Id == actualId);
                if (actual.ImageId != target.ImageId || actual.Kind != (byte)intent.Kind || actual.ActorId != expected.Properties.ActorId ||
                    actual.EmployeeForId != intent.EmployeeForId || expected.Properties.Signatures.Any(x => x.Id == actualId) ||
                    !after.Properties.Signatures.Where(x => x.Id != actualId).SequenceEqual(expected.Properties.Signatures) ||
                    (intent.Geometry is { } geometry ? actual.StampId != geometry.StampId || actual.Page != geometry.Page ||
                        actual.X != geometry.X || actual.Y != geometry.Y || actual.Zoom != geometry.Zoom :
                        actual.StampId is not null || actual.Page is not null || actual.X is not null || actual.Y is not null || actual.Zoom is not null))
                    throw new InvalidDataException("Original signature insert receipt does not match its exact intent.");
            }
            return new(DocumentSignatureOutcome.Committed, actual, confirmedFinancial, target, after);
        }
        catch (Exception error) when (dispatched)
        {
            string reference = error is DatabaseFailureException failure ? failure.OperationId.ToString("N") :
                error is DocumentSignatureException signature ? signature.DiagnosticReference : Guid.NewGuid().ToString("N");
            throw new DocumentSignatureException(reference, true, confirmedFinancial);
        }
    }

    /// <summary>Строит только исходные необязательные столбцы и скалярные типы; дата и угол принадлежат серверным часам и исходному триггеру.</summary>
    private static (string Sql, Dictionary<string, object?> Values) OriginalInsert(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent)
    {
        List<string> columns = ["КодДокумента"]; List<string> expressions = ["@КодДокумента"];
        var values = new Dictionary<string, object?> { ["КодДокумента"] = expected.Scope.DocumentId };
        void Add(string column, string parameter, object value) { columns.Add(column); expressions.Add("@" + parameter); values[parameter] = value; }
        if (expected.Scope.ImageId is { } image) Add("КодИзображенияДокумента", "КодИзображенияДокумента", image);
        Add("КодСотрудника", "КодСотрудника", expected.Properties.ActorId);
        Add("КодСотрудникаЗА", "КодСотрудникаЗа", intent.EmployeeForId);
        columns.Add("Дата"); expressions.Add("GETUTCDATE()"); Add("ТипПодписи", "ТипПодписи", (byte)intent.Kind);
        if (intent.Geometry is { } geometry)
        {
            if (geometry.StampId is { } stamp) Add("КодШтампа", "КодШтампа", stamp);
            Add("Page", "Page", geometry.Page); Add("X", "X", geometry.X); Add("Y", "Y", geometry.Y);
            Add("Zoom", "Zoom", geometry.Zoom); Add("Rotate", "Rotate", geometry.Rotation);
        }
        return ($$"""
            INSERT ПодписиДокументов ({{string.Join(',', columns)}}) VALUES ({{string.Join(',', expressions)}});
            SELECT @@IDENTITY AS Id;
            """, values);
    }

    /// <summary>Наблюдает закреплённое разрешённое содержимое после нормального ответа, сохраняя полномочия Work/Shared и исходную область интерфейса.</summary>
    private async Task<DocumentSignatureSnapshot?> ReadReceiptAsync(DocumentSignatureScope scope, bool financial = false)
    {
        // Независимое подтверждение SQL использует срок ожидания исполнителя, переживая позднюю отмену вызывающего.
        var origin = scope.Origin is CatalogDocumentContext or SearchResultsContext ? new DocumentNodeContext(scope.DocumentId) : scope.Origin;
        var receipt = await ReadCoreAsync(scope with { Origin = origin }, financial ? "Signature.FinancialReceipt" : "Signature.Receipt", CancellationToken.None).ConfigureAwait(false);
        return receipt is null ? null : receipt with { Scope = scope };
    }

    /// <summary>Нормальное завершение команды необходимо, но только последующее разрешённое наблюдение доказывает последствия.</summary>
    private static void RequireResponse(IReadOnlyList<ResponseRow> rows)
    { if (rows.Count != 1 || rows[0].Responded != 1) throw new InvalidDataException("Original signature command response is missing."); }

    private static Dictionary<string, object?> Values(DocumentSignatureScope scope, out string prelude, out string filter)
    {
        var values = SqlDocumentPropertyStore.Parameters(scope.Origin, scope.DocumentId, out prelude, out filter);
        if (scope.ImageId is <= 0) throw new ArgumentException("Invalid signature image.", nameof(scope));
        values["ImageId"] = scope.ImageId; return values;
    }

    /// <summary>Требует фактическую существующую форму или изображение; ограничивает строки процедуры и сериализацию крупных электронных данных до создания результата.</summary>
    private static string Guard(DocumentSignatureScope scope, string filter) => $$"""
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwДокументы d
            WHERE d.КодДокумента = @DocumentId
            AND ({{filter}}))
        RETURN;
        IF @ImageId IS NULL
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.ДокументыДанные
            WHERE КодДокумента = @DocumentId)
        RETURN;
        IF @ImageId IS NOT NULL
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.vwИзображенияДокументов
            WHERE КодИзображенияДокумента = @ImageId
            AND КодДокумента = @DocumentId)
        RETURN;
        IF (
            SELECT COUNT (*)
            FROM dbo.ЛицаДокументов
            WHERE КодДокумента = @DocumentId) > 1024
        OR (
            SELECT COUNT (*)
            FROM dbo.ПодписиДокументов
            WHERE КодДокумента = @DocumentId) > 4096
        OR (@ImageId IS NULL
            AND (
                SELECT COUNT (*)
                FROM dbo.Транзакции
                WHERE КодДокументаПодтверждения = @DocumentId) > 4096)
        OR (@ImageId IS NULL
            AND EXISTS (
                SELECT 1
                FROM dbo.ДокументыДанные
                WHERE КодДокумента = @DocumentId
                AND DATALENGTH (ТекстДокумента) > 262144))
        BEGIN
            RAISERROR ('Signature review capacity exceeded', 16, 1);
            RETURN;
        END;
        """;

    /// <summary>Полные токены поставщика, ограниченные до передачи; непрозрачный электронный текст не является полем представления.</summary>
    private const string Revisions = """
        DECLARE @ContentRevision nvarchar (max),
        @FinancialRevision nvarchar (max),
        @FinancialCount int;
        """ + RevisionValues;
    private const string RevisionValues = """
        IF @ImageId IS NULL SET @ContentRevision = CONVERT (nvarchar (max), (
                SELECT data.*
                FROM dbo.ДокументыДанные data
                WHERE data.КодДокумента = @DocumentId FOR XML RAW ('D'), ROOT ('Content'), TYPE));
        ELSE SET @ContentRevision = CONVERT (nvarchar (max), (
                SELECT image.*
                FROM dbo.ИзображенияДокументов image
                WHERE image.КодДокумента = @DocumentId
                AND image.КодИзображенияДокумента = @ImageId FOR XML RAW ('I'), ROOT ('Content'), TYPE));
        SET @FinancialRevision = CONVERT (nvarchar (max), (
                SELECT t.*
                FROM dbo.vwТранзакции t
                WHERE @ImageId IS NULL
                AND t.КодДокументаПодтверждения = @DocumentId
                ORDER BY t.КодТранзакции FOR XML RAW ('T'), ROOT ('Financial'), TYPE));
        -- FOR XML TYPE with no rows returns SQL NULL; an empty collection has a real bounded revision.
        SET @FinancialRevision = ISNULL (@FinancialRevision, N'<Financial/>');
        SELECT @FinancialCount = COUNT (*)
        FROM dbo.vwТранзакции
        WHERE @ImageId IS NULL
        AND КодДокументаПодтверждения = @DocumentId;
        IF DATALENGTH (@ContentRevision) > 2097152
        OR DATALENGTH (@FinancialRevision) > 4194304
        BEGIN
            RAISERROR ('Signature revision capacity exceeded', 16, 1);
            RETURN;
        END;
        """;

    /// <summary>Фиксирует OUTPUT процедуры только после завершения INSERT EXEC; искусственные строки создателя и редактора сохраняются.</summary>
    private const string Display = """
        DECLARE @Capability smallint;
        DECLARE @Display table (Id int, ActorId int, EmployeeForId int, [At] datetime, Caption varchar (100), ActorCaption varchar (100),
            EmployeeForCaption varchar (100), Kind tinyint, CanRemove tinyint);
        """ + DisplayRows;
    private const string DisplayRows = """
        INSERT @Display
        EXEC dbo.sp_ПодписиДокумента @КодДокумента = @DocumentId,
        @КодИзображенияДокумента = @ImageId,
        @МожноПодписать = @Capability OUTPUT;
        IF @Capability IS NULL
        OR @Capability NOT IN (- 1, 0, 1, 2)
        BEGIN
            RAISERROR ('Invalid signature capability output', 16, 1);
            RETURN;
        END;
        """;

    private const string Columns = """
        ,@Capability AS AddCapability,@ContentRevision AS ContentRevision,@FinancialRevision AS FinancialRevision,@FinancialCount AS FinancialCount,
        ISNULL(CONVERT(nvarchar(max),(SELECT Id,ActorId,EmployeeForId,[At],Caption,ActorCaption,EmployeeForCaption,Kind,CanRemove
          FROM @Display ORDER BY Id FOR XML RAW('R'),ROOT('Rows'),TYPE)),N'<Rows/>') AS DisplayXml,
        ISNULL(CONVERT(nvarchar(max),(SELECT TOP(257) e.КодСотрудника AS Id,
          CASE WHEN (SELECT Язык FROM Инвентаризация.dbo.Сотрудники WHERE КодСотрудника=@PropertyActor)='ru' THEN e.ФИО ELSE e.IOF END AS Caption
          FROM Инвентаризация.dbo.Сотрудники e WHERE e.КодСотрудника IN(SELECT КодСотрудника FROM Инвентаризация.dbo.fn_ТекущийСотрудник())
          ORDER BY CASE WHEN e.КодСотрудника=@PropertyActor THEN 0 ELSE 1 END,e.КодСотрудника FOR XML RAW('E'),ROOT('Employees'),TYPE)),N'<Employees/>') AS EmployeesXml
        """;

    private async Task<IReadOnlyList<T>> Query<T>(string operation, string sql, object values, CancellationToken token)
    {
        try { return await database.QueryAsync<T>(operation, sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentSignatureException(error.OperationId.ToString(), false); }
    }

    private class SnapshotRow : SqlDocumentPropertyStore.PropertyRow
    {
        public short AddCapability { get; set; }
        public string ContentRevision { get; set; } = "";
        public string FinancialRevision { get; set; } = "";
        public int FinancialCount { get; set; }
        public string DisplayXml { get; set; } = "";
        public string EmployeesXml { get; set; } = "";
    }
    private sealed class ResponseRow
    {
        public decimal? Id { get; set; }
        public int Responded { get; set; }
    }
    private sealed record GuardRow(int Outcome);
}
