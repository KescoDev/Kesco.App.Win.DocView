# Revision44 — pre-merge review: CHANGES_REQUIRED

Поручение пользователя 11.10.2026 16:32 МСК: проверить сделанное и merge только если всё в порядке. Условие не выполнено: подтверждён Escape defect и не проверена совместимость последнего UI с runner. Integration не изменять до исправления/повторной проверки. Это узкое дополнение текущих задач, не новый широкий пакет.

Reviewed heads:
- А 528163cdf45a31bb62a15ff1917b4bce3e168d79.
- Б 501a98d9b6f95632d693c73fe0f1c72a35a0aafe.
- Integration ab2a1eeb1bd70571f74c5a8977672d640da7a303.
Координатор сверил исходники/changesets/отчёты/physical receipts и upstream WPF source, не повторял Windows runs.

## Что подтверждено и не требует переделки

А: main/editor source detail, CoverageGrayV1, worker session, detail drain/dirty retry; scoped184/184 для каждого backend и actual WPF TIFF/PDF проверки. Пакеты quality9b7e14a5 одинакового source опубликованы.
Б: CoreGui3/3 Managed и3/3 Native на frozen8ddc8aa0 (PDF125/TIFF124); independent324/324 area и66/66 small compatibility requests на9b7e14a5. Эти результаты полезны, но имеют разные pins/область.
Core means72389.2127/71877.4724ms — ограниченный GUI route, не whole heavy scenario/codec speedup. Нативный backend не объявлен победителем.
Не повторять неизменные unit/codec suites без затронутого контракта. Сохранить все старые evidence immutable.

## Блокер R44-1 — Escape применяет preview resize

Б повторил exact-target physical pilot на8ddc8aa0 и9b7e14a5: foreground/focus/capture принадлежат своим окнам, DPI96; после Escape capture=0, splitterX154→214. Исходная geometry восстановлена cleanup, не отменой. Required Escape assertion FAIL.
Evidence: docs/audits/agent-b-gui-profiling-corrections-02-2026-10-11/revision43-final-physical-pilot.json, current-status.md.

Координатор подтвердил сохранение механизма на текущем А528163cd:
- Content/ImageResizeGesture.Track owner.PreviewKeyDown вызывает thumb.CancelDrag и выставляет Handled.
- DocumentEditorSurface имеет отдельный такой же перехват thumbnailSplitter.CancelDrag.
- Track.Unloaded также вызывает CancelDrag — проверить тот же commit risk при закрытии.
- Для GridSplitter ShowsPreview=true Thumb.CancelDrag не равен штатному cancel resize. Upstream GridSplitter.OnDragCompleted применяет adorner offsets при _resizeData!=null; OnKeyDown Escape сначала вызывает CancelResize, очищающий данные. Preview interception не позволяет этому обработчику выполниться.
Источник: https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/GridSplitter.cs (OnDragCompleted/OnKeyDown/CancelResize). Для реализации сверить используемую .NET10 WPF версию.

### Задание А — R44-1 и свежие пакеты

1. Исправить ownership/cancel sequence стандартного GridSplitter, сохранив собственный WorkspacePanelSplitter/Thumb контракт. Устранить оба PreviewKeyDown перехвата, а не только один. Не просто снять Handled, оставив уже совершившийся CancelDrag/commit.
2. Передать штатному GridSplitter Escape до любой completion/commit, корректно завершить resize deferral и telemetry. Закрытие/unloaded/lost capture тоже не должно неожиданно применять смещение. При focus вне splitter выбрать явный безопасный путь, без reflection в private WPF fields и без синхронных ожиданий UI.
3. Проверить preview и editor, один held gesture→Escape, release после Escape, затем следующий обычный drag. Original geometry, selection, scroll anchor сохранены; нет resize-driven expensive commit на cancel, deferred-state не зависает. Также close/unload при held gesture и пользовательский custom splitter.
4. Регрессионная actual WPF event-sequence проверка + bounded physical input когда exact own foreground доступен. Fake CancelDrag без штатного GridSplitter не покрывает баг. Если у А physical desktop unavailable, Б выполняет independent targeted proof по готовому пакету; А обязан дать causal/code regression и handoff.
5. Последний visual commit528163cd разрешён локальным поручением пользователя; legacy icons/thumbnail style и группировку output меню НЕ откатывать ради старого runner. Обеспечить именованные AutomationIds/accessibility и отсутствие lost command guards.
6. Выпустить новую immutable Managed/Native pair одного clean source/tree, включающую Escape fix И latest visual commit. Пакеты9b7e14a5 не перезаписывать. Handoff: source/tree/manifests/assets/runtime identity, exact menus path и changed-file→check map.
7. До handoff не добавлять новые features/визуальные перестановки. Б получает стабильный интерфейс для приёмки. Product source/test/build остаются только у А; profiler не редактировать.

## Блокер R44-2 — новейший UI и runner расходятся

А528163cd после последнего quality package перенёс output operations из parameter toolbar в два контекстных меню:
Editor.PageMenu / Editor.ThumbnailMenu → Editor.Download.Menu или Editor.Print.Menu → Editor.DownloadSelected / Editor.PrintSelected.
IDs листовых действий сохранены, но они создаются/доступны в открытом popup, а Current() snapshot устанавливается menu.Opened.

Б501a98d9 Program.cs по-прежнему:
- Find(editor,"Editor.DownloadSelected")/Click напрямую в editor-download-chooser-cancel и TemporaryExport;
- Find(editor,"Editor.PrintSelected")/Click напрямую в editor-print-chooser-cancel.
Открытие context menu, раскрытие группы и owned popup navigation для этих шагов отсутствуют. Успех предыдущего CoreGui не переносится на новый UI.
Последний визуальный А commit имеет own65/65 и actual WPF geometry/resource proofs, но он не включён в проверенные Б9b7 packages и не проверен новым end-to-end output route.

### Задание Б — R44-2 и независимая приёмка fix

1. Обновить menu route: штатно открыть нужное context menu у точного owned page/thumbnail, дождаться menu.Opened и captured selection/revision, раскрыть group, invoke выбранное действие по AutomationId. Popup может быть отдельным top-level UIA tree — проверять exact process/window/session ownership.
2. Проверить обе точки входа page и thumbnails, selected vs all семантику, disabled cases при отсутствии выбора/смене revision. Не вызывать скрытый command через reflection/прямой ViewModel и не возвращать кнопки в product.
3. Cleanup закрывает собственные popups/choosers; failure остаётся failure. После изменения runner новый hash/bundle/smoke и short output pilot на новом final package А. Старые successes не repin.
4. Повторить focused physical preview и editor Escape на новой pair: до/после geometry/anchor/capture/focus/typed outcome; не компенсировать до assertion. Сохранить fail старых пакетов. Обычный release и cancel должны различаться в product lifecycle.
5. Только после targeted pilots — согласованная final Core/Full matrix по3 повторения backend на одном новом product source. Core success отдельно; Full/heavy/independent displayed PDF/Wang/atomic-output пробелы прежних задач не объявлять закрытыми unit/worker oracle.
6. Если остаётся подтверждённый code defect — короткий reproducer А, не продолжать бесконечную полную серию. Внешний domain/equipment gate отдельно от локального дефекта.
7. Перенос unchanged codec evidence допустим только с явным unchanged-source/binary contract и labels; GUI evidence для новой формы/жеста нужно новое. Не требовать324+66 снова лишь из-за иконок, если фактический imaging/protocol/worker inventory неизменен. Shared parent/build changes проверять отдельно.

## Ownership / завершение

Те же ветки; А product и related tests, Б external automation/oracles/reports. Shared coordinator docs не редактировать. Ordinary push своей ветки, no merge moving sibling, no force/reset/clean/rebase. Protected host/legacy/submodules/tags/untracked сохранить.
Факсы paused, full-page cache OFF/default Managed/SQL patterns/schema checks OFF/ADR0007/SingleInstance/console policies прежние.
Runtime supervised bounded own PID/start/session, без shared stand lock, чужие процессы/окна не менять. Публикация назначения не запускает агента.
Следующий coordinator review сравнивает exact final heads/package pins и решает merge. Main/integration остаются без изменений. User condition «если всё в порядке» не выполнена до закрытия R44-1/R44-2; отчёт должен сохранять другие открытые acceptance gates явно.
