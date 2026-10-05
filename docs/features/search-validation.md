# B08 — результаты проверки на стенде

## Восстановление saved-query SQL patterns — 05.10.2026

По [source-based заданию](saved-query-pattern-restoration.md) восстановлены
original Save/Rename column sets и отдельные mutation boundaries/порядок.
Full Release build0 warnings/errors,7.97s, focused format/verify PASS;
65 focused saved-query/source-read/content/Persistence/message/catalog/rule/
architecture tests PASS/0 SKIP,46s. SQL changes только synthetic rollback fixtures.
Новые регрессии подтверждают failure между командами, lost deletion response,
cancel после confirmed delete, one-column rename и сохранение partial source
в MVVM с запретом новой записи до explicit refresh. Ambient autocommit rejection
проверен до создания connection, без network/SQL effects.

Existing supervised saved-query tree simulator GUI PASS: edit/cancel/save,
rename conflict No/Yes, original source ID/XML, delete No/Yes, owner-close при
незавершённом rename. Последнее действие68.5s; actual exit0 в пределах10s,
unexpected dialogs0. Screenshots/report только TEMP. Это simulator visual/state
flow, не native SQL lost-response GUI или измерение визуального процента.
Production SQL2008R2/permissions/parity не проверялись этим срезом. Older B08
acceptance ниже историческая; сама по себе не доказывает нынешние SQL patterns.

## Текущий source-shaped workflow — 02.10.2026

Актуальный visual target по решению пользователя 02.10.2026 — примерно 80%
сходства, без строгого matched-baseline требования. Source geometry и просмотренные
checkpoints подтверждают узнаваемую композицию поиска/редакторов; точный процент
не измерялся. Отсутствие runtime-пары legacy больше не блокирует этот этап.

Main использует SourceSearchWindow, source condition editors и общий Found grid.
Проверено после wiring и отладки:

- Release solution: 0 ошибок/предупреждений, без DB guards.
- Полный SQL-enabled набор: **1060 PASS, 0 FAIL, 0 SKIP**, 1 мин 19 с.
  Новые 48 случаев: SourceSearchLocalWorkflowTests, SourceSearchEditorDraftTests,
  SourceSearchDirectoryTests и SourceSearchSqlStandTests. SQL DML выполнялся
  в откатываемых fixtures; accounting simulator читался отдельно без DDL.
- Дополнительно SourceLookupSqlStandTests: **4 PASS** — binary exact names,
  literal LIKE, storage lazy route/pages, historical employee states и recent
  persons through original views/triggers. Последняя проверка обнаружила пустую
  `КличкаRL` в начальном synthetic seed. Исправлен seed и заполнены только пустые
  копии помеченных synthetic persons штатными функциями БД; повтор и полный
  набор прошли. См. [данные стенда](../test-stand-data.md).
- Test-DocViewSourceSearch: **8 checks PASS** — три режима Found, zero/No,
  SaveAs с выбором узла, nested unrestricted confirmation, одиночный read-only
  выбор и закрытие владельца с открытым child. Артефакты:
  `%TEMP%/docview-source-search-6516153c0296463e95883ae075c52f37`.
- Test-DocViewSourceEditors: **15 checks PASS** — literal/title position, free
  input, missing number, Today, numeric bounds, description Add/AND, format and
  transport flags, financial/accounting selection restoration, printed-form
  child, storage/descendants, employee mode/two lists и recent-person choice.
  Проверено повторное открытие условий. Артефакты:
  `%TEMP%/docview-source-editors-ed0aeaba84934f91a0edf90fdc72be0d`.
- Test-DocViewTypeLookup: **5 checks PASS** через новый source entry и summary;
  артефакты `%TEMP%/docview-type-lookup-ui-2159101d0ca44d1d86ed176ea7b47b7a`.
- Test-DocViewSavedQueryTree: **7 checks PASS** — edit/cancel/save, rename,
  отказ от перезаписи, изменение имени сбрасывает подтверждение, подтверждённая
  перезапись, delete/No/Yes и закрытие владельца с открытым rename. Контекстное
  меню открывается Shift+F10 на выбранном узле. Native-input self-test прошёл.
  Артефакты `%TEMP%/docview-saved-tree-f269d7b2dc4d4550ae26c9db3e8fc7e9`;
  снимки редактора и конфликта просмотрены, matched legacy baseline пока нет.

Исправлено обнаруженное GUI-проверками: TogglePattern менял флажок без обработки
старого Click handler; synchronous busy state прерывал завершающий UIA выбор
категории. Редакторы теперь реагируют на Checked/Unchecked, а выбор вкладки
заканчивает UIA callback перед постановкой изменения категории в очередь.
Ошибочный GUI запуск завершился с FAIL по конечному ожиданию, очистив owned
process; открытая форма не была засчитана как PASS. Новый снимок chooser,
employee editor и printed-form chooser просмотрен, чёрных областей нет.

Первый общий прогон: 1051 PASS/1 FAIL; прежний CatalogSqlStandTests ожидал чтение
бухгалтерий без отдельного подключения. Тест исправлен под уже реализованный
контракт, добавлена проверка отдельного маркированного accounting simulator.
Повтор: 1053 PASS; после четырёх новых lookup-тестов — 1057 PASS.
Это не изменение production-схемы.

Test-DocViewFoundSearch/Test-DocViewSearchEditor теперь совместимые entry scripts
к новым supervised сценариям. Старые raw-XML/tab сценарии относятся к удалённому
из Main прототипу, доступны в Git history и не выдаются за актуальное GUI-покрытие.
Их predicate/repair/CAS coverage сохраняется в unit/SQL tests.

SourceLookupLifetimeTests дополнительно проверяет поздние ответы при закрытии
storage picker и смене ввода сотрудника, а также одновременную отмену обеих
загрузок printed-form picker. Последний тест воспроизвёл последовательную отмену;
исправлено: оба slot закрываются до ожидания любого из них. 12 targeted tests
прошли. Release solution: 0 warnings/errors. Повтор source-editor GUI — 15 PASS,
`%TEMP%/docview-source-editors-d942449db2804625ae9a6247781b8a4f`.

**Отдельная дальнейшая проверка:** matched legacy screenshots при одинаковых
DPI/данных/состоянии — B19; дополнительный GUI revocation во время linked preview —
B09/B10 (его source/target authorization уже проверены unit/SQL). Внешние web selectors
отложены пользователем; отдельное content window и полная DocControl поверхность —
B10. Точное визуальное совпадение не является текущим блокером. Успех demo/SQL2022 не
доказывает production rights, реальную бухгалтерию или SQL Server 2008 R2 runtime.

B08.01/.02 переведены в StandVerified; продолжение — B09.01. Итоговая регрессия
после исправления shutdown: 1060 PASS, 0 FAIL, 0 SKIP, 1 мин 19 с.
Это завершение локальной проверки этапа, не production acceptance.

## Историческая проверка прежнего search entry — 01.10.2026

01.10.2026, локальная ветка `codex/docview-rewrite`, legacy pin `cda8bc4`.
Логика B08.01/B08.02 завершена и проверена на синтетическом стенде.
Это не production parity и не подтверждение SQL Server 2008 R2 runtime.

**Уточнение текущей приёмки:** после этих функциональных прогонов пользователь
установил обязательную legacy-визуальную компоновку уже сейчас. Приведённые PASS
не подтверждают этот новый критерий: сопоставление Search/Query/Found форм и
повторный GUI прогон в их композиции остаются обязательными. См.
[legacy-ui-composition.md](../legacy-ui-composition.md). Логика и результаты
автоматических тестов не обесцениваются; визуальная приёмка отдельно открыта.

## Проверено

- Release всей solution: 0 ошибок, 0 предупреждений; никаких DB guards в сборке.
- `DOCVIEW_TEST_SQL=1 dotnet test ... -c Release --no-build --no-restore`:
  **902 пройдено, 0 ошибок, 0 пропусков**, исполнение 1 минута 28 секунд.
- [Матрица 90 пользовательских критериев](search-criterion-matrix.md): редактор →
  XML-анализ → типизированный контракт → SQL compiler. Каждый sample прошёл
  автоматическую проверку; SQL smoke не заменяет отдельные semantic tests.
- `ExtendedSignatureSearchTests`: независимые ожидания типов/авторов/замещаемых,
  same-signature conjunction, дат, отрицаний и исторического NULL image ID.
  `ExtendedSignatureSqlStandTests`: допустимые записи с исходными триггерами,
  реальными image IDs, текущим фактическим автором и активным замещением.
- `ExtendedPersonSearchTests`, `ExtendedWorkflowSearchTests`: same-person,
  same-message, same-image, financial roles/type/date, циклы связей и исчезнувшие
  типы. `ExtendedWorkflowSqlStandTests`: положительные/отрицательные SQL-результаты
  участников/буквального текста/прочтения сообщений, metadata отдельных изображений,
  контрагентов, суммы формы, прямых/транзитивных циклических связей.
- `SavedQueryTests` и `SavedQuerySqlStandTests`: lifecycle/CAS/atomic overwrite,
  owner isolation, кодировка, имена/страницы, отмена, потерянный ответ commit,
  failed follow-up read и запрет повторной записи до явной сверки.
- `SearchCriteriaEditorTests`: original XML, unknown/fixed metadata, ограничение
  размера, DTD rejection, старый/новый режим номера, stale editor/review,
  явное подтверждение широкого отрицательного поиска.

SQL fixtures работают внутри откатываемой транзакции. Триггеры не отключаются,
схема/роли SQL/учётные данные не меняются. В fixture сообщений исторический
отправитель создаётся разрешённым UPDATE после INSERT, который всегда фиксирует
текущего оператора. Синтетические metadata-only изображения не выдаются за файлы.

## GUI в симуляторе

`tools/Test-DocViewSearchEditor.ps1` прошёл полностью: lazy editor → номер/contains
→ исходный текст → поиск → fixed restriction/clear → save-as → конфликт/cancel →
name edit invalidates confirmation → confirmed overwrite → load without implicit
search → remove only Found → captured document-work child → explicit query delete
→ shutdown. Неожиданных диалогов нет. Screenshot checkpoints:
`criterion-editor.png`, `saved-query-lifecycle.png`; визуально проверен первый.
Артефакты: `%TEMP%/docview-search-editor-ui-e166691952a0462bac25f8741d3394a7`.

`tools/Test-DocViewFoundSearch.ps1` прошёл полностью: три режима, paging, XML
repair/review/skip/invalidation, literal text, content integrity, completion,
types/forms/images/storage и reopen. Неожиданных диалогов нет.
Артефакты: `%TEMP%/docview-found-ui-92b8d0d75a294c44ac5c60a18932689c`.
Скриншоты и transient logs не включены в Git.

Исправлены обнаруженные дефекты: synchronous busy state мешал завершить выбор
вкладки UI Automation; выбор combo text вместо selectable parent ломал сценарий;
SQL темы контрагентов неверно квалифицировал поле `Сотрудник` — оно принадлежит
`Лица_ТипыЛиц`, как в исходном join, а не `ТипыЛиц`. Последний случай покрыт SQL
регрессией без изменения бизнес-семантики.

## Ограничения

В импорте нет `Инвентаризация.dbo.vwРуководители/vwПодчинённые`.
Соответствующие два критерия выдаются как недоступная зависимость **до** изменения
Found; прежний результат сохраняется. Представления не синтезированы.
Production hierarchy/CLR/UDP sender не проверены. SQL stamp rights и повреждённые
NULL DSP rows не создавались обходом triggers: расширенная truth table проверена
в симуляторе, SQL valid marks — отдельно. Финансовые/кураторские полные наборы
проверены симулятором и SQL smoke; production corpus не получен.
Полноценные pickers — B09, содержимое найденного — B10. Legacy composition —
mandatory текущая приёмка; B19 обеспечивает общую settings/language/UI регрессию,
не откладывает правильную компоновку этих форм.

## Повторный функциональный прогон и контроль зависания

После сообщения пользователя об остановке на dropdown редакторный сценарий
повторён до фактического завершения приложения: **7 checks PASS**, неожиданных
диалогов нет. Артефакты:
`%TEMP%/docview-search-editor-ui-7c5eaa19566948179d676b0657e5ad2b`.
`result.json`, `shutdown.json`, `state.json`, `steps.json` сохраняются вне Git.

Сценарий теперь контролируется отдельным worker supervisor: общий deadline
240 s, deadline шага 65 s, инструментальные действия до 20 s, diagnostics до
3 s каждый. Выбор dropdown подтверждает selected state и закрытие popup.
Заголовки вкладок не отключаются во время завершающей UIA focus операции;
изменяющие команды/поля остаются guarded. MainWindow ожидает фактическое Closed
дочернего search window. Scoped WM_CLOSE заменил безрезультатное подтверждение
WindowPattern.Close; подтверждение dispatch не считается завершением окна.

Негативные прогоны supervisor для намеренно открытого dropdown подтверждали
overall/step timeout и отсутствие оставшихся owned процессов. Полный tool self-test
с keyboard/mouse не прошёл из-за недоступного foreground: `query session`
показал RDP-сеанс `Disc`. Снимки с чёрным содержимым **не приняты** как visual
checkpoints; functional PASS не означает visual parity. Эти проверки повторить
в подключённом незаблокированном сеансе вместе с исправлением legacy композиции.

Повторная SQL-enabled regression всей существующей suite после исправлений:
**902 PASS, 0 FAIL, 0 SKIP**, 50 s. В предшествующем параллельном прогоне
`ProcessRendererTests.CancellationKillsAnActiveChildAndNextCallRestartsIt`
не дождался startup marker за 8 s; отдельный повтор прошёл за 285 ms, затем
полная suite прошла. Его timeout не увеличивался и production decoder не менялся;
задержка startup под нагрузкой остаётся наблюдением стенда, не доказанным дефектом.
Новая B09 lookup логика ещё ожидает тестовой фазы целого этапа.

Следующий полный прогон снова воспроизвёл startup-marker timeout: 901/902 PASS,
изолированный запуск — PASS 301 ms. Существующие ProcessRendererTests помещены
в DecoderProcessCollection с DisableParallelization; deadlines не увеличены,
production decoder не менялся. Повтор полного SQL-enabled набора: 902/902 PASS,
0 SKIP, 55 s. Это предотвращает наложение process fixtures на другие тесты,
но не доказывает причину задержки Windows startup и не покрывает новую B09 логику.
