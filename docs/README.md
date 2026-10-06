# Документация миграции DocView

Текущее задание: [Agent A START HERE](codex-prompts/agent-a/00-START-HERE.md).
[Независимый текущий DataAccess audit](audits/dataaccess-current-disposition.md)
отделяет historical findings, исправления и недоступные native capabilities.

Основной порядок реализации, зависимости и статусы всей известной бизнес-логики:
[сквозной план миграции](migration-plan.md). Перед новым этапом сверять и обновлять
его; [parity-plan.md](parity-plan.md) описывает способы сравнения с legacy.

[Карта исходников](source-layout.md) описывает функциональные папки всех проектов
`src`. [Навигатор правил агента](agent-reference/README.md) содержит подробные
инструкции, вынесенные из постоянного контекста `AGENTS.md`; читать их по задаче.

[Отчёт о фактически используемых сторонних библиотеках](third-party-libraries-report.txt)
содержит версии, назначение и разделение зависимостей приложения, тестов и инструментов.

[Тестовая Windows x64 публикация](deployment-stand.md) описывает single-file
apphosts и общий private .NET runtime; это ранняя упаковка, не полная приёмка B20.

[Текущий B13 save/recovery](features/document-save-progress.md) разделяет уже
реализованную логику, оставшиеся adapters/visual/tests и production master gates.
После supported-capability B12 приёмки миграция продолжается по этому заданию.
[Приватное хранилище каталога симулятора](features/document-save-private-catalog-assignment.md)
задаёт текущий технический срез; логика идентификаторов/прав и полная B13-приёмка
остаются отдельной следующей работой.

[Сохранение выбранных страниц и остатка](features/document-save-subset-assignment.md)
описывает единый снимок, отдельное владение файлами и исходный full RPC;
подготовка остатка не означает право на автоматическую замену источника.

[A-DEV-01 desktop assignment](features/agent-a-b13-subset-desktop-assignment.md),
[проверки](features/agent-a-b13-subset-desktop-validation.md) и
[текущий handoff](audits/agent-a-main-development-handoff.md) описывают новый
standalone UI выбора страниц, остатка, независимой копии и точного восстановления.
[Кандидаты новых форм](ui-handoff/agent-a-ready-forms.md) не расширяют резерв Б.

[A-DEV-02 existing rendition / printed replacement](features/agent-a-existing-rendition-desktop-assignment.md),
[проверки](features/agent-a-existing-rendition-desktop-validation.md) и
[handoff](audits/agent-a-existing-rendition-desktop-handoff.md) описывают local
import в документ actual complete receipt, явную замену всех изображений формы,
affected draft review и exact recovery. B13 остаётся InProgress; native gates
и whitelist Б не расширяются.

[A-DEV-03 главный workspace](features/agent-a-main-workspace-assignment.md),
[валидация](features/agent-a-main-workspace-validation.md) и
[handoff](audits/agent-a-main-workspace-handoff.md) описывают compact content,
пять разделителей, manual profile/viewport fitting, ready commands и отдельный
учёт historical resize/SharedAccess flakiness. Резерв 42 views Б не расширяется.

[A-DEV-04 connected image workflow assignment](features/agent-a-image-workflow-assignment.md)
defines the standalone target/edit/save/delete scope. It does not activate
native save/deletion or transfer new forms to B; its historical49-view reserve
is superseded by the active revision5 ownership.
[A-DEV-04 executor handoff](audits/agent-a-image-workflow-handoff.md) records the
connected local/UNC SaveAll/replacement/deletion and exact lost-response recovery,
test receipts, retained source/history, known cold-start limitation and native gates.
[A-DEV-05 composition analysis and implementation order](features/agent-a-workspace-composition-assignment.md)
records the completed available main/child toolbar, upper variants/signatures,
message display facts and bounded local audit-card work; revision5 applies.
[A-DEV-05 executor handoff](audits/agent-a-desktop-completion-handoff.md) records
exact source/test/tool snapshots, scoped tests and leased GUI, ready Views,
retained first failures and open cold/production limitations.

[Аудит DIV/DataAccess-контрактов](audits/div-dataaccess-contracts.md)
содержит нарушения/неподтверждённые границы, индивидуальную инвентаризацию и
source-based задачи восстановления. Предыдущий `StandVerified` не доказывает
соответствие новому ограничению неизменности контрактов DocView ↔ SQL Server.
Текущая передача Agent A: [handoff](audits/agent-a-remediation-handoff.md),
[индивидуальные current verdict](audits/dataaccess-current-disposition.md) и
[B13 acceptance](features/agent-a-b13-validation.md).

Новый DocView разрабатывается с нуля на C# / .NET 10 / WPF без XAML.
Правила поведения устанавливает legacy, архитектурные ограничения —
[AGENTS.md](../AGENTS.md). Выполнен первоначальный анализ и реализован первый
сценарий чтения рабочих папок, списка документов, реквизитов и PDF/TIFF preview. Это промежуточная
реализация; полнота поведения legacy ещё не достигнута.

Сквозная архитектура UI — MVVM с переносимыми командами/состоянием;
[промежуточный аудит](audits/mvvm-intermediate.md) содержит изменения и проверку.
Поддерживается [внутренний ограниченный кэш](features/document-page-cache.md);
полноразмерный кэш сейчас выключен по умолчанию. Управление — конфиг/CLI,
без переключателя в интерфейсе; миниатюры и текущий displayed frame независимы.
Добавлены [создание своих рабочих папок](features/folder-create.md),
[переименование](features/folder-rename.md),
[удаление поддерева с сохранностью архива](features/folder-delete.md) и
[перенос/порядок папок](features/folder-move.md),
[добавление одного документа в работу и его расположения](features/document-work.md),
[пакетные расположения и завершение работы](features/work-batch.md),
[undo/redo целых рабочих действий](features/work-history.md),
[замещения и права рабочих операций](features/substitutions.md),
[исходные отдельные операции общего доступа и частичные результаты](features/shared-grants-pattern-restoration.md),
[исходные операции правил папок и частичные удаления](features/folder-rule-crud-pattern-restoration.md),
[исходные операции подписей, штампов и финансового удаления](features/document-signature-pattern-restoration.md),
[исходный RPC поиска похожих и общий mapper B11/B13](features/document-similar-pattern-restoration.md),
[исходные процедуры дерева и списка каталога](features/catalog-read-pattern-restoration.md),
[исходная навигация каталога и серверные изменения фильтра](features/catalog-resolve-pattern-restoration.md),
[просмотр сообщений и счётчики](features/messages.md),
[ручное и автоматическое прочтение с общей историей](features/message-read.md), а также
[отправка сообщений и списки рассылки B06.02](features/message-send.md) и
[ручная проверка колонок](../tools/DocView.SchemaGuard/README.md): автоматический
вызов при сборке удалён; полная сверка схемы отключена полностью по решению пользователя.

## Рабочие каталоги и Git

- `C:\docView_migration\docView_old` — эталон legacy на
  `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`.
- `C:\docView_migration\docView` — независимый клон для разработки,
  локальная ветка `codex/docview-rewrite`.
- Аннотированный тег `codex-baseline-20260930-125236` опубликован до первого
  изменения и указывает на этот же коммит. Gitlinks всех подмодулей входят в тег.
- Уточнение пользователя: промежуточные ветки на GitHub не отправляются.
  Ветки анализа и новой реализации остаются локальными; промежуточные коммиты
  сохраняются только в локальном репозитории.
- `AGENTS.md` разработки дополнен решениями пользователя и командами UI-тестов.
  Исходники и `AGENTS.md` эталона не редактируются.

Изначально в клоне отсутствовали все 12 подмодулей. Они были загружены в обоих
каталогах на точных gitlink-коммитах; версии не обновлялись на другие ревизии.
Основной репозиторий и подмодули прошли `git fsck --full`. Проверка рабочего
дерева не обнаружила удалённых отслеживаемых файлов, sparse/partial clone
настроек или указателей Git LFS. История основного репозитория содержит
8 коммитов и не является shallow; это история предоставленного импорта,
а не утверждение о наличии всей предшествующей истории разработки.

Адреса подмодулей в локальных `.git/config` настроены на HTTPS-репозитории
организации `KescoDev`. Отслеживаемый `.gitmodules` сохранён; он содержит
исторические SSH-адреса `Postnn`. Изменения локальной авторизации не являются
изменениями исходного кода. При подготовке чистой ветки `codex/docview-rewrite`
legacy-проекты, gitlinks, `.gitmodules` и `_Assemblies` удалены из её рабочего
дерева. Они сохранены в `docView_old`, истории и baseline-теге. Новый код находится
в `src/`; структура папок может отличаться от legacy по уточнению пользователя.

## Материалы

- [Обязательная legacy-компоновка и GUI acceptance](legacy-ui-composition.md) —
  текущая, а не отложенная до B19, визуальная проверка каждой формы.
- [Детализированные задания для агента B00–B20](migration-agent-plan.md) —
  обязательный порядок выполнения всех областей: зависимости, логика, границы
  слоёв, тесты, GUI и критерии завершения.
- [Сквозной анализ legacy B00–B20](legacy-business-analysis.md) — подтверждённые
  цепочки, SQL-побочные эффекты, отключённые функции и открытые вопросы.
- [Реестр исполнения](migration-progress.csv), [согласованные расхождения](legacy-divergences.md)
  и [аудит этапов 0–4](audits/stages-0-4.md).
- [Уведомления B07](features/notifications.md): очереди, клиентские подписки,
  согласованная контрольная сверка и ограничения стенда.
- [Задание B11: реквизиты, связи и подписи](features/document-properties-assignment.md):
  проверенные source paths, атомарная запись, подтверждения и открытые ветки.

- [Анализ legacy](legacy-analysis.md) — проверенные цепочки вызовов,
  зависимости, риски и пределы выводов.
- [Целевая архитектура](architecture.md) — заданные пользователем границы
  и решения, которые ещё требуется согласовать.
- [План проверки поведения](parity-plan.md) — воспроизводимые сценарии,
  ожидаемые эффекты и необходимые уровни тестов.
- [Решение о новой реализации](adr/0001-new-implementation.md).
- [ADO.NET + Dapper и отдельная сборка исполнения БД](adr/0002-data-access.md).
- [Изолированный PDF/TIFF renderer](adr/0003-isolated-imaging.md).
- [Просмотр документов: контракт, ограничения и измерения](features/document-preview.md).
- [TIFF 116,7 МБ / 200 страниц: проверка и оптимизация](performance/tiff-100mb.md).
- [Лицензии imaging-зависимостей](third-party-notices.md).
- [Рабочие папки и карточка реквизитов](features/workspace-browser.md) —
  источники legacy, ограничения, воспроизводимые проверки и результаты.
- [Проверка экспорта БД](database-import-preflight.md) — состав, ошибки
  и зависимости предоставленных SQL-файлов.
- [Результат частичного импорта](database-import-result.md) — созданные объекты
  и точный перечень пропусков.
- [Тестовые сотрудники и документы](test-stand-data.md) — заполнение существующих
  таблиц, Windows-вход, состав набора и переход к рабочим данным.
- [Инструменты UI-тестирования](../tools/README.md) — команды и ограничения.

## Конфигурация стенда

Установлены .NET SDK `10.0.401`, Windows Desktop Runtime `10.0.12`,
Visual Studio 18 Community / MSBuild и reference assemblies .NET Framework
4.7.2. У legacy-библиотеки `Kesco.Lib.Log` отдельная цель — .NET Framework 3.5.

Локальный SQL Server: `localhost`, версия `16.0.1000.6`, Developer Edition.
Windows-аутентификация проверена. Для альтернативного SQL-входа по просьбе
пользователя сохранены User environment variables:

| Переменная | Назначение |
| --- | --- |
| DOCVIEW_SQL_SERVER | Локальный сервер тестовых БД |
| DOCVIEW_SQL_USER | Имя SQL-пользователя |
| DOCVIEW_SQL_PASSWORD | Пароль SQL-пользователя |

Значения секретов в репозитории не хранятся. Уже запущенные процессы могут
не видеть изменения User environment variables; инструментам текущего сеанса
нужно читать их через `Environment.GetEnvironmentVariable(name, "User")`.
Legacy пока не адаптирован к этим переменным: его настройки соединений читаются
через `Kesco.Lib.Win.Options`. Сохранение переменных само по себе не означает
переключение legacy на локальный сервер.

## Проверка сборки эталона

Каноническая команда, запускаемая из `docView_old`:

```powershell
& 'C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe' `
    '.\Архив документов.sln' `
    /restore /p:RestorePackagesConfig=true /p:Configuration=Debug /m
```

Первый запуск восстановил NuGet-пакеты и выявил отсутствие .NET Framework 3.5
для `Kesco.Lib.Log` (`MSB3645`, `MSB3644`). Пользователь разрешил доустановку
зависимостей. После включения NetFx3 повторная авторитетная сборка эталона
завершилась с кодом 0; остались предупреждения legacy-кода.
Временные журналы сборки и установки находятся вне Git.

## Чистое новое решение

`Архив документов.sln` создан заново; текущие сборки и зависимости перечислены
в [архитектуре](architecture.md). Продуктовые проекты не зависят от инструмента
UI Automation. Нет legacy-кода, WinForms, XAML или старых бинарных ссылок.
Пользователь выбрал ADO.NET + Dapper и PDFiumCore + LibTiff.NET в отдельном worker.

```powershell
dotnet build '.\Архив документов.sln'
dotnet test '.\tests\DocView.Tests\DocView.Tests.csproj'
.\tools\Invoke-DocViewUi.ps1 -Action self-test
.\tools\Test-DocViewArchive.ps1
```

Сборка нового решения прошла без ошибок и предупреждений. Синтетический UI-тест
прошёл 11 проверок инструментов автоматизации. Тест стартового окна подтвердил
запуск, UIA-идентификаторы, снимок и штатное закрытие; PNG визуально просмотрены.
Дополнительно проверены навигация, страницы списка, карточка и закрытие нового
окна на синтетических данных; SQL-сценарий после заполнения таблиц проверяет
реальные запросы дерева, списка и карточки тестового оператора. Сравнение со старым
приложением на одинаковых рабочих данных, печать, сканирование и отправка почты
ещё не выполнены. Причина исторического зависания не установлена.

Повторное обновление legacy по просьбе пользователя: `git pull`,
`git submodule sync --recursive`, `git submodule update --init --recursive`
выполнены. `main` остался на cda8bc4; новый удалённый коммит ebb6ae5 находится
в `origin/chore/update-submodule-urls` и меняет адреса подмодулей. Эта ветка
не слита в эталон. Все 12 подмодулей соответствуют gitlinks основной ветки.

Согласованные расхождения бизнес-логики: [единый реестр](legacy-divergences.md).

B08 current evidence: [search validation](features/search-validation.md), [90 criterion matrix](features/search-criterion-matrix.md).


После B20 обязательны [полный аудит визуальных макетов и профилирование тяжёлых
сценариев](audits/post-b20-ui-performance-plan.md), включая исправления и повторные проверки.
