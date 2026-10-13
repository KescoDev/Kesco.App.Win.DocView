using System.Security.Cryptography;
using System.Text;
using DocView.DataAccess;

namespace DocView.Tests;

/// <summary>Bounded equality evidence for populated synthetic fixtures; never logs or restores raw table payload.</summary>
/// <remarks>Captured before fixture setup and after owned cleanup. Explicit columns cover preference,
/// activity and message/work side effects; a mismatch fails instead of overwriting unrelated state.</remarks>
internal sealed record SqlFixtureSnapshot(string Settings, string Activity, string Messages, string Recipients, string Queue, string Work)
{
    /// <summary>Reads six bounded payloads sequentially, also supporting one rollback-owned connection without MARS.</summary>
    /// <remarks>Each read has a 30-second deadline. Returned hashes contain no reconstructible raw rows;
    /// the caller compares before/after records and owns observation of failures.</remarks>
    internal static async Task<SqlFixtureSnapshot> ReadAsync(IDatabaseExecutor db)
    {
        return new(await Digest(db, "Настройки", 3, SettingsColumns, "SID"),
            await Digest(db, "ПоследняяАктивностьСотрудника", 3, "КодСотрудника,Когда", "КодСотрудника"),
            await Digest(db, "Сообщения", 2000, "КодСообщения,Сообщение,КодДокумента,КодСотрудникаОтправителя,Отправитель,Sender,Получатели,Recipients,Персональное,Отправлено", "КодСообщения"),
            await Digest(db, "ПолучателиСообщений", 2000, "КодСообщения,КодСотрудникаПолучателя,КодСообщенияОсновного,Прочитано", "КодСообщения,КодСотрудникаПолучателя"),
            await Digest(db, "ПолучателиСообщенийНаОтправку", 2000, "КодСообщения,КодСотрудникаПолучателя,НачалоОбработки", "КодСообщения,КодСотрудникаПолучателя"),
            await Digest(db, "ДокументыВРаботе", 2000, "КодДокументаВРаботе,КодДокумента,КодСотрудника,КодПапкиДокументов,ВремяСообщения,Прочитан,Изменил,Изменено", "КодДокументаВРаботе"));
    }

    // Identifiers are private constants, never arbitrary caller data or an unbounded table dump.
    private static async Task<string> Digest(IDatabaseExecutor db, string table, int limit, string columns, string order)
    {
        string sql = $$"""
            IF (
                SELECT COUNT (*)
                FROM dbo.[{{table}}]) > {{limit}}
            BEGIN
                RAISERROR ('Synthetic snapshot exceeds its bound', 16, 1);
                RETURN;
            END;
            SELECT (
                SELECT COUNT (*)
                FROM dbo.[{{table}}]) AS [RowCount],
            CONVERT (nvarchar (max), (
                    SELECT {{columns}}
                    FROM dbo.[{{table}}]
                    ORDER BY {{order}} FOR XML RAW ('row'), ROOT ('snapshot'), BINARY BASE64, TYPE)) AS Payload;
            """;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var row = Assert.Single(await db.QueryAsync<PayloadRow>("Test.FixtureSnapshot", sql, null, deadline.Token));
        Assert.True(row.RowCount == 0 || row.Payload is not null, $"Missing populated snapshot payload for {table}");
        // SQL's empty typed FOR XML result can map to null; only a proven zero-row snapshot admits it.
        string payload = $"{row.RowCount}:{row.Payload ?? "<snapshot />"}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }

    private sealed record PayloadRow(int RowCount, string? Payload);

    private const string SettingsColumns = """
        SID,КодЛица,ПорядокГруппировки,КодыДокументовСвязующих,УведомлениеСообщения,ВремяОтметкиПрочтения,
        ДокументыПодуровней,ФильтрДатыАрхивирования,ФильтрДатыДокумента,ФильтрДатыСоздания,ПодтвУдаления,
        ПодтвГрупповыхОпераций,ПоказыватьНовости,СохранениеДобавитьВРаботу,СохранениеОткрытьСохранённый,
        СохранениеПослатьСообщение,ПодписьВыполненоСообщение,ФаксыВходящиеТолькоНеСохранённые,
        ФаксыОтправленныеТолькоНеСохранённые,ПереходНаСледующийПриОтправкеСообщения,
        ИскатьНесколькоДокументовПоШтрихкоду,ЛичныеСпискиРассылкиПоказыватьПервыми,
        ПрочитыватьСообщениеПриЗавершенииРаботы,Принтер,ВремяОбновленияПапокЗапросов
        """;
}
