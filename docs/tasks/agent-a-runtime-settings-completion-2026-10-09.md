# Статус 10.10.2026: handoffs объединены, прежнее ACTIVE назначение окончено

Оба результата включены в bd56399b5ae19471bdf5305dbc56835c324471af. Сейчас А выполняет [MERGE-ONLY-07](agent-a-merge-only-validation-2026-10-10.md) в codex/docview-rewrite, Б WAIT_MERGE_ONLY_07. Следующий функциональный этап только после PASS/review; нижеследующий пакет/план исторический и повторно не запускается.

---

# A-RUNTIME-SETTINGS-07 — запуск, диагностика, настройки и runtime UI

**ACTIVE — ПОЛНЫЙ НЕЗАВИСИМЫЙ ПАКЕТ. Работа только в указанной новой ветке; integration ведёт координатор.**

Рабочая ветка: **codex/agent-a-runtime-settings-2026-10-09**. Принятый product: **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree **03bedd15f022cb20de4cea73b64061bd11fa49fb**. Исходный merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c** принят как PASS_MERGE_ONLY, remaining_merge_defects=0. Общая база создания обеих веток/current integration до активации: **c9216346cbc3eadf10dcf9668b7d5bcf858753ff**, tree **7d536f6a89fd9115121acabd70deded137ace9d9** (добавлены отчёт и isolated proof, product после d67a844 не менялся). Activation commit: **df9597cc5af7a28b1878c64351427f3f192e911b**, tree **ce913878d87ed8ece7b5021e4207f30bcd29f810**. Обе новые ветки созданы, задания проверены readback; последующий completion marker меняет только документы. Обязательны [ownership/план разделения](post-merge-parallel-plan-2026-10-09.md) и [review](../audits/merge-2026-10-09-evening/coordinator-review.md). Scope: M09E-01/02/03/05/06, runtime часть M09E-07, BGA-001/018/019/020 и доступный B19 backlog. Б независимо завершает native save/mutations/forms; эти roots не править.

## А0 — готовый baseline и карта потребителей

Не повторять MERGE-ONLY-06. Зафиксировать activation base, проверить package/root source identity. Прочитать exact mandatory DB/logging/splash handoffs А и stopped BGA closure. Создать docs/features/runtime-settings-completion/{consumer-map,acceptance-matrix,integration-handoff}.md: source legacy→existing consumer→missing integration→test. Учитывать fixes другой ветки только после immutable handoff, без предположений.

## А1 — независимые DS роли (M09E-01)

Составить source-backed таблицу для всех реальных executors: legacy DALC connection и DS_user/doc/person/buh, purpose, read/write pattern. В Program/shared composition передавать независимые существующие LegacyDatabaseConnection factories. Не выводить роль только из трёхчастного SQL имени. Агрегатор SqlOperatorLanguageStore имеет language/message/fax/workflow ports — при разных исходных ролях разделить injection, не перемещать их вместе без доказательства.

Единый resolver HKCU SOFTWARE/Kesco first, environment same key только при отсутствии. Сохранить REG_SZ/REG_EXPAND_SZ и подтверждённое позднее исправление default TrustServerCertificate=true при отсутствующем значении; explicit false/true/Encrypt сохраняются. Не менять registry и не писать secrets. DS_buh недоступен на стенде по уточнению пользователя: не делать повторные smoke/подмену БД/grants; optional accounting не блокирует обычные unrelated действия. Никаких старых DOCVIEW_SQL_SERVER/default localhost/shared catalog fallback.

TestConnection/WSID только исходного Documents product role; metadata-only read-only preflight без этих эффектов. Проверить consumers, включая background/catalog/person/language/accounting split, unknown/invalid/access denied и отсутствие случайного использования соседней роли. Существующие native business SQL/providers Б не переписывать. Для changed integration можно выполнить bounded read-only SELECT1 доступных трёх DS; не объявлять этим business/native-domain acceptance.

## А2 — настоящий SQL producer→лог→UI (M09E-02)

Одна run-owned SqlDiagnosticSession перед созданием SQL producers; publisher во всех реальных Query/Write/non-atomic/nonquery/bounded/original-discovery/workstation paths, с DatabaseKey и stable operation. Различать connection/execution/timeout и добровольную cancellation. Original error/Unknown/commit/recovery outcome сохраняется.

Один 30s monotonic admission перед обоими outputs; убрать повторные outer SQL error logs. First event сразу, concurrent duplicates подавлены, dismiss не сбрасывает кеш, disabled UI не отключает log. Внести существующий presenter в actual lifetime, решить lost-startup error при !owner.IsVisible и pending.Clear, не вводить periodic replay. Closing/main failure не теряют уже admitted ошибку и не оставляют окна/подписки.

Проверить full real producer path с контролируемыми provider errors, не только прямым Publish: connection/command timeouts, background, разные DS, два независимых процесса, 0/29/30+ секунд, close/resume/disabledUI/startup failure. Полезные читаемые диагностические причины при DisableAnonymization=true; credentials всегда защищены. Совместимость native adapters Б через старые ports сохранить.

## А3 — логи и реально показываемая заставка (M09E-03)

Проверить актуальные defaults и единственный logging pipeline на всех actual producers: retention максимум3 дня, event-local-day/run GUID, midnight/startup/size rotation и owned cleanup. Не менять уже доказанные independent sinks без причины; new exact composition требует check для session lifetime и окончания процесса.

Подключить StartupSplashPresenter и исходный embedded GIF, SHA 5ADAE8BE80466D576E1D05967542110B458508F488C182328BCD4A3948E2A657. Первый реальный paint до slow config/SQL/helpers после admission нового UI owner. Application dispatcher/MainWindow/ShutdownMode должны позволять responsive async startup. Close сразу по actual main ready, включая собственное error/loading state, не ждать lazy images. Error/cancel/shutdown closes once; никаких N-секундных задержек.

Обычный/быстрый/медленный/неудачный старт, закрытие при startup, второй forwarding process, worker/headless и UDC callback исключения. SQL notification остаётся видимой/закрываемой. Evidence exact actual DocView entry и owned exit, не synthetic main. Native DPI только фактически доступные; новые package builds не запускать.

## А4 — порядок загрузки и независимость окон (M09E-05/06)

ArchiveWorkspaceViewModel non-Work paths обходят LoadMessagesFirst через Task.WhenAll (baseline202/317): использовать existing RunContentSelectionAsync с selection revision/latest/cancellation guard. Cover Work/Found/Catalog/Shared/DocumentNode/child. Отмена первого этапа не запускает второй старому документу. Не менять read marks/authorization/server query/decoder semantics.

Устранить подтверждённые product причины failed A full-path main/new-child page-isolation proof; сначала отделить UIA locator/foreground failure. Использовать scope actual owned HWND, без global duplicate IDs. Проверить per-window page/thumbnail/web/info-grid и сохранение defaults для новых окон, late results, закрытие с pending reads, отсутствие лишних decode/SQL/cache mutation.

## А5 — полный доступный settings backlog B19

По settings-inventory/command-ui-matrix довести реальные consumers message/read delay/GotoNext, fax display/filter, workflow, barcode launch, folder refresh/news/printer preferences в пределах существующих интерфейсов. Scope includes NativeFaxDesktop*.cs/NativeIncomingDesktop*.cs только preference/admission integration; **NativeDocumentSaveDesktop*.cs, save receipt/consumer и mutable business logic Б не менять**. Если нужен иной interface — handoff Б.

Detached Cancel/defaults/Apply; changed-fields-only source SQL, Unknown требует reread без retries. Read-only legacy profile import, corrupted/future version protection и independent windows. Подключённость команды доказывать actual handler/VM consumer; inactive legacy no-op не выдумывать. Неподключённый consumer не маскировать enabled empty action.

## А6 — языки и UI своей области

RU/EN/ET static captions/formatting, keyboard/accessibility/UIA, main/settings/document surface/annotation toolbar, viewport/layout/high-contrast в доступной среде. Сохранить captured numeric culture незавершённого draft; не переводить SQL/document/user text. Native save/eform views Б не менять: замечания только в handoff. Не превращать это в глобальный post-B20 аудит. Полное дерево UI/profiles проверить по поимённой собственной матрице; недоступные DPI150/200 не выдавать за PASS.

## А7 — legacy launch/IPC и runtime diagnoses

BGA-001: закончить active legacy callback/replicate/tray/console и requested image/page путь с точным source contract, authenticated peer/user/session/deployment, bounded queue/expiry/duplicate/readiness/shutdown. IPC PrintDoc source no-op не превращать в печать; electronic-form print producer у Б. Не выдумывать production callback endpoints.

BGA-018/019/020: адресные cold actual-worker/readiness/catalog startup/maximize-restore reproduction. Сохранять первый failure и exact setup; исправлять только установленную причину. Не делать full stress sweep, повторный зелёный benchmark, произвольный sleep/timeout increase. Если source unchanged и сценарий не воспроизведён — honest NOT_REPRODUCED с границами, не фиктивный FIXED.

## А8 — доступная тестовая готовность и передача

Имя главного apphost — DocView.exe; managed identity остаётся DocView.Presentation.Wpf. Developer build/launch проверены в d67a844, новая публикация не выполнялась. Уточнить поддержку historical sealed packages: WindowDriver допускает старое имя, но Invoke-DocViewUiScenario.ps1 теперь принимает только DocView.exe. Не заявлять общую совместимость всех wrappers без проверки; сохранить старые sealed ZIP, при необходимости source-only привести receipt/name admission к явному согласованному контракту, без новой RC публикации.


Обновить runbook/preflight source под реальные role factories, logging/startup flags, deployment arbitrary cwd и user context. Существующие sealed ZIP не перезаписывать; future package/domain acceptance список отдельно. Coordinator получает runtime/settings progress proposals B19/B20 и M09E-07 без записи общего CSV/state.

Финальная адресная сборка и regression собственного полного changed scope; actual main/child/startup/error UX и processes drain. Include independent native adapters seams без импорта незаконченной ветки Б. Audit root docs/audits/agent-a-runtime-settings-2026-10-09/, tools/validation/runtime-settings-completion/, proposals docs/proposals/agent-a-runtime/. Если Б ещё работает, закончить свой самостоятельный пакет и дать exact integration contract, не простаивать на ожидании.

## Общие правила и завершение

Полный пакет выполняется последовательно до исчерпания доступной независимой работы, без остановок после мелких checkpoints. Не создавать занятость full suite/повторными уже зелёными матрицами, искусственными stress loops или бесконечным ожиданием другой ветки. Фиксировать законченные блоки обычными commits/push только в свою назначенную ветку.

Перед работой проверить свежие AGENTS/state и указанный coordinator accepted base. Preserve local/untracked/experiments, protected DocumentEditingHostService.cs read-only; никаких reset/clean/force, legacy/submodule edits. .NET10/WPF C# без XAML, MVVM/portable Core, original SQL2008R2 server-visible access patterns. Schema/column checks OFF, full-page cache OFF. Default logging/SQL rules и запрет secrets сохраняются. Нет общих блокировок даже одного RDP-сеанса; finite supervisor, unique invocation mutex, собственные PID/starttime/session/descendants/fixtures и доказанный cleanup.

Реальные домен/SQL2008R2/production web/EWS/принтер/UDC/fax/scanner остаются отдельными разрешёнными gates; publication новых RC USER_DEFERRED. Не инсталлировать drivers/master/DDL/grants, не подменять неизвестные внешние контракты. Старые packages не объявлять текущими. При недоступном внешнем шаге закончить независимый код/controlled proof и продолжить пакет.

Финальный report.md/json в собственном audit root: findings→commits/files→checks, source/tree/binary hashes, первый failure и disposition, actual vs synthetic vs untested, owned cleanup, оставшиеся gates. Public handoff, progress proposal и новые DIV записывать в свою директорию proposals, общий реестр/AGENTS/state/ownership не менять. Coordinator затем сведёт оба отчёта и выполнит integration review. Без явного назначения не импортировать moving ref другого агента и не менять integration/main.
