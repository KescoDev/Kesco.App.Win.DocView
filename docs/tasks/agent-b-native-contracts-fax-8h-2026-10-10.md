# B-NATIVE-CONTRACTS-FAX-08 — перезапись, факсовые получатели и native завершение, ориентир 8 часов

**ACTIVE — B-NATIVE-CONTRACTS-FAX-08.** Работа только в новой ветке **codex/agent-b-native-contracts-fax-2026-10-10**. MERGE-ONLY-07 принят; к нему не возвращаться. Принятый product **bd56399b5ae19471bdf5305dbc56835c324471af**, tree **1330ba39e53aeb03f045665851c1f13ae5ec00ed**. Общая исходная база новых веток **b076a98120c8fceefc8ef4b8b77185e30634d799**, tree **86b10b9a0acfb4028aaff5880d397a0b9fb5715c** (отчёт и отдельная обёртка проверки, product не менялся).

Полное функциональное задание активировано координатором. Ordinary commit/push только своей новой ветки, integration ведёт координатор. Перед началом сохранить local/untracked/protected файлы; можно использовать свой текущий рабочий каталог после безопасного переключения, отдельный worktree нужен лишь при конфликте локальной работы. Восьмичасовой ориентир и резерв сохранены полностью.


Обязателен [план/ownership](parallel-completion-8h-plan-2026-10-10.md). Исходные документы: B-NATIVE-FORMS-07 report и source/acceptance/integration-handoff, gate-conditional-overwrite.md, ADR0007, runtime-settings consumer-map (FaxRecipientData=DS_person), existing fax feature assignment. А подключает уже законченные ports к main UI; Б не ждёт этих bindings и не правит shared Program/MainWindow.

## Результат пакета

Получить **новое доказательство** по полному серверному/file протоколу перезаписи, а не ещё один пересказ отсутствия expected revision. Завершить доступный missing native fax-recipient use case и его owned UI/SQL-role contract. Устранить подтверждённые пробелы native save/recovery и renderer в своём scope. Если overwrite невозможно включить при текущих правилах — предоставить конкретное решение с вариантами, сохранив guard, и выполнить остальные блоки.

## Очередь — 8 часов основного объёма

| Блок | Ориентир | Законченный результат |
| --- | --- | --- |
| Б0 | 0:30 | Инвентаризация доступных server/legacy источников и собственного остатка |
| Б1 | 1:45 | Полная цепочка overwrite/previous/remainder и доказательный decision packet |
| Б2 | 2:00 | Source-backed native fax-recipient service/provider/owned chooser |
| Б3 | 1:00 | Подключение recipients к существующему fax workflow в своей области |
| Б4 | 1:00 | Исправления обнаруженных native recovery/completion/renderer gaps |
| Б5 | 1:45 | Адресные реальные окна/worker checks, итоговая приёмка и handoff |
| **Итого** | **8:00** | Основной объём, затем резерв при раннем завершении/локальном gate |

### Б0 — не начинать повторно с общего аудита

Зафиксировать accepted baseline и сохранившиеся gated capabilities. Existing master/WSC/Kesco_XP на стенде уже отмечены установленными: blanket «master не предоставлен» без проверки фактических доступных источников недопустим. Read-only инвентаризация definitions/version/hash текущего разрешённого стенда и файлов в owned checkout, без reinstall/DDL/grants.
Нужны source exact legacy call sites: DocImageFileUpdate/DocImageInsert/SaveAfterAdd/selected remainder; sp_ИзображенияДокументов_InsUpd; master sp_CreateDocImage и реально вызываемый WSC/native implementation. Для отсутствующего binary source явно различать доступный executable/version и недоступную реализацию. Ни наличие файла, ни успешный вызов не доказывает atomicity.

### Б1 — серверная перезапись до физического файла

Создать docs/features/native-contracts-fax-8h/overwrite-contract.md:
- Diagram/table от user action до SQL metadata commit, master/native call, temp/final file replacement, size/date/main image, previous printed image delete, replication/UDP и client receipt.
- Для каждого шага: original function/definition hash, image/doc/actor/archive/temp identity, lock/transaction lifetime, file sharing/rename/replace primitive, failure branch/compensation, authoritative observation и окно конкурентного legacy writer.
- Проверить **все три** отдельные операции: ordinary replace, printed previous-rendition replacement, source remainder после уже committed selected-page Save. Перечень side effects/file inventories различается; один общий Unsupported не является исследованием.
- Выяснить, существует ли в оригинальном полном протоколе уже реализованная защита baseline, которая отсутствовала в экспортированном fragment. Session lock без участия legacy writers не достаточен; не добавлять новый shared client lock/outer SQL transaction.
- Допустима контролируемая конечная модель interleaving на двух owned temporary files и записанных fake phase ports для демонстрации lost update/crash window. Она **не** доказывает реальное server CAS. Нельзя выполнять эксперименты над настоящими archive images/production или менять server options.
- Если исходный существующий protocol доказан, описать точные client prerequisites/receipt/recovery и узкий adapter plan. До coordinator contract review capability guard не снимать.
- Если требуемой гарантии нет: дать варианты минимум (a) сохранить отказ; (b) явно согласованная legacy-equivalent семантика с исходными ограничениями и честным concurrency risk; (c) изменение server/file протокола как отдельный проект, запрещённый без разрешения. Для каждого — данные/совместимость/потери/DDL/операционные требования/что станет возможно. Выбрать рекомендацию, не внедрять её вместо принятого ADR.
- Финал этого блока: PROVEN_EXISTING_PROTOCOL либо DECISION_REQUIRED/MISSING_SPECIFIC_SOURCE; какие новые источники просмотрены относительно прошлого отчёта и что они изменили. Лимит исследования ориентировочный; при недоступном исходнике перейти к Б2, не простаивать.

### Б2 — недостающий native получатель факса

По legacy DocumentEnvironment.FaxRecipientData(ConnectionStringPersons), соответствующему DALC/UI и активным call sites восстановить **реальный** сценарий выбора/редактирования адресата. Не считать номер телефона безопасным произвольным строковым полем и не выдумывать таблицу.
- source-map: recipient/person identities, отображаемые поля, формат номера и country/office prefix именно как в legacy, lookup/search/page limits/rights, момент явного подтверждения, изменяется справочник или только адресат одной отправки.
- Реализовать provider-neutral contracts/service/ViewModel и SQL provider с **отдельно переданным DS_person IDatabaseExecutor**. Не создавать второй resolver, не использовать Documents из-за удобства. Составные document/person permissions читаются по исходным ролям отдельно.
- Read-only chooser делать сначала. Persist/create/update recipient реализовать **только если активный legacy use case и exact existing SQL contract подтверждены**; если не подтверждены, показать read-only выбор и объяснить точный gate, не выдумывать CRUD.
- Проверить bound/page/prefix параметры, Unicode/null/duplicate rows, current/substitute actor и stale/removed recipient; reuse common latest-operation cancellation, не загружать весь справочник и не возвращать фиксированный обрезанный первый1024.
- Нужные новые Domain/Application/Fax/Persistence/Fax/Core/Fax/WPF/Fax файлы у Б. Existing APIs backward-compatible; composer factory принимает captured recipient service/selection как optional additive dependency, не меняя A-owned Program.
- Actual owned WPF chooser: search/loading/empty/error, current row selection, confirm/cancel, keyboard/tab/UIA, доступные RU/EN/ET через existing localization; если нужен общий новый resource key — handoff А, не второй localization engine.
- SQL exception идёт через общий diagnosed executor/session, UI не дублирует raw logs. Missing/invalid DS_person disables только этот сценарий. Ветка должна собираться без wiring А.

### Б3 — замкнуть fax workflow своей области

В NativeFaxDesktop*/FaxFeatureFactory/FaxViewModel/FaxSendWorkflow и своём recipient adapter подключить явный выбор к существующему NativeFaxSender контракту, где legacy это предусматривает. Если текущий accepted source не содержит активного места отправки для этого выбора, оформить отдельную собственную фабрику captured use case и exact Program injection handoff, без invented native send command.
- Не активировать внешнюю отправку, не менять printer/fax hardware/службы. Controlled sender записывает exact request, но не выдаёт физическое Delivered.
- Различить receiver choice, prepared content, admitted send, accepted server response, actual delivered и Unknown. Отмена выбора не создаёт dispatch; повтор click не даёт второй send.
- Захватить source file revision/artifact/actor/recipient до await; directory refresh/filter/preferences/new selection не меняет текущую pending отправку. Сохранить исправленные A preference filters и B fax save/recovery paths.
- No read-all file into RAM, reuse existing artifact/prepared fax owner. Cancel/close/revoke/late response требует правильного disposal и наблюдаемой uncertainty.
- Missing dependency блокирует только отправку, а archive save/mail resend/history просмотра остаются доступны по своим capabilities.
- Публичный handoff: factory signature, optional default behavior на baseline, DS_person injection point, owner/lifetime, required captures, command availability и smoke entry. А не должен додумывать интерфейс.

### Б4 — собственные remaining native gaps

Провести точечный source review новых B-NATIVE-FORMS-07 boundary классов на реальные непокрытые комбинации, затем исправить **найденные** дефекты:
1. NativeDocumentSaveCompletion: durable attempt fence, confirmed prefixes, fresh approval/links/rights, journal failure до/после dispatch, историческая запись без capture; ни content staging, ни optional forms, ни uncertain group не повторяются.
2. NativeArchiveMutationBoundary/NativeImageDeletionBoundary: aborted-before-dispatch vs unknown-after-dispatch, request mismatch/wrong actor, complete/partial server response и reopen mixed-kind journal. Не объявлять успех по отсутствию документа.
3. ElectronicFormPrintPreparation/Report2005 worker: captured source revision/selected template, page count/stream limits, EMF/TIFF content validation, actual media/margins, cancellation/parent exit/worker failure и cleanup. Renderer contracts стабильны для А.
4. Post-save eform error не теряет committed Save receipt и не вызывает второй Save; UI показывает раздельные persisted/route outcomes. MainWindow/DocumentWindow здесь read-only; если defect там, exact handoff А.

Не делать все уже зелёные матрицы повторно. Подтверждённое исправление должно иметь first failure или ясный source reproducer и один целевой regression. Изменение business behavior/ADR отдельным proposal, не самостоятельное снятие защиты.

### Б5 — доказать готовность независимого пакета

Один финальный affected build, targeted fax/native/renderer regressions. Actual recipient window и существующая owned fax window на captured fixtures; controlled sender/journal/SQL recording ports явно обозначены. Для renderer — существующий actual worker route только если код реально затронут, без повторения полной старой матрицы.
Evidence включает no forbidden writes/send/print, own windows/processes drained, missing DS_person/rights/stale recipient, failure before/after dispatch, disabled other capabilities regression.
Report.md/json в docs/audits/agent-b-native-contracts-fax-2026-10-10/: exact product/tree/hashes, completed blocks, per-capability CONNECTED/IMPLEMENTED_NOT_WIRED/gate, source decisions, owned cleanup, первые failures. Честно разделять код/controlled/реальный domain. Handoff в docs/handoffs/agent-b-native-contracts-fax/, progress/DIV proposals в docs/proposals/agent-b-native-contracts-fax/.

## Резерв при раннем завершении/блокере (ещё 2–3 часа)

1. По source matrix проверить точный field/parameter/order contract native copy/merge/eform delete против доступных definitions; исправить подтверждённое расхождение без DDL/новых server writes. Не переснимать schema baseline.
2. Подготовить HTML print-template **decision packet** из legacy PrintUrl/orientation/template/credentials/renderer, current IE POC/Chromium capability и отсутствующих согласований. Конкретные missing contracts и варианты, без включения IE POC, новых browser origins или обещаний print parity.
3. В своём fax UI довести save/history/resend отказ/Unknown/status/keyboard и owned close для pending source read; не менять FaxSettings global preferences.
4. Проверить точные частичные states journal, оставшиеся prepared files/cleanup debt и user-facing recovery messages в B-owned views; изолированные исправления по новым фактам.
5. Свести overwrite findings в короткий decision-ready документ с источниками, достаточный для одного решения пользователя; отсутствие expected revision уже известно и само по себе не новый результат.

## Что не считается завершением

Повтор предыдущего Unsupported-отчёта без новых источников; fake DS_doc вместо DS_person; chooser в harness без точного integration handoff; guessed recipient CRUD; controlled Accepted назван физической доставкой; новый store/queue/lock вместо existing owner; «нет домена» как оправдание отсутствующего service/provider/UI. Завершить доступный независимый код, decision gates зафиксировать отдельно, продолжить очередь.

## Режим работы и сохранённые ограничения

Это ориентир на **8 часов полезной автономной работы**, не гарантированная длительность и не требование выждать таймер. Оценки блоков ориентировочные. Не останавливаться после первого исправления, первого внешнего gate, пары зелёных тестов или промежуточного коммита: пройти весь основной список, затем доступный резерв по приоритету. Если весь основной и резервный объём действительно исчерпан раньше, дать поимённое доказательство, а не искусственно растягивать тестирование. Если к восьми часам работа осталась — закончить безопасный текущий этап, опубликовать checkpoint с точным остатком; unfinished не называть COMPLETE.

Обычные commits/push только в своей **новой активированной** ветке; meaningful checkpoint после законченной функциональной части, не запрос разрешения на каждый шаг. Self-review diff перед commit. Shared source другого владельца не редактировать и moving refs не импортировать. Работать на общем accepted baseline с backward-compatible additive contracts; потребности другой стороны передавать через точные signatures/lifetime/ownership примеры в своём handoff и продолжать независимые пункты. Статусы CONNECTED/IMPLEMENTED_NOT_WIRED/EXTERNAL_GATE/DECISION_REQUIRED разделять.

Приоритеты неизменны: .NET10/WPF C# без XAML, MVVM/portable Core, SQL2008R2 и исходные server-visible patterns. Cache OFF/schema/column checks OFF. Отдельные DS_user/DS_doc/DS_person/DS_buh, HKCU SOFTWARE/Kesco first, fallback same-key env только при отсутствии; REG_EXPAND_SZ и explicit TLS values сохраняются. DS_buh недоступен — не повторять соединение. Логи readable default, secrets исключены, date/run <=3дня, SQL UI+log 30s admission. Не менять legacy, submodules, tags/main/integration, protected DocumentEditingHostService.cs; сохранить local/untracked/experiments, без reset/clean/force/rebase.

Нет общей stand/RDP блокировки: уникальная invocation, конечный supervisor, own PID/starttime/session/descendants/fixtures и фактический exit/drain. Чужие процессы/файлы не очищать. Не публиковать raw secrets/данные/скриншоты автоматически. Нет DDL/grants/master reinstall/новых серверных опций/драйверов. Domain/ordinary operator/SQL2008R2, реальные browser/report/device/EWS/fax/scanner endpoints и новая RC публикация остаются USER_DEFERRED. Не запускать physical send/print ради отчёта. Реализацию доступной части закончить на controlled ports, отдельно указать пределы. Неподдержанное поведение не выдумывать и ADR/бизнес-правила самовольно не ослаблять.

Сначала source-backed логика, затем её legacy UI и адресные проверки. Не делать full suite, повторные принятые большие матрицы/benchmark или новый тест на каждую механическую правку. Обязательны проверки реального изменённого маршрута, а не только нового класса в изоляции. Первый failure сохранять; product, harness и environment причины разделять. Отчёт указывает точный product SHA/tree, actual binaries и границы evidence; documentation-only commit не выдаётся за проверенную новую сборку.
