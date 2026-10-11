# Agent B GUI/application profiling report

Status: baseline completed with explicit correctness/coverage gates; not production/domain acceptance. Product source read-only. Three full identical route attempts are separate from three fully successful executions. Failed/refused operations remain visible. No Native comparison in this task.

## Pinned execution
Product source 538610d1e42a8366bf166190b6a40bef83f10aec; tree d659990c12e70b47c63fbfb753ec227a969a929f. Same existing managed-source package, runner DLL and private route across three attempts. Requested window sizes and action order are fixed; keyboard splitter deadline failures leave geometric restoration and preference-state parity unproven. Actual backend identity event is absent; this is not a measured backend comparison. Cache OFF; OS caches not reset. Source files hashed before/after timing. Interactive local admin stand, local SQL/archive; not ordinary domain operator or real SMB acceptance.

## GUI route durations (three measured intervals)

Run 1: 407233.0924 ms (407.233 s); route completed=True; all actions passed=False
Run 2: 303820.9591 ms (303.821 s); route completed=True; all actions passed=False
Run 3: 365645.2893 ms (365.645 s); route completed=True; all actions passed=False
Arithmetic route mean: 358899.78026666673 ms (358.900 s). Failed actions are retained; not a successful scenario mean.

## Supervisor receipts

Run 1: 412558.8072; route-complete=True; all-actions-pass=False; timeout=False; own-primary-exited=True; main peak working set bytes=780345344
Run 2: 303894.6559; route-complete=True; all-actions-pass=False; timeout=False; own-primary-exited=True; main peak working set bytes=825929728
Run 3: 365719.4812; route-complete=True; all-actions-pass=False; timeout=False; own-primary-exited=True; main peak working set bytes=780640256
Arithmetic observed attempt mean: 360724.31476666668 ms. Successful full-route mean:  (blank when any required action fails).
Scenario elapsed includes observer/artifact/owned-cleanup overhead; measured independently, not by adding nested stages. Per-action tables retain three values and outcomes. Short refusal is not fast success. Numeric CSV uses invariant decimal points; final tables are regenerated from original JSON.

## Corpus and route
11 existing documents: small color/bilevel/tiled/large TIFF, 200-page TIFF, real 1000-page TIFF, 8-page mega TIFF, small/1000-page/mega PDF, and malformed negative TIFF. Exact safe IDs/page counts/bytes in format-coverage.csv. User-authorized local synthetic registration bound four existing stress files; no document generation, schema/procedure/grant change or original overwrite. PNG/JPEG/BMP fixture coverage is absent, not generated.
Route: folder navigation; main panel width/height; general/ID search; three settings forms; each document properties, preview resize, first/middle/last page, zoom/rotation, loaded thumbnail scrolling and multi-column width reflow, real editor selection/flip/undo/redo/color, download/print chooser prepare/cancel, close during load/reopen; negative refusal; own primary exit. No physical print, EWS/mail/fax/scanner or archive save.
Remaining crop/annotation/stamp gestures, actual output copy/reopen, message/rights/link forms and exhaustive method timing are explicit NOT_MEASURED rows in operation-coverage.csv. This route is broad but does not prove all UI workflows or every method.

## Findings and priority
weakness-register.csv ranks errors/deadlines before the longest three-success actions, with three times, means, fixture dimensions, reproduction, expected/actual, layer uncertainty and evidence. Editor print preparation reports DeliveryRefusalException; typed issue is missing. Do not infer permissions, printer or driver cause. Splitter/search deadlines may reflect UIA route/state; they are not proven product hangs.
WM_NULL probes measure message-pump response including OS/observer scheduling, not pixels or exact input latency. Main process peak memory is measured; worker CPU/memory is not. UIA metadata/geometry/loaded-accessibility checks are not source-pixel parity. CSV call totals are inclusive boundaries; do not add parent/child or parallel rows. Logs have no captured dropped-event count, so exhaustive coverage is UNKNOWN.

## Reusable domain automation
Use tools/validation/gui-profiling-01/README.md and Invoke-DocViewGuiProfile.ps1. Self-contained automation ZIP under C:\docView_migration contains no document corpus or credentials and needs no SDK. Supply a private existing authorized domain route and optional real SMB incoming path/source hash manifest. DocView reads current user registry-first DS_user/DS_doc/DS_person/DS_buh; runner changes no connection or permissions. No artificial network delay. This report does not claim that domain run occurred.

## Library split and next task
editor-library-share.csv retains per-attempt library shares; blanks mean missing pure-library instrumentation, not zero. Three-share arithmetic means require complete correlated Windows QPC library intervals and no dropped events. Nested/parallel intervals are unioned. WorkerRoundtrip cannot stand in for pure PDFium/LibTiff/Core duration. Remaining wall time includes application/WPF/SQL/SMB/queue/IPC/observer work, not WPF CPU. Exact additive capture contract is in docs/handoffs/gui-profiling-01/editor-library-share-contract.md.
Per user sequence, coordinator reviews this report first and issues implementation corrections plus additional Native LibTiff profiling. Compare only pinned Managed/Native packages afterward using this same corpus/route/three-repeat protocol; never import a moving A ref.

## Agent assessment and request to coordinator
The longest successful operations in weakness-register.csv warrant dependency/cancellation/queue and continuation/layout review. High signature/stamp/content SQL call counts warrant checking for N+1/repeated metadata work, particularly thumbnail scrolling/reflow; repeated observed calls alone do not prove redundancy. LatestOperation serialization and repeated incoming directory enumeration are source candidates, not established defects. Research and Microsoft primary references are in async-review-method.md.
Coordinator: analyze correctness of each flagged implementation before assigning optimizations: dependencies versus independent awaits, N+1 SQL/SMB calls, obsolete work and cancellation propagation, Dispatcher continuations/layout, repeated refresh and resource lifetime. Establish typed print refusal and genuine UIA timeout causes before fixing them. Separate pure-library intervals from application/WPF work.

Original per-child cleanup receipts complete: False. See cleanup-postmortem.json for the separate read-only confirmation; original receipts remain unchanged.
GUI route wall mean (same monotonic start/end interval across all three): 358899.78026666673 ms. See full-gui-route.csv for all three values. Prior five-run evidence was removed by user TEMP cleanup; this report must use the new three-run evidence only.
Additional coordinator task: [defer expensive resize work until mouse release](../../handoffs/gui-profiling-01/resize-commit-task-proposal.md). Preview already has ShowsPreview=true; editor thumbnails and custom splitters require independent lifecycle review. Keyboard/UIA measurements do not test physical mouse hold.

## Итоговая оценка агента Б и задание координатору

По прямому уточнению пользователя выполнены **три** повторения одного маршрута: **407.233 / 303.821 / 365.645 с**, арифметическое среднее **358.900 с**. Это единый monotonic интервал startup → primary-close, включающий неуспешные действия; успешного среднего всего сценария нет. Supervisor-метрика отдельно: 412.559 / 303.895 / 365.719 с, среднее 360.724 с; она включает финальную проверку cleanup. Никакие вложенные стадии не суммируются и не вычитаются для приписывания времени библиотекам.

По 233 шага в каждом прогоне; 11 исходных файлов проверены до/после и не изменены. Логи: 328805 строк, 0 malformed, 87547 allowlisted terminal-call наблюдений. Это все наблюдаемые instrumented boundaries, **не доказательство покрытия каждого метода проекта**: dropped-event counter и Dispatcher queue/callback spans отсутствуют. Полный сортированный список — observed-calls.csv; три времени/средние каждого UI действия — averages.csv; per-boundary totals — operation-means.csv; ошибки/deadlines и приоритеты — weakness-register.csv.

| Подозрительно долгая успешная составная операция | Документ | Среднее трёх, с |
| --- | --- | ---: |
| Перестройка сетки миниатюр, прокрутка и восстановление ширины | 1000-page PDF 37316 | 12.402 |
| То же | 1000-page TIFF 37314 | 10.240 |
| То же | 200-page TIFF 119 | 10.038 |
| Открытие редактора | 1000-page PDF 37316 | 9.520 |
| Четыре quarter-turn с восстановлением | mega TIFF 37315 | 8.921 |
| Startup до готового окна/первого документа | стенд | 5.174 |

Resize/reflow здесь включает последовательные изменения ширины 360/600 DIP, загрузку видимых плиток, прокрутку и восстановление. Это **не** время одного пикселя drag и **не** физическое удержание мыши; измерен Preview, не отдельный Editor thumbnail drag. Повороты — четыре вызова, не один. Наиболее приоритетны orchestration и публикация миниатюр, затем открытие редактора большого PDF. Разброс отдельных значений значительный; OS caches не сбрасывались, причинная зависимость от cache/нагрузки не установлена.

У Signature.Read зарегистрировано 5424 / 5288 / 5369 SQL calls; средний observed total 62.702 с. Content.ImagePage — 3758 / 3602 / 3694 calls, 16.686 с; Stamp.Page — 2316 / 2257 / 2289 calls, 14.549 с. Проверить fan-out, повторные маршруты, cancellation и возможность допустимого coalescing. Signature/Stamp/revalidation включают обязательные fresh authorization/revision checks: считать их лишними без анализа неправильно. Эти totals включают успехи/ошибки/отмены и перекрываются с pipeline spans; складывать их в «общее потерянное время» нельзя. WorkerRoundtrip 110.948 с — включающий IPC/file/library boundary, не чистый LibTiff/PDFium.

Оба main panel keyboard resize и ID-search дали timeout во всех трёх повторениях. Editor print preparation отказал на всех десяти документах в каждом прогоне; physical print не выполнялась. Причина отказа не установлена без typed issue. Keyboard SendMessage/UIA route и ожидаемую геометрию проверить отдельно: deadline не доказывает продуктовый UI hang; восстановление splitter/preference state после timeout не подтверждено. В WM_NULL пробе — 2 / 0 / 0 ответов, не уложившихся в 250 мс; оба в первом прогоне при startup/folder navigation. На долгих шагах редактора/сетки таких timeout не зарегистрировано. Это сообщение о message pump, не измерение FPS, paint/input latency или WPF CPU.

Все три основных процесса завершены. Из 367 исходных child verification receipts один сохранил MetadataUnreadableAfterJobClose; дополнительная CIM-проверка подтвердила повторное использование PID другим starttime. Исходный receipt не перезаписан; postmortem-unverified=0. STAND_RELEASED относится только к своим invocation. Чужие процессы не завершались, общей блокировки нет.

Доля чистых PDFium/LibTiff/Core остаётся UNKNOWN, поскольку correlated pure-codec intervals не предоставлены; CSV оставляет её пустой. Реальный домен SQL/SMB, pixel parity, worker CPU/memory, отсутствующие форматы, оставшиеся формы/annotation gestures и фактический copy/export/reopen перечислены как NOT_MEASURED. Настоящие EWS/mail/device endpoints отложены пользователем. Native comparison выполнить отдельным последующим заданием после review этого отчёта, без импорта moving refs.

Готовый self-contained runner: C:\docView_migration\DocView-GuiProfile-Automation-3runs-20261011.zip; SHA256 CB8F53186E943CA033BBAAAC232B5C284347C8F7EF46806E59A942E8259B142F. Не содержит corpus/credentials или DocView product, не требует SDK. Точная фиксация исполненного и поставляемого artifact — artifacts.json; runner DLL одинаков, export/entry scripts уточнены для трёх колонок и postmortem. Private evidence сохранён вне TEMP в C:\docView_migration\artifacts\AgentB-GuiProfile\Evidence.

**Координатору:** проанализировать корректность программной реализации перечисленных долгих операций: последовательные зависимости против независимых awaits, fan-out SQL/SMB, отмена устаревшей работы, очередь/Dispatcher publication, повторный decode/refresh и lifetime. Сохранить свежие проверки прав/revision, cache OFF и SQL patterns. Уточнить typed print refusal и причины UIA timeout до исправления. Выдать отдельную задачу по [отложенному commit растяжения панелей/форм](../../handoffs/gui-profiling-01/resize-commit-task-proposal.md), особенно миниатюр ImageEditor: лёгкий preview во время удержания, одна актуальная тяжёлая операция после release, корректные cancel/lost-capture/DPI/keyboard paths. Её приёмка — три настоящих mouse-drag замера; текущие Transform/keyboard проверки этот контракт не подтверждают. Затем назначить необходимые product corrections и дополнительное сравнение pinned Managed/Native LibTiff по одному корпусу/маршруту.
## Erratum — 2026-10-11, coordinator revision41

Исправление только narrative: утверждение выше, что оба main-panel resize получили timeout во всех трёх повторениях, неверно. И width, и height имеют **TIMEOUT / PASS / TIMEOUT** по исходным receipts и CSV. ID-search — TIMEOUT / TIMEOUT / TIMEOUT. Итого прежняя серия: **7 TIMEOUT**, **30 print ERROR**; outcomes по прогонам 220 PASS/3 TIMEOUT/10 ERROR, 222/1/10, 220/3/10. Successful mean всего сценария отсутствует. Raw receipts, прежние CSV/JSON и failed baseline не переписаны. GUI mean 358899.7802666667 ms и supervisor mean 360724.3147666667 ms остаются разными измерениями. Correction runner и pilot/new series имеют отдельные hashes и evidence.