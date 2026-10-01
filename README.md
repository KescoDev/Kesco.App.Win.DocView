# DocView

Новая реализация на C# / .NET 10 / WPF без XAML и WinForms. Первый рабочий
сценарий: дерево рабочих папок, постраничный список документов, карточка
реквизитов, просмотр основного PDF/TIFF, страницы, поворот, масштаб и отмена.
Доступны [создание собственных рабочих папок](docs/features/folder-create.md) и
[переименование](docs/features/folder-rename.md), а также
[удаление поддерева](docs/features/folder-delete.md) и
[перенос/порядок папок](docs/features/folder-move.md), с контроллерами MVC и проверками прав.
Декодирование выполняется в отдельном процессе. Доступ к БД: ADO.NET + Dapper,
соединения и обработка ошибок вынесены в отдельную сборку DocView.DataAccess.

Разработка: `C:\docView_migration\docView`, локальная ветка
`codex/docview-rewrite`. Эталон: `C:\docView_migration\docView_old`.
Промежуточные ветки не публикуются на GitHub.

```powershell
dotnet build '.\Архив документов.sln'
dotnet test '.\tests\DocView.Tests\DocView.Tests.csproj'
.\src\DocView.Presentation.Wpf\bin\Debug\net10.0-windows\DocView.Presentation.Wpf.exe --demo
.\tools\Invoke-DocViewUi.ps1 -Action self-test
.\tools\Test-DocViewArchive.ps1
```

Каждая обычная сборка выполняет [быстрый контроль схемы БД](tools/DocView.SchemaGuard/README.md)
по закреплённому отпечатку исходного импорта: около 1 секунды на этом стенде.
Полная сверка DDL доступна отдельной командой `DocView.SchemaGuard.dll --full`.
Недоступная БД, изменённый снимок или расхождение метаданных останавливают сборку.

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
Отправка сообщений находится в реализации B06.02.
Изменение документов, полный поиск, печать,
сканирование и почта ещё не реализованы.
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
