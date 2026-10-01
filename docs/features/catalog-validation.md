# B09 — проверочная фаза

Этап остаётся InProgress. Основа — B09.01 в [детализированном задании](../migration-agent-plan.md),
[контракты каталога](catalog.md) и [обязательная legacy-композиция](../legacy-ui-composition.md).

Добавлено 82 B09 test: CatalogDomainTests (codec/route/CSV/captions),
CatalogWorkflowTests (grouping/date/resolve/CAS/share/pins), CatalogLinkTreeTests
(field/type ordering, authorization, direct levels/paging), CatalogControllerTests
(lazy restoration, refresh, selected pins, detached confirmation, latest queue,
unknown writes and drain), CatalogLookupTests (all 13 kinds, original/invalid
drafts, literal text, flags, separators and deadlines), CatalogSqlStandTests.
NotificationControllerTests дополнен двумя regression cases: собственная загрузка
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
