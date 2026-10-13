using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using static DocView.Tests.FolderCreateSqlStandTests;

namespace DocView.Tests;

/// <summary>Creates one uniquely marked synthetic document with no work entries, tests real trigger/transaction behavior, then removes only that fixture.</summary>
[Collection("SQL stand")]
public sealed class DocumentWorkSqlStandTests
{
    [SqlStandFact]
    public async Task LookupAddRootFolderDuplicateAndConcurrentInsertPreserveDocumentAndAuthorization()
    {
        var db=Executor(); int owner=await Guard(db); var provider=new SqlDocumentWorkStore(db); var original=await ReadTree(db);
        string marker="DV-WORK-"+Guid.NewGuid().ToString("N"); int document=0;
        try
        {
            var folder=(await new SqlFolderWriter(db).CreateAsync(new(owner),marker,default))!;
            document=await CreateDocument(db,marker); var metadata=await Metadata(db,document);
            var state=await provider.ReadAsync(document,owner,default); Assert.NotNull(state); Assert.Empty(state.Placements);
            Assert.Null(await provider.ReadAsync(document,owner+1,default)); Assert.Null(await provider.ReadAsync(int.MaxValue,owner,default));
            int hidden=Assert.Single(await db.QueryAsync<int>("Test.WorkHidden","""
                SELECT КодДокумента
                FROM dbo.Документы
                WHERE НомерДокумента = 'DV-TEST-139'
                """,null,default));
            Assert.Null(await provider.ReadAsync(hidden,owner,default)); Assert.Null(await provider.AddAsync(hidden,new(owner),default));
            int foreign=original.Single(x=>x.EmployeeId!=owner).Id;
            Assert.Null(await provider.AddAsync(document,new(owner,foreign),default)); Assert.Null(await provider.AddAsync(document,new(owner+1),default));
            Assert.Null(await provider.AddAsync(document,new(owner,int.MaxValue),default));
            var parallel=await Task.WhenAll(Enumerable.Range(0,4).Select(_=>provider.AddAsync(document,folder.Key,default)));
            Assert.Single(parallel,x=>x!.Created); Assert.Single(parallel.Select(x=>x!.Placement.WorkItemId).Distinct());
            var audit=await Audit(db,document); Assert.Single(audit); Assert.Equal(owner,audit[0].Editor); Assert.Equal(1,audit[0].IsRead); Assert.Null(audit[0].MessageAt);
            var duplicate=await provider.AddAsync(document,folder.Key,default); Assert.False(duplicate!.Created); Assert.Equal(audit,await Audit(db,document));
            var root=await provider.AddAsync(document,new(owner),default); Assert.True(root!.Created); Assert.Null(root.Placement.Folder.FolderId);
            state=await provider.ReadAsync(document,owner,default); Assert.Equal(2,state!.Placements.Count);
            Assert.Equal(metadata,await Metadata(db,document)); Assert.Equal(original.Count+1,(await ReadTree(db)).Count);
            Assert.NotNull(await new SqlArchiveReader(db).GetDocumentAsync(folder.Key,document,default));
        }
        finally{await CleanupDocument(db,document,owner,marker);await Cleanup(db,owner,marker);}
        Assert.Equal(original,await ReadTree(db)); await Guard(db);
    }
    [SqlStandFact]
    public async Task PostInsertFailureCancellationAndTimeoutRollbackWithoutChangingArchive()
    {
        var db=Executor(); int owner=await Guard(db); string marker="DV-WORK-"+Guid.NewGuid().ToString("N");int document=0;
        try
        {
            document=await CreateDocument(db,marker);var metadata=await Metadata(db,document);
            var failing=new SqlDocumentWorkStore(new AfterInsert(db,"RAISERROR('Synthetic after-insert failure',16,1);"));
            await Assert.ThrowsAsync<DocumentWorkException>(()=>failing.AddAsync(document,new(owner),default)); Assert.Empty(await Audit(db,document));
            var delayed=new SqlDocumentWorkStore(new AfterInsert(db,"WAITFOR DELAY '00:00:05';"));
            using var cancel=new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>delayed.AddAsync(document,new(owner),cancel.Token)); Assert.Empty(await Audit(db,document));
            var timeout=new SqlDocumentWorkStore(new AfterInsert(Executor(1),"WAITFOR DELAY '00:00:05';"));
            await Assert.ThrowsAsync<DocumentWorkException>(()=>timeout.AddAsync(document,new(owner),default));Assert.Empty(await Audit(db,document));
            Assert.Equal(metadata,await Metadata(db,document));
        }
        finally{await CleanupDocument(db,document,owner,marker);} await Guard(db);
    }
    internal static async Task<int> CreateDocument(SqlDatabaseExecutor db,string marker)=>Assert.Single(await db.WriteAsync<int>("Test.WorkFixture","""
        INSERT dbo.Документы (КодТипаДокумента, НазваниеДокумента, НомерДокумента, Описание)
        SELECT КодТипаДокумента,
        N'Синтетический документ вне работы',
        @Marker,
        @Marker
        FROM dbo.Документы
        WHERE НомерДокумента = 'DV-TEST-125';
        SELECT CONVERT (int, SCOPE_IDENTITY ());
        """,new{Marker=marker},default));
    internal static async Task<MetadataRow> Metadata(SqlDatabaseExecutor db,int document)=>Assert.Single(await db.QueryAsync<MetadataRow>("Test.WorkMetadata","""
        SELECT НазваниеДокумента AS Title,
        НомерДокумента AS Number,
        Описание AS Description,
        Изменено AS Modified,
        Сохранено AS Saved,
        КодИзображенияДокументаОсновного AS ImageId
        FROM dbo.Документы
        WHERE КодДокумента = @Id;
        """,new{Id=document},default));
    private static Task<IReadOnlyList<AuditRow>> Audit(SqlDatabaseExecutor db,int document)=>db.QueryAsync<AuditRow>("Test.WorkAudit","""
        SELECT КодДокументаВРаботе AS Id,
        КодСотрудника AS Owner,
        КодПапкиДокументов AS Folder,
        Изменил AS Editor,
        Изменено AS Modified,
        Прочитан AS IsRead,
        ВремяСообщения AS MessageAt
        FROM dbo.ДокументыВРаботе
        WHERE КодДокумента = @Id
        ORDER BY КодДокументаВРаботе;
        """,new{Id=document},default);
    internal static async Task CleanupDocument(SqlDatabaseExecutor db,int document,int owner,string marker)
    {
        if(document==0)return;
        // Fixed localhost executor, original stand guard before creation, and exact per-run ID+marker prevent touching original rows.
        await db.WriteAsync<int>("Test.WorkCleanup","""
            IF NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()
                AND КодСотрудника = @Owner
                AND Login = 'docview.test.operator')
            OR EXISTS (
                SELECT 1
                FROM dbo.РегистрацияРассылки)
            RAISERROR ('Fixture cleanup refused', 16, 1);
            ELSE
            DELETE dbo.Документы
            WHERE КодДокумента = @Id
            AND Описание = @Marker
            AND НомерДокумента = @Marker
            AND Сохранил = @Owner;
            SELECT 1;
            """,new{Id=document,Owner=owner,Marker=marker},default);
    }
    internal sealed record MetadataRow(string Title,string Number,string Description,DateTime Modified,DateTime Saved,int? ImageId);
    private sealed record AuditRow(int Id,int Owner,int? Folder,int Editor,DateTime Modified,int IsRead,DateTime? MessageAt);
    private sealed class AfterInsert(ITransactionalDatabaseExecutor inner,string suffix):ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)=>inner.QueryAsync<T>(name,sql,parameters,token,type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)=>inner.WriteAsync<T>(name,sql+"\n"+suffix,parameters,token,type);
    }
}
