# A-COMPLETE-1518 — завершить B15–B18 одним пакетом

**ACTIVE. Агент А, `codex/agent-a-b15-b18-completion-2026-10-08`.** Общая исходная база `832a782fad2603dc630c58248a2b74afca669b0f`, проверенный product `614c81105544afcc5e0be3f496d1f9fed5e5cac0`. [Общий порядок, приёмка MERGE-VAL-04, worktree, ownership и стенд](post-validation-b13-b18-rotation-2026-10-08.md) обязателен. Прежние WAIT/validation-only/первый A-B15-B18-01 заменены этим заданием.

Цель — закончить весь доступный остаток B15.01/B16.01/B17.01/B18.01 до реально подключённых сценариев. Не останавливаться после очередного этапа или на первой недоступной внешней системе. Порт/симулятор/семь открытых окон уже есть; повторная выдача их за завершённый native функционал не принимается.

## 1. Сверить реальный остаток и контракты

Прочитать AGENTS, разделы 20–23 migration-agent-plan, текущие feature assignments/DIV, b15-b18 implementation/integration-request, original legacy L15–L18 и последний merge validation по pinned ссылке общего порядка. Для каждого подпункта зафиксировать actual code/UI, отсутствие реализации, отсутствие wiring и только внешнюю runtime блокировку отдельно. Исследовать существующие adapters перед написанием новых; legacy пустые методы не являются контрактом устройства.

В новом docs/features/b15-b18/completion-2026-10-08.md вести матрицу по всем 5/6/5/5 пунктам разделов B15/B16/B17/B18. В начале опубликовать integration-request для Б: exact factory/config/dependency/Program/MainWindow/node/IPC changes, awaited lifetime/recovery, требуемые B13/B14 ports. Изменения producer/shared файлов выполняет Б. Сохранять принятые R1/R2/R3 и desktop NotStarted terminal proof/authority: старый intent после restart не вызывает prepare/dispatch/audit снова.

## 2. B15 — настоящая почта и переписка

1. Реализовать native EWS adapter по source-backed Exchange 2010/2013 контрактам: sender/доступные mailbox, подготовка всех attachments, HTML/body, один send/save-copy, исходные UID/ItemId/ConversationId и business audit. Graph/SMTP или придуманный SOAP workflow не заменяют legacy EWS. Нет endpoint — всё равно закончить код/тестируемый протокол, если контракт достоверно известен.
2. Подключить настоящий compose с доступным форматированием, reply/forward и validated SendDocs IPC/context Mails по фактическому legacy поведению. Attachment body/download — только по запросу и с текущими membership/rights; не загружать все письма/вложения заранее. Секреты/HTML/body/адреса не попадают в произвольный log.
3. Реализовать history/subscription/reconnect ownership, duplicate event invalidation, отмену позднего ответа при смене контекста; ровно один действующий subscription owner.
4. Email-specific fresh rights/audit/physical mark и finished stream Б должны удерживаться до установленного исхода/cleanup. Local-only FinishedLocalMailPreparation не даёт разрешения архивной почте. Не переоткрывать путь и не подменять Email Download аудитом.
5. Lost reply/timeout после отправки — Unknown, status/reconciliation по исходной identity, без повторной отправки. Fax MarkResend и удаление временных исходников — только по утверждённому DIV и established outcome. Primary-address/account substitution сначала исследовать; account mutation без отдельного разрешения не выполнять. DIV proposal передать Б до изменения native поведения.

Проверка: meaningful EWS contract/serialization и adapter tests; доступный dedicated test mailbox/конкретные разрешённые адресаты — настоящий smoke. Если их нет, указать точный конфиг/доступ; simulator PASS не закрывает EWS runtime.

## 3. B16 — native печать, формы, Return/Reprint

1. Закончить isolated Windows print/spooler adapter: printer enumeration/settings, prepare/submit/status/cancel capabilities, job identity. Блокирующий driver/COM не на UI; bounded apartment/process ownership, deadline, cancel/drain. Submitted не означает физически напечатано.
2. Реальное rendering по captured request: страницы/порядок/копии/DPI/fit/original/orientation/margins/crop, annotations/stamps; source leases живут до окончания. Синтетический PDF с текстовыми intent labels не доказывает pixel fidelity. Preview и actual prepared output должны соответствовать одному snapshot.
3. Document/image/electronic-form routes, выбор шаблона/языка/версии и прав; неизвестная real form capability остаётся explicit unavailable до достоверного contract, без открытия заблокированного IE POC. Source-backed grouped LogPrint контракт — не выдумывать новый SQL, если legacy перегрузка ошибочна.
4. Native UDC profile/job/callback: inspect actual file/type/doc/image/printed form, verified completion, duplicate/foreign callbacks, matching original target. Return делегирует B13 через original captured intent, использует actual receipt и открывает правильное окно; Reprint — новое явное намерение.
5. PDF24 при наличии установленной интеграции — отдельный реальный adapter, не alias synthetic PDF. Нет driver/profile/device — закончить независимый adapter/validation code, явно назвать внешний gate.
6. Никакого legacy uncertain Print(false) retry без заранее опубликованного DIV: Unknown не создаёт вторую печать.

Проверка: независимое открытие prepared output, layout/fidelity assertions, actual feature GUI, duplicate callback/restart/parent-close и права Print. Physical output только на разрешённый test printer; отсутствующее устройство не мешает тестам реального prepare/render pipeline.

## 4. B17 — системные папки, входящие файлы и сканирование

1. Закончить подключение реальных SystemFolder/Scaner node/list/preview через factories; paging/virtualization, metadata date, watched directory scope, readiness lock/dopisanie/rename/version, overflow bounded rescan. UNC/network path — реальный отменяемый bounded filesystem adapter, не объявлять уже поддержанным нынешним local-fixed-volume provider.
2. Selection→captured ordered held streams→requisites→native B13. Не re-open по имени после захвата, не создавать synthetic archive ID. New document и add-to-current отдельны, target/rights/signatures перепроверяются. Много файлов — один определённый atomic admission/explicit partial contract, без тихого частичного импорта.
3. Recovery в actual factory/window: стабильный authority до lazy init, terminal evidence через wrapper Б, original journal reopen. Proven NotStarted разрешает лишь явное новое намерение после cleanup; Unknown запрещает replay. Сохранить исправления M08-R2-WIRING.
4. Scanner: установить фактический доступный API/оборудование из среды/source, затем replacement spec/DIV для пустых legacy ScanNewCurrentDoc/SelectScanner. Не угадывать TWAIN/WIA по имени. Реализовать доступный достоверный контракт, pages/order/duplex если поддержаны, cancel/disconnect. Нет device — отдельно блокирован hardware smoke, не весь folder import.
5. Любой отказ/отмена сохраняет original files; source/watcher/preview worker/releases drain при закрытии. Не «лечить» блокировку удалением источника.

Проверки: real valid TIFF/PDF/JPEG/PNG, lock/partial/rename replacement/overflow, mixed batch и corrupted second item, new/add, original hashes, actual main-menu restart через Б. Не повторять весь старый viewport/performance audit.

## 5. B18 — факсы и связи с B13/B15

1. Native configured FaxIn/FaxOut/unsaved source с original SQL/папкой/rights, lazy paging/preview и late file; bounded UNC locator при необходимости. Направление/raw status/read/spam/resend различать. UDP12 только invalidation/read, не повтор mutation.
2. Properties/description/read/spam — actual captured IDs и текущие права, исходные поля/procedures, отдельные receipts; не присваивать server-owned audit/time/operator поля.
3. Save→B13 native requisites→actual archive receipt→original fax association/contact→reopen. Already-saved/duplicate/lost reply не создают второй документ; Б владеет producer/fax association save phases, А — consumer/fax workspace.
4. Mail resend через B15 с правильным source/defaults/MarkResend/cleanup; не считать факс пересланным до подтверждённого исхода. Publish required DIV через Б до native activation.
5. Fax sender реализовать по фактическому legacy/configured server contract, status/reconciliation/cancel limits. Установка шести master procedures **не** означает наличие/приёмку sp_SendFax или конфигурации телефонии. Реальные номера не использовать для проверки.

Проверки: SQL contract + доступный synthetic-row stand, late file/status disagreement, права, stale target, duplicate UDP/save, Unknown/no resend, actual окна входящих/исходящих. Native telephony отдельно требует разрешённого endpoint/номера.

## 6. Подключение, проверки и handoff

Сначала вся доступная логика и UI пакета; затем targeted unit/contract/native-render tests и supervised GUI, исправления внутри этого же прохода. Изменённые production SQL — source compatibility SQL2008R2; SQL2022 не заменяет runtime2008. Все shared wiring указать точными diffs/сигнатурами Б; свой код/тесты публиковать обычными checkpoint commits, не требовать подтверждения каждого.

Закончить integration-request так, чтобы Б смог реально подключить команды/порты после merge, а не оставить документ вместо реализации. Передать exact final published SHA; после merge Б делает affected native B13↔B17/B18 и B14↔Mail/Print checks. При отсутствии согласованных endpoints отдельный BLOCKED: что именно отсутствует, что уже реализовано, какая одна проверка нужна при появлении доступа. Не маркировать весь B15–B18 Completed, если обязательные сценарии остаются неподключёнными.

Handoff: docs/audits/agent-a-b15-b18-completion-2026-10-08.md и .json; status COMPLETE означает законченный доступный пакет с перечисленными gates, не production parity. Source/tree, touched paths/ownership, per-Bxx.yy matrix, commands/results/first failures, binary/tool hashes и line endings, actual exit/cleanup/stand release, precise A→B requests, registry/DIV proposals. Raw evidence вне Git. Push только `HEAD:refs/heads/codex/agent-a-b15-b18-completion-2026-10-08`; затем ждать review, integration/main не менять.
