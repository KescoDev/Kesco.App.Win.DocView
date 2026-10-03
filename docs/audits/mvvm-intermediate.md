# Промежуточный MVVM-аудит

Архитектурное решение: [ADR 0006](../adr/0006-portable-mvvm.md).

Назначен пользователем 02.10.2026 после завершения общего логирования, до
продолжения B10. Исходное состояние: `abb9834`, локальная ветка
`codex/docview-rewrite`. Legacy не изменяется. Это архитектурная коррекция
современной реализации, не изменение бизнес-правил legacy и не смена UI на Avalonia.

## Задание перед реализацией

1. Проверить зависимости Domain/Application/Presentation.Core и все группы
   перенесённых окон: архив/каталог, папки/общий доступ/правила, рабочие
   расположения/история, сообщения, поиск/редакторы/справочники, просмотрщик/веб.
2. Сохранить существующие нейтральные состояния и очереди. По уточнению пользователя
   03.10.2026 привести имена типов и файлов состояния к `*ViewModel`, включая partial
   и связанные тесты/документацию. Очередь фоновых уведомлений именовать
   `NotificationCoordinator`, orchestration действий архива без своего observable
   состояния — `ArchiveInteractionService`. Остальные модели владеют состоянием
   окон/редакторов/списков/настроек и получают суффикс ViewModel. Не изменять
   SQL/wire-контракты, business IDs, legacy baseline или виртуализацию ради имён.
3. Вынести правила доступности команд главного окна из WPF в переносимую модель.
   UI передаёт только признаки владения окнами/активности; права и состояние
   рабочих операций проверяются по существующим переносимым моделям.
4. Ввести общий переносимый async-command: CanExecute, явное уведомление,
   наблюдаемая задача, запрет повторного выполнения, отмена/дренирование,
   безопасное состояние ошибки и общий ILogger. Ошибка ICommand.Execute не
   должна превращаться в ненаблюдаемую async-void exception. Не использовать
   CommandManager/таймер для CanExecute.
5. Перенести команды/доступность/ввод страницы просмотрщика и состояние редактора
   имени папки в Core; связать WPF с командами/свойствами. Оставить в WPF только
   визуалы, преобразование кадров, HWND/browser adapters и lifetime окон.
6. Проверить остальные View: обработчик, который только переводит событие в
   существующий переносимый API, допустим; бизнес-валидация/права/переходы состояния
   в обработчике недопустимы. Исправить обнаруженные нарушения, явно указать
   ограничения проверки. Не вводить фиктивные ViewModels для чистых DTO/сервисов.
7. После реализации добавить регрессионные проверки команд, доступности,
   уведомлений/отмены и архитектурных границ; прогнать существующие тесты и
   supervised GUI для затронутых сценариев. Сохранять 80% legacy composition,
   виртуализацию и bounded queues. Скриншоты остаются в TEMP.
8. Обновить этот отчёт, architecture/Core README/AGENTS, сделать локальный коммит
   и продолжить B10 tests/GUI/performance по document-content-assignment.

## Первичные подтверждённые находки

| Область | Состояние до исправлений | Действие |
| --- | --- | --- |
| Domain/Application/Core | Plain net10.0, есть dependency tests; WPF types в контрактах не требуются | Сохранить границы, расширить проверку команд |
| Архив/каталог | Наблюдаемые Core модели уже владеют чтением, latest-request/cancel и результатом | Сохранить и описать как ViewModels |
| MainWindow | CanCreate/CanRename/CanOpenSearch/CanMark/CanHistory и другие условия находятся в WPF | Перенести policy в shell ViewModel |
| Общие UI actions | Button.Click вызывает Task через разрозненные обёртки | Общий переносимый async-command и привязки |
| DocumentContentSurface | Правила ready/page/zoom и ввод страницы находятся в WPF | Команды и input/state в PreviewViewModel |
| FolderNameWindow | Ввод хранится только в TextBox, busy/save/error вычисляются в View | Отдельный observable editor ViewModel и bindings |
| SharedFolderMembershipWindow | Разбор/проверка кодов и captured confirmation находятся в View | Переносимый draft/command ViewModel |
| SourceSearchWorkflow | Решение zero-results/retry и повторный XML цикл находятся в WPF | Перенести цикл в Core, оставить создание/закрытие окон в UI adapter |
| Windows/browser/images | HWND, BitmapSource, Dispatcher и создание окон — реальные UI adapters | Оставить в конкретных сборках, не переносить в Core |

## Исправления и охват

Архитектурно проверены Domain/Application/Core и границы всех production projects;
проверены группы уже перенесённых сценариев B01–B10. Это промежуточный аудит
ответственностей и выбранных полных цепочек, не построчная проверка каждого метода
и не перенос всех Windows adapters на другую ОС.

| Группа | Переносимая ответственность и результат |
| --- | --- |
| Архив/каталог/найденные/общие папки | ArchiveViewModel, ArchiveWorkspaceViewModel, CatalogViewModel, SearchResultsViewModel и SharedFoldersViewModel уже публикуют observable state и владеют reads/cancel; сохранены lazy pages и typed scopes |
| Основные команды и права | Новый ArchiveShellViewModel: owner-only folder CRUD, substitution work employee, shared FullAccess, send/read/history guards, paging; WPF сообщает только физическое владение окнами |
| Папки/правила/расположения | FolderViewModel теперь уведомляет об editor lifetime; FolderNameEditorViewModel владеет bound draft/save; CanCreateFolderAt в WorkBatch/DocumentWork повторно использует Core policy |
| Общий доступ и membership | Проверка serialized recipients/IDs в Core; SharedFolderMembershipViewModel фиксирует draft до подтверждения, отключает конфликтующий input/refresh и не пишет при Cancel/ReadOnly |
| Сообщения/история | Existing portable queued ViewModels остаются; toggle caption, captured marking и shared/work history reconciliation вынесены из MainWindow в shell |
| Поиск/редакторы/справочники | Typed drafts/XML validation/acceptance остаются в Core/Application; SourceDocumentSelectionViewModel владеет zero/retry/retained-XML loop; UI adapter только показывает/закрывает editor/decision/picker |
| Изображения/веб | PreviewViewModel.Commands содержит page/variant/copy/zoom availability и input; bounded metadata captions в Core. WPF хранит только BitmapSource/scroll/layout; браузер/HTTP/stdio остаются отдельными adapters |

AsyncUiCommand использует BCL ICommand (`System.ObjectModel`), explicit
CanExecuteChanged, одну наблюдаемую задачу, запрет повторного запуска,
cancellation/drain и безопасную Error. Общий ILogger получает correlation/timing
и исходный exception; параметры/документы не логируются. Framework events могут
передавать намерение в существующий ViewModel API; сами по себе обработчики
selection/scroll/Loaded/Closed не являются нарушением MVVM. Pure DTO и services
не обязаны иметь команды или property notifications.

При замене WPF сохраняются эти состояния, команды, validation/permissions и
workflow. Потребуется заменить visual trees/bindings, UI dispatch, owned-window
adapters, image/browser display; для другой ОС отдельно реализуются Windows job,
HWND, printer/scanner/native/file-observer adapters. Avalonia сейчас не подключена.
По уточнению 03.10.2026 переименованы 34 модели состояния (38 src-файлов с partial),
2 технических помощника и 5 связанных файлов тестов. В src больше нет файлов
с Controller в имени. Типы, construction sites, generic logger categories,
XML documentation, тесты и ссылки в docs приведены к новым именам; прежние имена
доступны через Git. SQL/UDP/HTTP/stdio/business IDs от rename не менялись.
Ранние feature reports с термином MVC не меняют действующее правило AGENTS.
Dormant FoundSearchWindow не имеет production creation
site; его portable child models сохранены, отдельный новый GUI run не выполнялся.

## Проверка

- Targeted headless regression: 51 PASS / 0 SKIP (MVVM, architecture,
  content/viewport and source selection). Проверяются duplicate/reentrant command,
  safe failure, cancel/drain, malformed draft, rights, preserved reviewed XML,
  zero-results cancellation и explicit final picker choice.
- Release solution: 0 errors / 0 warnings перед GUI циклом.
- Новый supervised `tools/Test-DocViewMvvm.ps1`: 4 PASS; actual process exit 0,
  preview page bounds/input validation, bound folder validation/save/selection,
  no unexpected Error/Fatal. Первый запуск выявил неверный exact-caption selector
  сценария: дерево законно добавляет `(0)`. По screenshot подтверждено создание;
  selector исправлен на stable folder identity + caption prefix + selection, затем
  весь сценарий повторён успешно.
- Existing supervised shared-folder GUI: 11 PASS; ReadOnly/FullAccess, lazy pages,
  scoped membership, cancelled removal, undo/redo, direct grants и owner shutdown.
- `dotnet format` применяется к изменённым C# файлам; full regression, повторная
  проверка `--verify-no-changes` PASS. Full SQL-enabled regression: 1225 PASS /
  0 SKIP (1 min 51 s; отдельный прогон тестов, не build hook).
- Source-search GUI после переноса zero/retry loop: 8 PASS, main Found modes,
  saved query, explicit zero-results choice, nested read-only picker и owner close;
  actual process exit подтверждён. Stand simulation, production URL parity не
  устанавливает. `%TEMP%/docview-source-search-4333ade2e39c43e4bc6046c3170296b9`.

B00.05 завершён на стенде (проверки закончены 03.10.2026). Далее выполняется B10
по текущему детальному заданию.

После naming pass 03.10.2026: все 40 переименованных src-файлов и пять файлов
тестов собираются; в src нет Controller filenames/types. Итоговая SQL-enabled
suite 1255 PASS/0 SKIP (1 min 47 s), focused `dotnet format --verify-no-changes`
для решения и UIA tool PASS. B10 supervised GUI: content/Chromium 8 checks,
SQL/native PDF/TIFF 7 checks, actual exit/worker shutdown. UIA duplicate-ID
owned-window probe PASS; пустые thumbnail containers больше не считаются
доказательством отображения pixels. Это дополнительная стендовая регрессия,
production gates перечислены в [B10 progress](../features/document-content-progress.md).

Артефакты последнего MVVM GUI:
`%TEMP%/docview-mvvm-ui-ef96f85ee9724a0088f7b2fdd109da52`.
Скриншоты не коммитятся; layout остаётся recognizable legacy, процент не измерялся.
Real production URLs/SMTP/SQL2008R2 и Avalonia runtime этим аудитом не проверяются.
Проверка схемы/колонок не включалась. B10 acceptance остаётся отдельным циклом.

B11 implementation checkpoint 03.10.2026: requisites, Similar choices, signatures,
relation mutations and electronic-editor handoffs use framework-neutral ViewModels.
Names/dated-person cards load through a bounded coalescing queue. Common history
reserves one accepted document action, observes actual receipts and drains its
lifetime before shutdown; uncertain writes block replay. Browser/editor objects
remain UI ports, SQL and URI adapters remain outside portable state. SQL WPF composition,
source interaction adapters and guarded readonly preparation are connected. Lazy signature
ownership, dated persons, rights pages and exact link selection stay portable; WPF owns
windows/bindings/browser lifetime. B11 portable state/owned lifetime, actual SQL
CAS/receipts/history and finite GUI are now covered; see
[B11 validation](../features/document-properties-validation.md). Validation fixed
readonly binding/Closing recursion and variant identity publication without moving
business rules into WPF. Real B12 dirty save, production server forms/accounting
and SQL2008R2 runtime remain separate gates. Build/format alone never establishes parity.
