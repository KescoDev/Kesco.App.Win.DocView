# B13 — долговременный private artifact и архивное staging

Logic-задание 05.10.2026, часть [save assignment](document-save-assignment.md).
Shared/local preparation уже передаёт независимый native TIF/PDF lease владельцу
B13. `ProcessEditingArtifactProvider` держит temporary workspace и удаляет свои
файлы при disposal. Поэтому удержание Task/lease само по себе **не** обеспечивает
recovery после закрытия процесса. Desktop Save до durable transfer не подключать.

## Срез 1: private transfer без SQL/archive side effects

1. Отдельный worker command, выполняемый до codec/GPU initialization. Только
   framed private stdin/EOF, bounded reply и фактический zero exit. Две минуты
   на copy/hash/flush и конечное завершение worker; read/delete имеют свой short
   deadline. Никаких повторов filesystem operation после lost response.
2. Root — только per-user LocalApplicationData/DocView/SaveArtifacts либо unique
   TEMP fixture `docview-save-artifacts-GUID`. Нет UNC/relative/arbitrary root.
   Empty-root adoption, literal marker, current user/SYSTEM/Administrators ACL
   (Unix0700), запрет reparse ancestors/targets, exclusive cross-process lock.
   Общие технические root guards переиспользовать с private journal, без бизнес-
   правил/SQL dependencies в Imaging.Contracts/Worker.
3. 256 operation records и общий reserved budget4GiB, один artifact<=1GiB,
   scalar metadata<=8KiB. OperationId/ArtifactId формируют имена, не user strings.
   Record содержит только GUID/format/pages/bytes/private SHA и Copying/Sealed,
   без paths, свойств документа, лиц, текста и replayable user request.
   Отдельный durable FileCreated fact записывается после exclusive create до
   копирования. При crash между create и записью этого fact нельзя удалить
   существующий target лишь по предполагаемому имени: incomplete требует review.
4. Copy принимает исключительно trusted owned source workspace+artifact ID,
   которые ProcessEditingArtifactProvider разрешает под своим reader reservation
   после проверки metadata и file guard. Новый файл не перемещает/изменяет source.
   Durable Copying record предшествует exclusive-create output. Streaming/hash
   через pooled128KiB, закрытые handles и Flush(true); independent reread hash
   предшествует durable Sealed record. Hash/bytes должны совпасть с inspected
   source descriptor. Page/fidelity proof уже получен preparation; copy не
   декодирует и не переоценивает изображения.
5. Existing operation не становится автоматическим copy retry: exact Sealed
   record+verified physical bytes допускает observation; Copying/partial/missing
   target — explicit incomplete/conflict. Source workspace после restart не
   нужен для exact Read sealed artifact. Changed descriptor same OperationId
   отклоняется. Unknown/lost response сохраняет запись и файл.
6. Delete — только по exact owned OperationId, под root lock и после решения
   Application о proven abort/required completion. Никакого recursive delete,
   обхода чужих файлов или удаления source. Сначала удалить derived artifact,
   затем record; crash cleanup допускает missing file, но повреждённую ownership
   record не использовать как разрешение удаления. Root marker сохраняется.
7. Infrastructure store не имеет UI/SQL. B13 staging использует Copy/Read;
   release — Delete после coordinator's durable abort/completion. Temporary
   provider lease остаётся до исходного Release; durable copy независимо
   переживает provider disposal. Transfer не является архивным сохранением.

## Срез 2: stand staging и standalone server simulator

Использовать разрешённый marked local/UNC stand archive и исходный basename
`~GUID.PDF/TIF` в Temp. Backend=SimulatorArchive, отдельные catalog/reopen/
completion receipts и никакой записи native SQL/source checkpoint. Staging
durably регистрирует ownership до exclusive create, streaming/hash/bytes verify,
закрывает handles до dispatch. Unknown удерживает оба artifacts; очистка только
owned basename после proven boundary. Перемена настроенного root после restart
не разрешает удалять файл в другом каталоге. Native staging/RPC не подключать
без source-compatible archive/native capability и exact content probe.

### Задание реализации stand staging, 05.10.2026

- Infrastructure adapter привязан к одному положительному ArchiveId и immutable
  root. Разрешены только существующая `\\localhost\DocViewMigration_SaveSim`,
  её точный физический stand root либо уникальный TEMP `docview-save-archive-GUID`.
  SMB marker проверяется, но не создаётся/не меняется приложением; TEMP fixture
  использует отдельный marker/ACL. Никакого arbitrary/production root.
- Новый business-neutral worker mode выполняет только файловый copy/read/delete.
  Stand root, private root и SHA передаются по stdin, не CLI/логам. Deadlines
  copy/read2min, cleanup10s; no retry после lost response. Imaging worker не
  получает Domain, SQL, свойства документа или бизнес-правила сохранения.
- Ownership ledger находится в private SaveArtifacts/Stages под общим cross-process
  artifact lock. Запись содержит operation/archive/token/descriptor, hash точного
  настроенного root, Copying/Sealed и durable FileCreated. Basename строго
  `~{StageToken:D}.PDF/TIF`. Другой root/ArchiveId/descriptor для той же операции —
  conflict до файловых side effects, в том числе при cleanup после restart.
- Copy использует только exact Sealed private source record. Private source
  удерживается общим lock до closed-output verification; новая shared bounded
  streaming utility не меняет поведение уже написанного private artifact path.
  Sealed stage нельзя повторно копировать: допускается только exact observation.
  Interrupted copy сохраняется, не достраивается/не отправляется автоматически.
- Stage records <=256, reserved4GiB; temp record inventory также ограничен.
  Никакого sweeping/recursive delete, чужих filenames или удаления исходника.
  Missing record не даёт права удалять target. FileCreated=false при существующем
  target требует review; FileCreated=true допускает exact owned cleanup.
- Adapter сначала Retain private artifact, потом Stage. Cleanup: stage -> private
  artifact, только после решения coordinator о proven abort/completion. Partial
  cleanup не освобождает последующую evidence раньше предыдущей. Unknown остаётся
  retained. Probe после restart проверяет физический stage без temporary provider.
- Это **не** server catalog/dispatch, SQL receipt или checkpoint. Standalone
  server/finalization и desktop composition остаются следующим logic-срезом.
  Реальная UNC/crash/cancellation/capacity приёмка — после всей B13 logic/visual.

## Приёмка после всей logic и visual B13

Normal/cancel/lost response/crash в каждой copy/flush/record boundary, reopened
sealed bytes, partial-state refusal, immutable source, descriptor collision,
marker/ACL/reparse/foreign entries/capacity, real UNC slow/failure cases, release
after abort/complete и retention после uncertain dispatch. Замер100MiB compressed
TIFF и larger bound, memory/worker exit/UI responsiveness. Новые functional/GUI
tests пока не пишутся; текущий logic-срез проверяется format/build и существующими
regressions. Никаких DDL, schema/column build checks или simulated production parity.
