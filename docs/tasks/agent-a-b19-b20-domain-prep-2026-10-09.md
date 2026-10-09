> **09.10.2026 19:49: это задание историческое.** A-POST-MERGE-06 отменено. Текущая работа А — [MERGE-ONLY-06](agent-a-merge-only-validation-2026-10-09.md) в integration; B19 backlog только в будущей новой ветке по [плану](post-merge-parallel-plan-2026-10-09.md).

> **Историческое задание после merge 09.10.2026.** Текущая работа А определяется [A-POST-MERGE-06](agent-a-post-merge-corrections-2026-10-09.md); прежний отчёт и его ограничения сохраняются. Не продолжать отдельно от нового общего baseline.

## Дополнение 09.10.2026 18:09 МСК — STARTUP-SPLASH-01

[Заставка «Архив документов»](../features/startup-splash-requirements.md) обязательна: исходный legacy cabinet.Image показать сразу, до тяжёлой startup/SQL работы; скрыть при actual main window ready, без искусственного интервала. Error/cancel/shutdown тоже освобождают owned splash; он не перекрывает закрываемые SQL-уведомления.

А делает новый WPF presenter/resource/localization/DPI/package; Б подключает его в shared Program/MainWindow и IPC startup lifecycle. Single owner/typed handoff, не дублировать и не merge moving ref. Сохранить локальную работу. Следующий отчёт: acknowledgement, source/asset hashes, actual first-paint/ready/close evidence и remaining gates. Требования подключения БД/логов и основной scope продолжаются.

## Уточнение09.10.2026 17:55 МСК — DB-CONNECTIONS-SOURCE-02

[Источник строк подключения](../database-connection-requirements.md): для каждого DS_user/DS_doc/DS_person/DS_buh сначала соответствующее значение `HKEY_CURRENT_USER\SOFTWARE\Kesco`; только при отсутствии раздела/значения — одноимённая переменная окружения. Выбор per-key, registry имеет приоритет. Invalid/empty/access error не маскировать fallback, SQL connection failure не переключает источник. Только чтение, текущий пользователь; JSON/CLI/общая строка не переопределяют этот порядок.

А реализует resolver/factory/preflight и source-precedence tests, Б использует единый typed contract в consumers/composition. Продолжать текущие задания, сохранить локальную работу, следующий handoff содержит acknowledgement DB-CONNECTIONS-SOURCE-02 и результаты проверок. Значения строк/секреты не публиковать.

## Новое требование09.10.2026 17:43 МСК — LOG-SQL-NOTIFY-01

Включить в текущее задание [новые обязательные правила логов и SQL-уведомлений](../logging-sql-notification-requirements.md). Default Logging.DisableAnonymization=true, retention<=3дня, date/run isolation; default SqlErrors.ShowNotifications=true, закрываемый UI и единый session duplicate throttle30секунд для показа/логирования. Предыдущее blanket redaction/14дней/shared log отменено этим прямым указанием пользователя; credentials не писать.

А — common logging/config/retention/redaction/admission contract+UI; Б — SQL boundary classification/event publication, отсутствие повторных outerlogs и shared Program/MainWindow wiring. Не дублировать механизм и не перезаписывать concurrent/local changes. Фабрики DS_* уА, executor SQL diagnostic publication уБ. Сначала typed handoff, затем exact integration; продолжать независимые части. В следующем отчёте explicitly acknowledge LOG-SQL-NOTIFY-01 и actual defaults/tests/остатки.

## Дополнение09.10.2026 17:23 МСК — DB-CONNECTIONS-LEGACY-01

Применить [обязательное требование пользователя](../database-connection-requirements.md): независимая строка каждой БД; DS_user/DS_doc/DS_person/DS_buh строго как legacy. Прежнее указание сохранять новый DOCVIEW_SQL_* env contract не разрешает подменять legacy имена. А реализует конфигурационный контракт и factories/preflight, Б применяет роли к consumers/shared composition. Не затирать concurrent/local changes; exact typed handoff и targeted routing tests. В следующем отчёте — acknowledgement, changed paths, compliance и remaining issues. Это дополнение к текущему заданию, не его перезапуск.

## Уточнение координации 09.10.2026 12:21 МСК — revision24

А продолжает это задание. Б теперь исправляет B01–B18 по [новому заданию](agent-b-b01-b18-remediation-2026-10-09.md) и [ownership24](development-ui-ownership.md). Прежнее разрешение А править любые shared files ограничено: новые direct edits existing Program.cs/MainWindow/*/StartupCommandLine.cs и other B43 paths не начинать; B19 extensions — собственные partials/adapters, существующие публичные contracts сохранить. Уже сделанные локальные shared edits НЕ удалять: сохранить checkpoint и docs/features/b19-b20/integration-handoff.md с exact files/members/contracts, coordinator объединит после review.

Глобальные MessageSettings/locale/settings implementation и B20 package/preflight/runtime config остаются А; соответствующий DEP-A19 принят. BGA-013 context projection и feature-specific B01–B18 UI не выполнять повторно. Принятый аудит Б содержит21 gap, включая4P1: B20 не объявлять complete поверх них; текущий package проверять scoped и указать target source. [Pinned report](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d/docs/audits/b01-b18-gap-audit-2026-10-09/report.md) относится к исходной базе, не к вашей текущей локальной реализации. А CSV только B19/B20, новые DIV148..199. Если уже выбран другой новый DIV-ID, сохранить факт и сообщить collision, чужие решения не переписывать. Не ждать Б для независимой реализации/упаковки.

# A-B19-B20-DOMAIN-01 — B19–B20 и подготовка запуска в реальном тестовом домене

**А ACTIVE**, ветка `codex/agent-a-b19-b20-domain-prep-2026-10-09`. Поручение пользователя 09.10.2026 10:46 МСК. MERGE-VAL-05 принят как SUCCESS_SCOPED; это разрешает следующий пакет, но не закрывает общую миграцию.

## Цель и границы

Реализовать доступные B19.01, подготовить и выполнить доступную часть B20.01, выдать воспроизводимый комплект и порядок первого запуска в реальном тестовом домене. Это implementation task, не только план/чеклист.

Основа: docs/migration-agent-plan.md §24–25, docs/legacy-business-analysis.md L19–L20, docs/migration-progress.csv, docs/legacy-divergences.md, docs/deployment-stand.md, ADR0010, docs/audits/post-b20-ui-performance-plan.md. Сопоставить с текущим кодом, а не историческими Planned/StandVerified словами.

Б параллельно только аудирует B01–B18 на исходной базе; его product source read-only. А владеет реализацией B19/packaging/preflight и нужными общими точками подключения. Не превращать этот пакет в независимую переделку B01–B18: обнаруженные недостающие бизнес-workflows/IPC/reprint и недоделанные feature UI вне B19 занести в handoff для координатора/Б. Исправлять необходимые settings/locale/command wiring места внутри existing views можно при сохранении их бизнес-семантики.

## Порядок выполнения

1. **Инвентаризация B19.** Создать docs/features/b19-b20/settings-inventory.md и command-ui-matrix.md. Для настройки указать legacy path/member, key/type/default, person/operator/machine/window scope, storage read/write, upgrade, malformed fallback, affected workflow и текущую реализацию/пробел. Включить RU/EN/ET и SQL-caption fallback, date/filter index mapping, columns/sort/group, image/page/window position, printer/output preferences, message confirmations/read options, links/fax filters. Доказать соответствие исходным серверным операциям; не изобретать новый storage.
2. **Реализация B19.** Закончить недостающее хранение/применение настроек, default/cancel/roundtrip/upgrade, языки и форматирование, уведомление собственных окон об изменениях, независимость окон и отмену только устаревших загрузок. Единые команды/capabilities для меню/toolbar/context menu/keyboard; отсутствующий B01–B18 use case не маскировать активной пустой кнопкой. ContextMode.None и no/single/multi-selection безопасны. Никакой бизнес-логики/SQL в WPF.
3. **Сквозной UI B19.** Сохранить узнаваемую композицию legacy и новый унифицированный визуал, InfoGrid, последовательности dialogs, фокус после close, keyboard-only, UIA names/IDs, длинные строки, busy/empty/error/progress, high contrast и доступные native DPI100/150/200. Web/help/clipboard/URI через existing interfaces/adapters с правильным lifetime/navigation. Не менять согласованный IE-POC/Chromium выбор без отдельного обоснования в существующем DIV. Не выдавать raster scaling за native DPI или source review за paired legacy run.
4. **B20 evidence matrix.** Создать docs/features/b19-b20/acceptance-matrix.md: source → contract → implementation → tests → exact runtime evidence по обязательным областям и всем открытым gates. Использовать принятые отчёты, не повторять успешные прогоны без изменения/риска. Результаты Б включать только по опубликованному exact SHA, при недоступности — зависимость pending. B20 не может стать Complete пока обязательные B01–B18/ordinary rights/SQL2008R2/external gates не закрыты или явно не изменён scope пользователем.
5. **Воспроизводимая поставка.** Доработать existing tools/Publish-DocViewStand.ps1 и необходимые packaging tests, docs/deployment-stand.md/ADR0010. Один private .NET runtime для main/imaging/browser, pinned source/runtime versions/provenance/hashes, native x64 dependencies/CEF locales, licenses/notices/SBOM, no secrets, безопасные defaults и перенос настроек. Собрать actual Release candidate в новом отдельном каталоге, manifest+SHA256 и ZIP рядом вне Git; зафиксировать размер, путь и точную команду восстановления. Старый пакет не перезаписывать. Не запускать schema checks из publish/preflight.
6. **Подготовка реального домена.** Реализовать безопасный read-only preflight в tools/deployment/ и параметризованный пример конфигурации без секретов; подготовить docs/deployment/test-domain-runbook.md и test-domain-inputs.md. Использовать существующий config/env contract, не придуманные switch names. Входы: тестовый DNS/domain/host/ОС, обычный оператор/Windows auth и SID mapping, реальные SQL instance/databases/version/provider/TLS, SMB/archive paths и права, web hosts/cookies/IE/Chromium prerequisites, UDP/IPC/порты, print/UDC/EWS/scanner/fax prerequisites, допустимые fixtures/отправители/получатели и владельцы отката. Неизвестные значения явно REQUIRED/UNVERIFIED, не подставлять production или админские credentials.
7. **Runbook первого запуска.** Пошагово: проверка комплекта/конфига → preflight без записей → запуск без SDK под обычным пользователем → read-only navigation/PDF/TIFF/web smoke → отдельные последующие native write/integration проверки на выделенных fixtures → диагностика и rollback. Любой probe с server side effect (например replication/read marker) не называть read-only и не выполнять как автоматический preflight. Preflight не меняет ACL/firewall/accounts/drivers/DB, не отправляет сообщения и не открывает секреты. Недостающие доступы собрать одним конкретным списком для пользователя в конце, не останавливать доступную реализацию.
8. **B20 проверки.** Протестировать actual published main/helpers/private runtime и owner shutdown, независимый cwd, paths с пробелами/non-ASCII, missing config/dependency/SQL/SMB errors, upgrade/rollback своих бинарных каталогов и сохранность settings/documents. Clean-machine/ordinary operator/SQL2008R2/coexistence проверять только в реально доступном разрешённом окружении; отсутствие обозначать gate. B20 локальные bounded performance/reliability прогоны делать по конкретному риску, заранее заданным длительности/лимитам и corpus, с parent+worker time/memory/handles/temp; без бесконечного soak/full-suite sweep. После B20 остаётся отдельный обязательный полный UI/performance audit — этот пакет не закрывает его автоматически.
9. **Приёмка и документация.** После логики/визуала meaningful targeted tests+actual GUI, build/format по affected files. Обновить только B19.01/B20.01 строки migration-progress.csv и относящиеся feature/docs. Все изменения поведения заранее в едином legacy-divergences.md с источником/решением/последствиями/проверкой; делегированное решение не называть новым одобрением пользователя. Остальные строки не повышать по аналогии.

## Результаты и критерий handoff

- Реализация B19, готовые publish/preflight инструменты, actual проверенный комплект при доступной среде.
- Полная B19 settings/commands матрица; B20 evidence/gates; runbook+required domain inputs с конкретными командами и rollback.
- docs/audits/agent-a-b19-b20-domain-2026-10-09.md и .json: task SHA, финальный product commit/tree, diff scope, exact commands/results/первые ошибки, package fingerprints, проверено локально/на реальном native/симулировано/не проверено, список оставшихся gates и next action.
- Нельзя закончить одним планом, если реализация/сборка доступны. Нельзя объявить реальный домен запущенным или B20 завершённым без evidence.
- Push только `HEAD:refs/heads/codex/agent-a-b19-b20-domain-prep-2026-10-09`; финальный SHA и пути handoff передать координатору.

## Общие правила этого пакета

Общая исходная база — integration `b27bde2863f30f850e3ac9930f627838bae7d699`; проверенный product source `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`, tree `1a48d800df570f753b654fa7ac051e96fd6b88b5`. Новый coordinator task commit добавляет только документы и принятый отчёт MERGE-VAL-05. Зафиксировать SHA своего task commit после checkout. Не брать moving HEAD чужого агента и не включать его изменения в свой отчёт о базе.

Сохранить local/untracked/user files, особенно пользовательский DocumentEditingHostService.cs. Получить новую ветку в отдельном собственном worktree, не reset/clean/stash чужую работу. Старые ветки остаются в истории; новый код/отчёты push только в назначенную новую ветку, без force, tags/submodules/integration/main не менять.

Windows GUI/SQL проверки — собственные invocation, уникальный mutex, PID+starttime+SessionId/descendants, finite supervisor, deadline и actual exit/owned cleanup. Общего lock/очереди/ожидания STAND_RELEASED нет даже внутри одного сеанса. Параллельная работа не даёт права трогать чужие процессы/данные. Тестовые записи только в своих разрешённых fixtures; SQL writes чужих сценариев не учитывать как собственные.

Cache default OFF; schema/column checks OFF во всех build/publish/test hooks. Не менять DB schema/procedures/triggers/grants/server options и server-visible legacy read/write patterns, не присваивать server-owned поля. Установленные master/WSC/Kesco_XP не переустанавливать. SQL2022/admin не выдавать за SQL2008R2/обычного оператора. Native production пути не подменять simulator; demo/test ports явно отмечать.

USER_DEFERRED для реальных EWS/SMTP, оборудования/печати/UDC/fax и продуктивных web endpoints сохраняется: текущий запрос разрешает подготовку реального тестового домена, не фактическую отправку или развёртывание в неизвестный домен. Не выводить credentials/connection strings/документы/сырые exception messages. В Git — код, безопасные конфиги, отчёты и хеши; ZIP/raw screenshots/TRX/private logs вне Git.

Прочитать актуальные AGENTS.md, ownership revision23 и документы по своему сценарию. Последнее назначение выше исторических ACTIVE/WAIT/запретов начала B19. Выполнять весь доступный пакет без остановок после каждого подпункта; blocker одного внешнего контракта не останавливает независимые работы. Первые ошибки сохранять, проверять только затронутое и необходимое для заявленной приёмки. После финального handoff ждать review.
