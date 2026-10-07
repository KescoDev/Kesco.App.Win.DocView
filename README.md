# DocView

Текущий increment A-DEV-06 поиска/выбора/закрытия:
[handoff](docs/audits/agent-a-search-workflow-handoff.md). Реализация и переносимые
регрессии и connected synthetic GUI проверены. [A06-R1/R2 corrections](docs/audits/agent-a-search-workflow-corrections.md)
проверены 47/47 affected regressions и owner/child GUI; review координатора ожидается,
исторический F06 остаётся открытым.

Новая реализация на C# / .NET 10 / WPF без XAML и WinForms. Первый рабочий
сценарий: дерево рабочих папок, постраничный список документов, карточка
реквизитов, просмотр основного PDF/TIFF, страницы, поворот, масштаб и отмена.
Доступны [создание собственных рабочих папок](docs/features/folder-create.md) и
[переименование](docs/features/folder-rename.md), а также
[удаление поддерева](docs/features/folder-delete.md) и
[перенос/порядок папок](docs/features/folder-move.md), с переносимыми ViewModels (MVVM) и проверками прав.
Декодирование выполняется в отдельном процессе. Доступ к БД: ADO.NET + Dapper,
соединения и обработка ошибок вынесены в отдельную сборку DocView.DataAccess.

Разработка: `C:\docView_migration\docView`, ветка А `codex/agent-a-development`.
Эталон: `C:\docView_migration\docView_old`.
Текущее поручение — [Agent A START HERE](docs/codex-prompts/agent-a/00-START-HERE.md).
По последней команде пользователя результат полностью завершённого задания
публикуется только в свою указанную ветку; затем её новые коммиты проверяются
каждые 15 минут. Во время выполнения задания GitHub не опрашивается.

```powershell
dotnet build '.\Архив документов.sln'
dotnet test '.\tests\DocView.Tests\DocView.Tests.csproj'
.\src\DocView.Presentation.Wpf\bin\Debug\net10.0-windows\DocView.Presentation.Wpf.exe --demo
.\tools\Invoke-DocViewUi.ps1 -Action self-test
.\tools\Test-DocViewArchive.ps1
```

Проверки схемы и колонок исключены из сборочных операций (restore/build/publish).
Полная проверка схемы отключена. [Инструмент колонок](tools/DocView.SchemaGuard/README.md)
сохранён только для отдельно запрошенного ручного запуска; обычная сборка к БД
для этих проверок не обращается.

`--demo` включает отдельный адаптер с синтетическими данными. Без аргумента
приложение читает локальный SQL Server с Windows-аутентификацией. На стенде
созданы 3 тестовых сотрудника и 140 документов; текущему Windows-входу доступны
138 документов оператора. Автоматического перехода на симулятор нет.
Состав и восстановление набора: [тестовые данные БД](docs/test-stand-data.md).

К шести тестовым документам подключены синтетические PDF/TIFF. Проверка окна:
`tools/Test-DocViewPreview.ps1`; [возможности и ограничения просмотра](docs/features/document-preview.md).
Дополнительно DV-TEST-119 содержит сжатый TIFF 116,7 МБ / 200 страниц;
`Test-DocViewPreview.ps1 -Stress` проверяет его в окне. Доступны ввод номера и
прямые переходы на первую/последнюю страницу. [Нагрузочный замер](docs/performance/tiff-100mb.md).
Доступны [добавление одного документа в работу и просмотр расположений](docs/features/document-work.md)
с точечным чтением по коду, [пакетные изменения расположений и завершение работы](docs/features/work-batch.md)
с явным выбором прочтения сообщений и [историей undo/redo](docs/features/work-history.md).
По решению пользователя от 01.10.2026 история отменяет целое действие и все
затронутые расположения; [реестр расхождений с legacy](docs/legacy-divergences.md).
Доступны [просмотр сообщений и счётчики рабочих папок](docs/features/messages.md)
через отдельный read-only запрос. [Ручное read/unread и автопрочтение](docs/features/message-read.md)
используют очередь записи и общую историю; задержка SQL по умолчанию — 5 секунд.
Менеджер [списков рассылки](docs/features/message-send.md) позволяет создавать и
редактировать свои списки, управлять общим доступом и просматривать доступные чужие.
Отправка сообщений и B08-поиск реализованы в поддерживаемых адаптерах.
B10–B12 включают веб-формы, свойства, подписи и редактор PDF/TIFF; B13-сохранение
остаётся InProgress. Доступны отдельные стендовые save-сценарии, но наличие кода
не доказывает GUI-приёмку или production parity. Печать, сканирование и внешняя
почта относятся к последующим этапам/недоступным интеграциям.
Актуальный охват и ограничения каждого сценария: [реестр миграции](docs/migration-progress.csv),
[B13 progress](docs/features/document-save-progress.md) и
[текущий аудит серверных контрактов](docs/audits/dataaccess-current-disposition.md).
Текущая приёмка поддерживаемого save-среза: [Agent A B13](docs/features/agent-a-b13-validation.md).
Запуск отдельного стенда: `--demo-save` или `--demo-save-unc`, без native SQL.
GUI: `tools/Test-DocViewSave.ps1` (`-Unc`, `-Fax`); подробные acceptance tests
требуют явного `DOCVIEW_TEST_SAVE_STAND=1` и существующего маркированного архива.
Совместимость с SQL Server 2008 R2 требует отдельного
испытания. Реализованная область и проверки: [рабочий архив](docs/features/workspace-browser.md).

Правила: [AGENTS.md](AGENTS.md). Анализ, архитектура, состояние стенда и отчёт
импорта: [docs/README.md](docs/README.md). Скриншоты, UI Automation, мышь и
клавиатура: [tools/README.md](tools/README.md).

[Общий план переноса бизнес-логики](docs/migration-plan.md) задаёт порядок,
зависимости, критерии завершения и ещё не реализованные области.

Локальная Release-сборка с worker и лицензиями (требует .NET 10 x64):

```powershell
dotnet publish src/DocView.Presentation.Wpf -c Release --self-contained false -o bin/preview-release
.\tools\Test-DocViewPreview.ps1 -Executable .\bin\preview-release\DocView.Presentation.Wpf.exe
```

Доступны [отправка сообщений и списки рассылки](docs/features/message-send.md).
Для реальной SQL-доставки на синтетическом стенде явно запускайте приложение с
`--stand-message-delivery`: адаптер заменяет только отсутствующий master launcher
вызовом существующей процедуры доставки, с проверкой тестового набора и без DDL.
Без этого флага используется production launcher; `--demo` не отправляет наружу.
Все согласованные расхождения: [единый реестр](docs/legacy-divergences.md).
