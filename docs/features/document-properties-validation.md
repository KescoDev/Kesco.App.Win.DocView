# B11.01 — проверка реквизитов, подписей, связей и веб-форм

## Текущая корректировка server-visible patterns05.10.2026

DIV-074: [исходный Similar RPC](document-similar-pattern-restoration.md) восстановлен
для existing B11; B13 creation использует общий mapper с source exclusion0.41
focused tests PASS/0SKIP5s с actual procedure и rollback-only fixtures: wire types,
omissions, NULL/midnight, all modes, hidden/current exclusion, Found unchanged,
explicit capacity and portable draft retention. Current GUI remains pending из-за
Windows foreground refusal; no new visual/production parity claim.

Подписи/штампы и финансовое снятие исправлены также по
[original command assignment](document-signature-pattern-restoration.md): source
optional columns/GETUTCDATE/@@IDENTITY, separate financial and signature DELETE,
read-only preflight/independent receipts/partial financial count.115 focused tests
PASS/0SKIP9s; Release0warnings/errors6.08s, focused format/verify PASS. Новая общая
transaction отменена, partial/unknown результат не получает fake undo/rollback.
Текущая GUI-проверка и её ограничения записываются в assignment после actual exit.

По [заданию восстановления](document-properties-pattern-restoration.md) native
properties/person writes разделены и возвращены к vwДокументы/vwЛицаДокументов,
без новой client transaction. Full preflight не означает atomic CAS. Историческая
atomicity формулировка ниже описывает предыдущую реализацию и не является
текущим контрактом. 82 focused tests PASS/0SKIP8s: real SQL separate-step/fault/
cancel/revoke/receipt tests с external rollback, property/rules/history/link и
portable partial-status quarantine и отказ от unsafe empty-person branch.
Full Release0warnings/errors4.16s, focused format/verify PASS. Native SQL GUI
PASS76.3s/actual exit0, eight checks; documents125/126 Restored=true. TEMP artifacts:
`docview-properties-ui-f1bd2f664f504367ac5dab06ebebcb2a`. GUI metadata не
симулированы; same-timestamp competing input — fixture injection. New partial
warning state проверен portable MVVM test, не этим GUI. Production/SQL2008R2 parity
не подтверждается. First rare-branch fixture неправильно задавал server-owned
audit timestamps; исправлен с сохранением triggers и external rollback, final82 PASS.

## Историческая приёмка03.10.2026

Проверка 03.10.2026 по [заданию B11](document-properties-assignment.md).
Базовый legacy: `docView_old` cda8bc4; современная ветка `codex/docview-rewrite`.
Статус: StandVerified; локальная проверка логики, SQL, visual и GUI выполнена.
Production parity
этот стенд не устанавливает. Ни схема, ни сборочные проверки БД не менялись.

## Автоматизированное покрытие

05.10.2026 native link strategy изменена по уточнению server-visible patterns:
[source restoration assignment](document-link-pattern-restoration.md). Original
sp_CheckDocsLink/sp_MakeDocsLink и view order/delete заменяют собственный graph/
outer transaction. Исторический общий прогон ниже подтверждает прежний срез;
он не является проверкой новой границы. Focused native/fix regressions уже34 PASS/
0SKIP6s; итоговый расширенный прогон48 PASS/0SKIP13s. Full Release build
0warnings/errors6.65s, focused format/verify PASS. Supervised native GUI PASS98.4s
до проверки actual exit0: actual add/delete relation, owner close, deferred editor
без invented save. Родитель подтвердил Restored=true для125/126. Artifacts только
TEMP `docview-properties-ui-9142c811dd1d46dfad8e4f963550c68d`, не Git.
Production parity и измеренный процент визуального совпадения не заявлены.

В фазе тестирования добавлены 14 файлов:

| Область | Тесты и проверяемый контракт |
| --- | --- |
| Реквизиты | `DocumentPropertyRulesTests`, `DocumentPropertyServiceTests`: границы полей/дат, nullable values, подписанные/derived поля, условия страны/лица, обязательные подтверждения, invalidated approval, no-op, conflict, uncertain receipt, отмена и deadline |
| Подписи | `DocumentSignatureRulesTests`, `DocumentSignatureServiceTests`: form/image kinds 0/1/2/100/101, geometry, actual actor/employee-for, financial-removal approval, opaque revisions, audit rows, некорректный receipt без повторной записи |
| Связи | `DocumentLinkRulesTests`: направления/даты, exact identities, invalid endpoints, immutable revisions и typed obstructions |
| MVVM | `DocumentActionViewModelTests`: detached editing, rejected number/date, явный reload, Similar merge handoff, общая history reservation, dirty guard, receipt before message failure и owned close |
| Lazy UI | `DocumentLazyPanelTests`: свернутая панель не читает БД; page/zoom не создают новые owners; смена image отменяет предыдущий scope; late person names не попадают в другую карточку |
| Опции подписи | `SignatureEmployeeChoiceTests`: перенос MessageOnEndSign через JSON port, выбор сотрудника, cancellation и отсутствие неявной отправки |
| Веб-формы | `ElectronicFormHandoffTests`: existing-data selection, запрещённый origin/type, current-person direction, выбор единственного/нескольких contracts, full recheck, unsafe/reserved URL parameters; запуск редактора не считается сохранением |
| Реальная БД | `DocumentPropertiesSqlStandTests`, `DocumentSignaturesSqlStandTests`, `DocumentLinksSqlStandTests`, `DocumentActionHistorySqlStandTests`, `SimilarDocumentsSqlStandTests`: original procedures/triggers, atomic properties+persons, exact Work authorization, full same-timestamp CAS, actual signature/link IDs, substitution revoke, hidden Similar rows, duplicate/reverse/indirect links, whole-pair order, fresh redo IDs |

SQL tests используют одну внешнюю transaction на тест и только rollback;
`DOCVIEW_TEST_SQL=1` разрешает их на проверенном локальном синтетическом стенде.
Окончательный общий прогон: 1402 PASS, 0 FAIL, 0 SKIP, 1 минута 41 секунда.
Release build: 0 warnings/errors; focused dotnet format + verify-no-changes: PASS.
Plan consistency: 21 областей / 42 сценария / 80 команд / 11 контекстов, PASS;
эта проверка подтверждает согласованность документации, а не production parity.

## Полный supervised GUI

Команда: `powershell -NoProfile -File tools/Test-DocViewProperties.ps1`.
Сценарий использует реальный SQL provider, исходные процедуры/триггеры и native
PDF worker, синтетические документы 125/126. Фикстура и конкурентная правка
симулируются; metadata/signature/link writes выполняются приложением в БД.

Последний полный сценарий: PASS, около 61 секунды, штатный exit code 0:

1. Просмотр свойств/лиц/аудита и прав → редактирование → отмена без записи.
2. Удаление номера → явное предупреждение → отмена без записи.
3. Review/save → фактическое сохранение описания и закрытие формы.
4. Конкурентное изменение с тем же timestamp → сохранённый draft → явный reload.
5. Lazy signatures → выбор actual employee → annul без сообщения → проверка
   заблокированных type/name/number/date → удаление собственной actual подписи.
6. Исходный поиск без изменения Found → ID 126 → actual card → date-constrained
   role → отдельное финальное подтверждение → actual link ID → exact deletion.
7. AddEForm → явная ошибка отсутствующего разрешённого адреса → закрытие owner;
   новых `ДокументыДанные` не появилось.
8. Закрытие приложения с завершением его операций; родитель восстанавливает
   captured metadata/audit обеих карточек и удаляет только свои signatures/links.

Артефакты: `%TEMP%/docview-properties-ui-114ea49c0b7d47969b5d3db3b00eac7b`.
Recovery baseline хранится в соседнем `*-stand-baseline.xml`; `result.json`
фиксирует восемь бизнес-проверок, `stand-cleanup.json` — восстановление 125/126.
Скриншоты не входят в Git. Осмотрены modern properties, rights, signature chooser,
link role и deferred-editor checkpoints. Компоновка сверена с исходными формами;
matched legacy runtime comparison и процент визуального совпадения не измерены.

Каждое действие/переход имеет конечный deadline, общий supervisor — 360 секунд,
deadline отдельного состояния — 50 секунд. UIA helpers и diagnostics имеют свои
короткие process deadlines. Неожиданное окно/меню завершает сценарий ошибкой.
Используется только собственное приложение и его окна; никакие чужие процессы
не завершаются. Вся очистка выполняется родителем даже после остановки worker.

## Дефекты, выявленные и исправленные проверкой

- SQL `FOR XML ... ROOT ... TYPE` для пустых наборов вернул NULL; provider теперь
  явно возвращает пустые корни Persons/Signatures/Rows/Employees/Financial.
  Отсутствующий image/form ContentRevision этим не маскируется.
- Объявление link table variable исправлено до вызова исходной процедуры.
- Context Properties переиспользует зарегистрированную команду; повторная
  регистрация при построении меню больше не завершает приложение.
- Readonly TypeCaption binding явно OneWay: default TextBox TwoWay пытался писать
  в readonly ViewModel property и завершал WPF.
- Четыре async window owners откладывают окончательный Close через Dispatcher:
  уже завершённый drain больше не вызывает повторный Close внутри OnClosing.
- При variant transition новая identity публикуется до снятия busy; панель
  подписей не перечитывает старое изображение между guard и новым selection.
- GUI selectors используют actual IDs. Отдельный menu popup вызывается по его
  captured owned UIA element; keyboard focus задаётся relation TreeViewItem.
  Cleanup writable view фильтруется по exact raw IDs, а не отсутствующим колонкам.

Первый общий прогон имел 3 FAIL; исправлены variant publication и две фикстуры.
Ранние GUI failures записаны как ошибки; они не засчитываются как успешные.
Это технические дефекты реализации/стенда, новых изменений бизнес-правил нет.

## Данные стенда и оставшиеся границы

Исходный trigger запрещает удалять последнее лицо документа. Документ 125 имеет
постоянные синтетические лица 1/2 с позицией 0; seed идемпотентный. GUI не
отключает trigger и не возвращает невалидное пустое множество. Старые SQL
фикстуры адаптированы к этому baseline, каждое их изменение откатывается.

Не проверены production web URLs/server form save, live бухгалтерские операции,
SMTP и runtime SQL Server 2008 R2. Financial approval/revisions покрыты Domain/
Application tests; реальная внешняя бухгалтерия остаётся integration gate.
B12 реализует dirty image guard и stamp/internal geometry UI; B13 — actual file/
form save, merge и post-save work placement. До этих этапов handoff не выдаётся
за сохранённый новый документ или готовый image editor.

Final focused format/verify and full Release passed (0 warnings/errors,3.29s);81 selected current Similar/property/signature/link/architecture regressions PASS/0SKIP9s. Plan consistency passed21areas/42scenarios; not a parity claim.
