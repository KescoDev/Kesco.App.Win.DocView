using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Independent positive/negative SQL expectations for correlated messages, image metadata, linked people, forms and cyclic links.</summary>
/// <remarks>Uses synthetic stand IDs and original triggers, never disables constraints or commits fixture mutations.</remarks>
[Collection("SQL stand")]
public sealed class ExtendedWorkflowSqlStandTests
{
    [SqlStandFact]
    public async Task SplitMessageAndImageRowsCannotSatisfyOneCorrelatedCondition()
    {
        await using var db = await Fixture.CreateAsync();
        await db.GrantAsync(0);
        await db.ExecuteAsync("""
            INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (N'prefix [x]% _~',
                123, 2, 'test');
            DECLARE @Message int = CONVERT (int, SCOPE_IDENTITY ());
            -- INSERT records the current author. Model an older message from employee 2
            -- with authorized stand-only UPDATE; all existing triggers remain enabled.
            UPDATE dbo.Сообщения SET КодСотрудникаОтправителя = 2
            WHERE КодСообщения = @Message;
            INSERT dbo.ПолучателиСообщений (КодСообщения, КодСотрудникаПолучателя) VALUES (@Message, 1);
            INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (N'other', 123, 1,
                'test');
            SET @Message = CONVERT (int, SCOPE_IDENTITY ());
            INSERT dbo.ПолучателиСообщений (КодСообщения, КодСотрудникаПолучателя) VALUES (@Message, 2);
            INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (N'prefix xAA', 124,
                2, 'test');
            SET @Message = CONVERT (int, SCOPE_IDENTITY ());
            INSERT dbo.ПолучателиСообщений (КодСообщения, КодСотрудникаПолучателя, Прочитано) VALUES (@Message, 2, GETDATE ());
            UPDATE dbo.Сообщения SET КодСотрудникаОтправителя = 2
            WHERE КодСообщения = @Message;
            UPDATE dbo.ИзображенияДокументов SET Изменил = 2
            WHERE КодДокумента = 123;
            UPDATE dbo.ИзображенияДокументов SET Сохранил = 2,
            Изменил = 2
            WHERE КодДокумента = 125;
            INSERT dbo.ИзображенияДокументов (КодДокумента, Сохранил, Сохранено, КодХранилища, ИзменилХранилище, ИзмененоХранилище,
                ТипИзображения, Страниц, Размер, Изменил, Изменено) VALUES (123, 2, GETUTCDATE (), 1, 1, GETUTCDATE (), 'PDF',
                10, 100, 1, GETUTCDATE ());
            """);
        var store = new SqlFoundSearchStore(db);
        await Check(store, "<Option name='Message.FromTo.Employees' value='2' value2='2'/>", 124);
        await Check(store, "<Option name='Message.FromTo.Employees' value='1' value2='2'/>", 123);
        await Check(store, "<Option name='Message.Incoming.Text' value='[x]%' mode='intext'/>", 123);
        await Check(store, "<Option name='Message.Incoming.Text' value='[x]%' mode='starttext'/>");
        await Check(store, "<Option name='Message.Incoming.By' value='2'/><Option name='Message.Incoming.Unread'/>", 123);
        await Check(store, "<Option name='Message.Incoming.Read'/><Option name='Message.Incoming.Unread'/>");
        await Check(store, "<Option name='Image.Сохранил' value='1'/><Option name='Image.ChangedBy' value='1'/>", 124);
        await Check(store, "<Option name='Image.Сохранил' value='2'/><Option name='Image.КоличествоСтраниц' min='10' max='10'/>", 123);
        await Check(store, "<Option name='Image.Сохранил' value='1'/><Option name='Image.КоличествоСтраниц' min='10' max='10'/>");
    }

    [SqlStandFact]
    public async Task LinkedPeopleFormsAndCycleTraversalKeepPositiveAndNegativeSelections()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица, Положение) VALUES (123, 1, 0),
            (123, 2, 0),
            (124, 2, 0),
            (125, 3, 0);
            -- Keep this search fixture's single person, replacing the valid lasting B11 person selection after inserting its replacement.
            DELETE dbo.ЛицаДокументов
            WHERE КодДокумента = 125
            AND КодЛица IN (1, 2);
            INSERT dbo.ДокументыДанные (КодДокумента, Money1) VALUES (124, 20),
            (125, 10);
            INSERT dbo.СвязиДокументов (КодДокументаОснования, КодДокументаВытекающего, ПорядокОснования, ПорядокВытекающего,
                Изменил, Изменено) VALUES (123, 124, 0, 0, 1, GETUTCDATE ()),
            (124, 125, 0, 0, 1, GETUTCDATE ()),
            (125, 123, 0, 0, 1, GETUTCDATE ());
            """);
        var store = new SqlFoundSearchStore(db);
        await Check(store, "<Option name='ЛицаКонтрагенты' value='1,2' mode='and'/>", 123);
        await Check(store, "<Option name='ЛицаКонтрагенты' value='2' mode='or'/>", 123, 124);
        await Check(store, "<Option name='ЛицаКонтрагенты' PersonOrganization='true'/>", 123);
        await Check(store, "<Option name='ЛицаКонтрагенты' PersonOrganization='true' PersonCheck='true'/>");
        await Check(store, "<Option name='ЛицаКонтрагенты' PersonOrganization='true' PersonUncheck='true'/>", 123);
        await Check(store, "<Option name='ЛицаКонтрагенты' PersonThemes='999;missing' PersonSubThemes='true'/>");
        await Check(store, "<Option name='СуммаДокумента' min='10' max='10'/>", 125);
        await Check(store, "<Option name='СуммаДокумента' min='11' max='20'/>", 124);
        await Check(store, "<Option name='EForm.ChangedBy' value='999'/>");
        await Check(store, "<Option name='СвязанСДокументом' ID='123' Osnovaniya='true' Vytekayuschie='false'/>", 125);
        await Check(store, "<Option name='СвязанСДокументом' ID='123' Osnovaniya='true' OsnovaniyaAll='true' Vytekayuschie='false'/>", 123, 124, 125);
        await Check(store, "<Option name='ТипОснования' value='999999C'/>");
        await Check(store, "<Option name='НетТипаОснования' value='999999C'/>", 123, 124, 125);
    }

    private static async Task Check(SqlFoundSearchStore store, string options, params int[] expected)
    {
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([123,124,125]),
            ..ExtendedSignatureSearchTests.Parse(options)], FoundSearchMode.Replace), default);
        Assert.Equal(expected, (await store.ReadAsync(new(), default)).Items.Select(x => x.DocumentId));
    }
}
