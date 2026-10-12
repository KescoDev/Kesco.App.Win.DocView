# B53 — editor thumbnail retry admission

R53-02 исправлен в назначенной ветке `codex/agent-b-found-tiff-2026-10-12`. Product **b2b49c042382938e54ecf095816426d684bca809**, tree **db39f2256eace69a80adbdd995b3e34a0d1d5c84**, coordinator base **f3ba98fb**. После product commit выполнены focused tests и actual editor checks обоих backend; последующий report commit меняет только документы. Статус **READY_FOR_SCOPED_REVIEW**, не production acceptance и не принятие объединённого дерева.

## Failing-before → passing-after

Новая regression `TerminalEditorThumbnailFailureSurvivesFiftyDemandsAndScrollAwayBack` запущена до исправления core retry admission, на рабочем дереве с прежним B52 pump. Это failing-before working-tree evidence, не отдельная pinned product сборка. Первичная страница с synthetic PageRange refusal получила **52** render calls вместо1: первая попытка,50 повторных viewport demands, возврат после ухода. TRX `b53-before.trx`:1 failed. Error был сброшен `row.Apply(null)`; B52 session source также теряла stable classification при переводе exception в обычный Failed result.

После исправления regression проходит:1 первичный refusal; repeated/overlapping demands и scroll-away/back дают0 новых failed-page calls; explicit refresh разрешает1 новую попытку. Физически новая страница успешно загружается. Ни исходные документы, ни assertions прежних тестов для PASS не подменены.

## Изменение продукта

- Editor хранит failure state отдельно от realized rows. VM является границей owner; sealed lease ArtifactId является source identity. Page-local key дополнительно включает stable page id/source page/geometry/transform/crop/inclusion/color через BasePageEquals. Annotation-only revision, filter и reorder не меняют базовую identity. Уход со viewport освобождает display pixels, но не стирает failure.
- Retained page failures ограничены256 entries; artifact-wide failures128. Они не удерживают файлы/leases/pixels. При превышении границы вытесняются старейшие записи; подавление относится к retained bounded identities, не является неограниченным permanent blacklist. Close/authority unavailable очищает owned state. Новый artifact получает самостоятельную identity.
- Terminal PageRange/Unsupported/UnsupportedContent не получают геометрических retries. IntegrityViolation/AccessDenied и invalid frame/purpose ack — artifact-wide terminal refusal: кадры этого artifact удаляются из session cache и presentation, ошибка не выдаётся за безопасный локальный сбой. Physical edit не снимает artifact-wide integrity failure; explicit refresh или новый artifact допускают новую проверку.
- Unknown/transport/timeout failure — transient с monotonic cooldown10s. Нет timer-driven retry. Caller cancellation не записывается как permanent failure. Refresh сбрасывает failure admission для запрошенных identities, но не отключает source seals/authority validation. При следующем отказе state опять сохраняется.
- `EditingRequestResult.ThumbnailFailure` и `EditingThumbnailFailure` — additive bounded completion metadata, не graph broadcast. EditingSession сохраняет typed thumbnail refusal/invalid ack classification. ProcessEditingArtifactProvider передаёт stable private worker outcome в ThumbnailRenderException только для thumbnail purpose; full-view обработка не менялась. Unknown exception text/native filenames не попадают в admission state.
- Здоровые overlapping rows/bitmap refs сохраняются; one-pump scheduler, purpose acknowledgement, authority recheck, late-result guards и finite cancellation/close drain не заменены.

## Проверки exact product

**Managed79 passed / Native79 passed, 0 failed, 0 skipped.** Filter: DocumentEditorViewModelTests, DocumentEditingSessionTests, EditingRendition, Thumbnail. Это только затронутая matrix, не повтор Full/corpus. Оба Probe Release build завершились:0 errors,320 existing compiler/analyzer warnings в окончательных сборках.

Четыре новые regressions:

1. Terminal refusal +50 demands + scroll away/back + explicit refresh + новая physical identity.
2. Transient refusal:50 demands до cooldown дают0 новых calls;9s ещё не разрешают retry;10s сами по себе не запускают работу, следующий demand восстанавливает frame.
3. Artifact-wide integrity: удаляется уже готовый sibling frame, повтор/physical edit не снимают отказ; импорт нового synthetic artifact работает независимо; explicit refresh старого после исправления controlled source восстанавливает frames.
4. Caller cancellation: accepted read отменяется и drains, row не получает persistent error, следующий demand загружается.

Прежние overlapping pending/cancel/late-publication/selection/rotation/cache/reorder/authority tests и три исходных B52 failing tests входят в79 и прошли в каждой конфигурации.

## Actual DocumentEditorSurface

На exact product выполнен narrow `-EditorRetryOnly` в существующем owned Probe для Managed и Native. Настоящий WPF Window / DocumentEditorSurface / outer coordinator / core / DocumentEditingSession / ProcessEditingArtifactProvider / process worker. Synthetic8-page TIFF; authorization/metadata controlled, SQL не используется. Это не standalone Image fixture.

Проблема введена явно: controlled renderer делает настоящий native/process base decode и **затем** выдаёт typed PageRange refusal для первой страницы. Сам worker этого корректного TIFF не падает. Такая отрицательная port seam проверяет настоящие editor admission/session/row lifecycle, не доказывает decoder причину исходного incident. Здоровые страницы и full view проходят через настоящий imaging worker.

Для каждого backend receipt:

- первая failed-page попытка1;
- **50** window geometry/focus alternations: **0 дополнительных ExecuteAsync, 0 дополнительных thumbnail decodes** на unchanged demand;
- здоровый sibling frame остаётся тем же объектом;
- scroll-away/back и annotation filter:0 дополнительных failed-page attempts, error остаётся;
- explicit refresh:1 новая failed-page попытка;
- после выключения controlled refusal и реального physical rotate загрузка восстанавливается;
- исходный TIFF SHA256 неизменен; own surface/worker cleanup выполнен.

Это **не** установление editor AutoHeight loop или причины старого dispatcher crash. Параметры mismatch5→4 в реальной metadata не исправлялись. Новые реальные10 TIFF incidents по-прежнему REAL_NOT_VERIFIED.

## Фазовая диагностика / handoff после merge

Common logger, без нового sink:

-2157 EditorThumbnailAdmission: visible page IDs, explicit refresh, cumulative suppressed candidates и actual ExecuteCount;
-2158 EditorThumbnailFailureAdmission: page/artifact/source page, closed classification, terminal/artifact-wide и actual execution count;
-2159 EditorThumbnailDrain: monotonic elapsed pump time, actual ExecuteDelta, suppressed, visible count, closed. Session action-end и worker scalar diagnostics сохраняют свои execution/decode фазы.

Public ThumbnailExecuteCount / ThumbnailRetrySuppressedCount — узкие cumulative phase counters. На final actual run можно связать первичный refusal и explicit refresh (два2158), geometry suppressions и завершение owned pump. Main-page/native preview counters не считать thumbnail ExecuteCount. Suppressed candidates не являются количеством SQL errors или декодирований.

[После-merge handoff](../../handoffs/agent-b-premerge-corrections-53/integration-request.md) задаёт одну конечную проверку совместимой сборки и фазовый разбор ранее полученного48-page MainWindow/local-editor DEADLINE_FAILED. Совместимого объединённого source пока нет; эту проверку Б **не запускал** и gate **POST_MERGE_SCOPED_VALIDATION_PENDING**. Narrow8-page B53 probe и B52 viewer PASS не закрывают48-page риск. Не вводится серия Full/soak/benchmark или повтор старого crash investigation.

## Сохранение ограничений и evidence

DatabaseAwareDeadline.cs неизменён, frozen blob **966cc3136a6c3f035500450e807e2a56a926107d**. SQL timeout policy/default120 остаётся централизованным; Б53 не меняет SQL/connection defaults, budgets в A-owned files, cursor API, DB texts/schema/registry/ACL/права. Frozen DatabaseActivity/DatabaseWaitCursor unchanged. Browser/dispatcher/MainWindow А не редактировались.

Protected DocumentEditingHostService.cs не читался/менялся/хешировался; runtime API применяется probe. `experiments/` сохранён untracked. No moving A import/merge/integration/main/force/reset/clean. Факсы/close122 paused. Код codec не изменён; corpus не повторялся.

Private evidence root `C:\docView_migration\artifacts\AgentB-B53`: before TRX, final Managed/Native TRX и build logs, `editor-final-Managed/proof.json`, `editor-final-Native/proof.json`, common JSONL. Worker EXE/DLL identity и receipts сохранены в adjacent report.json. Сырые artifacts/логи/изображения в git не добавлены.

Повторить только narrow actual editor case в собственной evidence directory:

```powershell
dotnet build tools/validation/found-tiff-52/Probe/Probe.csproj -c Release -p:DocViewTiffBackend=Managed -p:DocViewSkipPublishedWorkers=true
powershell -NoProfile -File tools/validation/found-tiff-52/Invoke-ActualSurfaces.ps1 -Backend Managed -EditorRetryOnly -OutputDirectory C:\own-evidence\b53-managed
```

Для Native заменить Managed. Не смешивать incompatible worker/browser DTO binaries; после coordinator merge пересобрать package согласованно. Probe internal240s / outer300s, cleanup только own PID/starttime/session children. Final wrappers сообщили **STAND_RELEASED**. После обычного push пакета Б остановится для review R53-02; R53-01 остаётся отдельной задачей А.
