# A-POSTMERGE-INC48-NOGUI — агент А

**Назначено пользователем 12.10.2026 13:15 МСК: проверить merge без GUI-сценариев.**
Рабочая ветка: **codex/docview-rewrite**, новую ветку для этой проверки не создавать.
Точный исходный merge: **a5a30042281f5bee84a4ed264a7a8f772d6e0204**.
Tree: **97ecf5cece5d00b59d8cecbd52a2ca722fde8c00**.
Родители: А **27dcf19ee2535faf8cec56d0e73108db272dea06**, Б **986ae8bf1aa81d2a199ba7a2b9f97bf6c2f67f12**.
[Проверка координатора](../audits/merge-incident48-2026-10-12/coordinator-review.md).

## Полномочия и границы

- Сохранить local/untracked/experiments и protected файл. Проверить status, fetch и безопасно перейти в integration; при грязном checkout использовать отдельный worktree. Никаких reset/clean/force/rebase, перезаписи пользовательской работы.
- Разрешены обычные commits и fast-forward push **непосредственно в codex/docview-rewrite**, только необходимые merge corrections, scoped tests и собственный отчёт. Разрешение действует до handoff. Main, старые A/B refs, submodules и tags не менять.
- Б ожидает; для затронутых обоими агентами файлов единственный исполнитель проверки/минимальных исправлений теперь А. Прежние запреты integration push и команды продолжить revision47 отменены только для этого узкого этапа.
- **Не запускать GUI:** ни основной DocView/--console, ни browser windows, UIA/FlaUI, автоматические или ручные GUI-сценарии, screenshot/DPI/foreground tests, profiler, Full/soak/benchmark. В частности НЕ запускать tools/validation/test-session-ui-48/Invoke-Proof.ps1 и ExternalFileProof.
- Разрешены сборки WPF/browser, static review, portable unit tests и headless worker/IPC checks, не открывающие окон. Перед test filter проверить, что выбранные тесты не запускают GUI. Нельзя обходить запрет через harness.
- Факсы paused; close122 DEFERRED_BY_USER_TIMEBOX, не возобновлять. Protected DocumentEditingHostService.cs blob abf9a00dd0f61be53ee2f8530d805368d6b83e76 неизменён.
- SQL2008R2/server-visible patterns/schema checks OFF, права, Managed/cache defaults, SingleInstance и действующая console policy сохраняются. Реальные DB writes/registry settings/документы/отправки/публикацию приложения не выполнять. Никакого fallback simulator в production.
- Эта проверка не должна превращаться в завершение archive replacement, устранение всех старых TIFF/stamp проблем или новые функции. Старые ограничения явно перечислить; исправлять только причинно необходимые merge/integration defects.

## 1. Зафиксировать источник

1. Прочитать верхний AGENTS/START, review и финальные отчёты обеих веток из merged tree.
2. Проверить наличие обоих родителей в истории, совпадение merge tree, защищённого blob и отсутствие потери файлов/иконок/tests/diagnostics.
3. Более поздние coordinator docs commits допустимы; отдельно записать exact tested HEAD и product merge. Если появились неизвестные product changes, не тестировать молча движущуюся базу.
4. Сверить два merged файла MainWindow.cs и MainWindow.Layout.cs с обоими родителями: сохранение А read-state glyph/icons/captions и Б external editor/menu/close/navigation.

## 2. Source review связок

- **M48-01:** ArchiveTreeHeader.IconConverter не имеет LocalFileNavigationNode. Согласовать file/directory mapping с уже включёнными legacy resources; placeholder/fallback не выдавать за покрытие новых узлов. Допустимо минимальное исправление и чистая проверка mapping без окна. Фактический rendered GUI оставить NOT_RUN_BY_USER_REQUEST.
- **M48-02:** external editor ↔ workspace guard ↔ main shutdown: подготовка/отмена/ошибка не теряют прежний draft; Cancel/Discard и поздняя ревизия сохранены; последующее закрытие после failed/cancelled open не блокируется сохранённой faulted Task; resource ownership/drain не дублируются. Существовавшее уже в одном родителе отличать от дефекта объединения и фиксировать отдельно.
- Согласованность compact pager/полного external DocumentEditorSurface, контекстов Work/archive/local, отсутствия fabricated IDs и отключения Shared.Roots. Не заявлять Save local draft реализованным из-за новых подписей меню.
- BrowserBootstrap.CookieResponseOnly/LegacyHost/client/selection endpoints должны собираться и использовать один protocol. Сборка всего browser комплекта обязательна; запуск браузера запрещён.
- DB-WAIT-CURSOR-01: общий счётчик/observer/dispatcher, параллельность/вложенность, reader/transaction/disposal и raw connection paths. Отдельно проверить AnnotationAuthor/StampCatalog/StampOverlay/Signature readers из handoff Б. Unit/source coverage не равно GUI cursor acceptance.
- Diagnostics обеих TIFF сборок: новый PageReply.Failure, bounded validation, сохранение error codes, identity/correlation, отсутствие молчаливого пропуска annotations или отключения integrity.
- Stamp SourceEvidence contradiction и pending native stamp diagnostics — **старый открытый backlog**, не включать их исправление автоматически в merge-only задачу.
- Архивный save/remainder/ADR0007 не ослаблять ради успешного теста. Новое решение о legacy-compatible replacement этим заданием не принято.

## 3. Сборки и разрешённые проверки

Использовать Windows/.NET10 и свои output/temp; не перезаписывать текущую пользовательскую поставку. Сохранить команды, exit codes, source SHA, backend и hashes бинарников.

- Release сборки WPF и транзитивных dependencies.
- DocView.Browser.Contracts, DocView.Browser.Wpf, DocView.Browser.Host и DocView.Browser.LegacyHost — согласованный комплект; только build.
- DocView.Imaging.Worker с **DocViewTiffBackend=Managed** и **Native**, отдельные штатные outputs.
- Focused portable tests: DatabaseActivityTests, Incident48DatabaseAddressTests, Incident48ElectronicFormTests, LegacyBrowserConfigurationTests, LegacyCookieSelectionTests, NativeDocumentSaveStagingTests, LocalFileEditingTests, ExternalFileWorkspaceTests и непосредственно затронутые DocumentEditorViewModel/DocumentEditingSession/host regressions. Выбрать конечный фильтр после просмотра классов; opt-in stand/GUI tests не запускать и не записывать PASS.
- Headless **tests/DocView.Incident48.Imaging.Tests** на реальных собранных Managed/Native workers: штатные 12 diagnostics checks для каждого. Пример из handoff Б:
  `dotnet run --project tests/DocView.Incident48.Imaging.Tests -c Release -- Managed "<own Managed worker exe>"`;
  аналогично Native. Перед запуском подтвердить отсутствие GUI в harness. Конечный supervisor, собственные fixture paths и cleanup только PID/starttime/session/descendants своего запуска.
- На найденный merge defect — причинное минимальное исправление и meaningful regression, затем только affected проверки. Не повторять весь suite/матрицы без конкретной причины. focused format/verify только своих правок.
- Недоступный backend/dependency зафиксировать BLOCKED с точной причиной; не заменять недоступный runtime выдуманным PASS.

## 4. Handoff и завершение

Опубликовать:
- `docs/audits/merge-incident48-2026-10-12/agent-a-report.md`;
- `docs/audits/merge-incident48-2026-10-12/agent-a-report.json`.

Включить exact source/tree/build hashes, команды/коды выхода/результаты, изменения по файлам, M48-01/02, список новых merge defects и отдельно старый backlog. Для каждого теста distinguish PASS/FAIL/SKIP/BLOCKED/NOT_RUN_BY_USER_REQUEST. GUI, real domain/forms/native write и production acceptance явно **не проверены**. Указать, завершены ли собственные worker/process resources; чужие не трогать. Полные реальные логи/документы/credentials в Git не добавлять.

Допустимый успех: **PASS_MERGE_NON_GUI_SCOPED** — объединённая версия собирается, разрешённые проверки прошли, подтверждённые дефекты объединения закрыты. Незавершённые parent features остаются OPEN/DEFERRED. При merge дефекте или блокировке — CHANGES_REQUIRED/BLOCKED с точным reproducer; старые gaps не маскировать.

После обычного push своего отчёта и проверки remote HEAD остановить product работу и ожидать следующего назначения. Новые ветки/полную GUI matrix самостоятельно не начинать.
