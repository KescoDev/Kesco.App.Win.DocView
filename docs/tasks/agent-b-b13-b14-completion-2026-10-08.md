# B-COMPLETE-1314 — завершить B13–B14 одним пакетом

**ACTIVE. Агент Б, `codex/agent-b-b13-b14-completion-2026-10-08`.** Общая исходная база `832a782fad2603dc630c58248a2b74afca669b0f`, проверенный product `614c81105544afcc5e0be3f496d1f9fed5e5cac0`. [Общий порядок, приёмка MERGE-VAL-04, worktree, ownership и стенд](post-validation-b13-b18-rotation-2026-10-08.md) обязателен. Прежние WAIT/corrections-only/B-B13-B14-01 заменены этим заданием.

Цель — закончить B13.01/B13.02/B14.01, прежде всего настоящий SQL/archive путь из рабочего UI. Существующие simulator/native-file tests — фундамент, не конечный результат. Выполнять весь пакет без остановок после подпунктов, не ждать нового разрешения на обычный commit/push.

## 1. Принятая база и остатки validation

MERGE-VAL-04 принят scoped; не повторять full suite/benchmark/всю матрицу. Прочитать pinned отчёт из общего порядка, actual code и план B13/B14 (разделы 18–19 migration-agent-plan), save ADR0007, route/printed replacement/fax/acquisition/recovery assignments, b13-b14 implementation/contracts.

На текущем UI пути уже исправлены viewport/PDF и передача terminal evidence в DemoIncomingDesktop. Не откатывать их. Б владеет wrapper/producer; Delivery/Acquisition consumer снова А. При следующих затронутых tests использовать reviewed bounded menu readiness и current CleanupRequired status; не сбрасывать остальные assertions. Оригинальный postflight survivor failure не имеет установленной identity: при следующей диагностике фиксировать безопасные pid/starttime/session/owned classification, не ослабляя Guard и не убивая чужое. Все общие runs/shell diagnostics последовательны. Нет задачи повторять успешный MERGE-VAL-04 ради исчезновения исторического failure.

## 2. B13.01 — реальный save по исходному SQL/master контракту

1. **До реализации восстановить actual call chain** по legacy и установленным процедурам: sp_ИзображенияДокументов_InsUpd, её callers, master procedures/WSC/Kesco_XP и транзитивные side effects. Читать именно затронутые definitions/metadata, не полный schema audit. Установленные зависимости реально подтверждены А; blanket «master отсутствует» больше не основание оставлять unavailable adapter.
2. В docs/features/b13-b14/completion-2026-10-08.md составить phase matrix: client temp→archive Temp→DB commit→server move/copy→metadata/links/persons→post-save work/message/open/CreateEForm. Для каждой — actor, original parameters/write targets, server-owned поля, commit point, proof/recovery/cleanup. SQL commit и file operation не атомарны. Сохранить SQL2008R2-compatible server-visible pattern; не подменять server file move клиентским новым workflow.
3. **Реализовать actual native boundary и composition**: нынешний SqlArchiveImageProcedure только строит параметры, а UnavailableNativeDocumentSaveBoundary не сохраняет. Подключить исходный DB call через DataAccess/Persistence и bounded awaited operations; реальные returned IDs/metadata/file verification, не fabricated receipts. Production/native commands не должны маршрутизироваться в StandDocumentSaveBoundary или JSON-каталог. Simulator — только явный demo/fault-test composition, без fallback после SQL failure.
4. Покрыть new document/new image-version/replace/main image/copy another document/EForm/printed form, local/editor/fax/import/UDC routes и current requisites/type/name/number/date/person/country/template/signature restrictions. Печатная форма vs electronic data — отдельные targets. Современный browser/IE POC gates не снимать; недоступную форму явно отметить, не fake save.
5. До dispatch конвертировать поддерживаемые JPEG/PNG/прочие форматы в valid TIFF/PDF; content inspection/page count/options/fidelity/source seal. Error/cancel conversion не создаёт DB row. Existing bounded artifact/worker/lease ownership переиспользовать; не второй store.
6. После подтверждённого save выполнить исходные metadata/links/person/fax association/contact/work/message/open use cases. Поздний отказ показывает partial completion с actual committed IDs и безопасным продолжением; не объявлять всё несохранённым и не повторять уведомление.
7. На локальном установленном SQL-стенде выполнить реальный **рабочий UI→native save→DB metadata/file→native reopen** на собственных synthetic valid TIFF и PDF, затем replace/add/subset/remainder/fax/incoming/UDC по доступным routes. Файл 14 bytes и simulator ID не подходят. Отдельно ordinary non-sysadmin operator/ACL/Temp/archive/DNS/HOST_NAME contract. Если такого principal/grants нет, закончить adapter и доступный smoke, оформить точный access gate; не создавать пользователя/роль/право/менять option без полномочия. Sysadmin smoke не выдавать за operator acceptance.

Не Install/Repair/ALTER, не включать server options, не восстанавливать master backup: установленный runtime уже есть, исходный package может отсутствовать. Production-клиент не выполняет собственный schema scan/DDL или новые column writes.

## 3. B13.01/02 — recovery и реальные merge/delete

1. До/после каждой фазы проверяемые NotStarted/Prepared/Committed/Rejected/Unknown. Оригинальный durable intent/captured actor/backend/target и journals переживают restart. Lost response/timeout не вызывает automatic re-dispatch. Существующие ID/receipts не дают серверной idempotency сами по себе; ambiguous correlation остаётся Unknown с явным reconcile.
2. Реальные fault tests где безопасно: deny/temp unavailable/SMB loss/cancel/stale source/duplicate submit/lost response after commit, retained cleanup. Не ломать общий сервер/сеть/права ради fault; destructive uncertainty моделировать на boundary и собственных fixtures. Recovery probe read-only по business effects; cleanup только proven-owned objects. Originals/foreign files остаются.
3. Merge: actual full legacy inventory и server transaction/trigger contract, surviving ID, images/forms/links/data/memberships/messages/signatures/conflicts/type/description и права обоих документов. Подключить executable backend вместо только unavailable review. Если конкретный исходный контракт отсутствует, записать точный объект/ветку и продолжать всё остальное, не выдумывать новый transfer workflow.
4. Document delete, image delete, electronic data/form delete — distinct commands, captured confirmed targets и fresh rights, main/signed/last-content rules по действующим DIV. Изучить реально установленные sp_Delete/sp_Delete_Документ и triggers/side effects; наличие имени не доказывает правильность. Only own synthetic stand entities, не чужие данные/реальные документы.
5. Crash/restart/partial/unknown для mutation; не повторять destructive call при uncertain reply. Реальные server effects/receipt/reopen проверяются отдельно от UI confirmation. Совпадение ID no-op не считается успешным document delete.

## 4. B14.01 — настоящий archive-selected output

1. Подключить current archive selection/документы/варианты/related/local/current-editor revision к existing OutputSelection→Plan→review→native prepare→finished output. Страницы/порядок/subset/fragment, format/name/reason/annotations/stamps. Не выдавать local-only bridge за archive authority.
2. Fresh real principal/rights/facts непосредственно перед release; исходный Download audit и actual LogID; physical TIFF ImageDescription/PDF Keywords mark согласно existing source-backed contract; независимый read-back. Оригинал не изменяется. Email/Print у А имеют собственные rights/audit; общий imaging не объединяет полномочия transport.
3. Закончить UI disk output выбранных/связанных/нескольких документов, preview/no-rights/reason, collision replace/skip/cancel, partial batch receipts и safe publish на volume/UNC согласно доступной capability. Locked target/disk full/cancel сохраняют old target/originals. Не обещать атомарность набора файлов.
4. Current editing graph/annotations/stamps и actual prepared bytes должны совпадать с capture, а не со старым disk path. Finished lease transfer один раз, immutable bytes до downstream окончания, explicit cleanup/recover без повторения audit/publication. Сохранять original audit identity на cleanup recovery.
5. Выяснить remaining PDF mark 64 MiB/1024 pages и nonlocal limits по текущей реализации/legacy supported use cases: снять искусственные блокировки bounded implementation где возможно; иначе точный documented capability с проверкой отказа, не silent loss. Не повышать memory limit и не включать cache как обход.
6. Параметры дальнейшего output сохранять только если это реально активный legacy use case. Не оживлять inactive UseParametersToSave новым SQL workflow; если исходная функция выключена, оформить source-backed disposition, не бессрочную заглушку.

## 5. Контракты, подключение А и общий интерфейс

Рано опубликовать additive producer contract changes и read-only recovery/native authority requirements в contracts-handoff. А получает достоверный интерфейс, не должен ждать всей реализации Б. Не менять его Mail/Printing/Acquisition/Fax consumers самостоятельно; запросить точный A adapter, shared B13 wrappers остаются у Б.

После final A handoff получить **exact published new A SHA**, проверить paths/contract notes и обычным Git merge включить в свою новую Б-ветку. Не merge движущийся ref/старую agent branch. Применить точный integration-request: actual Program/MainWindow/menu/node/IPC/config/factories, native save consumers и archive Email/Print preparation/rights/mark. Закрытие parent дожидается child/worker/stream drain. Недостаточно только doc со списком будущих вызовов.

Б единственный меняет registry/DIV: актуализировать B13–B18 по фактам и предложениям А, убрать устаревшее отсутствие master и старый уже исправленный recovery blocker. DIV публиковать до отклонения native print retry/fax-mail cleanup/scanner spec; не менять server-visible DB contract под видом DIV. Внешние EWS/device/fax gates отдельно.

## 6. Проверки и итог

После законченной логики/UI: focused format/verify, affected Release builds с настоящими helpers, meaningful regression/SQL contract/native tests и bounded GUI. Не полный suite, не старый performance audit. При ошибке исправить и повторить затронутое, сохранив first receipt. Порядок стенда в общем плане; перед передачей А STAND_RELEASED.

Минимальные связные проверки: native save→open TIFF/PDF; partial/Unknown→original journal restart без replay; rights/signature denial; собственные native merge/delete/form targets где контракт доступен; archive selection→actual audit/mark/output→read-back; после A merge Mail/Print own rights/finished holds, incoming/fax/UDC Return→B13, parent close и отказ cleanup. EWS/physical print/telephony только с конкретными разрешёнными test endpoints; отсутствие такой проверки явно BLOCKED, не PASS.

Handoff docs/audits/agent-b-b13-b14-completion-2026-10-08.md/.json и docs/audits/agent-b-b13-b18-completion-integration-2026-10-08.md/.json: exact own/A/merge SHA и tree, per-Bxx.yy source→implementation→UI→evidence→remainder, actor class, real procedure/file effects, commands/first failures, binaries/tool hashes/line endings, original/foreign integrity/actual owned exit/lease, public contract changes, registry/DIV, precise missing access/contracts. Implemented/SimulatorVerified/StandVerified/ProductionVerified раздельно. Неподключённый native save не может иметь status Completed.

Обычный push только `HEAD:refs/heads/codex/agent-b-b13-b14-completion-2026-10-08`. Integration/main пишет координатор. Завершить доступный пакет и final local A integration; если A ещё работает, publish checkpoint без ложного заявления integrated и продолжить после его handoff. После итогового push ждать review.
