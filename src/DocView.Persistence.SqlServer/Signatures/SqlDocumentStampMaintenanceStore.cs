using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Original StampDALC/StampRightsDALC/StampChecksDALC targets, types, order and separate transactions.</summary>
public sealed class SqlDocumentStampMaintenanceStore(IOriginalStampSqlExecutor database, IDatabaseExecutor reads) : IDocumentStampMaintenanceStore
{
    public async Task<IReadOnlyList<StampMaintenanceCatalogItem>> ReadCatalogAsync(CancellationToken token)
    {
        var rows = await reads.QueryAsync<StampMaintenanceCatalogItem>("Stamp.AdministrativeCatalog",
            """
                SELECT TOP (1001) КодШтампа AS Id,
                Штамп AS Name,
                ШтампEn AS NameEn
                FROM Штампы
                WHERE Удален = 0
                ORDER BY КодШтампа
                """, null, token).ConfigureAwait(false);
        if (rows.Count > 1000 || rows.Any(x => x.Id <= 0)) throw new InvalidDataException("Administrative stamp catalog exceeds its bound.");
        return rows;
    }
    public async Task SetNameAsync(int id, string name, bool english, CancellationToken token)
    {
        int changed = await database.ExecuteStampNonQueryAsync(new(
            english ? """
                UPDATE Штампы SET ШтампEn = @Value
                WHERE КодШтампа = @ID
                """ : """
                UPDATE Штампы SET Штамп = @Value
                WHERE КодШтампа = @ID
                """,
            [new("@Value", english ? SqlDbType.VarChar : SqlDbType.NVarChar, name), new("@ID", SqlDbType.Int, id)]), token).ConfigureAwait(false);
        if (changed <= 0) throw new InvalidDataException("Stamp name update was not confirmed.");
    }
    public async Task<int> CreateAsync(string name, string nameEn, byte[] bmp, CancellationToken token)
    {
        var value = await database.ExecuteStampScalarAsync(new(
            """
                INSERT INTO Штампы (Штамп, ШтампEn, Изображение) VALUES (@Name, @NameEn, @Stamp)
                SELECT SCOPE_IDENTITY ()
                """,
            Names(name, nameEn), [.. bmp]), token).ConfigureAwait(false);
        return value is decimal id && id is > 0 and <= int.MaxValue && decimal.Truncate(id) == id ? (int)id : throw new InvalidDataException("Unconfirmed stamp identity.");
    }
    public async Task ReplaceAsync(int id, string name, string nameEn, byte[] bmp, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        int changed = await database.ExecuteStampNonQueryAsync(new("""
            UPDATE Штампы SET Штамп = @Name,
            ШтампEn = @NameEn,
            Изображение = @Stamp
            WHERE КодШтампа = @Id
            """,
            Names(name, nameEn).Add(new("@Id", SqlDbType.Int, id)), [.. bmp]), token).ConfigureAwait(false);
        if (changed <= 0) throw new InvalidDataException("Stamp update did not confirm an existing row.");
    }
    public Task SetCreatorRightsAsync(int id, int actorId, CancellationToken token) => database.ExecuteStampTransactionAsync([
        new("""
            DELETE vwПраваШтампы
            WHERE КодШтампа = @Id
            """, [new("@Id", SqlDbType.Int, id)]),
        new("""
            INSERT vwПраваШтампы (КодШтампа, КодСотрудника, ДаватьПраваЗамещающим) VALUES (@Id, @UserId, @EnableProxies)
            """,
            [new("@Id", SqlDbType.Int, id), new("@UserId", SqlDbType.Int, actorId), new("@EnableProxies", SqlDbType.Bit, false)])], token);
    public Task AddCreatorRuleAsync(int id, int actorId, CancellationToken token) => database.ExecuteStampTransactionAsync([
        new("""
            INSERT ПраваНаУстановкуШтампов (КодШтампа, КодСотрудника, КодТипаДокумента, КодЛица) VALUES (@Id, @UserId, @DocType,
                @PersId)
            """,
            [new("@Id", SqlDbType.Int, id), new("@UserId", SqlDbType.Int, actorId), new("@DocType", SqlDbType.Int, DBNull.Value), new("@PersId", SqlDbType.Int, DBNull.Value)])], token);
    private static ImmutableArray<DatabaseProcedureParameter> Names(string name, string nameEn) =>
        [new("@Name", SqlDbType.NVarChar, name), new("@NameEn", SqlDbType.VarChar, nameEn)];
}
