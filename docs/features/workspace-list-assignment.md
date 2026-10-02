# B02.02 — список документов и переносимые display profiles

Статус: локальная логика B02.02 реализована и проверена на стенде 02.10.2026.
Production/SQL2008R2 parity и ещё не подключённые source contexts остаются ниже.
Это дополнение к [обязательному заданию B02](../migration-agent-plan.md#7-b02--workspace-infogrid-фильтры-и-выделение).
Цикл: вся логика → автоматические тесты и supervised GUI → отладка → локальный
коммит → B05.03/.04. Снимки, credentials и временные отчёты не коммитить.

## Проверенные исходные цепочки

- `Kesco.Lib.Win.Document/Grid/SelectDataGrid.cs:MakeSortOrder`,
  `SelectDataGrid_ColumnHeaderMouseClick`: максимум пять видимых сортируемых
  колонок. Новая колонка становится первой, DESC; первая меняет направление;
  вторичная переносится на первое место с прежним направлением. Старое пятое
  поле вытесняется. Нет обязательного Shift. DataView сортирует всю таблицу.
- `Kesco.App.Win.DocView/Grids/Styles/Style.cs` создаёт options folder по имени
  класса style. `ColParams.cs` хранит видимость/ширину/порядок колонок и строку
  `Сортировка`. `Style.SaveSortOrder` вызывается после header action.
  Настройка списка относится к стилю, а не отдельному документу.
- `Forms/MainFormDialog.cs` читает `General.ShowInMainWindow` и
  `Layout.InfoGridVisible`, размеры дерева/InfoGrid/левой области; записывает их
  при сохранении layout. InfoGrid размещается под деревом, слева от документа
  либо под документом. На стенде сообщения и их visibility уже реализованы B06.
- Новые цепочки: MainWindow → ArchiveWorkspaceController → ArchiveViewModel /
  CatalogController / SearchResultsController → соответствующий Application
  browser → SQL или simulator. Каждый документ/preview/message читает свой
  DocumentReadContext. Catalog organization/date/grouping уже принадлежат B09
  и сохраняются существующим CAS; их нельзя дублировать в local display profile.

## Контракты и назначение слоёв

1. Domain: неизменяемая сортировка из enum-полей, максимум пять уникальных
   условий, проверенные направления; PageRequest переносит её вместе с offset
   и bounded size. Отсутствие условий сохраняет текущий source default order.
   SQL-провайдер сортирует полный разрешённый набор до ROW_NUMBER/page,
   использует allowlist и ID tie-breaker. Simulator применяет такое же правило
   до Skip/Take; сравнение строк simulator не доказывает production collation.
2. Presentation.Core: lifecycle и сортировка активного источника; отдельные
   профили Work/Found/saved query/Catalog/Document. Смена order инвалидирует
   card/media и старые чтения, начинает offset 0. Расширение дерева не получает
   document sort. Перестановка колонок не становится SQL fragment.
3. Application: переносимый контракт display preferences, без WPF/registry.
   Infrastructure: bounded JSON в каталоге текущего OS-пользователя,
   асинхронное чтение, атомарная замена файла, ограничение размера; никаких SQL
   изменений. Controller сериализует сохранение асинхронной очередью,
   коалесцирует промежуточные layout events и наблюдает ошибки. Закрытие
   дожидается owned task. Нет timer/debounce и необработанного fire-and-forget.
4. WPF: sortable headers, direction/priority glyphs; окно настройки колонок с
   visibility/order/width и reset. Меню расположения сообщений и splitter
   сохраняют переносимое состояние. По умолчанию maximized, left 25%; сохранённое
   ручное изменение применяется только как явная пользовательская настройка.
   Demo без явного fixture path использует непостоянные настройки, чтобы GUI
   сценарии не зависели от предыдущих запусков.
5. Selection: стабильные source row IDs; смена folder/context/filter/order
   очищает прежнее поколение. При paging сохраняются явные множественные выборы
   текущего контекста, команды захватывают их до enqueue и повторно проверяют
   права в существующих use cases. Одиночная card загружается только для
   текущей видимой строки. Нет обхода authorization через скрытый ID.
   Refresh/удаление сохраняет только всё ещё разрешённые/current identities.

## Порядок работы и проверочная фаза

Сначала перенести ordering во все Work/Found/Catalog/Document-node provider
paths и MVC. Затем profiles/columns/InfoGrid persistence и selection. После
завершения логики: header cycle, пять полей, null/duplicate/reverse completion,
границы page и changed context; SQL с rollback подтверждает глобальный order
и отсутствие изменения состава разрешённых строк. Profile tests: corrupt/
oversized JSON, cancellation, atomic replacement, concurrent save/drain,
оператор/источник isolation. Selection tests: страницы A/B/A, removal/revocation,
смешанные поколения и команды с detached capture.

Supervised GUI проверяет header DESC/ASC и переход страниц, columns cancel/apply/
reset, все три InfoGrid placements, visibility, profile reopen, keyboard selection,
context switch и настоящий выход окна. Измерить first page и realized containers,
не материализовать весь архив. Все действия/ожидания имеют конечные deadlines.

Fax/File/Mails и отдельное document window пока ещё не реализованы: переносимые
контракты используют будущие контроллеры в B10/B15/B16/B18. Dirty guard — B12/B13,
а не фиктивная проверка отсутствующего editor. Эти зависимости явно остаются в
плане; локальный B02 не утверждает их production validation. Участки B09
organization/date/grouping повторно не переписывать, проверять их совместную
инвалидацию сортированного списка.

## Решения и ограничения

DIV-053 описывает server-side ordering и стабильные ties вместо полной клиентской
DataView. DIV-054 описывает local JSON display profiles вместо legacy registry.
Оба решения принимает Codex по делегированному пользователем правилу для DIV.
SQL Server 2008 R2 runtime и production collation требуют отдельной проверки;
использование ROW_NUMBER само по себе их не подтверждает.

DIV-055 задаёт bounded cross-page selection (1000 Work batch / 100 compose),
refresh/write оставляет только видимый разрешённый intersection. Work refresh
сохраняет страницу, clamping использует direct-folder counters; после удаления
единственной выбранной строки берётся ближайшая оставшаяся видимая строка.
Placeholder navigation не очищает выбор. Источник списка у замещаемого использует
Work style независимо от owner-only создания папок; Shared style остаётся отдельным.
Display initialization и final saves имеют наблюдаемое завершение при закрытии.
Для GUI reopen: `--demo --demo-display-profile <TEMP-path>` изолирует JSON от
настроек оператора. Неиспользуемый старый FoundSearchWindow prototype не получает
новые headers; основной список идёт через SearchResultsController/reader.

## Проверка стенда 02.10.2026

WorkspaceDisplayTests/WorkspaceListTests проверяют header cycle, immutability,
границы профилей, detached cancel/apply/reset, JSON corruption/oversize, отмену
atomic replacement, раздельные файлы, единственное initialization/drain, bounded
coalescing queue, cross-page capture/clear/reconciliation, source/order invalidation,
foreign row instances, end-work neighbour/page clamping и стили Catalog/Document.
WorkspaceSortingSqlStandTests проверяют все допустимые aliases, full-set sort до
малых страниц, NULL dates/stable ties и неизменность authorized membership Work,
Catalog, Found. Fixture writes откатываются; схема, triggers и production не меняются.

Первый целевой прогон — 28 PASS с ArchiveInteractionTests и SQL. Полный regression
— **1083 PASS / 0 FAIL / 0 SKIP, 2m19s**. После полного прогона уточнены порядок
сохранения sort intent и восстановление defaults при локальном read deadline;
добавлены две regression проверки. Обновлённый portable B02 набор — **19 PASS**.
Таким образом, полная suite запускалась до последних двух правок; эти правки
проверены целевым набором, повторный полный прогон не заявляется.

Test-DocViewWorkspaceDisplay — **14 PASS**, unexpected dialogs = 0, actual exit
обоих запусков, keyboard Ctrl+Home/Down с проверенным foreground. Проверены ASC/
DESC headers, cross-page selection, all-page clear, columns cancel/apply/reset,
все три InfoGrid placements, visibility и fixture profile reopen. Checkpoints
осмотрены; TEMP/docview-display-ui-11a99836a5ca4a3eaad5623b3e487e1f.
First-page readiness с накладными расходами UIA — 2481/2033 ms, видимые UIA rows
33/36 при provider page 100. Это не SQL latency/memory benchmark и не измерение
всех созданных визуальных контейнеров. Виртуализация включена в WPF; большой архив,
high-DPI и matched legacy runtime сравнение требуют отдельной B19 проверки.

В отладочных GUI прогонах выявлены два разных наблюдения: открытое WPF-меню
экспонирует один UIA element через owner/popup paths (сравниваем runtime identity,
разные видимые элементы по-прежнему запрещены), а Collapsed pane может отсутствовать
в UIA tree. Сценарий учитывает оба состояния. Keyboard initialization требует
реального current cell, не только UIA SelectionItem. Неуспешные прогоны завершились
bounded failure/cleanup; они не засчитываются как PASS. Это изменения сценария,
не новые business DIV. Последние две Core правки не меняют проверенную компоновку.
