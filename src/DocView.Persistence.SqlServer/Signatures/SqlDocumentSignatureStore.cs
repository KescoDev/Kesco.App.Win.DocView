using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>B11 signature adapter retaining original capability procedure, insert/delete triggers and financial writable view.</summary>
/// <remarks>One DataAccess-owned transaction per mutation, serializable rechecks and explicit underlying locks for
/// legacy NOLOCK dependencies. Full content/financial revision tokens are bounded and never logged/displayed.
/// New identity is resolved by locked before/after set difference, avoiding legacy @@IDENTITY's trigger ambiguity.
/// Confirmation-transaction deletion and final removal roll back together (DIV-073). No DDL or automatic retry.
/// SQL2008R2 syntax; stand/production runtime and complete stage validation remain pending.</remarks>
public sealed partial class SqlDocumentSignatureStore(ITransactionalDatabaseExecutor database) : IDocumentSignatureStore, IDocumentStampPlacementStore
{
    /// <inheritdoc />
    public async Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        var values = Values(scope, out var prelude, out var filter);
        var sql = DocumentPropertySql.Actor + prelude + Guard(scope, filter) + Revisions + Display +
            "DECLARE @PropertyOutcome int=1;" + DocumentPropertySql.Snapshot(scope.Origin, filter, extraColumns: Columns);
        var rows = await Query<SnapshotRow>("Signature.Read", sql, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        return Snapshot(rows.Single(), scope);
    }

    /// <summary>Maps canonical snapshots for both read and same-transaction mutation receipts; no late unguarded read is needed.</summary>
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
        // Stamps require exact chosen artwork/page guards through the dedicated placement port.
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
        var rows = await Query<string>("Signature.MessageText", DocumentPropertySql.Actor + prelude + $"""
            SELECT TOP(2) CASE WHEN e.Язык='ru' THEN m.ТекстСообщения ELSE m.ТекстСообщенияEn END
            FROM dbo.vwДокументы d JOIN dbo.ТипыДокументовСообщенияПодписи m ON m.КодТипаДокумента=d.КодТипаДокумента
              AND m.ТипПодписи=@Kind AND m.КодСотрудника=0
            JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника=@PropertyActor
            WHERE d.КодДокумента=@DocumentId AND ({filter});
            """, values, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    }

    /// <summary>Locks full review facts, recomputes capability and returns one confirmed row; all rejected guards produce no mutation.</summary>
    private async Task<DocumentSignatureReceipt> Mutate(DocumentSignatureSnapshot expected, DocumentSignatureIntent? intent,
        int? removedId, bool removeFinancial, CancellationToken token, DocumentStampWriteGuard? stampGuard = null)
    {
        var target = expected.Scope; var values = Values(target, out var prelude, out var filter);
        SqlDocumentPropertyStore.AddExpected(values, expected.Properties);
        values["ExpectedContentRevision"] = expected.ContentRevision; values["ExpectedFinancialRevision"] = expected.FinancialRevision;
        values["ExpectedFinancialCount"] = expected.ConfirmationTransactionCount; values["ExpectedCapability"] = expected.AddCapability;
        values["ExpectedEmployees"] = new XElement("Employees", expected.Employees.Select(x => new XElement("E", new XAttribute("Id", x.Id)))).ToString(SaveOptions.DisableFormatting);
        values["Kind"] = intent is null ? null : (byte)intent.Kind; values["EmployeeFor"] = intent?.EmployeeForId;
        values["StampId"] = intent?.Geometry?.StampId; values["Page"] = intent?.Geometry?.Page; values["X"] = intent?.Geometry?.X;
        values["Y"] = intent?.Geometry?.Y; values["Zoom"] = intent?.Geometry?.Zoom; values["Rotation"] = intent?.Geometry?.Rotation;
        values["RemovedId"] = removedId; values["RemoveFinancial"] = removeFinancial;
        if (stampGuard is not null) AddStampGuardValues(values, stampGuard);
        var sql = "SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;" + DocumentPropertySql.Actor + DocumentPropertySql.WriteLocks + DocumentPropertySql.AuthorityLocks(target.Origin) + ExtraLocks +
            prelude + Guard(target, filter) + $"IF ({DocumentPropertySql.Allowed(target.Origin)})<>127 RETURN; DECLARE @PropertyOutcome int=0;" +
            DocumentPropertySql.Compare + "IF @PropertyOutcome=2 BEGIN SELECT 1 AS Outcome; RETURN; END;" + Revisions + Display + Compare +
            (stampGuard is null ? "" : StampPlacementGuardSql) +
            "DECLARE @ActualSignature xml,@RemovedFinancial int=0;" + (intent is null ? Remove : Add) +
            RevisionValues + "DELETE @Display; SET @Capability=NULL;" + DisplayRows +
            DocumentPropertySql.Snapshot(target.Origin, filter, receipt: true, extraColumns: Columns +
                ",CONVERT(nvarchar(max),@ActualSignature) AS ActualSignatureXml,@RemovedFinancial AS RemovedFinancial");
        IReadOnlyList<ReceiptRow> rows;
        try { rows = await database.WriteAsync<ReceiptRow>(intent is null ? "Signature.Remove" : "Signature.Add", sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentSignatureException(error.OperationId.ToString(), error.CommitOutcomeUnknown); }
        if (rows.Count == 0) return new(DocumentSignatureOutcome.Denied);
        var r = rows.Single();
        if (!Enum.IsDefined(typeof(DocumentSignatureOutcome), r.Outcome)) throw new InvalidDataException("Invalid signature outcome.");
        if ((DocumentSignatureOutcome)r.Outcome != DocumentSignatureOutcome.Committed) return new((DocumentSignatureOutcome)r.Outcome);
        var actual = SqlDocumentPropertyStore.Parse(r.ActualSignatureXml, "Signatures", "S", 1, x => new DocumentPropertySignature(
            (int)x.Attribute("Id")!, (int?)x.Attribute("ImageId"), (int)x.Attribute("ActorId")!, (int)x.Attribute("EmployeeForId")!,
            (DateTime)x.Attribute("SignedAt")!, (byte)(int)x.Attribute("Kind")!, (int?)x.Attribute("StampId"), (int?)x.Attribute("Page"),
            (int?)x.Attribute("X"), (int?)x.Attribute("Y"), (int?)x.Attribute("Zoom"), (int?)x.Attribute("Rotation"))).Single();
        if (r.DocumentId != target.DocumentId || actual.ImageId != target.ImageId || actual.Id <= 0) throw new InvalidDataException("Invalid committed signature scope.");
        return new(DocumentSignatureOutcome.Committed, actual, r.RemovedFinancial, target, Snapshot(r, target));
    }

    private static Dictionary<string, object?> Values(DocumentSignatureScope scope, out string prelude, out string filter)
    {
        var values = SqlDocumentPropertyStore.Parameters(scope.Origin, scope.DocumentId, out prelude, out filter);
        if (scope.ImageId is <= 0) throw new ArgumentException("Invalid signature image.", nameof(scope));
        values["ImageId"] = scope.ImageId; return values;
    }

    /// <summary>Requires an actual existing form/image; bounds procedure rows and electronic LOB serialization before materialization.</summary>
    private static string Guard(DocumentSignatureScope scope, string filter) => $"""
        IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) RETURN;
        IF @ImageId IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.ДокументыДанные WHERE КодДокумента=@DocumentId) RETURN;
        IF @ImageId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов WHERE КодИзображенияДокумента=@ImageId AND КодДокумента=@DocumentId) RETURN;
        IF (SELECT COUNT(*) FROM dbo.ЛицаДокументов WHERE КодДокумента=@DocumentId)>1024 OR
          (SELECT COUNT(*) FROM dbo.ПодписиДокументов WHERE КодДокумента=@DocumentId)>4096 OR
          (@ImageId IS NULL AND (SELECT COUNT(*) FROM dbo.Транзакции WHERE КодДокументаПодтверждения=@DocumentId)>4096) OR
          (@ImageId IS NULL AND EXISTS(SELECT 1 FROM dbo.ДокументыДанные WHERE КодДокумента=@DocumentId AND DATALENGTH(ТекстДокумента)>262144))
          BEGIN RAISERROR('Signature review capacity exceeded',16,1); RETURN; END;
        """;

    /// <summary>Raw link/derived-signature and confirmation-transaction locks cover NOLOCK reads in the original removal trigger.</summary>
    private const string ExtraLocks = """
        SELECT @PropertyLock=КодСвязиДокументов FROM dbo.СвязиДокументов WITH(HOLDLOCK)
          WHERE КодДокументаОснования=@DocumentId OR КодДокументаВытекающего=@DocumentId;
        SELECT @PropertyLock=КодПодписиДокумента FROM dbo.ПодписиДокументов WITH(HOLDLOCK)
          WHERE КодДокумента IN(SELECT КодДокументаВытекающего FROM dbo.СвязиДокументов WHERE КодДокументаОснования=@DocumentId);
        SELECT @PropertyLock=КодТранзакции FROM dbo.Транзакции WITH(UPDLOCK,HOLDLOCK)
          WHERE @ImageId IS NULL AND КодДокументаПодтверждения=@DocumentId;
        """;

    /// <summary>Full provider-owned tokens, bounded before transport; opaque electronic text is not a presentation field.</summary>
    private const string Revisions = "DECLARE @ContentRevision nvarchar(max),@FinancialRevision nvarchar(max),@FinancialCount int;" + RevisionValues;
    private const string RevisionValues = """
        IF @ImageId IS NULL
          SET @ContentRevision=CONVERT(nvarchar(max),(SELECT data.* FROM dbo.ДокументыДанные data WHERE data.КодДокумента=@DocumentId FOR XML RAW('D'),ROOT('Content'),TYPE));
        ELSE
          SET @ContentRevision=CONVERT(nvarchar(max),(SELECT image.* FROM dbo.ИзображенияДокументов image
            WHERE image.КодДокумента=@DocumentId AND image.КодИзображенияДокумента=@ImageId FOR XML RAW('I'),ROOT('Content'),TYPE));
        SET @FinancialRevision=CONVERT(nvarchar(max),(SELECT t.* FROM dbo.vwТранзакции t
          WHERE @ImageId IS NULL AND t.КодДокументаПодтверждения=@DocumentId ORDER BY t.КодТранзакции FOR XML RAW('T'),ROOT('Financial'),TYPE));
        -- FOR XML TYPE with no rows returns SQL NULL; an empty collection has a real bounded revision.
        SET @FinancialRevision=ISNULL(@FinancialRevision,N'<Financial/>');
        SELECT @FinancialCount=COUNT(*) FROM dbo.vwТранзакции WHERE @ImageId IS NULL AND КодДокументаПодтверждения=@DocumentId;
        IF DATALENGTH(@ContentRevision)>2097152 OR DATALENGTH(@FinancialRevision)>4194304
          BEGIN RAISERROR('Signature revision capacity exceeded',16,1); RETURN; END;
        """;

    /// <summary>Captures procedure OUTPUT only after INSERT EXEC completes; synthetic creator/editor rows are retained.</summary>
    private const string Display = """
        DECLARE @Capability smallint;
        DECLARE @Display table(Id int,ActorId int,EmployeeForId int,[At] datetime,Caption varchar(100),
          ActorCaption varchar(100),EmployeeForCaption varchar(100),Kind tinyint,CanRemove tinyint);
        """ + DisplayRows;
    private const string DisplayRows = """
        INSERT @Display EXEC dbo.sp_ПодписиДокумента @КодДокумента=@DocumentId,@КодИзображенияДокумента=@ImageId,@МожноПодписать=@Capability OUTPUT;
        IF @Capability IS NULL OR @Capability NOT IN(-1,0,1,2) BEGIN RAISERROR('Invalid signature capability output',16,1); RETURN; END;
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

    private const string Compare = """
        DECLARE @EmployeeXml xml=CONVERT(xml,@ExpectedEmployees);
        IF CONVERT(varbinary(max),@ContentRevision)<>CONVERT(varbinary(max),@ExpectedContentRevision) OR
          CONVERT(varbinary(max),@FinancialRevision)<>CONVERT(varbinary(max),@ExpectedFinancialRevision) OR @FinancialCount<>@ExpectedFinancialCount OR
          @Capability<>@ExpectedCapability OR EXISTS(SELECT КодСотрудника FROM Инвентаризация.dbo.fn_ТекущийСотрудник() EXCEPT
            SELECT e.value('@Id','int') FROM @EmployeeXml.nodes('/Employees/E') n(e)) OR
          EXISTS(SELECT e.value('@Id','int') FROM @EmployeeXml.nodes('/Employees/E') n(e) EXCEPT SELECT КодСотрудника FROM Инвентаризация.dbo.fn_ТекущийСотрудник())
          BEGIN SELECT 1 AS Outcome; RETURN; END;
        """;

    private const string Add = """
        IF (SELECT COUNT(*) FROM dbo.ПодписиДокументов WHERE КодДокумента=@DocumentId)>=4096
          BEGIN RAISERROR('Signature insertion capacity exceeded',16,1); RETURN; END;
        IF @EmployeeFor NOT IN(SELECT КодСотрудника FROM Инвентаризация.dbo.fn_ТекущийСотрудник()) RETURN;
        IF (@Kind=0 AND @Capability NOT IN(0,1,2)) OR (@Kind=1 AND (@Capability<>1 OR @ImageId IS NOT NULL)) OR
          (@Kind=2 AND (@Capability<>2 OR @ImageId IS NULL)) OR (@Kind IN(100,101) AND @ImageId IS NULL) RETURN;
        INSERT dbo.ПодписиДокументов(КодДокумента,КодИзображенияДокумента,КодСотрудника,КодСотрудникаЗА,ТипПодписи,КодШтампа,Page,X,Y,Zoom,Rotate)
          VALUES(@DocumentId,@ImageId,@PropertyActor,@EmployeeFor,@Kind,@StampId,@Page,@X,@Y,@Zoom,@Rotation);
        DECLARE @Created int,@CreatedCount int;
        SELECT @Created=MIN(КодПодписиДокумента),@CreatedCount=COUNT(*) FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=@DocumentId
          AND NOT EXISTS(SELECT 1 FROM @ExpectedSigns old WHERE old.Id=s.КодПодписиДокумента);
        IF @CreatedCount<>1 BEGIN RAISERROR('Signature identity receipt mismatch',16,1); RETURN; END;
        SET @ActualSignature=(SELECT s.КодПодписиДокумента AS Id,s.КодИзображенияДокумента AS ImageId,
          s.КодСотрудника AS ActorId,s.КодСотрудникаЗА AS EmployeeForId,s.Дата AS SignedAt,s.ТипПодписи AS Kind,
          s.КодШтампа AS StampId,s.Page,s.X,s.Y,s.Zoom,s.Rotate AS Rotation FROM dbo.ПодписиДокументов s WHERE s.КодПодписиДокумента=@Created
          FOR XML RAW('S'),ROOT('Signatures'),TYPE);
        """;

    private const string Remove = """
        IF NOT EXISTS(SELECT 1 FROM @Display WHERE Id=@RemovedId AND CanRemove=1) RETURN;
        IF @RemoveFinancial=1 AND (@ImageId IS NOT NULL OR NOT EXISTS(SELECT 1 FROM @Display WHERE Id=@RemovedId AND Kind=1)) RETURN;
        IF @RemoveFinancial=0 AND @FinancialCount>0 AND EXISTS(SELECT 1 FROM @Display WHERE Id=@RemovedId AND Kind=1) RETURN;
        SET @RemovedFinancial=0;
        IF @RemoveFinancial=1
        BEGIN
          DELETE dbo.vwТранзакции WHERE КодДокументаПодтверждения=@DocumentId;
          SET @RemovedFinancial=@@ROWCOUNT;
          IF @RemovedFinancial<>@FinancialCount OR EXISTS(SELECT 1 FROM dbo.Транзакции WHERE КодДокументаПодтверждения=@DocumentId)
            BEGIN RAISERROR('Signature financial receipt mismatch',16,1); RETURN; END;
        END;
        DELETE dbo.ПодписиДокументов WHERE КодПодписиДокумента=@RemovedId AND КодДокумента=@DocumentId;
        IF EXISTS(SELECT 1 FROM dbo.ПодписиДокументов WHERE КодПодписиДокумента=@RemovedId)
          BEGIN RAISERROR('Signature deletion receipt mismatch',16,1); RETURN; END;
        SET @ActualSignature=(SELECT Id,ImageId,ActorId,EmployeeForId,SignedAt,Kind,StampId,Page,X,Y,Zoom,Rotation
          FROM @ExpectedSigns WHERE Id=@RemovedId FOR XML RAW('S'),ROOT('Signatures'),TYPE);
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
    private sealed class ReceiptRow : SnapshotRow
    {
        public int RemovedFinancial { get; set; }
        public string ActualSignatureXml { get; set; } = "";
    }
}
