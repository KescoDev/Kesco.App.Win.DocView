using System.Data;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Real SQL compiler/found triggers with isolated log fixtures; no email, fax, printing or schema changes.</summary>
[Collection("SQL stand")]
public sealed class DistributionSearchSqlStandTests
{
    [SqlStandFact]
    public async Task CompilerUsesTypedChannelsSameFiltersAndRelationalEmployeeConjunction()
    {
        await using var db=await Fixture.CreateAsync();
        // Only log sources are replaced by table variables. Authorized image/document views,
        // found-table triggers and rollback transaction remain real.
        var store=new SqlFoundSearchStore(new LogFixture(db));
        async Task<int[]> Find(ImageDistributionCriterion criterion)
        {
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([119,120,121,122,123,124,125]),criterion],FoundSearchMode.Replace),default);
            return (await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId).ToArray();
        }
        async Task Check(int[] expected, ImageDistributionCriterion criterion)
        {
            var actual = await Find(criterion);
            Assert.Equal(expected, actual);
        }
        await Check([122,123,124],new(ImageDistributionChannel.Fax,false));
        await Check([119,120,121,125],new(ImageDistributionChannel.Fax,true));
        await Check([123,125],new(ImageDistributionChannel.Email,false));
        await Check([119,120,121,122,124],new(ImageDistributionChannel.Email,true));
        await Check([124],new(ImageDistributionChannel.Email|ImageDistributionChannel.Fax,false,[1,2],true));
        await Check([119,120,121,122,123,125],new(ImageDistributionChannel.Email|ImageDistributionChannel.Fax,true,[1,2],true));
        await Check([124],new(ImageDistributionChannel.Fax,false,[1],false,new(2026,10,1),new(2026,10,2),"+111"));
        Assert.Empty(await Find(new(ImageDistributionChannel.Fax,false,from:new(2026,10,2))));
        await Check([121],new(ImageDistributionChannel.Print,false,destination:"alpha",containsText:true));
        Assert.Empty(await Find(new(ImageDistributionChannel.Print,false,destination:"alpha",containsText:false)));
        await Check([120],new(ImageDistributionChannel.Download,false,destination:"alpha",containsText:true));
        await Check([125],new(ImageDistributionChannel.Email,false,destination:"alpha@example.test"));
        await Check([120],new(ImageDistributionChannel.Download,false,destination:@"C:\alpha test\doc.pdf"));
    }

    [SqlStandFact]
    public async Task DIV011LiteralDestinationMatchesWithoutNormalizationWildcardsOrTruncation()
    {
        await using var db = await Fixture.CreateAsync();
        foreach (object[] example in DistributionSearchTests.LiteralDestinationCases())
        {
            string value = (string)example[0], destination = (string)example[2];
            bool contains = (bool)example[1], expected = (bool)example[3];
            var store = new SqlFoundSearchStore(new LogFixture(db, destination));
            foreach (bool negative in new[] { false, true })
            {
                var criterion = new ImageDistributionCriterion(ImageDistributionChannel.Print, negative, destination: value, containsText: contains);
                var receipt = await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([121]), criterion], FoundSearchMode.Replace), default);
                Assert.Equal(expected != negative ? 1 : 0, receipt!.Count);
                Assert.Equal(value, criterion.Destination);
            }
        }
    }

    [SqlStandFact]
    public async Task ActualFaxViewRespectsSuccessfulOutgoingEventsAndCurrentEmployeeMapping()
    {
        await using var db=await Fixture.CreateAsync();
        Assert.Equal(0,Assert.Single(await db.QueryAsync<int>("Test.NoUdpSubscribers","""
            SELECT COUNT (*)
            FROM dbo.РегистрацияРассылки
            """,null,default)));
        await db.ExecuteAsync("""
            DECLARE @Sender varchar (150) = (
                SELECT LoginFull
                FROM Инвентаризация.dbo.Сотрудники
                WHERE КодСотрудника = 1);
            INSERT dbo.[log] (КодПапкиФаксов, Status, Direction, АдресОтправителя, АдресПолучателя, ВремяКонцаПередачи) VALUES (2,
                0, 2, @Sender, '+111', '20261001');
            DECLARE @Fax int = CONVERT (int, SCOPE_IDENTITY ());
            INSERT dbo.Факсы_ИзображенияДокументов (КодФакса, КодИзображенияДокумента) VALUES (@Fax, 2);
            INSERT dbo.[log] (КодПапкиФаксов, Status, Direction, АдресОтправителя, АдресПолучателя, ВремяКонцаПередачи) VALUES (2,
                510, 2, @Sender, '+111', '20261001');
            SET @Fax = CONVERT (int, SCOPE_IDENTITY ());
            INSERT dbo.Факсы_ИзображенияДокументов (КодФакса, КодИзображенияДокумента) VALUES (@Fax, 3);
            INSERT dbo.[log] (КодПапкиФаксов, Status, Direction, АдресОтправителя, АдресПолучателя, ВремяКонцаПередачи) VALUES (1,
                0, 1, @Sender, '+111', '20261001');
            SET @Fax = CONVERT (int, SCOPE_IDENTITY ());
            INSERT dbo.Факсы_ИзображенияДокументов (КодФакса, КодИзображенияДокумента) VALUES (@Fax, 4);
            """);
        var store=new SqlFoundSearchStore(db);
        foreach(bool negative in new[]{false,true})
        {
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([122,123,124]),new ImageDistributionCriterion(ImageDistributionChannel.Fax,negative,[1],from:new(2026,10,1),until:new(2026,10,2),destination:"+111")],FoundSearchMode.Replace),default);
            Assert.Equal(negative?[122,123]:[124],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
    }

    private sealed class LogFixture(ITransactionalDatabaseExecutor inner, string? destination = null):ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)=>inner.QueryAsync<T>(name,sql,parameters,token,type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)
        {
            string fixture="""
                DECLARE @Email TABLE (КодИзображенияДокумента int, КодСотрудника int, ВремяОтправки datetime, EmailПолучателя varchar (300));
                INSERT @Email VALUES (1, 1, '20261001', 'alpha@example.test'),
                (3, 2, '20261001', 'target');
                DECLARE @Fax TABLE (КодИзображенияДокумента int, КодСотрудника int, ВремяОтправки datetime, АдресПолучателя varchar (300),
                    Direction int, ТипОтправления int);
                INSERT @Fax VALUES (2, 1, '20261001', '+111', 2, 1),
                (2, 2, '20261001', '+111', 2, 1),
                (3, 1, '20261001', '+222', 2, 1),
                (4, 2, '20261001', '+222', 2, 1),
                (1, 1, '20261001', 'alpha@example.test', 2, 2),
                (5, 1, '20261001', '+333', 1, 1),
                (7, 1, '20261001', 'email@example.test', 2, 2);
                DECLARE @Print TABLE (КодИзображенияДокумента int, КодСотрудника int, ВремяПечати datetime, Принтер nvarchar (max));
                INSERT @Print VALUES (5, 1, '20261001', 'Printer alpha');
                DECLARE @Disk TABLE (КодИзображенияДокумента int, КодСотрудника int, ВремяСохранения datetime, Путь nvarchar (500));
                INSERT @Disk VALUES (6, 1, '20261001', N'C:\alpha test\doc.pdf');
                """;
            if (destination is not null)
            {
                fixture += """
                    
                    UPDATE @Print SET Принтер = @FixtureDestination;
                    
                    """;
                parameters = new Dictionary<string, object?>((IDictionary<string, object?>)parameters!) { ["FixtureDestination"] = destination };
            }
            string compiled=sql.Replace("dbo.logEmail e","@Email e").Replace("dbo.logPrint e","@Print e")
                .Replace("dbo.logSaveDisk e","@Disk e").Replace("dbo.vwИзображенияДокументовlog e","@Fax e");
            return inner.WriteAsync<T>(name,fixture+Environment.NewLine+compiled,parameters,token,type);
        }
    }
}
