using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Explicit production replication queue command; disabled on the imported development stand.</summary>
/// <remarks>Composition must affirm the external native/master capability before enabling this adapter. Disabled means
/// no database/native procedure call. Enabled calls the legacy procedure with Wait=0, never its file-copy/WAITFOR path.
/// A serializable transaction preserves exact read-context authorization and checks a queue/membership receipt.
/// No retry after uncertain commit. SQL2008R2 syntax; production native dependency/runtime not verified here.
/// DataAccess owns connections and error handling; caller owns the cancellable task.</remarks>
public sealed class SqlArchiveCopyRequester(IDatabaseExecutor database,bool enableNativeReplication=false):IArchiveCopyRequester
{
    /// <inheritdoc />
    public async Task<ArchiveCopyOutcome> RequestAsync(DocumentReadContext context,int documentId,int imageId,
        int destinationArchiveId,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(documentId<=0||imageId<=0||destinationArchiveId<=0)throw new ArgumentOutOfRangeException(nameof(documentId));
        if(!enableNativeReplication)return ArchiveCopyOutcome.Unsupported;
        var parameters=new Dictionary<string,object?>{["DocumentId"]=documentId,["ImageId"]=imageId,["DestinationArchive"]=destinationArchiveId};
        var (prelude,filter)=DocumentReadSql.For(context,parameters);
        string sql="""
            SET NOCOUNT ON;SET XACT_ABORT ON;SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
            BEGIN TRY
              BEGIN TRANSACTION;
            """+prelude+$"""
              DECLARE @Outcome int;
              IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d
                JOIN dbo.vwИзображенияДокументов i ON i.КодДокумента=d.КодДокумента
                WHERE d.КодДокумента=@DocumentId AND i.КодИзображенияДокумента=@ImageId AND ({filter}))
                OR NOT EXISTS(SELECT 1 FROM dbo.АрхивыИзображений WHERE КодАрхиваИзображений=@DestinationArchive)
                SET @Outcome=3;
              ELSE IF EXISTS(SELECT 1 FROM dbo.АрхивыИзображений_ИзображенияДокументов
                WHERE КодИзображенияДокумента=@ImageId AND КодАрхиваИзображений=@DestinationArchive)
                SET @Outcome=0;
              ELSE
              BEGIN
                DECLARE @Wait int;SET @Wait=0;
                EXEC dbo.sp_ИзображенияДокументов_Copy @КодИзображенияДокумента=@ImageId,
                  @КодАрхиваИзображенийTo=@DestinationArchive,@Wait=@Wait OUTPUT;
                IF EXISTS(SELECT 1 FROM dbo.АрхивыИзображений_ИзображенияДокументов
                  WHERE КодИзображенияДокумента=@ImageId AND КодАрхиваИзображений=@DestinationArchive)
                  SET @Outcome=0;
                ELSE IF EXISTS(SELECT 1 FROM dbo.АрхивыИзображенийРепликация
                  WHERE КодИзображенияДокумента=@ImageId AND КодАрхиваИзображенийTo=@DestinationArchive)
                  SET @Outcome=1;
                ELSE RAISERROR('Replication receipt unavailable',16,1);
              END;
              COMMIT TRANSACTION;SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
              SELECT @Outcome AS Outcome;
            END TRY
            BEGIN CATCH
              IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
              SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
              RAISERROR('Archive replication request failed',16,1);
            END CATCH;
            """;
        try
        {
            var rows=await database.QueryAsync<CopyReceipt>("Content.RequestCopy",sql,parameters,token).ConfigureAwait(false);
            if(rows.Count!=1||rows[0].Outcome is not(0 or 1 or 3))throw new InvalidDataException("Invalid replication receipt.");
            return (ArchiveCopyOutcome)rows[0].Outcome;
        }
        catch(DatabaseFailureException error){throw new DocumentContentException($"Не удалось подтвердить запрос копии. Проверьте очередь архива перед повторной попыткой. Код операции: {error.OperationId}.");}
    }
    private sealed record CopyReceipt(int Outcome);
}
