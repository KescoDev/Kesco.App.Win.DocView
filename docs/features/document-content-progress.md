# B10 — состояние реализации, 02.10.2026

Это progress record, не приёмка. Работа строго по
[детализированному заданию](document-content-assignment.md). Вся логика → визуал
legacy → automated tests и simulator GUI → debug/validation → следующий этап.

## Реализованная логика, подтверждённая пока только сборкой

- Domain: typed image/data variant identity, metadata, source ordering/main/data
  fallback. Наличие paper original, main и printed — независимые признаки.
- Application: revalidated exact-image catalog/page/copies, immutable snapshot,
  safe integrity/revoke errors, owned bounded session registry, 16 MiB/64-entry LRU.
- SQL: scoped work/catalog/found/document/shared guarded reads, rotation, data
  existence, form URL. Separate copy requester **disabled by default**, без native
  calls на стенде. Enabled production path использует Wait=0, serializable queue
  receipt; uncertain response не ретраится. Это не проверка production capability.
- Worker: positive known file size, bounded format header и positive known page
  count сверяются с metadata; read lease запрещает concurrent Windows write/delete.
  MissingFile fallback отделён от integrity error. Проверка не является checksum.
- Portable presentation: variant viewport restoration, stale cancellation и
  bounded visible-first thumbnail controller. SQL/file permissions не заменяются cache.
- Main/search preview используют общий registry с exact-context identity, отдельными
  leases и viewport. Native renderer cleanup идёт вне registration gate; retiring
  sessions учитываются в лимите до полного drain. Ошибка catalog read очищает
  старые thumbnail references, а не только главную страницу.
- MainWindow и отдельный DocumentWindow используют C# DocumentContentSurface:
  variants → page toolbar → virtualized thumbnail lane + image/browser.
  Indexed page source хранит count, не массив pages; scroll queue один, visible
  максимум 32, prefetch максимум 2. WPF pixel copies только для отображаемых frames.
  Variant/page/rotation/zoom/normalized scroll сохраняются независимо для каждого окна.
  Ctrl+W, DocGrid menu, linked leaf и nested picker открывают owned content window.
- Local fixed-drive file events направляются в существующую notification queue,
  без remote watchers/таймера. Единый subscription session регистрирует employee
  и до восьми уникальных main/child document IDs; один ID не получает повторный
  usage insertion из-за другого view context. Main queue/60-second recovery
  обслуживает активные child views, root editing по-прежнему откладывает root refresh.
- CefSharp.Wpf.HwndHost 152.0.100: отдельный x64 WPF host, bounded private IPC,
  origin/resource guards, owned process/job/commands/queue and coalesced native
  viewport adapter. Main/child content surface подключает browser только при
  электронной selection и явно разрешённом origin. Native
  HWND attachment/DPI/focus/actual page rendering не проверялись.
- Два канала выбора: HTTP listener и actual main-frame CefSharp.PostMessage →
  private host stdio → тот же Application session/validator. Capabilities не в
  command line/query/logs. Portable WebSelectionController invalidates old drafts.
  Application broker limits 16 sessions/proposals, serial consumer, finite session
  wait и cooperative validation deadline. Ни один из новых wire paths ещё не
  проверялся runtime tests; реализация не доказывает browser/production parity.
- Application-owned DesktopWebSelectionRuntime создан в composition: общий broker
  и optional listener по явному DOCVIEW_WEB_SELECTION_PORT, configured origins,
  owned startup вне Dispatcher и shutdown. Selector View/current draft wiring
  и реальный external bootstrap ещё не завершены. Поздние native/transport failure
  и blocked navigation передаются через portable display state в UI без retry.
  Private IPC rejects duplicate JSON members на всех уровнях.
- Явные simulation ports: несколько versions/printed/data и selected IDs,
  independent authorized scope, explicit copy completion, deterministic bounded
  generated page. Они не являются production file/archive discovery.

## Обязательное оставшееся до завершения B10

1. Завершить shared viewer wiring для nested picker и source InfoGrid child
   composition; затем review legacy composition ~80%.
2. Wire selection endpoint к current draft/owned selector View.
   Bootstrap внешних production pages ещё требует их реального согласованного
   контракта; URL ранее отложены пользователем. Не выдавать API за эту интеграцию.
3. Проверить все relevant file/metadata/copy events и owner close, preserve
   selection/viewport, bounded queue и очистку cache/pixels при revoke в tests.
4. После всей логики/визуала добавить unit/service/SQL/IPC/HTTP/simulator tests,
   supervised GUI, worker/large TIFF measurements и отладить найденные ошибки.
5. Проверить exact bundled runtime notices/redistribution, CEF native/runtime
   dependencies, airspace/DPI/input and process exit. BSD CefSharp/CEF не заменяет
   аудит лицензий всех Chromium components; packaging остаётся незавершённым.

Последняя Release solution build: 0 errors/0 warnings (8.68 s; наблюдались 3.7–15 s
при разном объёме пересборки, это не benchmark).
Schema/column checks в сборке отключены. Новая логика ещё не StandVerified;
последняя полная suite 1136 PASS относится к завершённому B05.04, не к B10.
