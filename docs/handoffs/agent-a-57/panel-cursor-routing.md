# A57 → B57: точные producer hooks для panel wait

Источник: A57 поверх product9b1643a, coordinator57/5 a55042a3. Изменения API находятся только у А; exact source pin указан в docs/audits/agent-a-scanner-ui-57-2026-10-13/report.json. Это не разрешение merge moving ref/integration. Release build,62focused tests и actual WPF44 checks прошли; production producer/native browser acceptance остаётся стыком Б.

Общий `DatabaseActivity` сохранён: EnterAsync/Observe/ObserveChanges/count/ack/cleanup совместимы. Additive `DatabaseActivityChange.PanelOwner` запоминается при actual SQL entry и сохраняется при release, включая release из другого async context. Нет owner → autonomous/background SQL учитывается, но не захватывает чужую панель. `Mouse.OverrideCursor` больше не используется.

Новый additive API:

```csharp
using var route = DatabaseActivity.RoutePanel(this, "Content");
// await существующей операции; SQL/reader disposal до завершения её владельца
```

А WPF уже связывает producer object/role с конкретной панелью:

| Producer | Role | Панель |
|---|---|---|
| PreviewViewModel | Content | scroll full-page viewer |
| PreviewViewModel | Browser | electronic surface |
| текущий ViewportThumbnailViewModel | Thumbnails | thumbnail lane |
| DocumentEditorViewModel | Content | editor page scroll |
| DocumentEditorViewModel | Thumbnails | editor thumbnail lane |
| текущий DocumentSignaturesViewModel | Signatures | signatures pane |
| ArchiveViewModel / ArchiveWorkspaceViewModel / Catalog / Search / Shared | List | main documents grid |

Для owned Б Preview load/detail/content producers, viewport thumbnail batch, editor render/thumbnail batch и signature load/mutation добавить route внутри **actual async operation delegate**, до actual SQL/render. Не держать route только вокруг callback enqueue: контекст consumer должен получить правильный producer. Использовать exact object из таблицы. Публичные signatures не менять. Не добавлять SQL/version/access/copy probes, per-thumbnail SQL, retries, budgets или timeouts. Если object отсутствует в WPF mapping, route намеренно снимает внешний маршрут; source-only фоновая операция не получает чужой cursor.

UI commands маршрутизируются А через PanelScopedCommand без новых async-void tasks: исходный AsyncUiCommand сохраняет task/error/cancel ownership. WPF busy/page scopes показывают соответствующую панель; actual routed SQL scope удерживает её после раннего busy=false до реального SQL cleanup. Два окна и две панели имеют независимые Guid и множества scope IDs.

## ElectronicFormDisplay: exact minimal patch для Б

В ShowCoreAsync, на том же месте после ClearAsync, заменить только:

```diff
- using var pageLoading = await DatabaseWaitCursor.EnterPageLoadingAsync(surface.Dispatcher);
+ using var pageLoading = await DatabaseWaitCursor.EnterPanelLoadingAsync(surface);
```

NativeBrowserWaitProjection уже А: ищет **свою** зарегистрированную parent browser panel и передаёт SetDesktopWait только её актуальное ожидание. Не читает Mouse.OverrideCursor/global DB count. Native host `IsLoading`/WM_SETCURSOR/SetDesktopWait/DTO остаются у Б, без отключения UI/SignalR. После Loaded+cleanup browser panel idle; чужой list/signature SQL не создаёт native wait.

Native executable/window icon: нужно использовать исходный cabinet2.ico, уже в A WPF `Assets/Shell/DocView.ico`; исходный multi-frame файл, не новый рисунок. Если нужен browser csproj/native window hook, Б готовит exact patch/resource reference, координатор объединяет; А не меняет browser/native files по revision57/4.

## Встречный handoff

Ожидаю exact docs/handoffs/agent-b-57/stamp-removal-refresh.md и необходимый WPF/surface wiring B57-04; B keyboard/PDF/content mutation producers не редактирую самостоятельно. Actual SQL/native/SignalR evidence не объявляется PASS на основании синтетического cursor probe.

Scanner discovery DTO changes are scoped to metadata: RecursiveWatch defaults false; only the dedicated root watcher opts in. UNC notifications preserve subtree names in that mode, with overflow requiring a root rescan. No source file acquisition/readiness/SQL/save changes.
