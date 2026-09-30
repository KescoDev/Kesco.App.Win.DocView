# Объекты, отложенные при частичном импорте

Источник — проверенный экспорт из каталога DbSchemas. Строки относятся к исходным SQL-файлам, а не к переписанным версиям. Пароли, бинарный код сборок и тела SQL не включены. Имена производственных пользователей/ролей опущены; объект однозначно определяется файлом и строкой.

## 42 пропуска по согласованным ограничениям

| Файл:строка | Объект | Причина |
| --- | --- | --- |
| 01-Документы.schema.sql:30 | CREATE USER (имя опущено) | Производственный principal исключён |
| 01-Документы.schema.sql:33 | CREATE USER (имя опущено) | Производственный principal исключён |
| 02-Справочники.schema.sql:30 | CREATE USER (имя опущено) | Производственный principal исключён |
| 02-Справочники.schema.sql:33 | CREATE USER (имя опущено) | Производственный principal исключён |
| 02-Справочники.schema.sql:36 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:30 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:33 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:36 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:39 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:42 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:45 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:48 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:51 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:54 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:57 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:60 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:63 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:66 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:69 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:72 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:75 | CREATE USER (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:78 | CREATE ROLE (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:81 | CREATE ROLE (имя опущено) | Производственный principal исключён |
| 03-Инвентаризация.schema.sql:84 | CREATE ASSEMBLY [Kesco_Lib_CLR_BeelineService] FROM <binary omitted> | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:89 | CREATE ASSEMBLY [Kesco_Lib_CLR_SQLExtention] FROM <binary omitted> | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:94 | CREATE ASSEMBLY [Kesco_Lib_CLR_TCPTerminal] FROM <binary omitted> | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:99 | CREATE ASSEMBLY [Kesco_Lib_CLR_WebRequest] FROM <binary omitted> | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:158 | CREATE FUNCTION [dbo] . [fn_CLR_BeelineService_JSON_ПодключенныеУслугиТелефонногоНомера] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:168 | CREATE FUNCTION [dbo] . [fn_CLR_BeelineService_JSON_ТарифныйПланТелефонногоНомера] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:178 | CREATE FUNCTION [dbo] . [fn_CLR_BeelineService_SIMКартыДоговора] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:193 | CREATE FUNCTION [dbo] . [fn_CLR_BeelineService_ДоговорыЛичногоКабинета] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:206 | CREATE FUNCTION [dbo] . [fn_CLR_BeelineService_ПредварительныеЗвонки] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:228 | CREATE FUNCTION [dbo] . [fn_CLR_BeelineService_ТелефонныеНомераДоговора] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:248 | CREATE FUNCTION [dbo] . [fn_CLR_BeelineService_ТокенЛичногоКабинета] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:258 | CREATE FUNCTION [dbo] . [fn_CLR_WebRequest] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:13082 | CREATE PROCEDURE [dbo] . [sp_CLR_ClearHTMLTags] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:13095 | CREATE PROCEDURE [dbo] . [sp_CLR_RegexIsMatch] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:13108 | CREATE PROCEDURE [dbo] . [sp_CLR_TCP_Connect] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:13121 | CREATE PROCEDURE [dbo] . [sp_CLR_TCP_Disconnect] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:13132 | CREATE PROCEDURE [dbo] . [sp_CLR_TCP_Flush] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:13143 | CREATE PROCEDURE [dbo] . [sp_CLR_TCP_Send] | CLR: сборка или внешний модуль |
| 03-Инвентаризация.schema.sql:13155 | CREATE PROCEDURE [dbo] . [sp_CLR_TCP_WaitRead] | CLR: сборка или внешний модуль |

## 42 пакета, не применённые после разрешения доступных зависимостей

28 пакетов создают программные объекты, ещё 14 добавляют extended properties к отсутствующим объектам. Ни один из этих пакетов не оставлен частично применённым: неудачные попытки откатывались в транзакции. Ошибки ниже приведены без текста SQL.

| Файл:строка | Объект | Код SQL | Причина |
| --- | --- | --- | --- |
| 01-Документы.schema.sql:4609 | CREATE VIEW [dbo] . [__NEW__vwИзображенияДокументовНаОтправкуВПапках] | 208 | Invalid object name 'ИзображенияДокументовНаОтправкуВПапках'. |
| 01-Документы.schema.sql:10215 | CREATE PROCEDURE [dbo] . [sp_ДобавлениеПропущенныхФаксов] | 207 | Invalid column name 'Address'. Invalid column name 'Attempts'. Invalid column name 'Baudrate'. Invalid column name 'CompletionTime'. Invalid column name 'CreationTime'. Invalid column name 'CSID'. Invalid column name 'Direction'. Invalid column name 'Duration'. Invalid column name 'FileName'. Invalid column name 'From_Address'. Invalid column name 'From_AddrType'. Invalid column name 'From_Name'. Invalid column name 'ItemsRecv'. Invalid column name 'ItemsSent'. Invalid column name 'JobNumber'. Invalid column name 'ModemID'. Invalid column name 'MsgType'. Invalid column name 'Status'. Invalid column name 'Subject'. Invalid column name 'SubmissionTime'. Invalid column name 'Template'. Invalid column name 'To_Address'. Invalid column name 'To_AddrType'. Invalid column name 'To_Name'. |
| 03-Инвентаризация.schema.sql:1882 | CREATE FUNCTION [dbo] . [fn_ОборудованиеСписано] | 7202 | Could not find server 'TITAN' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:3278 | CREATE VIEW [dbo] . [vwADSI_Computers] | 7202 | Could not find server 'ADSI' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:3292 | CREATE VIEW [dbo] . [vwРаботаСотрудниковТекущая] | 208 | Invalid object name 'vwADSI_Computers'. |
| 03-Инвентаризация.schema.sql:4251 | CREATE VIEW [dbo] . [vwrpКомпьютерыВыданныеНеВДомене] | 208 | Invalid object name 'vwADSI_Computers'. |
| 03-Инвентаризация.schema.sql:4565 | CREATE VIEW [dbo] . [vwrpSIMкартыВыданыНетАктивности] | 208 | Invalid object name 'Тарификация.dbo.vwТарификацияСотовых'. |
| 03-Инвентаризация.schema.sql:4725 | CREATE VIEW dbo . vwrpAPACS_НесоответствиеКарточекСотрудников | 208 | Invalid object name 'Apacs.dbo.Уровни доступа сотрудников'. |
| 03-Инвентаризация.schema.sql:4753 | CREATE VIEW dbo . vwrpAPACS_НесоответствиеСотрудников | 208 | Invalid object name 'Apacs.dbo.Сотрудники'. |
| 03-Инвентаризация.schema.sql:4777 | CREATE VIEW dbo . vwrpAPACS_НесоответствиеКарточек | 208 | Invalid object name 'Apacs.dbo.Карточки'. |
| 03-Инвентаризация.schema.sql:4908 | CREATE VIEW dbo . vwrpКлючиСданныеCотрудникамиБезПрав | 208 | Invalid object name 'Охрана.dbo.ВыдачаКлючей'. |
| 03-Инвентаризация.schema.sql:4998 | CREATE VIEW [dbo] . [vwrpНесоответствияСотрудниковЛиц] | 7202 | Could not find server 'TITAN' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:5304 | CREATE VIEW [dbo] . [vwADSI_Printers] | 7202 | Could not find server 'ADSI' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:5314 | CREATE VIEW [dbo] . [vwПринтерыРабочие] | 208 | Invalid object name 'vwADSI_Printers'. |
| 03-Инвентаризация.schema.sql:6433 | CREATE VIEW [dbo] . [vwrpТелефоныНетВСправочнике] | 7202 | Could not find server 'TITAN' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:6667 | CREATE VIEW [dbo] . [vwrpUPSПроблемыТестирования] | 208 | Invalid object name 'ЗаявкиIT.dbo.СообщенияПользователей'. |
| 03-Инвентаризация.schema.sql:6774 | CREATE VIEW [dbo] . [vwrpSIMкартыБилайнНетАктивности3мес] | 208 | Invalid object name 'Тарификация.dbo.vwТарификацияСотовых'. |
| 03-Инвентаризация.schema.sql:7046 | CREATE VIEW [dbo] . [__ToDel__vwСертификатыРасположениеКлючей] | 208 | Invalid object name 'СертификатыРасположениеКлючей'. |
| 03-Инвентаризация.schema.sql:7391 | CREATE VIEW [dbo] . [vwrpSIMКартыЗаказчикДоговораНеСоответствуетРаспорядителюБК] | 7202 | Could not find server 'TITAN' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:7653 | CREATE VIEW [dbo] . [vwSIMКартыСписок] | 7202 | Could not find server 'TITAN' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:7858 | CREATE VIEW [dbo] . [vwТелефонныеНомераДолжностей] | 208 | Invalid object name 'vwSIMКартыСписок'. |
| 03-Инвентаризация.schema.sql:8079 | CREATE VIEW [dbo] . [vwADSI_AllUsers] | 7202 | Could not find server 'ADSI' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:13531 | CREATE PROCEDURE [dbo] . [sp_MailboxesSlBlSynchronize] | 15151 | Cannot execute as the user 'SQLservice', because it does not exist or you do not have permission. |
| 03-Инвентаризация.schema.sql:18331 | CREATE PROCEDURE [dbo] . [sp_ВыданноеПоУказаниюОборудование] | 7202 | Could not find server 'TITAN' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:18488 | CREATE PROCEDURE [dbo] . [sp_ВыданныеКарточкиСписок] | 7202 | Could not find server 'BO-HMKRD' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:19522 | CREATE PROCEDURE [dbo] . [sp_ПараметрыДоговоровСвязиБилайн] | 207 | Invalid column name 'Отключен'. Invalid column name 'Логин'. |
| 03-Инвентаризация.schema.sql:19826 | CREATE PROCEDURE [dbo] . [sp_ПодключенныеУслугиБилайн] | 207 | Invalid column name 'Отключен'. Invalid column name 'Логин'. Invalid column name 'ДоПлан'. |
| 03-Инвентаризация.schema.sql:21269 | CREATE PROCEDURE [dbo] . [sp_Сотрудники_InsUpd] | 7202 | Could not find server 'TITAN' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers. |
| 03-Инвентаризация.schema.sql:28806 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwADSI_AllUsers', or the object does not exist. |
| 03-Инвентаризация.schema.sql:28927 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwADSI_AllUsers', or the object does not exist. |
| 03-Инвентаризация.schema.sql:28929 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwADSI_Computers', or the object does not exist. |
| 03-Инвентаризация.schema.sql:29044 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwADSI_Computers', or the object does not exist. |
| 03-Инвентаризация.schema.sql:29938 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpAPACS_НесоответствиеКарточек', or the object does not exist. |
| 03-Инвентаризация.schema.sql:30038 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpAPACS_НесоответствиеКарточек', or the object does not exist. |
| 03-Инвентаризация.schema.sql:30040 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpAPACS_НесоответствиеКарточекСотрудников', or the object does not exist. |
| 03-Инвентаризация.schema.sql:30140 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpAPACS_НесоответствиеКарточекСотрудников', or the object does not exist. |
| 03-Инвентаризация.schema.sql:30142 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpAPACS_НесоответствиеСотрудников', or the object does not exist. |
| 03-Инвентаризация.schema.sql:30261 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpAPACS_НесоответствиеСотрудников', or the object does not exist. |
| 03-Инвентаризация.schema.sql:30573 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpКлючиСданныеCотрудникамиБезПрав', or the object does not exist. |
| 03-Инвентаризация.schema.sql:30709 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpКлючиСданныеCотрудникамиБезПрав', or the object does not exist. |
| 03-Инвентаризация.schema.sql:32167 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpТелефоныНетВСправочнике', or the object does not exist. |
| 03-Инвентаризация.schema.sql:32314 | EXEC sys . sp_addextendedproperty @name | 15135 | Object is invalid. Extended properties are not permitted on 'dbo.vwrpТелефоныНетВСправочнике', or the object does not exist. |
