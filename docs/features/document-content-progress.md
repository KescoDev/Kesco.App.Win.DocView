# B10 — состояние реализации и проверок, 03.10.2026

## Дополнение A-DEV-03 — главный workspace, 06.10.2026

[Handoff](../audits/agent-a-main-workspace-handoff.md) и
[валидация](agent-a-main-workspace-validation.md) фиксируют current shell/content
на final candidate `6dd7749` (full/connected tested source `71803e4`): compact existing commands, window-local lazy thumbnail visibility,
messages placements/paging/pixel scroll, five explicit-track splitters и manual
profile с отдельным minimum-viewport fitting. Work/Catalog/Found и readonly SQL
Properties/signature/clean editor routes прошли supervised GUI; 50/50 targeted
tests; один full2141/2141 PASS, no failures/skips/native0. После узкой WPF
MinHeight160 правки — только BoundsOnly GUI PASS на6dd7749; full не повторён.
Final release: DocView/testhost0,140 source archive files unchanged по SHA256.
Historical S04/F06/cold-read failures не объявлены закрытыми по successful run.
42 reserved B views, persistence contracts, full-page cache default/config и
production/browser/native gates не менялись. Ниже сохранена историческая B10
запись: её ранний cache default и read-only scope не отменяют последующие решения.

Это запись приёмки на локальном стенде, без заявления production parity. Работа строго по
[детализированному заданию](document-content-assignment.md). Вся логика → визуал
legacy → automated tests и simulator GUI → debug/validation → следующий этап.

## Реализованная логика

- Дополнение 03.10.2026: bounded full-page cache для repeat opening по thumbnail,
  default enabled, internal startup config only, без UI toggle. Fresh DB/copy
  scope + worker handle evidence до hit, DB check после; unknown evidence decode.
  128 MiB/8 frames, close/generation eviction, thumbnails отдельно. 64 focused
  tests PASS и оба real native GUI режима PASS (2 hits enabled, 0 disabled),
  TIFF 116737622 bytes/200 pages и actual shutdown/source hashes. Это не B12
  draft acceptance; details/limits: [Full-page cache](document-page-cache.md).
- Domain: typed image/data variant identity, metadata, source ordering/main/data
  fallback. Наличие paper original, main и printed — независимые признаки.
- Application: revalidated exact-image catalog/page/copies, immutable snapshot,
  safe integrity/revoke errors, owned bounded session registry, 16 MiB/64-entry LRU.
- SQL: scoped work/catalog/found/document/shared guarded reads, rotation, data
  existence, form URL. Separate copy requester **disabled by default**, без native
  calls на стенде. Enabled production path восстановлен к original Wait=1 RPC,
  без новой outer transaction; copy/queue выбирает сервер, actual membership/queue
  перечитываются после RPC. Uncertain response не ретраится. Это не проверка production capability.
- Worker: positive known file size, bounded format header и positive known page
  count сверяются с metadata; read lease запрещает concurrent Windows write/delete.
  MissingFile fallback отделён от integrity error. Проверка не является checksum.
- Portable presentation: variant viewport restoration, stale cancellation и
  bounded visible-first thumbnail ViewModel. SQL/file permissions не заменяются cache.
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
  и до шестнадцати уникальных main/child/picker source/target IDs; один ID не получает повторный
  usage insertion из-за другого view context. Main queue/60-second recovery
  обслуживает активные child/picker views, root editing по-прежнему откладывает root refresh.
  Общий лимит семь дополнительных views; nested picker сохраняет anchor choice,
  обновляет точный intended preview target в latest slot и очищает revoked pixels.
  File observers/window registrations дренируются до preview leases. DIV-066
  фиксирует новое UDP-обновление относительно закомментированного legacy receiver.
- CefSharp.Wpf.HwndHost 152.0.100: отдельный x64 WPF host, bounded private IPC,
  origin/resource guards, owned process/job/commands/queue and coalesced native
  viewport adapter. Main/child content surface подключает browser только при
  электронной selection и явно разрешённом origin. Native
  HWND attachment и actual synthetic page rendering проверены GUI. Полная DPI/input
  матрица и production pages остаются отдельной приёмкой.
- Два канала выбора: HTTP listener и actual main-frame CefSharp.PostMessage →
  private host stdio → тот же Application session/validator. Capabilities не в
  command line/query/logs. Portable WebSelectionViewModel invalidates old drafts.
  Application broker limits 16 sessions/proposals, serial consumer, finite session
  wait и cooperative validation deadline. HTTP/stdio contracts проверены automated
  tests; это не доказывает интеграцию с отложенными production selector pages.
- Application-owned DesktopWebSelectionRuntime создан в composition: общий broker
  и optional listener по явному DOCVIEW_WEB_SELECTION_PORT, configured origins,
  owned startup вне Dispatcher и shutdown. Selector View/current draft wiring
  подключены к employee/person search editors с явными configured URLs;
  реальный external production bootstrap ранее отложен. Поздние native/transport failure
  и blocked navigation передаются через portable display state в UI без retry.
  Private IPC rejects duplicate JSON members на всех уровнях.
- Явные simulation ports: несколько versions/printed/data и selected IDs,
  independent authorized scope, explicit copy completion, deterministic bounded
  generated page. Они не являются production file/archive discovery.
- Copy command: exact-image revalidation → одна explicit request → bounded event
  wait → guarded membership reread; no polling/retry. Demo notification action
  завершает pending virtual copy и посылает настоящий loopback packet 14|IDl.
  SQL destination требует явной DOCVIEW_ARCHIVE_COPY_DESTINATION, native adapter
  остаётся disabled на стенде. Membership не доказывает доступность physical bytes.
- Portable variant transition guard сохраняет предыдущий variant до разрешения;
  stale/cancel не заменяет его. B10 read-only policy, real edits/save/close guards —
  B12/B13. Browser surface не отсоединяется при перестройке child InfoGrid.

## Приёмка на стенде

Source composition reviewed: Main split/tree/DocGrid и source SubForm InfoGrid
placements сохраняются; общий viewer variants/toolbar/thumbnails используется
также в SelectDocUniversal lower-right, people/links слева, query/results сверху.
Main maximized, left 25%; screenshot checkpoints просмотрены, процент не измерялся.

- Итоговая SQL-enabled regression после visual/fixture правок:
  1255 PASS / 0 SKIP, 1 min 47 s; Release build 0 errors/0 warnings.
  Catalog ordering/revision/selection, revoke/stale/late frame, exact copy receipt,
  variant guard, bounded cache/leases, cancellation/drain и HTTP/stdio contracts
  проверяются без production endpoints.
- SQL: восемь rollback-only content tests на исходных tables/views/triggers.
  Work/substitution, catalog-preference revision, found membership, saved/ad-hoc
  XML, shared descendants/revocation и direct linked relation проверяются всеми
  read ports. Fixture executor возвращает raw RAISERROR 50000 при stale catalog;
  production DataAccess переводит его в ArchiveAccessException. DDL не выполняется.
- Native worker: header/format/size/page-count/page-range mismatch, alternate root,
  crash/restart/cancel/deadline и active child disposal; исходные bytes неизменны.
- `tools/Test-DocViewContent.ps1`: восемь checks — main/non-main/printed viewport,
  действительно опубликованные thumbnail pixels, copy только после explicit UDP
  completion, два независимых окна, настоящий Chromium на явной loopback fixture,
  закрытие browser descendants, pending HTTP response и pending simulated render,
  отсутствие Error/Fatal. Actual application exit 0, окна не остаются открытыми.
  Metadata/codec pixels этого сценария симулируются; CEF runtime настоящий.
- `tools/Test-DocViewNativeContent.ps1`: семь checks на Windows-auth SQL и реальных
  PDF/TIFF: first/last page, bounds, rotation/restoration, color TIFF, bounded
  realized containers (9 для 200 pages), worker/process exit и source hashes.
  Compressed TIFF 116737622 bytes; metadata и codec не симулируются.
- Обе GUI программы имеют независимый overall/per-step supervisor. Первое ожидание
  SQL rows превысило 30 с; другие запуски дали 2–20 с. Причина разброса не установлена;
  ожидание ограничено 60 с, диагностический сбой не маскирует исходную ошибку.
- Производительность текущих session/cache/native paths:
  [измерения и ограничения](../performance/tiff-100mb.md). Cache ≤16 МиБ, sampled
  managed/handles plateau на трёх проходах; это не долгосрочный production soak.

Отладка выявила два дефекта новой реализации: copy-success message терялось при
same-revision refresh (regression test сохраняет его только для точного revision);
WPF ItemsControl заменял DataContext контейнера integer page index и скрывал
декодированные миниатюры. Explicit panel DataContext исправляет binding; accessible
loaded state и GUI ожидание pixels предотвращают ложный pass по пустым контейнерам.
Это исправления нового кода, не новые отличия бизнес-логики от legacy.
UIA driver теперь исключает owned top-level windows из поиска внутри другого HWND;
duplicate-ID probe проверяет обе физические области. CEF cold initialization
заняла 18,4 с в одном запуске; startup deadline 40 с, последующие commands 20 с,
общий Show 65 с. Safe phase logs не содержат URL/capabilities/credentials.

Артефакты вне Git:
`%TEMP%/docview-content-ui-3274e9fb4e6042ef9d8ee9648253da34` и
`%TEMP%/docview-native-content-ui-90637b199867432f818ee59517cb0244`.
Release solution build 0 errors/0 warnings. Schema/column checks остаются вне build.

## Открытые production gates

Production archive IP/locality/native replication, real EForm/selector URLs,
form validation/save и accounting, native SQL Server 2008 R2, annotation/signature
fidelity, network/cold-disk corpus и production soak не проверены этим этапом.
Real editor/save/dirty-close guards входят в B11/B12/B13; current policy read-only.
Полная DPI/airspace/input матрица, точные bundled Chromium notices, dependency
redistribution/servicing и installer/runtime packaging должны быть закрыты до B20.
BSD CefSharp/CEF не заменяет аудит лицензий всех bundled components.
Недоступные external pages ранее отложены пользователем; bootstrap не выдумывается.
