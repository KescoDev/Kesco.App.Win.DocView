# Организация исходников

Задание пользователя от 03.10.2026: сгруппировать исходники во всех проектах
верхнего уровня `src`. Частичный класс и `Type.*.cs` находятся в одной папке
с именем класса. Остальные контракты, модели и реализации сгруппированы по
функциональным областям внутри прежней сборки. Уже существующие Diagnostics
и Assets сохраняют назначение. Program.cs и AssemblyInfo.cs могут оставаться
в корне; проектные файлы, конфигурация и README также остаются на своих местах.

Это изменение физической структуры исходников, а не разделение Git-репозиториев,
переписывание истории, изменение public API или пространств имён. При добавлении
новых файлов использовать текущую группу, сохраняя границы слоёв. Например:

```text
src/DocView.Application/CatalogBrowser/
    CatalogBrowser.cs
    CatalogBrowser.PrintedForms.cs
    CatalogBrowser.SearchEmployees.cs
    CatalogBrowser.SearchPersons.cs
    CatalogBrowser.Storages.cs
```

## Карта групп

| Проект | Основные группы |
| --- | --- |
| Application | Archive, CatalogBrowser, Content, DocumentEditingSession, DocumentSave, DocumentProperties, DocumentLinks, DocumentRights, Folders, Messages, Notifications, Search, Signatures, Work, Workspace, ElectronicForms, WebSelection, Diagnostics |
| Domain | Archive, Catalog, Content, DocumentEditingState, DocumentSave, DocumentProperties, DocumentLinks, Folders, Messages, Search, Signatures, Work, Workspace |
| DataAccess | Contracts, SqlServer, Configuration |
| Persistence.SqlServer | SqlCatalogStore, SqlFolderRuleStore, SqlSharedFolderStore, FolderRuleSql; остальные файлы по функциональным областям |
| Presentation.Core | CatalogViewModel, DocumentEditorViewModel, DocumentPropertiesViewModel, FoundSearchViewModel, PreviewViewModel, WorkHistoryViewModel; остальные модели по функциональным областям |
| Presentation.Wpf | MainWindow, DocumentWindow, FoundSearchWindow; остальные диалоги/controls по функциональным областям; Assets без переноса |
| Infrastructure | Logging, Configuration, Browser, Content, DocumentSave, EditingWorkerTransport, ProcessEditingArtifactProvider, ElectronicForms, Notifications, Preferences, Search, WebSelection |
| Imaging | Pdf, Tiff, Wang, WangAnnotationValueWriter, Annotations, Rendering, Preparation, Errors |
| Imaging.Contracts | Annotations, Output, Preparation, PrivateFiles, Rendering |
| Imaging.Rasterization | Annotations |
| Imaging.Worker | Annotations, Output, Preparation, PrivateFiles; Program — точка композиции |
| Browser.Contracts / Browser.Host / Browser.Wpf | Protocol / Hosting / Controls |
| Simulation | SimulatedArchiveReader, SimulatedCatalogStore, SimulatedFoundSearchStore, SimulatedSubstitutionArchive; остальные симуляторы по функциональным областям |

Пустые неотслеживаемые каталоги от отложенных экспериментов не становятся новыми
проектами и не включаются в решение в рамках этого задания.

## Порядок и проверка

1. Зафиксировать текущую функциональную правку отдельно от перемещения.
2. До переноса проверить все абсолютные пути внутри нового `src`, отсутствие
   конфликтов назначения и составить карту старый→новый с SHA-256 каждого файла.
3. Переместить только выбранные исходники. Сверить хеши, количество файлов и
   co-location всех частей классов; обновить реальные ссылки в docs, реестре,
   README и инструментах. SDK compile globs продолжают собирать те же типы.
4. Проверить форматирование, Release build, зависимости слоёв и согласованность
   migration plan. Не запускать проверки схемы/колонок БД. Не создавать новые
   зеркальные тесты для перемещения файлов и не заявлять GUI parity по сборке.
5. Локальный коммит, затем немедленно продолжить B12 согласно детальному заданию.

Перемещены 517 файлов в 15 проектах; SHA-256 каждого исходника совпал до/после
переноса. Пространства имён и состав сборок сохранены. Обновлены 30 строк
implementation registry. Release build: 0 warnings/errors; `dotnet format` по
`src` с `--verify-no-changes` прошёл; 4 ArchitectureTests PASS, 0 FAIL/SKIP.
Проверены 191 локальная Markdown-ссылка и согласованность migration plan
(42 сценария/21 область; это не проверка полноты). Этап B12 остаётся InProgress.
