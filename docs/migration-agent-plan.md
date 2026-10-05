# Подробный план полной миграции DocView для агента

Версия 1, 01.10.2026. Охват: **все области B00–B20**, включая незавершённые
части ранее пройденных этапов. План подготовлен по просьбе пользователя до
возобновления реализации. Это рабочее задание агенту, а не объявление готовности.

Обязательные документы:

- [AGENTS.md](../AGENTS.md) — действующие ограничения и полномочия.
- [Сквозной анализ legacy](legacy-business-analysis.md) — факты, исходники,
  отключённые ветви, серверные правила и неизвестные; разделы L00–L20.
- [Общий порядок](migration-plan.md) — области и макроэтапы 0–12.
- [Реестр исполнения](migration-progress.csv) — единственный источник статусов
  сценариев Bxx.yy; этот план не повышает их автоматически.
- [Команды](migration-command-map.csv), [контексты](migration-context-map.csv),
  [parity](parity-plan.md), [архитектура](architecture.md).
- [Единый реестр DIV](legacy-divergences.md) — все изменения поведения.
- [Аудит DIV и DataAccess-контрактов](audits/div-dataaccess-contracts.md) — 05.10.2026:
  запрет подменять original SQL операции, wire-параметры/результаты, ошибки,
  транзакционные границы и server effects самостоятельным решением агента.
  При дальнейшей SQL-работе учитывать индивидуальные outstanding findings;
  прошлый StandVerified не означает соответствие этому ограничению.
- [Общий движок логирования](logging.md) — сквозное требование к каждой новой
  области; приоритетное задание пользователя 02.10.2026 выполняется перед
  продолжением текущего B10 по [детальному заданию](features/logging-assignment.md).
- [Промежуточный MVVM-аудит и задание](audits/mvvm-intermediate.md) — требование
  пользователя 02.10.2026: MVVM вместо прежней формулировки MVC; исправить текущие
  границы до продолжения B10. Далее каждый этап сохраняет переносимые ViewModels,
  команды и состояние без зависимости от WPF/Avalonia.
- [Обязательная legacy-компоновка](legacy-ui-composition.md) — текущий критерий
  визуальной приёмки каждой формы и исходная карта главного окна.
- [Результат импорта](database-import-result.md), [пропуски](database-import-omissions.md),
  [стенд](test-stand-data.md), [лицензии](third-party-notices.md).

## 1. Как агент выполняет этот план

1. Работать только в `C:\docView_migration\docView`, локальная ветка
   `codex/docview-rewrite`. Legacy `docView_old` остаётся на `cda8bc4`.
   Не делать push промежуточных веток. Опубликованный baseline-тег не повторять.
2. Перед началом области сверить её статус, последнюю feature-карточку, DIV,
   фактический код и рабочее дерево. Не переписывать реализованные use cases
   из-за смены агента и не удалять незавершённые изменения предыдущей работы.
3. Прочитать указанные legacy-цепочки полностью для выбранного сценария:
   handler → условия доступности → вызываемые методы → DALC → SQL/триггеры →
   callback/настройки/побочные эффекты. Пример входа и ожидаемый результат записать
   до реализации; неизвестное не выдавать за факт.
   Для View также изучить Designer/resx и runtime layout: композиция legacy
   обязательна уже сейчас. Сценарии сразу писать под неё; функциональный GUI PASS
   в другом визуале не закрывает acceptance. B19 не служит основанием отложить
   эту обязанность. Старое stand evidence не доказывает новое visual requirement.
4. Выполнять каждый этап по этому детальному заданию в порядке, уточнённом
   пользователем 02.10.2026: **миграция логики → приведение визуала к legacy →
   покрытие тестами и GUI-сценариями → отладка/проверка → следующий этап**.
   Сначала реализовать всю логику области: Domain, Application, provider/simulator,
   переносимый Controller, UI actions/state и документацию. Затем привести
   композицию WPF View к legacy по актуальному приблизительному visual target.
   Небольшие локальные коммиты допустимы и не останавливают работу; новые тесты
   после каждой мелкой операции не писать.
5. Когда логика и legacy visual alignment завершены — написать/дополнить тесты и GUI-сценарии
   симулятора, выполнить их, отладить ошибки, повторить затронутые проверки.
   Существующие тесты и возможность сборки сохранять во время реализации.
   Каждый GUI-сценарий имеет независимый supervisor, общий deadline и лимиты
   действий/переходов; unhandled state/вечное открытое окно завершается FAIL
   с последним шагом, ограниченной диагностикой и очисткой собственных процессов.
6. Записать evidence и остатки, сделать локальный коммит и продолжить следующую
   готовую область без запроса подтверждения. Коммит не является остановкой.
   Исследование будущих зависимостей разрешено до завершения текущей области.
7. Любой DIV можно решить рекомендуемым вариантом по делегированию пользователя;
   **сначала** записать основание, решение, последствия и статус проверки в
   `legacy-divergences.md`, затем менять поведение. Не создавать второй реестр DIV.
8. Не менять схему/триггеры/процедуры для удобства реализации или теста.
   **Полные проверки схемы отключены. Проверка колонок исключена из сборки**
   и запускается только по отдельному явному запросу пользователя.
9. Прерываться только при действительно обязательной внешней зависимости или
   действии вне полномочий; отсутствие production-оборудования само по себе
   не мешает реализовать установленный контракт на симуляторе. Неизвестный
   контракт устройства/сервиса нельзя выдумать. Не объявлять такую часть проверенной.

В этом документе «макроэтап» означает строку 0–12 основного плана, «область» —
Bxx, «сценарий» — существующую строку Bxx.yy. Подпункты a/b/c ниже — задания
внутри сценария, а не новые независимые статусы. B08.01/.02 могут одновременно
находиться InProgress как части одной текущей области B08.

## 2. Текущее состояние и следующий запуск

| Области | Реально имеющаяся основа | Что нельзя считать завершённым |
| --- | --- | --- |
| B00/B01/B02 | Чистое решение, слои, отдельный DataAccess, shell, SQL-стенд, paging | Полный startup/IPC, InfoGrid, все настройки и production parity |
| B03/B04 | CRUD своих папок, рабочие расположения, batch, undo/redo; есть stand evidence | Большие деревья, совместная работа с legacy, dirty guard, общий доступ |
| B05 | Авторизованные read views и замещения; owner-only создание | Общие папки, правила, вся матрица write/export/sign rights |
| B06/B07 | Внутренние сообщения/рассылки/прочтение, очередь и подписки 11/14 | Все production adapters, fax/replication/multiwindow и настройки |
| B08 | Поиск, редактор и сохранённые запросы: 902 tests + оба simulator GUI прошли; search-validation.md | Production corpus/hierarchy views, SQL2008R2, final UI parity |
| B09 | Бизнес-контракты a–h, shared MVC workspace, typed media scopes, pins/CAS, person navigation и source MenuList реализованы; начата фаза tests/GUI-доработки | Новые tests/SQL/supervised GUI и mandatory legacy visual acceptance не завершены; отдельное content window — B10 |
| B10 | StandVerified read-only content catalog, exact copies, variants, lazy thumbnails, independent windows, native PDF/TIFF и Chromium; tests/GUI/measurements выполнены | Production replication/IP, URLs/form-save, annotations/signatures, SQL2008R2 и deployment runtime; подробные границы в document-content-progress.md |
| B11–B18 | Найдены entry points, часть правил используется поиском/preview | Полные workflow записи, редактирования, вывода, почты, печати, сканов, факсов |
| B19/B20 | Часть UI и инструменты автоматизации | Полная совместимость UI и приёмка продукта |

Первое действие после подготовки плана — продолжить **B08 testing/debugging**.
Оно выполнено: 902 теста и оба simulator GUI прошли; подробности в
[search-validation.md](features/search-validation.md). Теперь выполняется B09.
Историческое состояние на момент планирования:

- есть незакоммиченные тесты расширенного поиска/сохранённых запросов,
  GUI-сценарий и исправления безопасной ошибки missing hierarchy и UI review;
- профильная группа редактора/saved-query/SQL smoke ранее прошла 113 проверок;
- последняя группа signatures/person/workflow: 43 PASS / 1 FAIL в SQL-fixture;
  исходный триггер запрещает подготовленные искусственные подписи;
- `Test-DocViewSearchEditor.ps1` ещё падает на выборе вкладки, причина неизвестна;
- текущий общий зелёный прогон и успешный новый GUI **не заявляются**.

Сначала привести SQL-fixture к допустимым исходным операциям. Исторические
повреждённые записи (например, ДСП без image ID) оставить отдельным simulator
контрактом, не отключать триггер ради вставки. Затем установить причину GUI-сбоя,
проверить текущий этап целиком и лишь после этого начинать B09.

## 3. Очередь выполнения и зависимости

| Макроэтап | Полная область работ | Порядок и результат перехода |
| --- | --- | --- |
| 0 | B00: инвентаризация и риски | Дополнять до конца миграции; ранняя проверка контрактов B10/B13/B15/B16/B17/B18 |
| 1 | B01.01/B02.01/B10.01: фундамент | Существующий код сохранить; общий async/MVC/DataAccess audit уже имеет отчёт B00.04 |
| 2 | B03.01–04 | На стенде закрыты; не повторять реализацию, включать регрессию при изменении прав/дерева |
| 3 | B04.01–03, B05.01–04 | B04/замещения есть; B05.03/.04 остаются обязательным возвратом, не потерянным остатком |
| 4 | B06.01–03, B07.01 | Существующие сообщения/очереди; подключать новые источники при готовности их областей |
| 5 | B08.01/.02 → B09.01 → остатки B02.02 и B05.03/.04 | Сейчас завершить B08; затем каталог и pickers, фильтры/контексты; после них закрыть правила/общие папки до новых write-workflow |
| 6 | B10.02/.03 и session/multiwindow часть B01.02 | Все варианты документа, archive capabilities, page/viewport, владение окнами |
| 7 | B11.01 | Полная запись реквизитов/связей/подписей с правами и конфликтами |
| 8a | Проектирование протокола B13.01 | До редактора зафиксировать ADR о файле+БД, save receipt, восстановлении и unknown outcome |
| 8b | B12.01/.02 → завершение B13.01/.02 | Редактор на рабочих копиях, затем сохранение/импорт/merge/delete и их отладка |
| 9 | B14.01 → B15.01 → B16.01 | Общий output pipeline, затем отдельные transport/print workflows |
| 10 | B17.01 → B18.01 | Приём файлов/сканирование и факсы через готовое сохранение/вывод/уведомления |
| 11 | Завершение B01.02, B19.01 | Все внешние команды подключены к готовым use cases; полный UI/settings parity |
| 12 | B20.01 | Сводная приёмка, production ограничения, совместимость, поставка/откат |

Уточнение старого порядка: B05.03/.04 не были завершены перед B08. Возврат
поставлен явно после каталога и до B11/B13, чтобы переиспользовать критерии,
lookup и навигацию, но не выпускать запись с неполной моделью прав. Это изменение
очереди, а не разрешение считать отсутствующую авторизацию работающей.

Контракт B13 проектируется раньше редактирования, его реализация завершается
после B12. Такая зависимость не означает цикл: B12 работает с временной сессией
и уже определённым save port. B19 реализуется вместе с каждым окном; в конце
закрывается сводная совместимость. PostgreSQL сейчас требует переносимых
контрактов, полноценный второй provider не заявляется готовым или обязательным
без отдельного объёма работ.

## 4. Общие контракты реализации

| Слой | Обязательное содержание | Запрещённая зависимость |
| --- | --- | --- |
| Domain | Инварианты, значения ID, критерии, permissions, state transitions | WPF, SQL, filesystem, устройства |
| Application | Use cases, транзакционные intentions, deadline/cancellation, workflow receipts | SQL-синтаксис, DbConnection, Dispatcher, конкретный драйвер |
| Presentation.Core | MVVM ViewModels/commands и сервисы, переносимое состояние, очередь пользовательских действий, подтверждения | WPF/WinForms/Avalonia controls, SQL, файловые операции |
| Presentation.Wpf | Дерево C#, bindings, input, UIA, отображение state | Бизнес-решения, самостоятельный запрос БД или декодирование |
| Persistence.SqlServer | Явный параметризованный SQL и mapping, исходные процедуры/права | Новая схема, SQL 2022-only поведение без согласованной стратегии |
| DataAccess | Соединение, Dapper/ADO.NET execution, transaction, безопасные DB errors | UI, знание конкретного окна |
| Infrastructure / integrations | Файлы, OS/IPC, настройки, транспорт, adapters | Прямые ссылки из Domain на Windows или конкретного провайдера |
| Imaging worker | Постраничная обработка, ограниченная память, native lifetime | Владение визуальным деревом или бесконтрольное число задач |
| Simulation | Детерминированные adapters/faults и сценарии | Автоматический fallback после ошибки production-соединения |

Рекомендуемые имена новых API ниже описывают ответственность, а не требуют
дублировать уже существующий аналог. Перед созданием интерфейса искать порт
с нужной семантикой. На каждый существенный контракт — XML-doc с владельцем,
вызовами, side effects, отменой, ресурсами и вариантом восстановления.

Асинхронные чтения: bounded pages, cancellation, номер поколения контекста и
отбрасывание stale completion. Записи: одна наблюдаемая последовательная очередь
на нужный aggregate/сессию; повтор после ошибки только после установления исхода.
Не делать глобальный сериализатор всех чтений, который заблокирует независимые окна.
Не вводить timer на каждую строку/страницу. Исключение B07 действует только в своём
согласованном объёме. Смена selection не должна отменять уже подтверждённую чужую
запись: captured target обязателен.

Ленивая загрузка: дерево — при раскрытии, списки — ограниченными страницами,
вкладки/диалоги — при открытии, изображения/thumbnail — по viewport. Cache имеет
лимит и eviction; все временные файлы/потоки/native handles имеют владельца.

## 5. B00 — карта всей программы и доказательства

**Основа:** L00, `Program`, `AppEnvironment`, command/context CSV, исходные
DbSchemas, отчёты импорта и аудита. B00.01/.03 остаются открыты.

**Задания агенту:**

1. B00.01/a: дополнить command map контекстными меню, SubForm, HideForm/DDE,
   DocControl, hotkeys, double-click/drag, timers/watchers/callback. Для входа
   записать active/disabled, handler, availability, область и точный source.
2. B00.01/b: построить таблицу прав: субъект, ресурс, операция, UI-check,
   Application-check, DB view/proc/trigger, revoke-between-read-write, simulator.
   Отдельно оператор, замещаемый, текущая организация, владелец, автор ЗА.
3. B00.02: поддерживать существующий synthetic stand и corpus manifest; fixtures
   должны отказываться от чужих данных. Проверки схемы не возвращать. При
   необходимости read-only исследовать только объекты конкретного workflow.
4. B00.03/a: для каждого master/linked/CLR/network/hardware вызова указать
   контракт, побочные эффекты, доступность, fake adapter, production evidence.
   Первые цели: archive discovery/write, EForm, UDC, EWS, scanner, fax.
5. B00.03/b: составить runtime matrix SQL 2008 R2: драйвер/TLS/auth, запросы,
   процедуры, timeout/cancel, Dapper mapping и transaction behavior. На SQL 2022
   можно проверить синтаксис/stand, но не закрыть эту строку runtime evidence.
6. B00.04: при изменении архитектуры повторять затронутую часть аудита;
   сверять UI portability, DataAccess boundary, отсутствие таймеров/блокировок,
   документацию и выполнение текущих решений пользователя.
7. B00.05: промежуточный MVVM-аудит уже перенесённого проекта по требованию
   02.10.2026, строго по [заданию/отчёту](audits/mvvm-intermediate.md) и
   [ADR 0006](adr/0006-portable-mvvm.md). Проверить все группы B01–B10 и общие
   зависимости; вынести WPF command policy/input/zero-retry workflow в Core;
   сохранить бизнес-правила, очереди, lazy visual и приблизительный legacy layout;
   headless tests + supervised GUI + regression + dotnet format перед commit.
   После исправлений продолжить текущий B10 tests/GUI/performance, не считать
   этот аудит приёмкой B10, production parity или переносом Windows adapters.

**Выход:** каждая найденная функция имеет владельца Bxx и состояние; неизвестные
контракты перечислены. Скрипт проверки плана подтверждает ссылки/ID/зависимости,
а не полноту бизнес-логики. Архитектурные тесты не требуют WPF или БД.

## 6. B01 — запуск, IPC, владение окнами и выход

**Основа:** L01; `Program`, `HideForm`, `SendAnswerMessageClass`, `SubFormDialog`,
`DocumentModel`, SingleInstance. Зависимости: базовый B02; для исполнения внешних
команд — соответствующий B08/B10/B13/B15/B16.

**Логика:**

1. B01.02/a: типизированная модель запуска — open document/image/page, path,
   search, sendmessage, senddocs, printdocs, tray/exit/checksimilar/console.
   Создать parser adapter legacy text/XML с лимитами и без DTD. Таблица атрибутов
   включает required/default/invalid/duplicates и callback result.
2. B01.02/b: единая очередь внешних команд после готовности сессии. Повторный
   процесс передаёт команду владельцу; сохранить существующий внешний формат
   через Windows adapter. Ошибочный аргумент не запускает частичный workflow.
3. B01.02/c: `IDocumentSessionRegistry` либо эквивалент: acquire/release,
   один владелец ресурсов документа, несколько view leases, отдельный selection
   окна. Dirty-конфликт и закрытие последнего окна не теряют изменения.
4. B01.02/d: callback ownership и ровно один ответ на завершённую команду;
   закрытие окна/cancel не оставляет незавершённый caller. Проверять допустимые
   адресаты callback на границе adapter без логирования секретных payload.
5. B01.02/e: staged shutdown — запрет новых команд, запрос решения по dirty,
   отмена чтений, завершение/установление исхода записей, освобождение подписок,
   worker/streams/temp и журналов. Пользовательская отмена выхода сохраняет сессию.

**Тесты после логики:** parser truth table; две одновременные активации;
команда во время старта/выхода; недоступный документ; неверная page/image pair;
callback success/cancel/error; закрытие одного из двух view; worker crash.
GUI: второй запуск открывает/активирует правильный документ, возврат в главное
окно, отмена выхода с dirty и последующий штатный выход. Реальный DDE/URI —
отдельный Windows integration test; fake не заменяет его.

**Готово:** нет осиротевшей сессии/подписки, target захвачен, команды вызывают
те же Application use cases, что GUI, без альтернативных SQL путей.

## 7. B02 — workspace, InfoGrid, фильтры и выделение

**Основа:** L02; DocGrid/InfoGrid/Styles, MainForm selection, текущие
`ArchiveBrowser/IArchiveReader/ArchiveViewModel`. B02.01 сохранить; B02.02 завершить.
Точные source paths, порядок реализации и проверки B02.02:
[Workspace list assignment](features/workspace-list-assignment.md).

**Логика:**

1. Описать `WorkspaceContext` для Work/Found/Catalog/Document/Fax/File/Mails,
   переносимые selection и command capabilities. Наличие строки не означает
   разрешение любого действия. Нельзя смешать выбранные IDs из разных поколений.
2. Вынести server-side sort/filter/page в provider-neutral запрос; разрешённые
   поля сортировки — enum, SQL строится по allowlist. Стабильный tie-breaker ID.
   Не сортировать только загруженную страницу и выдавать за сортировку всего списка.
3. Перенести фильтры лица/дат, grouping, бухгалтерские индикаторы и InfoGrid.
   Настройка относится к context/session/оператору согласно legacy; изменение
   фильтра отменяет старую загрузку и согласованно обновляет дерево/список.
4. Сохранить выбор по ID, текущую строку после удаления/end-work, multiple
   selection при paging, действия double-click/клавиш. Недоступный ID не
   раскрывается через подробную карточку обходным запросом.
5. Подключить preview/message actions через Controller и существующие use cases;
   единый dirty guard B12/B13 на смену контекста, а не новый dialog в каждом handler.

**Проверки:** A→B с обратным completion; пустой/последний page; изменившаяся
сортировка/право; выделение через границу page; null дата/название; отключение
фильтра. GUI: дерево/список/InfoGrid, быстрый scroll и выбор, keyboard navigation,
снимки каждого расположения InfoGrid. Замерить первый page и число созданных rows.

**Готово:** список не материализует весь архив, все действия работают с тем
контекстом, который пользователь подтвердил, поздние ответы не меняют экран.

## 8. B03 — свои папки

**Основа:** L03, feature-карточки folder-create/rename/delete/move; B03.01–04
уже StandVerified. Не создавать второй folder service.

**Оставшиеся работы:**

1. Применить существующие owner-only проверки в каждом новом picker/дочернем
   окне/drag path. Проверять root/NULL, чужой владелец, изменение имени/порядка.
2. При добавлении общего дерева сохранить разные contracts shared/work;
   удаление поддерева сохраняет архив и чужие work memberships.
3. Большой nested-set tree: конкурентные move/delete, запрет цикла, порядок
   после отмены/ошибки, повторное чтение после unknown commit.
4. Проверить совместные операции старого/нового клиента на одинаковой БД;
   не вводить схему блокировок, которую старый клиент никогда не соблюдает,
   как единственную защиту инвариантов.

**Регрессия:** существующие service/SQL/GUI; новые tests только под новые
пересечения/подтверждённые дефекты. GUI create→rename→move/Ctrl reorder→delete;
подтверждённый target не меняется при переименовании/перезагрузке дерева.
**Готово:** права/структура/порядок целы, legacy runtime evidence либо явный остаток.

## 9. B04 — рабочие расположения и история

**Основа:** L04; DocumentWork/WorkBatch/WorkHistory, DIV-002 и существующие tests.

**Оставшиеся работы:**

1. Подключить те же use cases из Found, Catalog, Document, IPC и multiwindow.
   Capture source employee/folder/IDs до постановки записи в очередь.
2. Для own/substitution/shared дать явную матрицу add/move/copy/remove/end-work;
   не переносить право создания папок вместе с CanManageWork.
3. Сохранить whole-action receipt и историю только фактических изменений;
   повтор/no-op и запись другого клиента не должны уничтожаться undo.
4. Интегрировать подтверждение прочтения и dirty-document guard. Отмена диалога
   не меняет memberships; прочтение имеет собственный receipt/историю.
5. Восстановление после uncertain DB outcome: перечитать затронутые memberships,
   не выполнять автоматически противоположную операцию или повторную отправку.

**Проверки:** batch с недоступным документом, отзыв замещения между read/write,
дубликаты, все исходные папки при undo end-work, открытые два окна, изменение
контекста во время операции. GUI сценарий через Found/Catalog/Document,
включая cancel и повторное чтение. **Готово:** семантика DIV-002 одинакова из
всех входов, нет отдельной ограниченной legacy-истории в новом окне.

## 10. B05 — полный доступ, правила и общие папки

**Основа:** L05/L09/L11, текущий authorization SQL и substitution tests.
B05.01/.02 не расширять по предположению; B05.03/.04 обязательны.
Уточнение active rule моделей, таблиц/процедуры и порядка реализации:
[Folder rule assignment](features/folder-rules-assignment.md). Его pre-implementation
audit gates входят в задание; RulesListDialog относится к штампам, не этим правилам.

**Логика:**

1. B05.03/a: описать все поля Rule из FolderRuleDALC и три диалога
   search/view/apply. Отделить matching от действий над найденными рабочими
   расположениями; использовать типизированные критерии B08 где эквивалентны.
2. B05.03/b: чтение/создание/редактирование/удаление правила, уникальность имени,
   typed nullable conditions, mode/type flags и full-field/audit CAS. В таблице
   нет Enabled/XML/stored scope: подпапки — параметр применения, не сохранения.
   Сохранение правила само его не применяет; own-ID/no-op/atomic delete и
   неподтверждённая запись следуют DIV-058.
3. B05.03/c: применение с captured rule revision и target scope; проанализировать
   `sp_ПрименитьПравилоПапкиДокументов` полностью, сохранить allowlisted поля,
   направление связей, исключения и insert/delete work side effects. Receipt
   перечисляет реальные изменения, пригодные для refresh/аудита.
4. B05.04/a: восстановление общих папок оформить в DIV: что включается вместо
   отключённых loaders. Явно определить владельца, recipient, ReadOnly/FullAccess,
   доступ к документам, rename/move/delete и взаимодействие с замещением.
5. B05.04/b: отдельные Application ports и SQL через существующие authorized
   объекты. Reader не подставляет SID другого человека. Флаги UI вычисляются
   из capabilities; write повторно проверяет те же права и принадлежность.
6. Выдача каталожных прав B09, права export/print/sign и отзыв — единая матрица,
   но разные операции. Удаление права не должно автоматически удалять документ.

**Проверки:** owner/substitute/shared-read/shared-full/outsider; истёкший grant;
правило без совпадений, вложенные папки, конфликт имени, циклические связи,
ошибка второй записи, no-op, unknown outcome. SQL tests с исходными triggers,
без DDL/отключения прав. GUI: видимость общего корня, запрещённые действия,
preview области применения и применение правила, отзыв во время открытого окна.

**Готово:** каждое разрешение обосновано серверным контрактом, правило не
становится неограниченной рассылкой/переносом при невалидном условии; восстановление
disabled functionality имеет DIV и отдельную приёмку.

B05.03: локальная реализация/27 feature tests и 10 supervised GUI checks
завершены; контракты и ограничения — [Folder rules](features/folder-rules.md).
SQL2008R2 runtime и production automatic routing не объявлены проверенными.
B05.04 выполнять по [Shared-folder assignment](features/shared-folders-assignment.md):
separate context/FullAccess placement scope, owner-only grants и DIV-060/061.
Локальная реализация завершена: 24 feature tests, 11 supervised shared GUI checks,
10 rule GUI regression checks, общий прогон 1136 PASS без skips; контракты и
production/SQL2008R2 ограничения — [Shared folders](features/shared-folders.md).
Следующее готовое задание — B10.02/B10.03, с дополнительным source анализом до кода.

## 11. B06 — сообщения, история, адресаты и рассылки

**Основа:** L06, существующие MessageBrowser/Read/Compose/Send/MailingList,
feature-карточки и DIV-001/003.

**Оставшиеся работы:**

1. Подключить send/reply/read к Catalog/Found/Document/IPC/fax и результату
   сохранения B13, сохранив текущий capture operator/source/recipient contract.
2. Полностью подключить настройки PersonMessage, отображение сообщений,
   автоматическое прочтение и min/max историю. Не превращать открытие списка
   в mark-all-read и не включать автопрочтение в history work placements.
3. Для long list — paging, lazy bodies, отсутствие логирования текста.
   Отложенное прочтение исполняется по событийному состоянию/очереди с отменой
   при смене документа. Новые polling timers не нужны.
4. В сценарии «отправить и завершить» сохранять однозначный результат каждого
   committed шага; пустой normalized текст/список и исчезнувший адресат дают
   отказ согласно DIV. При uncertain result не отправлять повтор автоматически.
5. Общий mailing list не превращает потребителя в владельца редактирования;
   конфликт параллельного изменения состава проверяется до отправки.

**Проверки:** повторный click, cancel перед/после первого committed сообщения,
закрытие окна, смена документа во время mark read, неизвестный адресат, scoped
history, права mailing list. GUI: ответ с prefill, переключение документа,
send-and-end-work, пустой input и явная ошибка без потери исходника.

**Готово:** новые точки входа не дублируют бизнес-логику и сохраняют существующие
проверенные side effects. Production launcher/UDP и SQL 2008 R2 проверяются отдельно.

## 12. B07 — уведомления и восстановление согласованности

**Основа:** L07; NotificationQueue/SubscriptionSession/Controller, DIV-005/006.

**Логика расширений:**

1. Для каждого нового subscription code выписать источник, grammar/encoding,
   IDs, invalidation target и минимальную достаточную перезагрузку.
2. Ввести document/image/fax scoped invalidations без прямого WPF вызова
   из transport. Coalesce дубликаты, не терять более сильное обновление.
3. Для multiwindow разделить одну source/session и view subscriptions; закрытие
   одного окна не удаляет подписку другого, последняя lease освобождает её.
4. Согласованная 60-секундная сверка активного окна проходит через ту же очередь.
   При inactive/shutdown она прекращается. Не утверждать наличие packet-loss detector.
5. Разрыв SQL/UDP, переподписка, backpressure, malformed/burst/reordered/drop
   не должны порождать неограниченные tasks. Повтор записи бизнес-действия не
   является способом восстановить отображение.

**Проверки:** fake time/transport для потерь и очереди; loopback; source recreation;
SQL register/unregister; multiwindow leases; flood + UI selection. GUI: внешний
update выбранного и невыбранного документа, потеря пакета и восстановление,
закрытие при pending refresh. **Готово:** приложение сходится к БД без polling
по каждой строке и без бесконечных retry; native sender остаётся отдельной проверкой.

## 13. B08 — завершить текущий поиск

**Уточнение 02.10.2026:** пользователь снизил текущий visual target до примерно
80% сходства. Прежние strict/matched-baseline требования ниже и в связанных
заданиях заменены [актуальными правилами визуальной проверки](legacy-ui-composition.md).
Не задерживать переход этапа только ради точных отступов или runtime-пары снимков;
проверки бизнес-логики, GUI completion и resource ownership остаются обязательными.

**Основа:** L08; все актуальные исходники и `features/search.md`; DIV-007–030.
Функциональная логика проверена на стенде: [результаты проверки](features/search-validation.md),
[матрица 90 критериев](features/search-criterion-matrix.md). Ниже сохранены
обязательные проверки и ограничения для затронутой регрессии. После нового
mandatory visual requirement **визуальная приёмка B08 открыта**, доработка View
и сценариев обязательна; имеющийся functional PASS её не закрывает.

**Завершить:**

1. Проверить соответствие каталога редактора всем поддерживаемым user-критериям
   SearchOptionsHandler; внутренние generated groups/folder rules не предлагать
   как самостоятельные неподдерживаемые элементы. Составить таблицу
   legacy name → typed criterion → SQL → simulator → field editor → tests.
2. Проверить атомарность Replace/Intersect/Add и удаления только членства Found,
   права оператора, лимит результата и сортировку/paging. Ошибка не должна
   очищать прежние найденные. Не превращать search в только SELECT.
3. XML: исходник сохранён, известные repair безопасны, whole malformed XML не
   превращается в пустой запрос. Пропуск unrepaired — отдельное подтверждение
   конкретного draft/mode; broad/unrestricted search подтверждается явно.
4. Сохранённые запросы: list/name paging, load-on-demand XML, save/save-as/rename/
   delete, подтверждённая overwrite с CAS, owner isolation, varchar/text encoding,
   запрет silent truncation, unknown commit и повторное чтение.
5. Исправить SQL signature fixture без обхода trigger; расширенные same-message,
   same-image, same-person, financial/link predicates проверить независимыми
   ожиданиями. SQL smoke «команда выполнилась» не заменяет positive/negative truth table.
6. Отладить новый editor GUI, общий review panel, fixed/unknown criteria,
   invalidation подтверждений, open work child и закрытие. Проверить старый
   FoundSearch GUI как затронутую регрессию.
7. Обновить DIV-024–030 по фактическим результатам; missing hierarchy двух
   условий явно отразить в capabilities/ограничениях, без schema workaround.
8. Сопоставить `XmlSearchForm : Kesco.Lib.Win.Document.Search.SearchOptionsDialog`,
   весь базовый dialog/ресурсы, legacy ID lookup и query nodes/действия.
   Перенести их реальные области, команды и последовательность окон. Не считать
   современное объединение XML/criteria/saved/results tabs исходной компоновкой.
   Результаты Found должны отображаться в соответствующем контексте основного
   дерева/DocGrid; общий каркас контекстов координировать с B09. Закрытие search
   после подтверждённого результата выполнять асинхронно без WindowsWait/DoEvents.
   Существующие DIV предупреждения/подтверждения сохраняют свои бизнес-контракты.
   После корректировки View повторить функциональные сценарии уже в этой
   композиции, добавить layout assertions и equivalent-state screenshots.
   Последовательное source-specific задание и подтверждённые пробелы:
   [search-legacy-layout.md](features/search-legacy-layout.md). После B09
   type-picker checkpoint вернуть правильный B08 entry/Found main-grid flow
   перед остальными lookup Views. Старый functional PASS остаётся evidence,
   но не закрывает эти новые проверки.
9. Перенести lv_ItemCheck coordination: NegativeOption conflicts, MainOption
   suboptions, SeparateType/Separate changes и fixed restrictions. Текущий
   одиночный XML patch/delete их не реализует. Полный explicit metadata manifest,
   pure atomic draft transitions, source error/Cancel behavior — до UI wiring;
   затем тесты и GUI в правильной source composition. Не запускать legacy
   assembly/static environment для получения runtime metadata в новом проекте.

**Тестовая матрица:** literal `% _ [ ~`/Cyr-Lat/диакритика, пустое/NULL,
AND/OR и отрицания; даты двух явных форматов; отсутствующий каталог; типы/синонимы;
формы/изображения/целостность; факс vs email; signatures actor vs represented;
same-row conjunction; cycle graph; cancel/timeout/rollback/unknown outcome;
сохранение исходного XML и fixed restriction; stale review и stale overwrite.

**GUI:** ID/XML/visual search, warning/confirm/cancel, все три режима, paging,
save-as→conflict→cancel→edit→confirm, load без самопоиска, rename/delete,
remove-found без удаления архива, открытие child/закрытие владельца.

**Готово:** текущие tests и GUI зелёные, неподдерживаемые production dependencies
видимы. B09 picker и B10 full viewer остаются именованными следующими задачами,
а не поводом заявить полную parity поискового окна.

## 14. B09 — каталог, текущая организация и lookup

Новый integration increment после локальной B09 проверки (требование 02.10.2026):
[Desktop/web selection protocol](integrations/desktop-web-selection.md).
Реализовать DocView HTTP listener, person/employee callback sessions и local
simulator/contract tests; production URL/baseline остаются отложенными. Browser
adapter для electronic forms согласовать с B10/B13, не вводить WinForms WebControl.

**Основа:** L09; CatalogNode family, PropertiesCurrentPersonDialog
(PropertesCurrentPersonDialog.cs), DocTreeSPDALC,
`sp_TreeSubNodes/sp_DocsList/sp_DocFullPath/sp_ПередатьАрхивнуюПапку`.
Зависимости: B08 и B05.02; sharing использует отдельный authorization use case.

**Логика B09.01:**

1. a: описать typed CatalogPath/segments и codec legacy `|\L:id\T:id`,
   допустимые grouping orders, ограничения длины, root и L:0. Разделить
   CurrentOrganizationId, PersonFilterId и ExecutingEmployeeId.
   Проверено по SQL: типовые подуровни заменяют последний T-сегмент, а не
   добавляют второй T; допустимые orders LT/TL/L/T (пустой отключает группировку).
   Settings trigger разрешает NULL organization только ролям 11/12/21;
   доступные организации — vwЛицаХолдингаСотрудника, default — sp_Настройки.
   Не выбирать произвольную организацию при отсутствии допустимой настройки.
2. b: `ICatalogReader`: root/children page, document page, resolve path for
   authorized document. Выход — kind/key/caption/hasChildren/continuation,
   без DataTable/SQL/WPF. Unknown kind и невалидный path не превращать в root.
3. c: SQL mapping по исходным предикатам прав, текущему лицу, датам,
   ДокументыПодуровней, nested-set/синонимам и accounting flags. До выбора между
   процедурами и эквивалентными paged SELECT измерить server materialization;
   процедура без paging не даёт bounded memory сама по себе. DDL не добавлять.
4. d: перенести хранение текущей организации и grouping/date preferences.
   Инициализацию отсутствующей настройки выполнить явным workflow с проверкой
   владельца; учесть, что старые procedures могут делать её внутри чтения.
   Read APIs ничего не инициализируют; явное создание/изменение проверяет
   доступную организацию и optimistic snapshot пяти catalog-настроек.
5. e: CatalogViewModel, одна очередь изменения контекста, lazy children,
   отмена прошлых загрузок, восстановление выделения/пути. При исчезновении
   узла показывать причину и ближайший допустимый контекст, не расширять права.
6. f: программный WPF-корень «Архив», типы/лица/внутренние документы,
   распознаваемое положение панелей, навигация к документу/лицу и назад,
   DocumentNode основания/вытекающие с защитой от циклов.
   Корень в общем legacy-дереве слева; документы — в общем левом DocGrid,
   документ — в правом docControl surface. Не вводить отдельную outer tab
   «Каталог» вместо этого размещения. Учесть InfoGrid placements 0/1/2 по
   SetInfoPlace. Подробная source map — legacy-ui-composition.md.
   Общий MVVM workspace в Presentation.Core объединяет только визуальную
   проекцию work/catalog rows: рабочий WorkItemId остаётся nullable и не
   подменяется кодом документа. Каталожная selection отменяет прежние work
   reads/automatic marks. Preview и сообщения получают отдельный typed
   read-context (work membership либо catalog path/preferences); каждый
   provider повторно проверяет именно этот контекст перед чтением.
   MainWindow воспроизводит default 309/8/right и tree/InfoGrid/DocGrid,
   поддерживает все три размещения сообщений и меню в исходном порядке.
   Это инфраструктура текущей B09 composition; variant/signature/content
   sections остаются именованными заданиями B10, без заявления полной
   визуальной приёмки до их реализации и runtime screenshot comparison.
   DocumentNode roots загружаются из существующего КодыДокументовСвязующих
   (varchar(1000)); сохранять исходный snapshot для CAS, не затирать чужие
   добавления/удаления. Root DocGrid — union непосредственных оснований и
   вытекающих; children — две ленивые direction-группы, а не рекурсивный граф.
   Для них использовать отдельный DocumentNodeContext с повторной проверкой
   доступности root/target и прямой связи. Организационные фильтры каталога
   не подменяют исходный DocumentNode workflow. Недоступные сохранённые IDs
   не удалять при чтении; узлы строить только по авторизованным captions.
   F5/notification сохраняют текущий path/viewport/доступную карточку при
   неизменном snapshot; обновление не должно возвращать каждый раз к root.
   Отделять исчезнувший тип от повреждённой hierarchy/provider failure.
   SelectPersonFolder — исходный DocGrid context submenu по лицам именно
   выбранного документа, с authorized bounded read и owned cancellation.
   DocumentNode addition — source links toolbar → MenuList popup →
   «Показать в каталоге» → выбрать root; не вводить вместо него новую команду
   главного меню. Изучить field/type grouping MenuList до реализации popup;
   linked leaf opens separate document window по B10, удаление связи по B11.
   Read MenuList: direction roots «Основания»/«Вытекающие», field groups из
   ПоляДокументов и unfield links; при числе unfield >= OldLinkCount (default 15)
   группировать по типу. Field/type children lazy, bounded pages и стабильные
   keys по link ID. LinkSort 0 = порядок связи, 1/2 = дата asc/desc только внутри
   type group, field group сохраняет исходный link order. Popup client 296×200,
   список сверху, «Показать в каталоге» снизу, возле source toolbar button;
   закрытие/dismissal дренирует только его read controller. Параметры отображения
   передаются нейтральным snapshot; хранение пользовательских layout prefs — B02.02.
7. g: lookup для редактора B08 и будущих свойств: типы с descendants/similar,
   лица/организации, сотрудники, хранилища, печатные формы, штампы и другие
   реально используемые справочники. Single/multiple/empty/removed ID,
   bounded search, cancellation и сохранение исходного значения. Не заменять
   недоступный ID произвольным первым элементом списка.
   Обязательное детализированное задание компоновки и call paths:
   [catalog-lookup-layouts.md](features/catalog-lookup-layouts.md).
   ТипДокументаSearchForm (список выбранных) → SelectTypeDialog (три раздела),
   а не TypesListSearchForm тем лиц и не универсальное side-by-side окно.
   Отдельный type-directory port читает named types/direct children/NULL-parent
   synonyms без фильтров документа/организации. Implement → tests/SQL/GUI,
   исходная последовательность окон и mandatory layout checkpoints.
8. h: передача каталожной папки — explicit recipient + confirmation snapshot;
   сервер повторно определяет допустимый состав и права. Записывает только
   предусмотренные ТипПрав=8, исключает защищённые/имеющие права, не создаёт
   work membership и не выдаёт права будущим документам. Refresh по receipt.

**Тесты:** grouping order, leaf/intermediate, same-person/internal/no-person,
дочерний/синонимный тип, current organization switch, date UTC boundaries,
старый/невалидный path, deleted type/person, права hidden document, бухгалтерские
признаки, revoked recipient, protected share exclusion, duplicate grant.
SQL — сравнение состава с исходными процедурами на rollback-only fixtures там,
где их side effects допустимы; чтение под admin не считается proof прав.

**GUI:** раскрыть только одну ветку; сменить организацию во время загрузки;
GotoCatalog/SelectPersonFolder; обратная навигация; picker с несколькими IDs;
передача папки cancel/confirm; denied document. Измерить количество загруженных
узлов/rows и задержку первого page. **Готово:** дерево и список согласованы,
lookup не изменяет критерий до Apply, grant имеет отдельный безопасный workflow.

## 15. B10 — полный просмотр, варианты, копии и thumbnails

Electronic web forms: заменить legacy WebControl современным browser adapter
(например Chromium), сохранив navigation/interaction и границы слоёв; интеграция
с web selectors использует [HTTP protocol](integrations/desktop-web-selection.md).

**Основа:** L10; DocumentModel/VariantType, DocumentEnvironment,
DocImageDALC/ArchiveDALC, текущий ProcessPageRenderer. B10.01 не переписывать.
Перед реализацией выполнять [Document content assignment](features/document-content-assignment.md):
полные source paths, SQL side effects, layer/viewport/session/browser/HTTP scope
и обязательные критерии общей приёмки B10.02/.03.

**Логика B10.02:**

1. `DocumentContentCatalog` с ordered variants: images/versions/printed forms/
   electronic data, main flag, право просмотра, доступность и диагностический
   статус. Не создавать формального изображения для формы без файла.
2. `IArchiveLocationProvider` отдельно от `IArchiveCopyRequester`: перечисление
   доступных копий, политика выбора local/network, запрос существующего
   production replication, ожидание через события/deadline. Проверить master
   зависимости до выполнения побочных процедур, adapter для стенда явный.
3. Определить верификацию фактического файла против метаданных, missing/corrupt/
   wrong format, временную недоступность, network failover. Не молча открыть
   файл другого image ID или считать metadata отсутствие отсутствием контента.
4. Session/leases B01: отмена obsolete page load, независимые view position,
   единый ресурс worker/session, release последнего consumer. Определить реакцию
   на внешний update/удаление и dirty состояние будущего редактора.

**Логика B10.03:**

5. Планировщик viewport pages/thumbnails: видимые первыми, малый явный prefetch,
   bounded pending work, generation ID, eviction offscreen, memory budget.
   Не загружать bytes всего TIFF или все thumbnail при открытии списка.
6. Сохранить page/zoom/scroll/rotation view по документу/варианту, клавиши и
   переходы. Поворот preview не выдаётся за сохранённое редактирование.
7. EForm/внешний renderer — отдельный adapter с sandbox/lifetime; недоступная
   форма отображается как capability limitation, а не как пустой документ.

**Тесты:** main/no-main/multiple variants, missing files, alternate copy,
copy request failure/timeout, page outside range, malformed PDF/TIFF, renderer
crash/restart, rapid scroll/switch, two windows, stale frame, handle/temp cleanup.
Fidelity: orientation/DPI/цвет/текст/аннотации на репрезентативном corpus.

**Performance:** отдельный запуск TIFF 116 737 622 bytes / 200 pages,
first page/thumbnail latency, peak private bytes parent+worker, cache plateau,
handle count и отмена. Сравнить один corpus до/после, не подменять сжатый размер
размером raster. Числовые бюджеты зафиксировать после базового измерения.
GUI: open→scroll→сменить variant→другое окно→close при decode.
**Готово:** ограниченная память и отсутствие утечек подтверждены измерением,
production archive discovery отдельно от stand adapter.

## 16. B11 — свойства, формы, связи, подписи и защита

**Основа:** L11/L13; PropertiesDBDocDialog, SimilarDocsDialog, DocDataDALC,
DocLinksDALC, DocSignatureDALC, BuhParamDocDalc и соответствующие triggers.
Зависимости: B05, B09, B10 content identities.

До реализации выполнять [Document properties assignment](features/document-properties-assignment.md):
source a/b analysis, person/confirmation contracts, CAS/atomic-write boundary,
link/signature/server side effects и именованные оставшиеся исследовательские задачи.

**Логика B11.01:**

1. a: спецификация полей по типу документа: тип/название/номер/дата/без номера,
   описание, лица/порядок, защита, дополнительные и бухгалтерские поля,
   обязательность и условия редактирования. Сохранить различие warning/confirm/error.
2. b: property snapshot/version, validate draft, explicit confirmations,
   recheck authorization и conditional update. При конфликте не терять draft;
   перечитать и предложить разрешение, не overwrite по устаревшему snapshot.
3. c: read/write EForm metadata через порт; различать создание данных,
   открытие web-редактора, печатную форму и persisted PDF/TIF. Исследовать поля,
   процедуры и внешние зависимости формы, не заменять её текстовым placeholder.
4. d: связи основания/вытекающие, типы/поля связи, duplicate/cycle semantics,
   разрешённые направления, создание дочерней формы. Скрытый документ не
   раскрывается через link lookup; unknown ID не удаляется автоматически.
5. e: подписи 0/1/2/100/101: реальный/замещаемый сотрудник, form/image scope,
   add/remove, reason/message если предусмотрены, влияние на доступность
   редактирования. Сохранить исходные серверные проверки и реальные даты.
6. f: SimilarDocs — отдельный read use case с критериями и пределом; совпадение
   не означает разрешение автоматического merge. Защита/бухгалтерские операции
   имеют отдельные permissions и transactional receipt.

**Тесты:** valid/invalid fields, nullable defaults, предупреждения о номере/лицах,
revoked access, two-editor conflict, rollback связанных записей, подпись чужая/
замещаемая/будущая дата/аннулированное изображение/последующая подпись/финоперация.
Fixtures создаются только допустимыми операциями; corruption simulations отдельно.
GUI: edit→cancel; concurrent edit→conflict→reload; add/remove link;
sign/annul с явным подтверждением; readonly после подписи.

**Готово:** WPF не содержит правил типов или SQL, серверные инварианты действуют
при прямом Application вызове, свойства/содержимое не расходятся после отказа.

## Организация исходников во время миграции

Текущее задание пользователя по всем проектам `src`: выполнить
[группировку исходников](source-layout.md), обновить ссылки и проверить сборку,
затем продолжить текущий этап. Это не изменение порядка B00–B20 и не разрешение
на отложенное разделение Git/submodules. Новую логику размещать в этих группах.

## 17. B12 — редактирование страниц, undo и аннотации

**Основа:** L12; ImageModel/PageModel, Undo/*, TIFF/PDF annotations/StampModel.
Зависимости: B10/B11 и спроектированный save protocol B13.01.

**Логика B12.01:**

Полные page/undo/coordinate source paths, B13 save seam, ресурсы и последовательность:
[Document editing assignment](features/document-editing-assignment.md).

1. Создать независимую editing session с source identity/revision, page graph,
   operations journal и dirty state. Рабочая копия имеет владельца; исходный
   файл не меняется до подтверждённого сохранения.
2. Перенести порядок/insert/delete/restore/rotate/flip/crop/selection и
   selected pages. Единицы координат, DPI и поворот описать явно; transform
   selection не должен дважды примениться при export/save.
3. Undo/redo целого действия с ограниченной памятью/дисковым spill при
   необходимости, ветка redo сбрасывается после нового действия. Не хранить
   полный bitmap всего документа для каждого шага.
4. Запретить destructive edit подписанного/защищённого по реальным permissions;
   разрешённый view rotation остаётся отдельной операцией.

**Логика B12.02:**

Verified binary/encoding/view-output call paths and implementation acceptance:
[Document annotations assignment](features/document-annotations-assignment.md).

5. Парсинг/редактирование/сериализация TIFF-аннотаций, текст/font/цвет/автор/
   visibility и embedded image; не терять неизвестные блоки при passthrough,
   а невозможную конверсию показывать до записи.
   **Заметки PDF обязательно поддерживают те же сценарии управления, что TIF**:
   создание/редактирование/перемещение/resize/удаление/видимость/undo/redo и
   сохранение с повторным открытием; общий MVVM, отдельный native PDF adapter.
   [Контракт](features/document-annotations-assignment.md#обязательное-управление-заметками-pdf-и-tif).
6. Штампы/ДСП: DB identity/геометрия/права, видимый слой и selected save policy
   keep/burn/remove. Видимость чужого слоя не разрешает его физическое удаление.
7. PDF transform/save capabilities исследовать отдельно. Выбор permissive
   библиотеки записи — после license/fidelity/performance сравнения; preview
   библиотека не обосновывает выбор полного редактора.
8. Dirty guard для смены документа, закрытия и внешнего update: save/discard/
   cancel; ошибка сохранения оставляет editing session доступной.

**Тесты:** undo/redo композиции разных операций, пустой/последний page,
неравный DPI, 90/180/270 rotation, crop boundaries, signed edit denied,
unknown annotation blocks, Unicode/font, авторские visibility, cancel worker.
Независимый reader повторно открывает сохранённый результат; сравнить pixels,
page order, tags, PDF text и ресурсы. GUI: серия операций→undo→redo→discard;
сохранить и заново открыть; закрыть во время обработки.
**Готово:** fidelity подтверждена, исходник цел, память ограничена,
read-only preview не называется editor parity.

## 18. B13 — протокол сохранения, импорт, merge и delete

Сохранение/validation electronic web forms должно работать с современным browser
adapter B10; desktop/web selection exchange использует B09 HTTP session protocol,
а не прямой вызов desktop/DB команд из страницы.

**Основа:** L13; Save*Component, AddDBDocDialog, DocImageDALC,
`sp_ИзображенияДокументов_InsUpd`, MergeDocsDialog, delete procedures.

**Сначала ADR B13.01/a:**

Обязательные phase boundaries, source receipts и задания дальнейшей реализации:
[Save protocol ADR 0007](adr/0007-document-save-protocol.md) и
[Document save assignment](features/document-save-assignment.md).
[Fax acquisition и исходная association-цепочка](features/document-save-fax-assignment.md)
— обязательное дополнение перед этим route adapter, включая ограничения stand/native.
[Замена существующих печатных форм](features/document-save-printed-replacement-assignment.md)
— capture всех прежних изображений, editor ownership и точная история замены.

[Явное завершение частичного сохранения на стенде](features/document-save-completion-continuation-assignment.md)
— новая review/approval без повторной отправки файла и без native retry workflow.

[Trusted fax fixture composition](features/document-save-fax-fixtures-assignment.md)
— inspected source provisioning, повтор только чтением и конечное runtime shutdown.

[Неархивированный редактор acquisition](features/document-save-acquisition-editing-assignment.md)
— отдельная source authority без фиктивных архивных IDs, общий graph/output owner.

1. Описать границы client temp → archive Temp → DB transaction → server file
   operation → metadata/links/persons → post-save work/message/navigation.
   Для каждого шага: владелец, commit point, повтор, probe результата, cleanup.
2. Выделить исходы NotStarted/Prepared/Committed/Rejected/OutcomeUnknown;
   не переводить сетевой timeout в «ничего не записано» без проверки.
3. Обосновать recovery metadata без изменения схемы: существующие ID/receipt
   и, если нужен, приватный локальный журнал операции. Запись журнала не даёт
   автоматически idempotency старой server procedure. Поиск результата должен
   иметь достоверную идентичность; иначе нужен явный ручной reconciliation.
4. Компенсация разрешена только для созданных этой операцией объектов с
   проверенной принадлежностью. Не удалять «похожий» файл/документ при ошибке.

**Реализация B13.01:**

5. Создание нового документа; новое изображение/версия; замена существующего;
   добавление EForm/печатной формы; main image; копирование в другой документ.
   Выход — receipt с фактически созданными IDs и завершёнными фазами.
6. Локальные JPEG/PNG/другие поддерживаемые форматы до сохранения конвертировать
   к TIF/PDF; проверить формат по содержимому, page count/fidelity, не только
   расширение. Отмена conversion не создаёт пустую DB-запись.
7. Перенести проверки type/name/number/date/person/country, шаблон/prefs,
   duplicate fax save, исходные ограничения подписей/printed form/local archive.
8. Post-save add-to-work/links/message/open/CreateEForm выполнять через готовые
   B04/B06/B11 use cases; ошибка позднего шага не маскируется под неудачу всего
   уже сохранённого документа. Не отправлять сообщение повторно при reload.

**Реализация B13.02:**

9. Merge: явный surviving ID, preview всех переносимых ссылок/images/data/
   memberships/messages/signatures, предупреждения о конфликте форм/типов,
   права обоих документов, транзакционные границы исходной server операции.
10. Delete document/image/form — отдельные действия и подтверждения captured
   targets. Сохранить запреты на main/signed/последнее содержимое по установленным
   правилам и DIV-013/014. Не вызывать отсутствующую master procedure «на пробу».
11. Повторный запуск после crash на каждой границе: определить completed/partial/
   unknown, восстановить безопасное состояние и показать действие пользователя.

**Тесты:** fault injection до/после каждой DB/file фазы, disk full/SMB loss,
permission denial, duplicate submit, cancel, crash/restart, lost response after
commit, stale source, conversion corruption, два save одного source. Проверять
сохранность оригинала и отсутствие выдаваемого неполного результата.
GUI: новый→save→open; replace signed denied; cancel; unknown outcome и reload;
merge forms conflict; delete confirmation target. Только synthetic stand.

**Готово:** определены и проверены все частичные исходы; нет обещания общей
SQL/filesystem атомарности. Production server-file procedures имеют отдельный
adapter/evidence; при недоступности симуляция явно указана.

## 19. B14 — единый вывод и сохранение на диск

Независимый срез анализа и чистого планирования вывода выделен второму агенту:
[детализированное задание и исключительные границы файлов](tasks/second-agent-b14-output-planning.md).
Он не выполняет транспорт/DB side effects и не завершает B14; общую интеграцию,
визуал и тестовую фазу после логики этапа выполняет основной агент после review/merge.

**Основа:** L14; SendDocumentsOut, SendDocumentsFromArchiveDialog,
DocumentModelToSend/ItemToSend, SendRightsHolder/DocImageToSendDALC.
Зависимости: B05/B10/B12 и готовые file ownership/contracts B13.

**Логика B14.01:**

1. `OutputSelection`/`OutputPlan`: документы, варианты, порядок, страницы/
   фрагмент, format, annotations/stamps policy, target name и причина выдачи.
   UI редактирует draft, Application валидирует snapshot и permissions.
2. Переиспользовать один bounded imaging pipeline для Disk/Email/Print,
   но сохранить разные transport rights и audit/receipt. Только разрешённые
   изображения; revoke непосредственно перед внешним выпуском.
3. SavePart/SaveSelected/несколько документов/связанные документы/локальные
   файлы/имена и коллизии; чётко определить replace/skip/cancel без потери файла.
4. Подготовить результат во временном месте; публиковать законченный файл,
   явно отмечать частично завершённый пакет. Не заявлять атомарность набора
   файлов на разных томах без протокола.
5. Сохранение параметров изображений для дальнейшего вывода — отдельный use case,
   с владелец/CAS/ошибка, без автоматической отправки после сохранения settings.

**Проверки:** mixed rights, no pages, order, filename collision, locked target,
disk full, cancel, huge document, fidelity/повторное открытие, cleanup.
GUI: выбранные страницы и preview; запрет выдачи; overwrite confirm/cancel;
batch partial receipt. **Готово:** оригинал не изменён, результат и DB-аудит
соответствуют реально выполненному действию, output не буферизуется весь в UI.

## 20. B15 — EWS/почта и переписка

**Основа:** L15; CreateEmailControl, LogEmailDALC, VariantListItem conversations,
DocControl EWS subscriptions и ContextMode.Mails. Зависимости: B14/B05/B07.

**Логика B15.01:**

1. Проследить выбор отправителя и helper временного primary address; определить,
   нужен ли этот внешний account mutation в production. Не менять аккаунт
   на стенде без отдельного разрешения. Fake сохраняет только установленный
   контракт compose/send, а не выдуманную административную возможность.
2. `MailDraft` и `IMailTransport`: sender/recipients/subject/body, attachment
   descriptors/owned streams, correlation, deadline и send receipt. Body не
   попадает в диагностический log. Бизнес-аудит исходной БД исследовать отдельно.
3. Подготовка/валидация всех вложений → журнал намерения согласно DB-контракту
   → один send → reconciliation UID/ConversationId/ItemId. Lost response
   оставляет Unknown, не вызывает автоматический повтор письма.
4. EWS subscription ownership/reconnect и история переписки по текущему
   оператору; сообщения/attachments грузятся по запросу, не всем деревом сразу.
5. Подключить senddocs IPC, reply/forward если реально доступны, Mails context,
   fax MarkResend и cleanup только после установленного исхода.

**Проверки:** invalid/no recipients/subject/attachments, access revoked,
attachment failure before send, accepted-but-response-lost, quota, timeout,
duplicate event, reconnect, account restore failure если такой контракт сохранён.
GUI: compose→cancel→send fake→receipt; неизвестный исход; conversation lazy load.
Production только с выделенным test mailbox/тестовыми адресатами и явным доступом.
**Готово:** симулятор не заявляется реальной почтой; нет двойной отправки из retry,
внешние ссылки/attachments не обходят права и cleanup не уничтожает retry source.

## 21. B16 — печать, формы и UDC/PDF24

**Основа:** L16; On_Print/On_PrintDoc/Return/Reprint, DocPrintDialog,
PrintDataDALC/LogPrintDALC, UDC handler. Зависимости B10/B14 и B13 для возврата.

**Логика B16.01:**

1. `PrintRequest` для image/document/EForm: страницы/порядок/фрагмент, копии,
   printer, orientation/fit/original, поля, annotations, причина, selected forms.
2. `IPrintAdapter`: prepare/submit/status/cancel capabilities, отдельный job ID
   и статус Submitted против физически напечатано. Не повторять uncertain job
   вслепую; решение о расхождении с legacy Print(false) сначала записать в DIV.
3. Preview и printer settings lazy, привязка параметров формы/пользователя;
   UI не вызывает драйвер/COM/GDI синхронно. Apartment/lifetime Windows adapter
   документировать; зависший driver ограничивать изоляцией/deadline.
4. EForm rendering и выбор формы, имя/язык/версии шаблонов; output поступает
   в тот же print workflow с установленными правами и журналом.
5. UDC adapter принимает фактический filename/metadata/callback, проверяет
   doc/image/type, дубликаты и полноту output; возврат сохраняет через B13,
   открывает правильное существующее окно или Return. Reprint имеет отдельный intent.
6. PDF24 stand adapter эмулирует согласованный output workflow и выдаёт test
   artifact. Не выдавать его за UDC API или подтверждение реального принтера.

**Проверки:** page sequence/copies/DPI/fit/crop/annotations, invalid/no printer,
driver failure, accepted/unknown/cancel, duplicate UDC output, malformed name,
wrong doc/type, отказ сохранения output. GUI: preview→print fake/PDF24→return;
выбор EForm, Reprint, закрытие окна во время работы. Независимо открыть output.
**Готово:** журнал обозначает реальный этап, transport retries не дают скрытых
дублей, production UDC/spooler ограничения документированы.

## 22. B17 — системные папки и acquisition

**Основа:** L17; ImageReader/ScanReader, SystemFolderNode/ScanerNode,
TextProcessor.ParseScanInfo, file watchers, пустые ScanNewCurrentDoc/SelectScanner.
Зависимости B10/B13/B07.

**Логика B17.01:**

1. `IIncomingFileSource`: перечисление страниц метаданных и события,
   идентичность файла/изменения, дата scan info против filesystem date,
   фильтр форматов и scoped directory. Сортировать эффективно, не вставлять
   каждый файл линейным поиском во все предыдущие.
2. Очередь event→probe→ready: файл может быть занят/дописываться/переименован.
   Watcher overflow и потеря события требуют ограниченной сверки каталога,
   дубликат не запускает второй импорт. Повтор — deadline/backoff в owning
   workflow, не бесконечный UI timer.
3. UI SystemFolder/Scaner: lazy list/preview, исчезнувший файл, refresh,
   выбор нескольких файлов и сохранение через B13. Конверсия только перед
   DB persistence; оригинальный локальный файл не удаляется при отказе.
4. Для реального scanner acquisition сначала установить доступный протокол
   по оборудованию/интеграции. В исходнике рабочей реализации нет; оформить
   восстановление как DIV/replacement spec. Simulator выдаёт последовательность
   страниц/ошибок/cancel; неизвестный hardware contract остаётся открытым.
5. New scan vs add to current document: captured target, запрет signed edit,
   order/multi-page/duplex если подтверждены contract, resource cleanup.

**Проверки:** неполный файл, lock, rename/delete, одинаковое имя другой версии,
overflow, mixed extensions, неправильная дата/metadata, inaccessible folder,
cancel after page N, device disconnect, огромный каталог. GUI: появление файла,
готовность→preview→import; отмена оставляет source. **Готово:** scanner simulation
отделена от подтверждённой поддержки устройства, no silent partial import.

## 23. B18 — полный цикл факсов

**Основа:** L18; FaxNodes/Fax*DALC/PropertiesFaxDialog/FaxItem,
SaveFaxIn/Out components, UDP 12, `master.dbo.sp_SendFax`.
Зависимости B06/B07/B10/B13/B14; почтовый resend использует B15.

**Логика B18.01:**

1. Выписать direction/status/прочитано/unsaved/spam/resend и переходы,
   формат имени/папки и доступ оператора. Не использовать один enum «отправлен»
   для всех транспортов и сохранять DIV-010/021 в поисковых интеграциях.
2. Folder/list provider и file locator: папка БД без доступного FaxPath,
   запись раньше файла/файл раньше записи, lazy paging/preview и stale context.
3. Properties/description/spam/прочтение/пересылка: dedicated use cases,
   captured IDs, permissions и receipt. Исключить повтор side effect по duplicate UDP.
4. Save to archive через B13, original fax association/contact creation,
   duplicate already-saved guard, prefill сообщения/адресата согласно source.
5. Fax sender adapter: server contract, test simulator, submit/status/unknown,
   cancellation limits и audit. Не вызывать master sender на реальные номера
   как способ проверки наличия процедуры.

**Проверки:** все переходы status/direction, mixed rights, поздний файл,
spam toggle, duplicate save, resend accepted/unknown, malformed notification,
SQL/file disagreement, reconnect. GUI: FaxIn/FaxOut, unsaved filter,
properties→spam→save→open archive, fake resend. **Готово:** состояние/fax link/
контакт/журнал согласованы; live telephony подтверждается отдельно.

## 24. B19 — настройки, клавиатура и узнаваемый интерфейс

**Основа:** L19; Settings/*, Options, HotKeys, MainForm/SubForm menus и Help.
Выполнять по мере появления окон, сводное закрытие — макроэтап 11.
Это сквозная регрессия уже воспроизведённых окон, а не разрешение перенести
mandatory legacy visual composition на конец миграции. Текущие feature stages
должны иметь правильную композицию до собственной GUI acceptance.

**Логика B19.01:**

1. Реестр settings: key/type/default/источник/scope/read/write/affected workflow;
   person vs operator vs machine vs window. Изменение настроек публикует событие
   владельцам и отменяет только реально obsolete loads.
2. Перенести язык RU/EN/ET, форматирование, SQL-caption fallback, колонки,
   сортировки/группы/даты, image/page position, printer/output preferences,
   показ/прочтение сообщений, подтверждения, ссылки и fax filters.
3. Единая команда/capability для toolbar/menu/keyboard/context menu/IPC;
   не дублировать бизнес-ветки в code-behind. ContextMode.None безопасен.
4. Сохранить дерево слева, список/карточку/просмотр, группировку действий,
   важные последовательности диалогов и положение InfoGrid. Существенные
   замены control документировать в feature-карточке, визуальные DIV — в реестре.
5. UIA IDs, keyboard-only, focus после закрытия dialog, DPI 100/150/200%,
   high contrast/обрезка длинных строк/empty/error/busy/progress. Virtualization
   не отключается из-за внешнего ScrollViewer или grouping без проверки.
6. Web/help/clipboard/external URI — interface/adapters, безопасное владение
   web view и ограничение навигации. Не вводить WinForms-host control в новый UI.

**Проверки:** settings roundtrip/default/malformed/upgrade/cancel, locale/time,
горячие клавиши всех активных contexts, single/multiple/no selection, DPI,
несколько окон. GUI screenshot checkpoints legacy/new на одинаковом сценарии;
изображения остаются вне Git, отчёт содержит путь и оценку различий.
**Готово:** 80 главных команд и дополнительные входы получили реализацию или
явно обоснованный статус, UI замена не скрыла недостающий business workflow.

## 25. B20 — приёмка и поставка

**Зависимости:** все обязательные сценарии реестра, включая открытые остатки
B00/B01/B02/B05; successful compilation не является условием готовности продукта.

**Задания B20.01:**

1. Сопоставить source → contract → implementation → tests → runtime evidence
   для каждой области/команды/контекста/внешнего входа. Ни одна Planned/InProgress
   строка не скрывается суммарным числом тестов. Все DIV имеют проверку или
   явно принятый предел. Отдельно documented disabled legacy functionality.
2. Выполнить SQL Server 2008 R2 runtime с реальным provider/driver/auth и
   representational data: reads/writes/transactions/cancel/errors/procedures,
   isolation/concurrency, date/text/collation, TLS и права обычного оператора.
3. Production-contract checks: архивы/репликация/сохранение, EForm, UDC,
   test mailbox EWS, scanner, fax. При невозможности проверки не объявлять
   полную готовность; отдельный перечень ограничения/владелец/условие закрытия.
4. Legacy coexistence: одна изменяемая запись двумя клиентами, rights revoke,
   saved-query совместимость нового атрибута position, message notifications,
   file version conflicts. Откат приложения не откатывает документы автоматически.
5. Нагрузочный/длительный прогон: compressed ~100 MB TIFF, PDF corpus,
   много документов/папок/сообщений, notification bursts, slow SQL/SMB,
   окно active/inactive, repeated open/close/worker restart. Метрики elapsed,
   p95 response where meaningful, parent+worker memory/handles/temp, cleanup.
6. Поставка: воспроизводимый Release package, native architecture, notices/
   licenses/SBOM, конфигурация без секретов, application logs, migration of user
   settings, fresh-install/upgrade/uninstall и возврат прежнего бинарного пакета.
   Установка driver/firewall/account изменения требуют отдельного разрешения.
7. Runbook: диагностика correlation ID, неизвестный outcome, зависший worker,
   temp recovery, недоступная БД/архив/почта, поддержка старого клиента,
   backup/restore ответственности. Не включать schema migration в установщик.

**Готово:** воспроизводимые результаты, пригодный пакет и проверенный rollback;
пользователь видит точно, что проверено, что симулировано, что не проверено.
Performance thresholds измерены и закреплены до регрессионного сравнения,
а не подогнаны после неудачного прогона.

## 26. Общая матрица приёмки каждой области

После завершения логики области заполнить строки, применимые к её контракту.
Не писать тест, который повторяет implementation expression вместо проверки
наблюдаемого результата на независимых данных.

| Уровень | Обязательные свидетельства |
| --- | --- |
| Domain | Инварианты/границы/NULL/пустые значения/AND-OR/права/переходы |
| Application | Успех, business refusal, cancel/deadline, partial/unknown outcome, no duplicate |
| Provider | Mapping, owner isolation, параметры, transaction/rollback, recheck rights, concurrency |
| Contract/simulator | Те же результаты портов, fault injection, отдельные ограничения симуляции |
| Controller | Captured target, очередь/backpressure, stale read, invalidated confirmation, shutdown |
| GUI simulator | Важные mouse/keyboard сценарии, ожидаемый результат, снимки checkpoints и ошибка |
| Performance | Только значимые hot paths: corpus, machine, elapsed/memory/handles, сравнение |
| Legacy runtime | Одинаковые данные/действия, фактический результат и принятые DIV; отдельно от stand |

GUI-сценарий записывает имя, исходные данные, важные действия, ожидаемый результат,
checkpoint, PASS/FAIL и неожиданные dialogs. Автоматизация взаимодействует только
со своим тестовым процессом; semantic UIA предпочтительна. Координаты — явно
записанный fallback. Скриншоты/логи/корпусы не коммитить автоматически.

SQL fixtures работают с synthetic stand, исходными triggers и rollback-only
DML, если это позволяет контракт. Процедура с внешними side effects не становится
безопасной только потому, что клиент начал SQL transaction. Для неё нужен fake
или специально изолированный integration scenario.

## 27. Формат отчёта и контроль перехода

Для каждого Bxx.yy в feature-карточке поддерживать:

```text
Legacy revision + files/methods + active/disabled source path
Input / result / permissions / settings / side effects / DB dependencies
Domain / Application / provider / controller / view / simulator ownership
Transactions / cancellation / unknown outcome / resource cleanup
Implementation complete? Tests pending? GUI pending? Known failures?
DIV references (one registry), production and SQL2008R2 limitations
Commands executed, outcomes, artifact paths, next scenario
```

В CSV поля Implementation/Tests/Evidence/ParityEvidence содержат реальные пути
репозитория. Название класса/метода и фраза «build passed» не являются путями.
ParityEvidence заполняется только фактическим сравнением с legacy.
Отсутствующий тест не обозначать ссылкой на предполагаемый будущий файл.

Контроль после изменения плана:

```powershell
.\tools\Test-DocViewMigrationPlan.ps1
```

Сборка и проверки конкретного этапа запускаются отдельно:

```powershell
dotnet build '.\Архив документов.sln' -c Release --no-restore -m:1 -v quiet
# Далее профильные test/GUI команды из feature-карточки текущей области.
```

Ни одна из этих инструкций не возвращает schema/column guard в build.
При миграции сначала завершить логику области, затем тесты/GUI/отладку;
новый полный прогон выполнять по реальной необходимости, не после каждого
изменения комментария. После проверки — локальный коммит и следующий готовый
этап без ожидания обычного подтверждения пользователя.

## 28. Обязательные аудиты после B20

После завершения B20, до окончательного закрытия миграции выполнить
[детальное задание полного UI-аудита и профилирования тяжёлых сценариев](audits/post-b20-ui-performance-plan.md).
Порядок: инвентаризация всех окон/состояний → сверка с исходниками и runtime legacy →
исправления макетов → конечные GUI-регрессии; затем baseline тяжёлых сценариев →
профилирование → оптимизация → повторные замеры и отчёт.
Максимальное визуальное воспроизведение в выбранном стеке обязательно; пиксельные
смещения/дефекты legacy не копируются. Текущий ориентир 80% не является критерием
завершения заключительного аудита. Два статуса аудита ведутся в указанном задании.
