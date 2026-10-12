# B52 — завершение thumbnail routes, retry admission и SQL120

Пакет Б готов к scoped review. Product commit **92ceb0e311b147275598c29fa488d653f7b4f869**, tree **1b282ed3c48a62e92f31a9160afc1cac2b2c031b**; ветка `codex/agent-b-found-tiff-2026-10-12`, coordinator base `a864e6d5`. Проверки ниже выполнены после commit на этом product. Последующий report commit меняет только документы. Production acceptance не заявляется.

| Область | Статус | Evidence / граница |
|---|---|---|
| SOURCE, B52-01/02 | PASS_SCOPED | Production adapters, editor session/cache, incremental pumps и coordinator реализованы, не оставлены B51 proposals |
| WORKER | PASS_SCOPED | Настоящий stdio IPC, по 11 assertions Managed/Native; проверяется compiled backend, не только аргумент probe |
| ACTUAL_VIEWER | PASS_SCOPED | Настоящий DocumentContentSurface через DocumentSessionRegistry, TIFF/PDF, WPF window/scroll/resize/selection |
| ACTUAL_EDITOR | PASS_SCOPED | Настоящий DocumentEditorSurface, editing session и process provider, TIFF/PDF, физические изменения и draft annotations |
| B52-RETRY | PASS_SCOPED | Actual viewer, metadata 5 / TIFF 4, 50 focus/layout alternations, отсутствие автоматической retry cascade |
| B52-SQL120, central / B-owned | PASS_SCOPED | ADO/Dapper command boundaries, фазовые budgets, unit/controlled tests и реальный read-only SQL |
| B52-SQL120, A-owned outer routes | INTEGRATION_PENDING_A_SQL_BUDGETS | Exact patch и полный консервативный inventory; чужие product files не изменены |
| REAL_DOCUMENT | REAL_NOT_VERIFIED | Исходные 10 incident TIFF недоступны; причина реального PageCountMismatch не установлена |

## Реальные маршруты продукта

Viewer: `DocumentContentSurface → PreviewViewModel / ViewportThumbnailViewModel → DocumentContentCatalog → DocumentSessionRegistry.BoundedRenderer → IThumbnailImagePageRenderer → ProcessPageRenderer → imaging worker`. StandDocumentPageRenderer также передаёт explicit thumbnail purpose; simulation подтверждает purpose только для известных synthetic base pixels. Unsupported adapter явно отказывает; full-page frame не становится thumbnail посредством переименования.

Editor: `DocumentEditorSurface → EditorViewportLoadCoordinator → DocumentEditorViewModel thumbnail pump → DocumentEditingSession.RenderAsync → IEditingThumbnailArtifactRenderer → ProcessEditingArtifactProvider → worker`. Frame purpose проверяется **до** cache и публикации. Graph, page, artifact и source authority seals сохраняются. Старый stdio peer без purpose acknowledgement отказал и viewer client, и editing transport.

Thumbnail cache identity включает владельца, базовый artifact/source page, geometry, physical transform/crop/color/inclusion и размер. Общая revision, annotation view/filter и output-only changes не пересоздают базовые кадры. Full-page cache по умолчанию OFF. Ready rows/frames переживают пересечение viewport; still-needed active read не отменяется новым demand. Removed/stale requests отменяются; late pixels другой authority/проекции не публикуются. Один последовательный editor pump, без prefetch; viewer сохраняет bounded prefetch 2. Visible rows ограничены 128; retained thumbnail pixels ограничены 16 MB. Queue/lifetime cleanup конечный.

Outer coordinator отделяет thumbnail lifetime от main-page hydration. Он не помечает demand выполненным во время ещё не готовой draft projection и обновляет excluded metadata, даже когда main page отсутствует. Фильтры слоёв обновляют full view без очистки base thumbnails.

## B52-03 — проверки и фактические счётчики

Обе Release сборки завершились без ошибок; в каждой 320 compiler/analyzer warnings, не скрывались. Использован **`-p:DocViewTiffBackend=Managed|Native`** и `-p:DocViewSkipPublishedWorkers=true`.

- **Managed: 148 passed, 0 failed, 0 skipped. Native: 148 passed, 0 failed, 0 skipped.** Это focused matrix, не Full suite. Три исходных failing tests прошли в обеих конфигурациях: ThumbnailViewportLoadsOnlyRequestedIncludedPages, SelectionHydrationAndSinglePageEditRetainOtherThumbnailPixels, ExplicitThumbnailRefreshDoesNotReusePreviousPixels. Assertions сохранены/усилены для frame identity и минимального количества вызовов.
- Unit/controlled matrix проверяет registry capacity/cancel/finally release, неподдерживаемые adapters и wrong ack, cache physical keys/reorder/filter/refresh/authority revoke, overlapping pending viewport, caller cancellation, excluded/restored rows и поздние результаты, terminal/page-local/transient failure admission, queued/nested SQL budgets и default/override command policy.
- Actual WPF: **11 receipts на backend**. Это не 11 отдельных окон: один конечный executable проверяет TIFF/PDF viewer/editor и negative peer. WorkerProof отдельно даёт **11 assertions на backend** плюс scalar IPC receipts.
- TIFF viewer: 5 unchanged realized bitmap references, **0 дополнительных thumbnail decodes при resize**. Настоящий ListBox scroll до последней страницы и назад; загружены все 8 страниц, selection обновляет full view. PDF viewer: 1 stable bitmap, 0 дополнительных decodes при resize.
- TIFF editor: 5 stable rows/bitmaps, **0 дополнительных thumbnail calls при resize/filter/draft-only edits**; PDF editor: 1 stable row/bitmap, 0 дополнительных calls. Rotation/crop перезагружают только изменённую страницу; undo восстанавливает путь. Excluded row остаётся metadata-only, restore возвращает pixels. Explicit refresh TIFF выполняет ровно 5 decodes для realized included rows.
- Настоящий worker рисует Wang/PDF annotation и controlled DB-like stamp в full view; thumbnail остаётся base-only. Baked black control pixels видны в обоих режимах. Draft annotations проверяются в настоящем editor. Main-view composition законна и учитывается отдельно (5 full compositions в editor phase); thumbnail composition — 0.
- Нули Signature.Read / Stamp.Page / Stamp.OverlayAppearance в viewer receipt обозначают **контролируемый bypass composition route**, а не инструментированные реальные SQL calls. Actual surfaces используют synthetic metadata/authorization и stamp port, не живую БД. Они не доказывают отсутствие этих SQL calls в реальном домене. Отдельная SQL проверка ниже доказывает timeout/cancellation, не thumbnail SQL workload.
- WorkerProof проверяет malformed Wang refusal full-view при успешном base-only thumbnail, valid Wang separation, PDF annotations/content, sharing violation с реальным HRESULT `0x80070020` и File object kind. Source SHA256 до/после совпадают. Все synthetic source files actual surfaces также неизменны после close.

## B52-RETRY — разрыв layout feedback

Terminal integrity/unsupported/page-range/access failures сохраняются для source identity; image-wide integrity failure прекращает загрузки остальных страниц. Page-local failure не удаляет здоровые frames. Transient failures имеют monotonic cooldown 10s; автоматического retry timer нет. CancelPending сохраняет source failure state; только explicit refresh или изменённый источник разрешают новый terminal attempt.

Actual reproduction: контролируемая metadata ожидает 5 страниц, настоящий TIFF содержит 4. После первого thumbnail failure выполнены **50** focus/layout alternations с viewport 4↔5 и видимым AutoHeight error status. В обеих конфигурациях: **0 новых thumbnail decodes**, **0 новых metadata reads**, ошибка остаётся видимой; suppression counter **458**. Explicit refresh допускает **ровно 1** новую неуспешную thumbnail попытку. После изменения исключительно synthetic metadata на реальный размер 4 healthy thumbnails восстанавливаются. Это проверка recovery, **не рекомендация исправлять реальную БД 5→4**.

Common JSONL содержит EventId **2155 ThumbnailRetryAdmission**, **2156 ThumbnailFailureAdmission**: source identity, image/context, ожидаемые bytes/pages/revision, purpose, generation, visible pages, classification, retry decision, suppression count. WPF lane добавляет геометрию/status height/cause viewport changes. В final Managed и Native JSONL по два thumbnail failure-admission события: первое и явный refresh; геометрия не генерирует повторные failure stacks. Catalog/worker сохраняют первичную подробную причину. Счётчик suppressed — число подавленных page candidates, не число SQL errors.

Причина исходного incident mismatch остаётся NOT_VERIFIED. Dispatcher-paused crash/focus observer принадлежат А; эти файлы не исправлялись. Устранён подтверждённый thumbnail interaction, а не заявлен полный fix чужого incident.

## B52-SQL120 — командные границы и внешние бюджеты

Единый default 120s в DatabaseAwareDeadline policy / LegacyDatabaseConnections / SqlDatabaseExecutor. Каждый созданный ADO и Dapper command получает timeout; text/SP scalar, query, reader, nonquery и transaction entry points учтены. Explicit shorter command override сохраняется и диагностируется; invalid 0/121 отвергается. Connection establishment timeout не изменён. Default read-only metadata executor больше не получает скрытый command timeout 5s. Реальная команда пишет **2415 SqlCommandBudget**: command identity, operation, DB key, type, actual timeout и default/override policy, без connection credentials.

DatabaseAwareDeadline приостанавливает только зарегистрированные автоматические non-SQL timers на actual SQL admission/open/execute/cleanup, затем продолжает оставшееся non-SQL время. Caller/owner lifetime cancellation всегда действует. SQL execution linked budget начинается после Open; stamp multi-statement route применяет командный бюджет отдельно к каждой statement. Frozen DatabaseActivity/DatabaseWaitCursor API не менялся. SQL texts, parameters, schema, registry values, права и connection strings не менялись.

На стенде выполнена одна read-only `WAITFOR DELAY '00:00:35'; SELECT CAST(1 AS int) AS Value` через DS_doc registry/env resolver и actual executor: **PASS**, actual CommandTimeout **120**, внешний non-SQL budget **30s**, elapsed **36438ms**. Отдельная read-only WAITFOR5 отменена caller token через 500ms: **PASS**. Этот pre-pin evidence выполнен на рабочем дереве реализации SQL120 до окончательного commit; финальные product отличия этого scope — range validation и защита timer callback от исключений subscribers, обе прошли финальную matrix. Долгое SQL ожидание повторно не запускалось. Проверка не подтверждает реальные mutation/SP/transaction side effects.

**Whole-project SQL120 не заявляется PASS.** В A-owned AccessService (10s), SessionFactory (2min), PropertyService (30s) и других mixed routes ещё остаются старые автоматические внешние budgets. [Exact handoff](../../handoffs/agent-b-thumbnail-completion-52/sql120-a-handoff.md) содержит patch для60 физических файлов, применяемый только владельцем после review; `git apply --check --unidiff-zero` PASS, product patch не применялся. Inventory CSV содержит329 деклараций:104 A-handoff кандидата,156 REVIEW_REQUIRED, остальные explicit non-SQL/connection/lifetime/implemented. Это консервативный список, не329 SQL defects. Helpers/linked CancelAfter требуют review scope/lifetime. Применение и проверка А обязательны для project-wide acceptance; увеличение codec/IPC/browser/LDAP/EWS/SMB timers не предлагается.

## B52-04 — сохранение и пределы

B50 SourceEvidence/stamp diagnostic corrections, bounded TIFF/Wang scalar JSONL, source code-page policy и Found presentation сохранены. Wang codepage0 не превращён в automatic UTF8/1251/culture fallback. Codec semantics не менялись; прежний corpus73/479pages на backend сохраняется как scoped evidence своего SHA, полный corpus не повторялся. Реальные10 incident TIFF — REAL_NOT_VERIFIED, повторно не запрашивались.

Protected DocumentEditingHostService.cs не читался/менялся/хешировался; публичный runtime API использован в probe. `experiments/` остался untracked и не включён. Frozen cursor/activity files неизменны относительно65bd1720. Нет общего guard/стендовой очереди. Probe имеет4min внутренний и300s внешний budget; root/children отслеживаются по PID/starttime/session, cleanup только своих процессов. Оба final wrapper завершились `STAND_RELEASED`; subprocess IPC workers используют конечный dispose/kill/drain. Чужие файлы/процессы/fixtures не очищались. Fax/old close122/Full/soak/benchmark и реальные внешние endpoints не запускались.

## Evidence и повторение

Private root: `C:\docView_migration\artifacts\AgentB-B52`. Финальные build/test logs, `b52-managed.trx`, `b52-native.trx`; `surfaces-final-Managed/proof.json`, `surfaces-final-Native/proof.json` и common JSONL; `worker-final-Managed/worker-proof.json`, `worker-final-Native/worker-proof.json`; pre-pin `sql-readonly/sql-proof.json`. Сырые логи, pixels, corpus и secrets в git не добавлены. Машиночитаемый report.json содержит worker hashes и все11 GUI receipts каждого backend.

Worker EXE SHA256 одинаковый у backends (общий apphost): `B3F6E21972894E0E99274137A86937BA803419A4428CEDBD199C0187C1063E91`. Managed worker DLL: `BA4B2EE58E3D3F18AE39DD6E2133DCB134A5F61736F3D13078E80E2BDFDAB099`; Native DLL: `A078AD576F0023B2FD3B41B970CA3A54746BF6531CAB7E6146902C9231D87ADE`. Actual surfaces и независимый WorkerProof hashes совпали, compiled backend проверен по worker diagnostic identity.

Для каждого backend последовательно:

```powershell
dotnet build tools/validation/found-tiff-52/Probe/Probe.csproj -c Release -p:DocViewTiffBackend=Managed -p:DocViewSkipPublishedWorkers=true
powershell -NoProfile -File tools/validation/found-tiff-52/Invoke-ActualSurfaces.ps1 -Backend Managed -OutputDirectory C:\own-evidence\b52-managed
```

Для Native заменить оба Managed на Native. Не использовать `TiffBackend` вместо `DocViewTiffBackend`. Probe контролируемый, standalone actual surfaces, не автоматическое подключение реального домена. Не строить обе конфигурации одновременно в общие intermediate paths. Полный test filter и результаты148 приведены в report.json. [Integration request](../../handoffs/agent-b-thumbnail-completion-52/integration-request.md) фиксирует перенос exact product и remaining A SQL handoff; merge в integration выполняет координатор.
