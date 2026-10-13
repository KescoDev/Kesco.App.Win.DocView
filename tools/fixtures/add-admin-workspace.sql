-- Explicit user authorization: support Nick and admin without replacing either SID.
-- Employee 4 was created separately on 2026-10-07; this script requires that binding.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 5000;
DECLARE @lock int;
EXEC @lock = sys.sp_getapplock @Resource = N'DocView.TestWorkspace.v1',
@LockMode = 'Exclusive',
@LockOwner = 'Transaction',
@LockTimeout = 0;
IF @lock < 0
BEGIN
    RAISERROR ('Fixture operation is active.', 16, 1);
    RETURN;
END;
IF CONVERT (nvarchar (128), SERVERPROPERTY ('MachineName')) <> @machine
OR CONVERT (nvarchar (128), SERVERPROPERTY ('Edition')) NOT LIKE '%Developer%'
OR (
    SELECT COUNT (*)
    FROM dbo.Документы) <> 140
OR EXISTS (
    SELECT 1
    FROM dbo.Документы
    WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
OR EXISTS (
    SELECT 1
    FROM dbo.РегистрацияРассылки WITH (TABLOCKX, HOLDLOCK))
OR (
    SELECT COUNT (*)
    FROM Инвентаризация.dbo.Сотрудники) <> 4
OR EXISTS (
    SELECT 1
    FROM Инвентаризация.dbo.Сотрудники
    WHERE Примечания <> N'DOCVIEW-TEST-v1'
    OR Примечания IS NULL)
BEGIN
    RAISERROR ('Dedicated synthetic stand guard refused.', 16, 1);
    RETURN;
END;
DECLARE @operator int,
@admin int;
SELECT @operator = КодСотрудника
FROM Инвентаризация.dbo.Сотрудники
WHERE Login = 'docview.test.operator'
AND SID = SUSER_SID (N'AIMACHINE\Nick');
SELECT @admin = КодСотрудника
FROM Инвентаризация.dbo.Сотрудники
WHERE Login = 'docview.test.admin'
AND SID = SUSER_SID (N'AIMACHINE\admin')
AND SID = SUSER_SID ();
IF @operator IS NULL
OR @admin IS NULL
OR @operator = @admin
OR (
    SELECT COUNT (*)
    FROM Инвентаризация.dbo.fn_ТекущийСотрудник ()) <> 1
BEGIN
    RAISERROR ('Expected separate operator identities required.', 16, 1);
    RETURN;
END;
IF (
    SELECT COUNT (*)
    FROM dbo.ДокументыВРаботе
    WHERE КодСотрудника = @operator) <> 138
OR (
    SELECT COUNT (*)
    FROM dbo.ДокументыВРаботе
    WHERE КодСотрудника = @operator
    AND КодПапкиДокументов IS NULL) <> 125
OR (
    SELECT COUNT (*)
    FROM dbo.ПапкиДокументов
    WHERE КодСотрудника = @operator) <> 3
OR (
    SELECT COUNT (*)
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @operator) <> 138
OR EXISTS (
    SELECT 1
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @operator
    AND КодДокумента IN (139, 140))
BEGIN
    RAISERROR ('Original operator workspace differs.', 16, 1);
    RETURN;
END;
DECLARE @created bit = 0;
IF NOT EXISTS (
    SELECT 1
    FROM dbo.ДокументыВРаботе
    WHERE КодСотрудника = @admin)
AND NOT EXISTS (
    SELECT 1
    FROM dbo.ПапкиДокументов
    WHERE КодСотрудника = @admin)
AND NOT EXISTS (
    SELECT 1
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @admin)
BEGIN
    DECLARE @map TABLE (OldId int PRIMARY KEY, NewId int);
    DECLARE @old int,
    @parent int,
    @newParent int,
    @name varchar (50),
    @new int;
    DECLARE folders CURSOR LOCAL FAST_FORWARD FOR
    SELECT КодПапкиДокументов,
    Parent,
    ПапкаДокументов
    FROM dbo.ПапкиДокументов
    WHERE КодСотрудника = @operator
    ORDER BY L;
    OPEN folders;
    FETCH NEXT
    FROM folders INTO @old,
    @parent,
    @name;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @newParent = NULL;
        IF @parent IS NOT NULL
        BEGIN
            SELECT @newParent = NewId
            FROM @map
            WHERE OldId = @parent;
            IF @newParent IS NULL
            BEGIN
                RAISERROR ('Folder parent is outside operator workspace.', 16, 1);
                RETURN;
            END;
        END;
        INSERT dbo.ПапкиДокументов (ПапкаДокументов, КодСотрудника, Parent) VALUES (@name, @admin, @newParent);
        SELECT @new = КодПапкиДокументов
        FROM dbo.ПапкиДокументов
        WHERE КодСотрудника = @admin
        AND ПапкаДокументов = @name;
        INSERT @map VALUES (@old, @new);
        FETCH NEXT
        FROM folders INTO @old,
        @parent,
        @name;
    END;
    CLOSE folders;
    DEALLOCATE folders;
    INSERT dbo.ПраваДокументы (КодДокумента, КодСотрудника, ТипПрав)
    SELECT КодДокумента,
    @admin,
    ТипПрав
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @operator;
    INSERT dbo.ДокументыВРаботе (КодДокумента, КодСотрудника, КодПапкиДокументов)
    SELECT w.КодДокумента,
    @admin,
    m.NewId
    FROM dbo.ДокументыВРаботе w
    LEFT
    JOIN @map m ON m.OldId = w.КодПапкиДокументов
    WHERE w.КодСотрудника = @operator;
    SET @created = 1;
END;
IF (
    SELECT COUNT (*)
    FROM dbo.vwДокументы) <> 138
OR EXISTS (
    SELECT 1
    FROM dbo.vwДокументы
    WHERE КодДокумента IN (139, 140))
OR (
    SELECT COUNT (*)
    FROM dbo.vwПапкиДокументов) <> 3
OR (
    SELECT COUNT (*)
    FROM dbo.vwДокументыВРаботеСообщения
    WHERE КодСотрудника = @admin
    AND КодПапкиДокументов IS NULL) <> 125
OR (
    SELECT COUNT (*)
    FROM dbo.ДокументыВРаботе
    WHERE КодСотрудника = @admin) <> 138
OR EXISTS (
    SELECT КодДокумента, ТипПрав
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @operator EXCEPT
    SELECT КодДокумента, ТипПрав
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @admin)
OR EXISTS (
    SELECT КодДокумента, ТипПрав
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @admin EXCEPT
    SELECT КодДокумента, ТипПрав
    FROM dbo.ПраваДокументы
    WHERE КодСотрудника = @operator)
OR NOT EXISTS (
    SELECT 1
    FROM Инвентаризация.dbo.Сотрудники
    WHERE КодСотрудника = @operator
    AND SID = SUSER_SID (N'AIMACHINE\Nick'))
BEGIN
    RAISERROR ('Independent admin workspace verification failed.', 16, 1);
    RETURN;
END;
SELECT @admin EmployeeId,
@created Created,
138 VisibleDocuments,
125 RootWorkItems,
3 Folders,
CAST (1 AS bit) PrivateDocumentsHidden,
CAST (1 AS bit) NickBindingPreserved;
