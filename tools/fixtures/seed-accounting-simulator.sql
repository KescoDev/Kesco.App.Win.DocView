-- Isolated development fixture for BuhDALC.Get1CName. This is not a production schema export.
-- Invoked only by Initialize-DocViewAccountingSimulator.ps1 after database identity checks.
SET XACT_ABORT ON;
BEGIN
TRANSACTION;
IF OBJECT_ID (N'dbo.SimulatedAccountingDirectory', N'U') IS NULL CREATE TABLE dbo.SimulatedAccountingDirectory (КодЛица int NOT NULL CONSTRAINT PK_SimulatedAccountingDirectory PRIMARY KEY,
    Бухгалтерия nvarchar (200) NOT NULL, Dbase nvarchar (200) NULL, ТипКонфигурации int NOT NULL);
IF OBJECT_ID (N'dbo.vwБазы1s', N'V') IS NULL
EXEC (N'CREATE VIEW dbo.vwБазы1s AS SELECT КодЛица,Бухгалтерия,Dbase,ТипКонфигурации FROM dbo.SimulatedAccountingDirectory');
;
WITH Fixture AS (
    SELECT 910001 AS Id, N'Стенд — основная бухгалтерия' AS Caption, 0 AS Kind
    UNION ALL
    SELECT 910002, N'Стенд — торговое подразделение', 0
    UNION ALL
    SELECT 910003, N'Стенд — зарубежное подразделение', 0
    UNION ALL
    SELECT 910004, N'Стенд — иной тип конфигурации (не в списке)', 1)
INSERT dbo.SimulatedAccountingDirectory (КодЛица, Бухгалтерия, Dbase, ТипКонфигурации)
SELECT Id,
Caption,
NULL,
Kind
FROM Fixture f
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.SimulatedAccountingDirectory d
    WHERE d.КодЛица = f.Id);
COMMIT;
SELECT COUNT (*) AS DirectoryCount
FROM dbo.vwБазы1s
WHERE ТипКонфигурации = 0;
