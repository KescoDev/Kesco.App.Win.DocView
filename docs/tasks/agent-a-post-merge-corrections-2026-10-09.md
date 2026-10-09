# A-POST-MERGE-06 — исправления объединённого DocView

## Назначение и исходная версия

Поручение пользователя 09.10.2026 19:32 МСК: после остановки А/Б объединить наработки, проверить их и подготовить исправления агенту А.

**Исполнитель: А. Б остановлен. Статус: READY_TO_RESUME; это подготовленное задание, не автоматический запуск.** После возобновления выполнять последовательно без промежуточных запросов подтверждения. Не возвращаться к старым независимым очередям А/Б.

Рабочая ветка остаётся **codex/agent-a-b19-b20-domain-prep-2026-10-09**. Координатор продвигает её fast-forward к объединённому product и этому заданию; новая ветка не нужна. Писать только в неё обычным push, не в integration/main/ветку Б.

- Product baseline: **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c**.
- Исходные stopped heads: А d5cf8710482b5416dfc022d40d8faaf78312af61; Б 5d115962ac465dcf778cb209b0969ec5a839ffdd.
- [Проверка MERGE-VAL-06](../audits/merge-2026-10-09-evening/coordinator-review.md) и adjacent JSON — обязательный вход.
- [Stop Б](../audits/b01-b18-remediation-2026-10-09/stop-handoff-2026-10-09.md), [closure Б](../audits/b01-b18-remediation-2026-10-09/closure.json), [handoff А](../audits/agent-a-b19-b20-domain-2026-10-09.md).
- [Typed DB/logging contracts](../features/b19-b20/new-mandatory-contracts-handoff.md), [splash handoff](../features/b19-b20/startup-splash-handoff.md).

Перед началом проверить status/remote и сохранить пользовательскую работу. Только fetch и обычный fast-forward/merge своей ветки. Не reset --hard, не clean, не stash/delete неизвестные файлы. Если untracked мешает checkout, использовать отдельный worktree на exact своей опубликованной версии. Защищённый DocumentEditingHostService.cs не изменять; пользовательские experiments/ и старые package/evidence не трогать.

## Владение — revision 28

А единолично исправляет перечисленный scope: общие Program/MainWindow/DocumentWindow/StartupCommandLine, DataAccess SQL boundaries/factories, settings/logging/splash и затронутые B01–B18 Application/Persistence/Infrastructure/UI/tests. Прежнее назначение shared composition Б отменено только в рамках этого задания. Б не продолжает свой прежний backlog и не импортируется как moving ref.

Можно изменять нужные файлы за пределами прежнего A B19 whitelist, когда они прямо необходимы для перечисленных исправлений; фиксировать связь с finding. Legacy и submodules read-only. Защищённый пользовательский файл остаётся read-only. Новые DIV выбирать из свободного A диапазона 166–199, проверяя отсутствие ID; исходные DIV 148–165/200–201 сохранить. Переписывать или удалять исторические reports нельзя.

## Шаг 0 — проверить именно объединённую версию

1. Зафиксировать exact HEAD/tree и product baseline, проверить состав merge. Сначала managed WPF build и существующие узкие tests пересечений: shell command availability/captured send, MessageRead preferences, DocumentWindow initialization/load order/close. Не запускать full suite.
2. При compile/constructor/analyzer failure исправить непосредственную причину объединения. Сохранить первый результат, не объявлять standalone A/B builds доказательством объединённой сборки.
3. Проверить MainWindow аргументы: contextSendFactory + messageSelectionAuthority Б и language А сохранены; DocumentWindow выполняет preferences initial + loaded barrier, отменяет actionLifetime и placementUpdates. Никакой потери message action, settings, cancellation/drain.
4. Выполнить focused format для реально изменённого кода и verify по существующим правилам. Не форматировать весь repository.

## Шаг 1 — реальные DB роли, SQL ошибки и заставка

### M09E-01 — независимые подключения

Существующий LegacyDatabaseConnections является единственным resolver. Не создавать второй parser или fallback.

- По legacy составить таблицу «потребитель / исходный DALC connection / DS key / executor / read-write pattern». Для каждого фактического вызова проверить роль; трёхчастное имя таблицы не является самостоятельным основанием смены соединения.
- Подключить DS_user, DS_doc, DS_person, DS_buh к нужным consumers. Сейчас Program в основном передаёт один DS_doc. SqlOperatorLanguageStore агрегирует несколько preference ports: при разных исходных ролях разделить injection, не переносить все операции вместе по имени класса.
- Для каждой роли: HKCU SOFTWARE\Kesco, затем одноимённая process environment только при отсутствии; REG_SZ/REG_EXPAND_SZ; invalid/empty/access error без fallback. Независимые server/catalog/auth/options сохраняются.
- Сохранить позднее исправление А: TrustServerCertificate=true только при отсутствии явного значения; explicit false/true и Encrypt не переопределять. DS_buh пользователь признал недоступным на данном стенде: не повторять бессмысленный smoke, не подменять другой БД и не менять права. Необязательные accounting actions отражают доступность честно, обычный старт не должен выполнять посторонние accounting запросы.
- Не менять исходные SQL targets/procedures, server-owned effects и column writes. Documents TestConnection/WSID не запускать для других ролей или metadata-only preflight. Не включать schema/column check.

Проверка: разные синтетические независимые настройки/маршруты; отсутствующий/неправильный ключ; нет обращения к соседней роли; explicit TLS override. Только адресный разрешённый read-only smoke доступных DS_user/doc/person при необходимости проверки изменённого пути. SELECT 1 не заменяет проверки business routing; реальные значения строк не публиковать.

### M09E-02 — общий путь SQL diagnostics

- Один SqlDiagnosticSession на запуск, созданный до SQL producers; один publisher во всех исполнителях и фоновых SQL adapters. Подключить все partial paths SqlDatabaseExecutor: Query/Write/non-atomic/text/procedure/bounded/original discovery/workstation, которые реально ловят provider failures.
- Классифицировать фазу Connection/Execution/Timeout, сохранять стабильные DatabaseKey/operation/provider facts и полезную защищённую причину. Добровольная cancellation не ошибка SQL. Сохранить original throw/Unknown/commit semantics; логирование никогда не меняет результат или не повторяет SQL.
- Admission перед логом и UI: первый сразу, одинаковый не чаще раза за 30 секунд, session-only cache, monotonic/thread-safe, dismiss не сбрасывает cooldown. Устранить повторный raw SQL error в outer catches; обычные краткие operation outcome timings разрешены.
- Подключить существующий SqlErrorNotificationPresenter и освобождать его до Dispatcher/logger teardown. Исправить потерю первого сообщения при !owner.IsVisible: нужен явный startup owner/доставка при его готовности, а не pending.Clear с последующим подавлением той же ошибки. Ошибка должна быть видна и закрываема даже при неудачной инициализации main.
- Defaults: DisableAnonymization=true, ShowNotifications=true; UI=false сохраняет тот же throttled log. Retention<=3 дней, date/run isolation; authentication secrets не раскрывать. Не создавать дополнительный логгер или таймер повторного показа.

Проверка настоящего producer→admission→log→WPF presenter пути с контролируемыми failures: open/execute/timeout, background, разные роли, одновременно одинаковые ошибки, 0/29/30+ секунд, close/reopen, UI off, startup error до main, shutdown. Нельзя ограничиться прямым вызовом Publish из GUI probe. Реальные провайдерные ошибки проверять только в разрешённой bounded конфигурации, без записей/изменений серверных параметров.

### M09E-03 — заставка реального старта

Использовать existing StartupSplashPresenter и embedded LegacyCabinet.gif. Сохранить asset SHA 5ADAE8BE80466D576E1D05967542110B458508F488C182328BCD4A3948E2A657.

- Новый интерактивный main owner сразу показывает и реально отрисовывает заставку до длительной config/SQL/helper инициализации.
- Запуск Dispatcher должен позволять await FirstPaint; не sync-wait, не DoEvents. Не блокировать UI после первого paint.
- Убрать по фактической готовности показанного/отрисованного main, включая рабочее empty/error/loading состояние; lazy images не задерживают закрытие. Без минимального времени и искусственного timeout-success.
- Корректно назначить Application.MainWindow/ShutdownMode; error/cancel/shutdown освобождают один presenter. SQL notification не перекрыта и не потеряна.
- Повторный процесс forwarding, workers/headless и UDC callback не запускают лишнюю main splash/session.

Проверка actual application entry, не isolated synthetic MainWindow: быстрый/медленный старт, config/SQL failure, закрытие во время старта, повторный процесс и helper. Зафиксировать FirstPaint→MainReady→Closed и owned cleanup. Новые package builds не требуются: publication остаётся USER_DEFERRED; runtime evidence привязать к developer binary и не выдавать за новый RC.

## Шаг 2 — post-save forms и согласованные настройки

### M09E-04 / BGA-016

- Сохранить committed DocumentId/receipt независимо от дальнейшей main selection. Ни один отказ optional form не повторяет Save и не откатывает известный commit.
- Перед SelectElectronicFormAsync при reuse дочернего окна выполнить свежие authority/details/content reads в его captured scope. Ожидание старого initial недостаточно.
- Переход в existing electronic form должен использовать актуальный catalog/variant и dirty guard; отозванные права/удалённая форма не оставляют устаревшее состояние.
- Разделить «Window зарегистрирован/виден», «инициализация/открытие формы приняты» и «сервер сохранил электронные данные». IsVisible не доказывает успешную initialization. Наблюдать результат browser/VM initialization и ошибки после регистрации ownership; возвращать корректный optional-action outcome.
- Связать cancellation до/во время construction и main/child close. Не оставлять orphan/дедуп-запись после отказа, не менять captured identity при reuse.

Проверка: новое/уже открытое окно, устаревший catalog, revoke, deferred/missing URL, initialization/browser failure, cancel/parent close, repeated optional request. Проверить неизменность committed receipt и ноль Save replay. Сначала controlled ports/actual owned WPF, внешние production web endpoints не активировать.

### M09E-05 — порядок загрузки во всех DB контекстах

ArchiveWorkspaceViewModel в non-Work selection paths (baseline строки 202/317) параллельно запускает Messages и Preview через Task.WhenAll, обходя новый LoadMessagesFirst.

Подключить общий existing RunContentSelectionAsync к Found/Catalog/Shared/DocumentNode и другим реально активным контекстам. Сохранить LatestOperation/token/selection revision и stale-result rejection; отмена первого этапа не должна запускать второй для старого документа. Не менять read marks, authorization, SQL и decoder/cache policy. Work/child регрессии должны остаться успешными.

### M09E-06 — завершить B19 consumers и узкий UI proof

Использовать settings-inventory/command-ui-matrix как поимённый список. Отдельно отметить connected, disconnected, source no-op и USER_DEFERRED, а не общий PASS.

- Подключить действительно активные legacy fax/workflow/message/barcode/folder-refresh/news/printer preferences там, где consumer доступен в scope. Не создавать пустые включённые команды и не включать hardware/network эффекты через чтение профиля.
- Разобрать последний failed main/new-child load/page isolation probe А: отделить ошибку locator/foreground от product bug. Использовать actual owned HWND/unique scope, не глобальный поиск совпадающих UIA IDs.
- Доказать независимость main/child page/thumbnail/web/load preferences, Cancel/Apply, unknown/future profile preservation, закрытие во время load и отсутствие stale updates.
- Проверить затронутые RU/EN/ET подписи/форматирование и annotation toolbar. Реальный DPI96 не называть 150/200; недоступные native DPI/monitor сценарии оставить конкретным gate.

## Шаг 3 — унаследованные недоделки B01–B18

После обязательной integration и исправления WIP продолжать незавершённые пункты, не заканчивать работу только на обновлении документов.

1. **R04b: BGA-005/006/007/008.** Завершить native replace/copy/previous rendition, merge/image/document/eform delete, remainder и missing-group continuation по исходному заданию Б и SQL matrix. Full-facts admission до writes, original commit boundaries, rights revoke/cancellation/Unknown/no replay и recovery. Не снимать существующие capabilities gates без реализации/проверки; не заменять native путь симулятором. Реальные destructive tests только на уже разрешённых собственных fixtures, с доказуемым rollback/reconcile.
2. **R08: BGA-014.** Source-backed electronic-form-only print producer и renderer handoff, включая negative cases. Legacy IPC PrintDoc no-op не путать с активной UI печатью. Не придумывать renderer URL/version/language/SelectedImage. При неизвестном внешнем renderer завершить независимую часть и оставить точный gate; legacy IE POC не объявлять production renderer.
3. **R01: BGA-001.** Закрыть source-supported callbacks/replicate/tray/console и actual requested image/page proof; неизвестные внешние контракты не выдумывать. Authenticated IPC, duplicate/expiry/queue bounds, owner readiness и no automatic replay сохранить.
4. **R09: BGA-018/019/020.** Короткие воспроизведения cold actual worker, catalog startup/read и repeated maximize/restore. Эти сбои ещё не установлены как текущие product defects. Сохранить первый failure, определить причину, исправить только подтверждённое. Не расширять timeout/делать retry/сон ради зелёного результата; NOT_REPRODUCED допустим только с exact environment, attempts и границами вывода.

11 прежних FIXED_SCOPED не переоткрывать без конкретного пересечения/регрессии. После смены общих DB/startup paths адресно проверить Save directory chooser, captured messages, external folders/fax, editor Mail/Print preparation и UNC/PDF output seams, которые реально затронуты. Полную старую матрицу не гонять.

## Шаг 4 — документация и handoff

M09E-07: актуализировать B19/B20 acceptance matrix, migration-progress, inventories и текущий remediation closure. Сохранить исторические отчёты А/Б неизменными; новый closure со ссылками вместо переписывания stopped evidence. 11 FIXED_SCOPED не означают live-domain acceptance; 10 PARTIAL не считать чисто внешними gates.

Отчёт: docs/audits/post-merge-corrections-2026-10-09/agent-a-report.md и agent-a-report.json. Для каждого M09E/BGA ID: результат, implementing commit/tree/files, exact checks/binary hashes, первый failure и disposition, remaining gate. Отдельно: source/build/unit, controlled real HWND/worker, actual SQL, actual domain. Счётчики перекрывающихся runs не складывать.

После каждого законченного связного блока обычный commit/push в свою ветку; сохранить возможность review. В конце handoff с итоговым source SHA и перечнем незакрытого. Не писать в main/integration/ветку Б. Пока идёт задача, другой агент не возобновляется автоматически.

## Постоянные границы

.NET 10/WPF C# без XAML, MVVM, platform-neutral Core. Нет DDL/schema/column checks/новых grants/master reinstall/server-owned column writes. Cache OFF. Общая блокировка агентов/стенда запрещена; только уникальный invocation mutex, свои PID/starttime/SessionId/descendants, finite supervisor и own cleanup. Не трогать пользовательские окна/процессы/данные. Secrets не выводить.

Публикация новых RC, развертывание домена, реальные EWS/print/UDC/fax/scanner и production web endpoints остаются USER_DEFERRED. Доступность существующего кода/контролируемого WPF proof не закрывает эти gates. Старые пакеты bb2640f/4fdb22f не переименовывать в актуальные.
