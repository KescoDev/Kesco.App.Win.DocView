# B09 — проверочная фаза

Current DIV-031 source restoration05.10.2026:
[original metadata RPC assignment](catalog-read-pattern-restoration.md). Original
VarChar path/noSize/noCodesOnly, TOP1001, tree order and server initialization
effects restored. Historical acceptance below does not prove this correction's
GUI/production parity. Current Windows foreground gate remains open.

Локальная проверка B09.01 завершена: StandVerified. Основа — B09.01 в [детализированном задании](../migration-agent-plan.md),
[контракты каталога](catalog.md) и [обязательная legacy-композиция](../legacy-ui-composition.md).

## Текущий GUI checkpoint — 02.10.2026

Актуальный ориентир пользователя — около 80% visual similarity; точный процент
не измерялся, matched screenshot pair не блокирует текущий этап. DIV-052:
главное окно запускается maximized, левая область имеет пропорцию 25/75 после
разделителя; ручной splitter сохранён. Проверены WindowPattern и реальные bounds
при maximized → normal → maximized, осмотрен main-work screenshot.

Test-DocViewCatalog.ps1: **11 checks PASS**, unexpected dialogs = 0, owned
приложение и открытый organization selector действительно закрылись.
Артефакты `%TEMP%/docview-catalog-ui-ad138f8fb1de47c7b407f7ef5c66d509`.
Дополнительно к прежним сценариям: lazy document-person submenu исключает
текущую организацию при нескольких лицах и сохраняет документ после перехода;
archive selector Cancel/Apply/reopen/All (ID0); folder grant cancel/explicit
confirm/repeat completion. Получатель выбирается локальным stand selector;
production Web.UserDialog явно отложен пользователем. GUI не измеряет changed
count: idempotence и право ТипПрав=8 покрывают отдельные service/SQL tests.

Исправлено UIA имя ComboBoxItem: объявляется видимый caption организации,
не представление внутренней записи Choice. Изначальные ошибки runner
(SelectionPattern API, попытка фокуса на DataGridRow, Grid без UIA peer)
исправлены; неудачные прогоны завершались FAIL с очисткой owned process.
Transient статус передачи заменяется фоновой сверкой при возвращении активности;
GUI теперь проверяет завершение принятого действия, не гонку за строкой статуса.
Release solution: 0 warnings/errors; plan checker согласован.
Последняя полная логическая регрессия: 1060 PASS/0 FAIL/0 SKIP (до этих View changes).

Итоговый audit lookup lifetime завершён. Проверка production corpus и прав,
SQL2008R2 runtime и deferred web selectors остаётся в rollout validation;
эти интеграции не выдаются за проверенные.
Старые strict-baseline ограничения ниже относятся к прежнему требованию;
для текущей приёмки применяются новые правила в AGENTS.md.

Добавлено 82 B09 test: CatalogDomainTests (codec/route/CSV/captions),
CatalogWorkflowTests (grouping/date/resolve/CAS/share/pins), CatalogLinkTreeTests
(field/type ordering, authorization, direct levels/paging), CatalogViewModelTests
(lazy restoration, refresh, selected pins, detached confirmation, latest queue,
unknown writes and drain), CatalogLookupTests (all 13 kinds, original/invalid
drafts, literal text, flags, separators and deadlines), CatalogSqlStandTests.
NotificationCoordinatorTests дополнен двумя regression cases: собственная загрузка
не отменяет сверку, а обычная навигация без уведомлений не запускает новую сверку.

SQL-проверки на localhost/SQL Server 2022: пять provider cases и дополнительный
procedure comparison **PASS, 0 SKIP**. Все данные fixture
откатываются, исходные triggers работают. Схема/логины/SQL-роли не менялись;
разрешение NULL organization задано существующей application role 11 внутри
rollback transaction. Проверены отсутствие implicit settings initialization,
preservation unrelated fields, CAS, authorized metadata/pages/resolve, все lookup
query sources, pinned edits, direct links and type-8 grants без Work mutations.
Состав root children и документы root/direct branches совпали с исходными
sp_TreeSubNodes/sp_DocsList(CodesOnly=1) для None/L/T/LT/TL × Sublevels false/true
на populated rollback fixture. Это сравнение не проверяет глубокие production
hierarchies, synonym captions, бухгалтерские markers и SQL2008R2 execution.
Проверка пустого справочника доказывает выполнение запроса, но не его production
corpus parity. SQL Server 2008 R2 runtime пока не проверен.

Подтверждённые дефекты и исправления:

- Session mapping: smallint date filters явно преобразуются в int перед Dapper
  constructor mapping; проверяется чтение отсутствующих и сохранённых настроек.
- Pin CAS: длина исходного varchar сравнивается с параметром, приведённым к
  тому же varchar; Unicode-параметр раньше давал ложный conflict для любого edit.
  Regression включает legacy whitespace/plus и сохранение недоступного ID.
- Notification feedback: transient busy не является новой активацией. Собственная
  сверка не приостанавливает себя; реальные события во время другой загрузки
  объединяются в одну последующую сверку без новых timers/parallel consumers.
- Неизменённые pinned roots сохраняют identity/раскрытие; текущие direction groups
  перепроверяются при refresh. Смена root/settings очищает старое выделение,
  чтобы binding старой группы не отменял GotoCatalog.
- Cancel/close preferences, organization и share picker обязательно публикует
  завершение lifetime в finally: кнопки владельца снова доступны без ожидания
  случайного следующего ModelChanged.
- Shared state JSON пишется с FileShare.ReadWrite/Delete; независимый supervisor
  не блокирует прогресс worker. Test-DocViewUiScenarioState проверяет 200 writes
  при удерживаемом открытом читателе.

`tools/Test-DocViewCatalog.ps1` использует исходный shared tree/DocGrid и Links
toolbar → popup → нижнюю «Показать в каталоге», затем type/person grouping и
document-date dialog. Overall deadline 240 s, step 35 s, каждое ожидание 25 s,
diagnostics имеют отдельный предел. Проверяется actual owner/child exit;
partial execution не считается PASS. Скриншоты и transient отчёты — только TEMP.
Первоначальные неудачные прогоны обнаружили перечисленные ошибки и конечным
образом завершились. Полный повторный сценарий **PASS**: шесть workflow/layout
checks, unexpected dialogs = 0, owner/child действительно закрылись. Проверены
непустые PNG checkpoints main work, source links, resolved catalog, grouping/date
dialogs. Артефакты: TEMP/docview-catalog-B09-20261002-run8, 32 s с учётом startup.
Общий regression после исправлений и procedure comparison: **986 PASS, 0 SKIP,
80 s**. Release build: 0 errors, 0 warnings. Plan checker подтвердил согласованность
21 area/21 detailed assignment/41 scenario; он не устанавливает behavioral parity.

Открыты: form-specific layout всех lookup windows, GUI выбора организации/
person submenu/share, cancelled late provider UI reads, глубокие catalog/procedure
production cases и matched legacy runtime screenshots.
Текущие скриншоты новой WPF composition пригодны для осмотра; это не baseline
legacy и не полная visual acceptance. Отдельный linked-content window — B10,
пользовательское хранение display preferences — B02.02.

## Дополнение: source-specific типы, 2026-10-02

После checkpoint 43c6404 реализованы [два исходных окна типов](catalog-lookup-layouts.md)
и ITypeLookupReader: отдельные directory/direct child/unnamed-parent synonym
reads, indexed locate, bounded selected-name resolution, any-child EXISTS для
исходного default C. Reader не использует архивные organization/date filters.
19 дополнительных tests в DocumentTypeLookupTests/DocumentTypeLookupSqlStandTests
прошли; два SQL cases работают с оригинальными триггерами внутри rollback и
сравнивают source DocTypeDALC predicate. Full suite **1005 PASS, 0 SKIP, 52 s**.
Release build после итоговой ru caption правки: **0 warnings/errors, 4.12 s**.
Это не SQL2008R2 runtime validation и не проверка production type corpus.

`Test-DocViewTypeLookup.ps1`: **PASS**, 5 workflow/layout checks,
0 unexpected dialogs, actual owner/search/hidden parent/picker exit.
TEMP/docview-type-lookup-B09-20261002-run7; около 33 s, из них около 18 s startup.
Просмотрены непустые source-type-picker, source-selected-type-list и
source-type-synonyms checkpoints. Проверены explicit S choice, отдельные C/plain
строки одного ID, точное удаление plain, child/default C и detached cancel/OK.
Окна следуют source filter/three-sections/list/footer и ru labels; фиксированный
picker и sizable editor скрывают исходно отсутствующие Minimize/Maximize.
Mandatory matched legacy runtime baseline **не подтверждён**; текущая B08
оболочка редактора также имеет отдельный незакрытый visual gap.

Отладка runner: owned WPF окна ищутся внутри owner tree, а не только среди
desktop siblings; scenario выбирает фактическую группу «Связи и типы».
ListBoxItem Automation.Name явно привязан к видимому caption (иначе WPF выдавал
имя CLR-типа). Первый actual UI failure на этом месте получил GUI regression.
Rapid double-click ждёт owned selection task и повторно проверяет identity.
Во время единственного параллельного full-suite/GUI run startup превысил 25 s:
сценарий завершился FAIL и убрал только owned process. Изолированный повтор
прошёл с прежними finite deadlines; лимиты не увеличены. Для проверок UI timing
не запускать CPU/imaging suite одновременно с GUI.

DIV-038 покрыт ID1/11/21 и независимыми C/plain вариантами. DIV-039 сохраняет
выраженное S/C намерение до выполнения; это отдельно записанное бизнес-различие,
не утверждение совпадения legacy-expanded строк. Прочие формы/HTML employee
picker, native input, source screenshot baseline остаются открыты в B09.

## Итоговая локальная проверка B09 — 02.10.2026

Полная SQL-enabled regression: **1064 PASS, 0 FAIL, 0 SKIP**, 2 min 29 s.
Release solution: 0 warnings/errors. Проверки SourceLookupLifetime,
CatalogLookup и SourceSearchDirectory: **33 PASS**. При закрытии общего списка
и списка лиц все активные read slots сначала получают отмену, затем владелец
дожидается их завершения. Некооперативный провайдер не задерживает отмену второго
слота и не публикует ответ в закрытое окно; исходный draft остаётся неизменным.

CatalogSqlStandTests дополнили сравнение с исходными sp_TreeSubNodes/sp_DocsList:
вложенный тип и безымянная группа, Type/PersonType/TypePerson × IncludeSublevels
false/true, обход всех видимых уровней и всех страниц документов. Оба SQL cases
PASS. DML откатывается; исходные триггеры работают, схема не меняется.

Повторные supervised GUI: TypeLookup **5 PASS**, SourceEditors **15 PASS**;
unexpected dialogs = 0, owned windows/processes закрылись. Артефакты только TEMP:
`docview-type-lookup-ui-b95b2eb2fa4343a3aa4d89b11ddc648c` и
`docview-source-editors-e2b55fd8614d4555a7510bfec0f0244d`.
Вместе с Catalog 11 checks закрыты локальные B09 acceptance criteria при текущем
приближённом visual target. Старые перечни открытого local GUI выше — история,
а не текущие блокеры. Измеренного процента визуального сходства нет.

Дальше B02.02: display profiles, сортировка и согласованное состояние списка.
Отдельный полный просмотрщик — B10. Не проверены production corpus/permissions,
SQL Server 2008 R2 execution и отложенные Web.UserDialog/PersonDialog; точный
matched baseline и polish относятся к B19.

Current correction:57 focused regressions PASS/0SKIP29s, including actual TOP1001 on1050 additional synthetic rows, no-result/optional column, source descriptors, capacity/lost response/current-context changes and portable limit/quarantine. Original triggers stay enabled; SQL effects external rollback only. One initial failure was a fixture raw SQLException on stale preflight; typed scalar guard now yields closed CatalogAccessException, and rerun passed. GUI remains pending from known Windows foreground refusal.

Expanded verification:61 tests PASS/0SKIP13s, including native autocommit DataAccess parser/completion and unchanged pre-existing settings. Initial expanded run failed two fixture assumptions: a scalar parser shape instead of production row class, and absence of settings after restored startup. Source-shaped native row projections and rollback-only explicit absent-settings fixture fixed them; production behavior did not change for either adjustment. Release0warnings/errors5.29s and focused format/verify passed; final recheck follows these test corrections.

DIV-032 current correction: original sp_DocFullPath restored, including source SavedAt matching, raw partial-person/noncatalog hints and server-owned date-filter reset. Independent finite receipt and portable MVVM preserve verified effects after late cancellation; unknown outcomes require refresh, never retry or fake rollback. [Assignment](catalog-resolve-pattern-restoration.md).87 selected tests PASS/0SKIP16s, including actual original SQL, rollback-only effects, lost response/receipt failure/concurrent settings, source outputs and TL person hints. Current GUI foreground gate and production/SQL2008R2 acceptance remain pending.