using DocView.Application;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Read-only exact release probes behind the unchanged synthetic SID/Developer/140-document guard.</summary>
/// <remarks>No audit INSERT, fixture change, rights grant or schema operation. Positive native audit remains blocked.</remarks>
[Collection("SQL stand")]
public sealed class DocumentReleaseSqlStandTests
{
    [SqlStandFact]
    public async Task UnsavedAndArchiveReadsRetainActualIndependentMaskWithoutGrantingDownload()
    {
        var executor = FolderCreateSqlStandTests.Executor(); await FolderCreateSqlStandTests.Guard(executor);
        int document = Assert.Single(await executor.QueryAsync<int>("Test.ReleaseFixture", """
            SELECT TOP (1) КодДокумента
            FROM dbo.Документы
            WHERE Описание LIKE N'DOCVIEW-TEST-v1:%'
            ORDER BY КодДокумента;
            """, null, default));
        var reader = new SqlDocumentReleaseRightsReader(executor);
        foreach (var id in new int?[] { null, document, document })
        {
            var result = await reader.ReadAsync(id, default);
            Assert.True(result.Succeeded); Assert.NotNull(result.Value);
            Assert.Equal(4, result.Value.RawMask); Assert.False(result.Value.CanEmail);
            Assert.False(result.Value.CanDownload); Assert.True(result.Value.CanPrint);
        }
        await FolderCreateSqlStandTests.Guard(executor);
    }

    [SqlStandFact]
    public async Task SyntheticReasonRunsActualLegacyFunctionsAndPreservesSeparateRawCapture()
    {
        var executor = FolderCreateSqlStandTests.Executor(); await FolderCreateSqlStandTests.Guard(executor);
        const string synthetic = "  DOCVIEW TEST Причина Å  ";
        var projector = new SqlDocumentReleaseReasonProjector(executor);
        var owner = new DocumentReleaseAdmission(new SqlDocumentReleaseRightsReader(executor), projector, new RefuseAudit(),
            NullLogger<DocumentReleaseAdmission>.Instance);
        var result = await owner.ProjectReasonAsync(synthetic);
        Assert.True(result.Succeeded); Assert.NotNull(result.Value);
        // Boolean assertions intentionally do not print even synthetic reason content on failure.
        Assert.True(result.Value.RawValue == synthetic);
        Assert.True(!string.IsNullOrWhiteSpace(result.Value.AuditValue));
        Assert.InRange(result.Value.AuditValue.Length, 1, 300);
        var exact = await executor.QueryAsync<DocumentReleaseScalarRow>("Test.ReleaseReasonReference",
            """
                SELECT Инвентаризация.dbo.fn_SplitWords (Инвентаризация.dbo.fn_ReplaceKeySymbols (@text)) AS Value;
                """,
            new { text = synthetic.Trim() }, default);
        Assert.True(exact.Count == 1 && exact[0].Value is string value && value == result.Value.AuditValue);
        await FolderCreateSqlStandTests.Guard(executor);
    }

    private sealed class RefuseAudit : IArchiveDownloadAuditWriter
    {
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token) =>
            throw new InvalidOperationException("Read-only release stand must never dispatch an audit.");
    }
}
