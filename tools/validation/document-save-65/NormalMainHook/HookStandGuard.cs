using System.Reflection;
using System.IO;
using System.Text.Json;
using DocView.DataAccess;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

internal static class HookStandGuard
{
    private static int observations;
    internal static async Task CheckAsync(HookManifest manifest,CancellationToken token)
    {
        var database=LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance,readOnlyMetadataProbe:true);
        string connection=(string)typeof(SqlDatabaseExecutor).GetField("connectionString",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(database)!;
        var configuration=new SqlConnectionStringBuilder(connection);
        if(!configuration.DataSource.Equals("localhost",StringComparison.OrdinalIgnoreCase)||configuration.InitialCatalog!="Документы"||!configuration.IntegratedSecurity)
            throw new InvalidDataException("Normal Main must use exact dedicated localhost integrated Documents configuration.");
        var rows=await database.QueryAsync<Row>("Validation.NormalMainHook.ReadonlyStandGuard","""
            SELECT CONVERT(nvarchar(128),@@SERVERNAME) ServerName,DB_NAME() DatabaseName,
              CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) Edition,CONVERT(int,SERVERPROPERTY('EngineEdition')) EngineEdition,
              (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorCount,
              (SELECT MIN(КодСотрудника) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorId,
              (SELECT MIN(ФИО) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorLabel,
              (SELECT MIN(CONVERT(nvarchar(512),Примечания)) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) ActorMarker,
              (SELECT COUNT(*) FROM Документы) DocumentCount,
              (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(4000),Описание) LIKE N'DOCVIEW-TEST-v1%' OR НазваниеДокумента LIKE N'DOCVIEW-TEST-v1%') MarkedDocumentCount,
              (SELECT COUNT(*) FROM Документы WHERE CONVERT(nvarchar(500),Описание)=@Marker) ExistingMarkerCount,
              (SELECT COUNT(*) FROM dbo.ИзображенияДокументов) ImageCount,
              (SELECT COUNT(*) FROM dbo.vwИзображенияДокументов) VisibleImageCount,
              (SELECT Сервер FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveServer,
              (SELECT ЛокальныйПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveLocalRoot,
              (SELECT СетевойПуть FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ArchiveNetworkRoot,
              (SELECT СетевойПутьScan FROM АрхивыИзображений WHERE КодАрхиваИзображений=1) ScannerRoot;
            """,new{Marker=manifest.CaseName},token);
        var row=rows.Single();
        var failed=new List<string>();
        void Require(bool value,string field){if(!value)failed.Add(field);}
        Require(row.ServerName=="OTR-AGENT-W-DEV","ServerName");Require(row.DatabaseName=="Документы","DatabaseName");
        Require(row.Edition=="Developer Edition (64-bit)"&&row.EngineEdition==3,"DeveloperEdition");
        Require(row.ActorCount==1&&row.ActorId==4&&row.ActorLabel=="Тестов А."&&row.ActorMarker=="DOCVIEW-TEST-v1","ExactMarkedActor");
        Require(row.DocumentCount==manifest.ExpectedDocumentCount,"DocumentCount");Require(row.MarkedDocumentCount==row.DocumentCount,"AllDocumentsMarked");
        Require(row.ImageCount==manifest.ExpectedImageCount,"BaseImageCount");Require(row.VisibleImageCount==manifest.ExpectedVisibleImageCount,"VisibleImageCount");
        Require(row.ExistingMarkerCount==0,"UnusedExactCaseMarker");Require(row.ArchiveServer=="OTR-AGENT-W-DEV","ArchiveServer");
        Require(row.ArchiveLocalRoot==@"C:\docView_migration\TestArchive\v1"&&row.ArchiveNetworkRoot==row.ArchiveLocalRoot,"ExactArchiveRoots");
        Require(row.ScannerRoot==@"C:\docView_migration\TestScan","ExactScannerRoot");
        File.WriteAllText(Path.Combine(manifest.ReceiptDirectory,$"readonly-stand-guard-{Interlocked.Increment(ref observations):D3}.json"),JsonSerializer.Serialize(new
        {
            Passed=failed.Count==0,FailedFields=failed,ProcessId=Environment.ProcessId,SqlWrites=false,
            BaseImageScope="dbo.ИзображенияДокументов",VisibleImageScope="dbo.vwИзображенияДокументов filtered by current-employee document rights/role view",
            Expected=new{DocumentCount=manifest.ExpectedDocumentCount,BaseImageCount=manifest.ExpectedImageCount,VisibleImageCount=manifest.ExpectedVisibleImageCount},
            Observed=new{row.ServerName,row.DatabaseName,row.ActorId,row.DocumentCount,row.MarkedDocumentCount,BaseImageCount=row.ImageCount,row.VisibleImageCount,row.ExistingMarkerCount}
        },HookManifest.Json));
        if(failed.Count!=0)
            throw new InvalidDataException("Readonly normal Main fixture guard refused target, counts, actor, marker or archive/scanner paths.");
    }
    private sealed class Row
    {
        public string ServerName{get;set;}="";public string DatabaseName{get;set;}="";public string Edition{get;set;}="";public int EngineEdition{get;set;}
        public int ActorCount{get;set;}public int ActorId{get;set;}public string ActorLabel{get;set;}="";public string ActorMarker{get;set;}="";
        public int DocumentCount{get;set;}public int MarkedDocumentCount{get;set;}public int ExistingMarkerCount{get;set;}public int ImageCount{get;set;}public int VisibleImageCount{get;set;}
        public string ArchiveServer{get;set;}="";public string ArchiveLocalRoot{get;set;}="";public string ArchiveNetworkRoot{get;set;}="";public string ScannerRoot{get;set;}="";
    }
}
