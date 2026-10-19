using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Явная команда рабочей очереди репликации, отключённая на импортированном стенде разработки.</summary>
/// <remarks>Composition must affirm the external native/master capability before enabling this adapter. Disabled means
/// no database/native procedure call. Enabled calls the original RPC with Int InputOutput Wait=1; the server
/// owns copy/queue selection. Read-only preflight and subsequent receipt are not atomic with that original call.
/// No retry after uncertain commit. SQL2008R2 syntax; production native dependency/runtime not verified here.
/// DataAccess owns connections and error handling; caller owns the cancellable task.</remarks>
public sealed class SqlArchiveCopyRequester(IDatabaseExecutor database, bool enableNativeReplication = false) : IArchiveCopyRequester
{
    /// <inheritdoc />
    public async Task<ArchiveCopyOutcome> RequestAsync(DocumentReadContext context, int documentId, int imageId,
        int destinationArchiveId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (documentId <= 0 || imageId <= 0 || destinationArchiveId <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        if (!enableNativeReplication) return ArchiveCopyOutcome.Unsupported;
        var parameters = new Dictionary<string, object?> { ["DocumentId"] = documentId, ["ImageId"] = imageId, ["DestinationArchive"] = destinationArchiveId };
        var (prelude, filter) = DocumentReadSql.For(context, parameters);
        string preflight = prelude + $$"""
              IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                JOIN dbo.vwИзображенияДокументов i ON i.КодДокумента = d.КодДокумента
                WHERE d.КодДокумента = @DocumentId
                AND i.КодИзображенияДокумента = @ImageId
                AND ({{filter}}))
            OR NOT EXISTS (
                SELECT 1
                FROM dbo.АрхивыИзображений
                WHERE КодАрхиваИзображений = @DestinationArchive)
            BEGIN
                SELECT 3 AS Outcome;
                RETURN;
            END;
            ELSE
            IF EXISTS (
                SELECT 1
                FROM dbo.АрхивыИзображений_ИзображенияДокументов
                WHERE КодИзображенияДокумента = @ImageId
                AND КодАрхиваИзображений = @DestinationArchive)
            BEGIN
                SELECT 0 AS Outcome;
                RETURN;
            END;
            SELECT 1 AS Outcome;
            """;
        try
        {
            var checks = await database.QueryAsync<CopyReceipt>("Content.RequestCopy.Preflight", preflight, parameters, token).ConfigureAwait(false);
            if (checks.Count != 1 || checks[0].Outcome is not (0 or 1 or 3)) throw new InvalidDataException("Invalid replication preflight.");
            if (checks[0].Outcome != 1) return (ArchiveCopyOutcome)checks[0].Outcome;
            if (database is not INonQueryDatabaseExecutor commands)
                throw new NotSupportedException("Replication requires the original nonquery procedure boundary.");
            var response = await commands.ExecuteProcedureAsync("Content.RequestCopy", "sp_ИзображенияДокументов_Copy",
                [new("@КодИзображенияДокумента",SqlDbType.Int,imageId),new("@КодАрхиваИзображенийTo",SqlDbType.Int,destinationArchiveId),
                 new("@Wait",SqlDbType.Int,1,ParameterDirection.InputOutput)], token).ConfigureAwait(false);
            var waits = response.Outputs.Where(value => value.Name == "@Wait").ToArray();
            if (waits.Length != 1 || waits[0].Value is not int wait || wait is not (0 or 1))
                throw new DocumentContentException("Результат копирования не подтверждён. Проверьте архив перед повтором.");
            // Исходный @Wait управляет сервером, но неизменившийся ввод не является подтверждением физического файла.
            var rows = await database.QueryAsync<CopyReceipt>("Content.RequestCopy.Receipt", """
                IF EXISTS (
                    SELECT 1
                    FROM dbo.АрхивыИзображений_ИзображенияДокументов
                    WHERE КодИзображенияДокумента = @ImageId
                    AND КодАрхиваИзображений = @DestinationArchive)
                SELECT 0 AS Outcome;
                ELSE
                IF EXISTS (
                    SELECT 1
                    FROM dbo.АрхивыИзображенийРепликация
                    WHERE КодИзображенияДокумента = @ImageId
                    AND КодАрхиваИзображенийTo = @DestinationArchive)
                SELECT 1 AS Outcome;
                ELSE
                SELECT 2 AS Outcome;
                """, parameters, token).ConfigureAwait(false);
            if (rows.Count != 1 || rows[0].Outcome is not (0 or 1))
                throw new DocumentContentException("Результат копирования не подтверждён. Проверьте архив перед повтором.");
            return (ArchiveCopyOutcome)rows[0].Outcome;
        }
        catch (DatabaseFailureException error) { throw new DocumentContentException($"Не удалось подтвердить запрос копии. Проверьте очередь архива перед повторной попыткой. Код операции: {error.OperationId}."); }
        catch (DatabaseNonQueryException error) { throw new DocumentContentException($"Не удалось подтвердить запрос копии. Проверьте архив перед повторной попыткой. Код операции: {error.Failure.OperationId}."); }
        catch (DatabaseNonQueryCanceledException error) when (error.DispatchAttempted) { throw new DocumentContentException($"Копирование прервано; результат неизвестен. Проверьте архив перед повтором. Код операции: {error.OperationId}."); }
    }
    private sealed record CopyReceipt(int Outcome);
}
