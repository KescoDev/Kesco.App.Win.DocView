# B13 — исходный nonquery RPC и наблюдаемые output parameters

Дополнение [save assignment](document-save-assignment.md), 05.10.2026.
Это задание восстановления исходного execution contract, не новый DIV и не
разрешение менять SQL. [Аудит](../audits/div-dataaccess-contracts.md) остаётся
источником исторических различий старых adapters. Последнее уточнение пользователя
требует сохранять паттерны доступа с точки зрения серверной СУБД, включая состав
column writes: эти различия нельзя автоматически называть нарушениями без
сопоставления actual server-visible operations/effects. В данном source-based срезе matrix ниже
сохраняется как выбранная реализация native file-save boundary, не как общий
запрет других параметров/выборок/транзакций во всех проектах.

## Прочитанный исходный путь

Legacy `Kesco.Lib.Win.Data/DALC/DALC.cs:829–919`: `CMD_Exec` открывает connection,
вызывает **ExecuteNonQuery**, закрывает connection; возвращает bool. Не читает
первый result set как scalar receipt. `DocImageDALC.cs:405–462` после bool читает
оба InputOutput-параметра, в том числе при false. Наблюдаемое положительное
значение не доказывает file completion и может совпадать с исходным target ID.
При отсутствии ответа нельзя придумывать returned/changed ID.

`DocumentEnvironment.GenerateTempFileNameOnGUID`: `~{Guid.NewGuid()}.{extension}`,
стандартный extension — **PDF/TIF**. `dbo.sp_ИзображенияДокументов_InsUpd`
полностью прочитан в original snapshot, включая COMMIT до master native file phase.
Исходного master implementation нет; capability остаётся unavailable до её
достоверного подтверждения. Технический executor не даёт такой capability.

## Неизменяемая wire matrix

| Параметр wrapper | SqlDbType / direction / исходное значение |
| --- | --- |
| КодАрхиваИзображений | Int, Input, selected image server |
| FileName | VarChar, Input, Temp basename, без пути |
| КодДокумента | Int, InputOutput, existing ID либо DBNull |
| КодИзображенияДокумента | Int, InputOutput, existing positive ID либо DBNull |
| КодТипаДокумента | Int, Input |
| НазваниеДокумента | NVarChar, Input |
| ДатаДокумента | DateTime, **omitted** при DateTime.MinValue |
| НомерДокумента | **NVarChar**, Input; исходный SP принимает varchar(50), не менять conversion |
| Описание | NVarChar, Input |
| Защищен | TinyInt, byte 0/1 |
| КодПечатнойФормы | Int, **omitted** при <=0 |
| КодХранилища | Int, **omitted** при 0 |
| ОсновноеИзображение | Bit, исходное Int32 0/1 |
| ТипИзображения | **Char**, строка PDF/TIF |
| Страниц | Int, positive native count |

Wrapper не устанавливает Size явно; исходный AddParam и driver inference надо
сохранить, не молча присвоить значения из SP. Server declarations:
FileName varchar(100), Name nvarchar(100), Number varchar(50), Description
nvarchar(500), Type char(3). ScanDate wrapper принимает, но **не отправляет**.
Оmission, DBNull, пустая строка и явно переданный zero — разные значения.

`DALC.AddParam` (строки973–990) подтверждён: `new SqlParameter(name,type)` и Value,
без Size/Precision/Scale. Wire procedure name в active wrapper — unqualified
`sp_ИзображенияДокументов_InsUpd`; не менять его schema resolution молча.
Отдельный `DocImageFileUpdate` (499–528) посылает только archive/file/type/pages,
оба InputOutput ID и **ОсновноеИзображение=Int32 0 (Bit)**. Metadata/date/printed/
storage/protection там **omitted**, а не обнулены; этот маршрут не заменять
полным DocImageInsert с default values.

## Задание на техническую сборку

1. Additive `INonQueryDatabaseExecutor` внутри DataAccess: exact stored-procedure
   name и immutable scalar parameter descriptors, SqlDbType/direction и только
   явно заданные size/precision/scale. Не отдавать SqlConnection/SqlCommand наружу.
   Существующие Query/Write/NonAtomic APIs не переопределять этим API.
2. Новый путь `SqlDatabaseExecutor`: original ExecuteNonQueryAsync, один вызов,
   no BeginTransaction/ambient enlistment, no SQL wrapper/append SELECT, no retry.
   Awaited task принадлежит caller; pooled connection/command принадлежат executor.
   Один конечный deadline включает open/execute; propagated cancellation.
3. После выполнения/ошибки снять значения Output/InputOutput/ReturnValue до
   освобождения command. Не выполнять conversion/trimming/normalization, не
   превращать DBNull в нулевой ID. Возвращать affected rows без трактовки -1
   как failure; оригинальный SET NOCOUNT ON даёт именно такой результат.
4. Failed SQL execution остаётся sanitized failure с operation ID, category,
   dispatch-attempt fact и observed outputs. Cancellation сохраняет тип
   OperationCanceledException и те же evidence. Исходные input-output значения
   могут остаться неизменными: observation не является доказательством успешного RPC.
   Не логировать outputs, SQL/parameter values/raw message; общий ILogger выводит
   только reviewed safe diagnostics и elapsed/outcome.
5. Native provider позже строит **точную matrix выше** и отдельно проверяет
   current admission/capabilities. При failure с положительными observed IDs
   передаёт DocumentSaveDispatchException; coordinator сохраняет journal и
   uncertainty без автоматического probe/finalization/cleanup/resend.
6. Не подключать native dispatch в desktop до original master/CAS specification,
   exact authorized content probe и required original-boundary finalization.
   Новый executor не создаёт DDL, не запускает отсутствующую процедуру и не
   доказывает исправление 17 прежних audit findings.

Pure provider builder разрешён до native capability: полная matrix только для
NewDocument/NewImage/PrintedForm, минимальная — для ReplaceImage, без EXEC.
Replacement request с MakeMain=true или явным новым storage/printed target не
превращается в другую SQL operation. CopyImage/move/replication не объединять
под одной matrix без source-based route evidence. Поведение original input-output
ID при failure остаётся observation, не proof нового ID.

Legacy CMD_Exec содержит повтор deadlock/connection failure и modal error UI.
Они не воспроизводятся в новой централизованной execution boundary: accepted
[DIV-080](../legacy-divergences.md#div-080--частичноенеизвестное-сохранение-не-разрешает-повторную-запись)
и ADR 0007 запрещают replay неизвестного save. Original procedure/parameters,
server error outcome и transaction/file effects при этом не заменяются.

## Приёмка в общей test phase B13

После всей logic и visual: original parameter descriptors (включая omissions),
NOCOUNT/affected=-1, output/return после нескольких result sets, NULL/unchanged
input-output, failed command с partial output evidence, cancellation до/после
dispatch, deadline/open failure, отсутствие retry/outer transaction и sensitive
logging. SQL stand checks — только transient permitted fixtures, без schema guard,
DDL/stub master/native EXEC и без утверждения production parity.

Во время logic разрешены compilation/format и существующие architecture tests;
новые B13 functional/GUI tests ещё не пишутся.
