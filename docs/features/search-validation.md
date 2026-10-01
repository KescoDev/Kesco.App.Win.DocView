# B08 — результаты проверки на стенде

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
