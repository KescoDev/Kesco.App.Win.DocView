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
- CefSharp.Wpf.HwndHost 152.0.100: отдельный x64 WPF host, bounded private IPC,
  origin/resource guards, owned process/job/commands/queue and coalesced native
  viewport adapter. Main executable пока не подключает browser visual. Native
  HWND attachment/DPI/focus/actual page rendering не проверялись.
- Два канала выбора: HTTP listener и actual main-frame CefSharp.PostMessage →
  private host stdio → тот же Application session/validator. Capabilities не в
  command line/query/logs. Portable WebSelectionController invalidates old drafts.
  Application broker limits 16 sessions/proposals, serial consumer, finite session
  wait и cooperative validation deadline. Ни один из новых wire paths ещё не
  проверялся runtime tests; реализация не доказывает browser/production parity.
- Явные simulation ports: несколько versions/printed/data и selected IDs,
  independent authorized scope, explicit copy completion, deterministic bounded
  generated page. Они не являются production file/archive discovery.

## Обязательное оставшееся до завершения B10

1. Подключить sessions/content/variants/thumbnails к главному и отдельным owned
   document windows; сохранить independent viewports и legacy composition ~80%.
2. Подключить guarded form policy/native browser в content surface без скрытой
   production navigation; wire owner lifetime/selection endpoint к current draft.
   Bootstrap внешних production pages ещё требует их реального согласованного
   контракта; URL ранее отложены пользователем. Не выдавать API за эту интеграцию.
3. Обработать relevant file/metadata/copy events через bounded async queue,
   preserve selected variant при refresh и очистить cache/pixels при revoke.
4. После всей логики/визуала добавить unit/service/SQL/IPC/HTTP/simulator tests,
   supervised GUI, worker/large TIFF measurements и отладить найденные ошибки.
5. Проверить exact bundled runtime notices/redistribution, CEF native/runtime
   dependencies, airspace/DPI/input and process exit. BSD CefSharp/CEF не заменяет
   аудит лицензий всех Chromium components; packaging остаётся незавершённым.

Текущая Release solution build: 0 errors/0 warnings (6–8 s на стенде; не benchmark).
Schema/column checks в сборке отключены. Новая логика ещё не StandVerified;
последняя полная suite 1136 PASS относится к завершённому B05.04, не к B10.
