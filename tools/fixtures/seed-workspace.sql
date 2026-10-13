-- Dedicated localhost stand fixture. No DDL, trigger changes, role grants or real data.
-- Invoked in one cross-database transaction by Initialize-DocViewStand.ps1.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @lockResult int;
EXEC @lockResult = sys.sp_getapplock @Resource = N'DocView.TestWorkspace.v1',
@LockMode = 'Exclusive',
@LockOwner = 'Transaction',
@LockTimeout = 0;
IF @lockResult < 0
BEGIN
    RAISERROR ('Another fixture operation is running.', 16, 1);
    RETURN;
END;
IF EXISTS (
    SELECT 1
    FROM dbo.РегистрацияРассылки)
BEGIN
    RAISERROR ('Fixture requires an inactive notification registry.', 16, 1);
    RETURN;
END;
-- An exact fixture can be inspected again; any other populated stand needs review.
DECLARE @existing int = (
    SELECT COUNT (*)
    FROM dbo.Документы);
IF @existing > 0
BEGIN
    IF @existing <> 140
    OR EXISTS (
        SELECT 1
        FROM dbo.Документы
        WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
    OR (
        SELECT COUNT (*)
        FROM Инвентаризация.dbo.Сотрудники) <> 3
    OR (
        SELECT COUNT (*)
        FROM Инвентаризация.dbo.Сотрудники
        WHERE Примечания = N'DOCVIEW-TEST-v1') <> 3
    OR NOT EXISTS (
        SELECT 1
        FROM Инвентаризация.dbo.Сотрудники
        WHERE Login = 'docview.test.operator'
        AND SID = SUSER_SID ())
    BEGIN
        RAISERROR ('Stand contains non-fixture or incomplete data; automatic reseeding is refused.', 16, 1);
        RETURN;
    END;
    -- Source person procedures populate this search copy explicitly; direct fixture inserts did not.
    -- Repair only marked synthetic rows, using the same existing normalization functions (no DDL).
    UPDATE Справочники.dbo.Лица SET КличкаRL = Инвентаризация.dbo.fn_SplitWords (Инвентаризация.dbo.fn_ReplaceRusLat (Кличка))
    WHERE Примечание LIKE N'DOCVIEW-TEST-v1:%'
    AND КличкаRL = '';
    RETURN;
END;
IF EXISTS (
    SELECT 1
    FROM Инвентаризация.dbo.Сотрудники)
OR EXISTS (
    SELECT 1
    FROM Инвентаризация.dbo.ЛицаЗаказчики)
OR EXISTS (
    SELECT 1
    FROM Справочники.dbo.Лица)
OR EXISTS (
    SELECT 1
    FROM dbo.ТипыДокументов)
OR EXISTS (
    SELECT 1
    FROM dbo.ПапкиДокументов)
OR EXISTS (
    SELECT 1
    FROM dbo.ДокументыВРаботе)
OR EXISTS (
    SELECT 1
    FROM dbo.ПраваДокументы)
BEGIN
    RAISERROR ('Initial fixture requires empty business tables; existing data is preserved.', 16, 1);
    RETURN;
END;
IF NOT EXISTS (
    SELECT 1
    FROM Инвентаризация.dbo.Языки
    WHERE Язык = 'ru')
INSERT Инвентаризация.dbo.Языки (Язык, Описание) VALUES ('ru', 'Русский');
INSERT Справочники.dbo.Лица (ТипЛица, Кличка, КличкаRL, Примечание) VALUES (1, N'Тестовая организация DocView',
    Инвентаризация.dbo.fn_SplitWords (Инвентаризация.dbo.fn_ReplaceRusLat (N'Тестовая организация DocView')), N'DOCVIEW-TEST-v1: синтетическая организация');
DECLARE @company int = CONVERT (int, SCOPE_IDENTITY ());
INSERT Инвентаризация.dbo.ЛицаЗаказчики (КодЛица, Кличка, КраткоеНазваниеРус, КраткоеНазваниеЛат, ЕстьДолжности) VALUES (@company,
    'Тестовая организация DocView', 'Тестовая организация DocView', 'DocView test organization', 0);
DECLARE @people TABLE (N int PRIMARY KEY, LastName nvarchar (50), FirstName nvarchar (50), Login varchar (32), PersonId int NULL,
    EmployeeId int NULL);
INSERT @people (N, LastName, FirstName, Login) VALUES (1, N'Тестов', N'Оператор', 'docview.test.operator'),
(2, N'Проверочкин', N'Рецензент', 'docview.test.reviewer'),
(3, N'Примеров', N'Наблюдатель', 'docview.test.observer');
DECLARE @n int = 1,
@last nvarchar (50),
@first nvarchar (50),
@login varchar (32),
@person int;
WHILE @n <= 3
BEGIN
    SELECT @last = LastName,
    @first = FirstName,
    @login = Login
    FROM @people
    WHERE N = @n;
    INSERT Справочники.dbo.Лица (ТипЛица, Кличка, КличкаRL, Примечание) VALUES (2, @last + N' ' + @first, Инвентаризация.dbo.fn_SplitWords (Инвентаризация.dbo.fn_ReplaceRusLat (@last + N' ' + @first)),
        N'DOCVIEW-TEST-v1: вымышленный сотрудник');
    SET @person = CONVERT (int, SCOPE_IDENTITY ());
    -- GUID preserves the test Windows SID through the existing employee trigger.
    -- Other employees have no SID: their workspaces must remain invisible to this login.
    INSERT Инвентаризация.dbo.Сотрудники (Фамилия, Имя, Отчество, КодЛица, КодЛицаЗаказчика, Пол, Состояние, Login,
        GUID, SID, AccountDisabled, Примечания) VALUES (@last, @first, N'', @person, @company, 'м', 0, @login, CASE WHEN @n = 1 THEN NEWID ()
        ELSE NULL
    END, CASE WHEN @n = 1 THEN SUSER_SID ()
    ELSE NULL
    END, CASE WHEN @n = 1 THEN 0
    ELSE NULL
    END, N'DOCVIEW-TEST-v1');
UPDATE @people SET PersonId = @person,
EmployeeId = CONVERT (int, SCOPE_IDENTITY ())
WHERE N = @n;
SET @n = @n + 1;
END;
DECLARE @operator int = (
    SELECT EmployeeId
    FROM @people
    WHERE N = 1),
@reviewer int = (
    SELECT EmployeeId
    FROM @people
    WHERE N = 2),
@observer int = (
    SELECT EmployeeId
    FROM @people
    WHERE N = 3);
IF (
    SELECT COUNT (*)
    FROM Инвентаризация.dbo.fn_ТекущийСотрудник ()) <> 1
BEGIN
    RAISERROR ('Current Windows principal did not resolve to exactly one fixture employee.', 16, 1);
    RETURN;
END;
-- INSTEAD OF triggers own nested-set L/R and identity generation. Read IDs by unique fixture names.
INSERT dbo.ТипыДокументов (ТипДокумента, TypeDoc) VALUES ('Тестовый договор', 'Test contract');
INSERT dbo.ТипыДокументов (ТипДокумента, TypeDoc) VALUES ('Тестовый акт', 'Test certificate');
INSERT dbo.ТипыДокументов (ТипДокумента, TypeDoc) VALUES ('Тестовый счёт', 'Test invoice');
DECLARE @contract int = (
    SELECT КодТипаДокумента
    FROM dbo.ТипыДокументов
    WHERE TypeDoc = 'Test contract'),
@certificate int = (
    SELECT КодТипаДокумента
    FROM dbo.ТипыДокументов
    WHERE TypeDoc = 'Test certificate'),
@invoice int = (
    SELECT КодТипаДокумента
    FROM dbo.ТипыДокументов
    WHERE TypeDoc = 'Test invoice');
INSERT dbo.ПапкиДокументов (ПапкаДокументов, КодСотрудника) VALUES ('Тестовые договоры', @operator);
DECLARE @contracts int = (
    SELECT КодПапкиДокументов
    FROM dbo.ПапкиДокументов
    WHERE КодСотрудника = @operator
    AND ПапкаДокументов = 'Тестовые договоры');
INSERT dbo.ПапкиДокументов (ПапкаДокументов, КодСотрудника, Parent) VALUES ('2026', @operator, @contracts);
DECLARE @year int = (
    SELECT КодПапкиДокументов
    FROM dbo.ПапкиДокументов
    WHERE КодСотрудника = @operator
    AND Parent = @contracts);
INSERT dbo.ПапкиДокументов (ПапкаДокументов, КодСотрудника) VALUES ('Пустая тестовая папка', @operator);
INSERT dbo.ПапкиДокументов (ПапкаДокументов, КодСотрудника) VALUES ('Документы рецензента', @reviewer);
DECLARE @private int = (
    SELECT КодПапкиДокументов
    FROM dbo.ПапкиДокументов
    WHERE КодСотрудника = @reviewer);
SET @n = 1;
DECLARE @document int,
@owner int,
@folder int,
@date datetime = CONVERT (datetime, '20260930', 112);
WHILE @n <= 140
BEGIN
    SET @owner = CASE WHEN @n = 139 THEN @reviewer WHEN @n = 140 THEN @observer
    ELSE @operator
END;
SET @folder = CASE WHEN @n BETWEEN 126
AND 135 THEN @contracts WHEN @n BETWEEN 136
AND 138 THEN @year WHEN @n = 139 THEN @private
ELSE NULL
END;
INSERT dbo.Документы (КодТипаДокумента, НазваниеДокумента, НомерДокумента, ДатаДокумента, Описание) VALUES (CASE @n % 3 WHEN 0 THEN @contract WHEN 1 THEN @certificate
    ELSE @invoice
    END, CASE WHEN @n = 125 THEN N''
    ELSE N'Тестовый документ ' +
    RIGHT ('000' + CONVERT (varchar, @n), 3)
    END, N'DV-TEST-' +
    RIGHT ('000' + CONVERT (varchar, @n), 3), CASE WHEN @n = 124 THEN NULL
    ELSE DATEADD (day, - (@n % 30), @date)
    END, N'DOCVIEW-TEST-v1: синтетический документ для стенда.' + NCHAR (13) + NCHAR (10) + N'Не содержит рабочих данных.');
SET @document = CONVERT (int, SCOPE_IDENTITY ());
IF @owner <> @operator
BEGIN
    -- Insertion grants the creator access. Isolated fixtures intentionally belong only to their owner.
    DELETE dbo.ПраваДокументы
    WHERE КодДокумента = @document
    AND КодСотрудника = @operator;
    INSERT dbo.ПраваДокументы (КодДокумента, КодСотрудника, ТипПрав) VALUES (@document, @owner, 1);
END;
INSERT dbo.ДокументыВРаботе (КодДокумента, КодСотрудника, КодПапкиДокументов) VALUES (@document, @owner, @folder);
SET @n = @n + 1;
END;
-- B11 requires a valid lasting person selection: the original DELETE trigger forbids removing the final person.
INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица)
SELECT 125,
Id
FROM (
    SELECT 1 AS Id
    UNION ALL
    SELECT 2) fixture
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.ЛицаДокументов existing
    WHERE existing.КодДокумента = 125
    AND existing.КодЛица = fixture.Id);
IF (
    SELECT COUNT (*)
    FROM dbo.vwДокументыВРаботеСообщения
    WHERE КодСотрудника = @operator
    AND КодПапкиДокументов IS NULL) <> 125
OR (
    SELECT COUNT (*)
    FROM dbo.vwДокументы) <> 138
OR (
    SELECT COUNT (*)
    FROM dbo.vwПапкиДокументов) <> 3
RAISERROR ('Fixture visibility validation failed.', 16, 1);
