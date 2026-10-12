# A55 — проверка merge и Native поставка

**Итог A55+A56: READY_FOR_REVIEW_SCOPED.** [Финальный A56 отчёт](../agent-a-thumbnail-sql-56-2026-10-12/report.md): исправлен fit-mode scrollbar feedback и unnecessary folder UI refresh; Native GUI48 теперь PASS с normal close,163/163 selected tests на каждом backend, actual SQL/viewer/editor/wait-cursor proof. Проверенный source/package `b2569b9520ef19d2106c09d45bdd96bc196298ff`, tree `272c6132da51c0ec78d3429a60edbe4e00639954`. Поставка `C:\docView_migration\publish\DocView-Native-A56-b2569b95\DocView.exe`, adjacent ZIP, private shared runtime; published worker12/12 и manifest verification PASS. Original/domain/foreground и opt-in gates не закрыты.

Ниже сохранён **исторический первоначальный checkpoint A55**, включая реальный DEADLINE_FAILED; его package/source/proof не выдаются за нынешнее итоговое состояние. Назначение A56 на той же ветке принято по5431406f/revision56/2.

**Первоначальный checkpoint: READY_FOR_REVIEW_WITH_GUI48_BLOCKER.** BUILD и выбранные TEST/SQL проверки прошли; GUI48 завершён по deadline, общий runtime PASS не заявляется.

Проверенный product merge: `fc66573c4af99e7753f2eff55d845eb6f3038084`, tree `85da904829ae2a9b478c4f4ed61ced8e54908d57`.
Начальный checkout: `84e93f8e7d52db8dae8baad60ec4d3a3733c4fa3`, tree `943313f2ca4fd9a0fbf8cc2d24c62bdbc6b1701a` (coordinator docs поверх merge).
Commit утилит проверки/публикуемый source: `4fa7a8ee77b02adfbe5f21d838fff2f57a64ef81`, tree `acebe7a207c5b82b7933e3ad699d9340b695b8ac`.
Только docs-коммит координатора `b872144f287283925807b16b9687cd3b066525be` включён обычным pinned merge `3881ffe150ab2d99b6601a930985fa7ee507005d`; tree `b9fe9d530159eb3e6fe2b48db26078e71572494c`. Он ставит A56/B56 в очередь **после принятия A55/разделения веток**; они не начаты.

`git diff fc66573c HEAD -- src` пуст: исходники продукта не исправлялись и не подмешивались из старых/moving A/B refs. Менялись только FolderProof phase/bitmap assertions, read-only SqlProbe и новый finite launcher `tools/validation/postmerge-55/Invoke-Checks.ps1`. Frozen helper/activity/cursor и protected host сохранены; host проверялся только по index blob metadata. Local/untracked пользовательские файлы сохранены.

## Результаты

| Gate | Статус | Evidence |
|---|---|---|
| BUILD | PASS Managed и Native | Последовательные Release builds WPF/Core/Application/DataAccess/Persistence/Infrastructure, imaging worker, Browser.Contracts/Wpf/CEF/LegacyHost, SQL и imaging probes. Errors0; прежние XML/platform/analyzer warnings сохранены. |
| TEST | PASS выбранные доступные случаи | На каждом backend287 passed,0 failed,4 skipped,291 total;29s. Включены A53 outer/queued budgets, A54 receipts, actual executor default/override, B53/B54 transient/terminal/overlap/cancel/refresh, thumbnail purpose acknowledgement, browser protocol и raw logging policy. |
| SQL | PASS scoped real SQL | Actual merged executor CommandTimeout120; настоящий A DocumentPropertyService с его registered30s budget и **controlled read adapter**. Один WAITFOR35s/SELECT завершён за36047ms; ранний caller cancel подтверждён, DB activity1→0 после cleanup в обоих случаях. Это не product Properties SQL acceptance. |
| GUI48 | **DEADLINE_FAILED** | Один actual MainWindow/local editor + actual Managed worker на48-page8×8 TIFF. Первое full-render и unchanged viewport/frame/bitmap checks прошли; после четырёх resize/scroll/navigation шагов остановка на пятом. Supervisor210s; forced own cleanup, whole tree завершено. |
| ORIGINAL_INCIDENT | NOT_RESOLVED / NOT_REVALIDATED | Причина original dispatcher по-прежнему UNKNOWN_CAUSE; позднее GUI48 зависание не доказывает ту же причину. Remote/domain forms и реальные TIFF не проверялись. Foreground не форсировался. |
| NATIVE_PACKAGE | BUILT_AND_WORKER_SMOKE_PASS | Только Native, private shared runtime, no DeploymentProbe; manifest/hash/backend identity и12 actual published-worker checks прошли. Это тестовая поставка с известным GUI48 gate. |

Четыре skipped на каждом backend — `DocumentRenditionDesktopTests`:
`ActualWorkerStaleRightsTypeAndOccupiedPrintedDraftDenyPublication`,
`ActualWorkerPrintedMainSecondaryAndSoleReplacementPreserveCanonicalHistory`,
`ActualRegisteredFaxHistoryOnPrintedImagePreventsItsReplacement`,
`ActualWorkerRenditionLostResponseRequiresExactReadonlyRecoveryAndExplicitCompletion`.
Точный xUnit reason: **Explicit marked standalone archive/worker opt-in required.** Не включался opt-in для архивных writes: текущее задание разрешает read-only SQL; fax paused. Эти случаи не считаются PASS. Отдельная разрешённая SQL-проба действительно выполнена.

## GUI48 — конкретный остаточный gate

Фазы записывались до открытия файла и во время работы: `phase-state.json`, `phase-trace.jsonl`; existing2157–2159 включены через debug logger настоящего editor/runtime.

- На6857ms: Pages48, CurrentPage1, FullFrameReady=true.
- На8880ms закончены unchanged viewport/resize проверки: full frame сохранён; visible6/ready6; executions6; loading=false. Assertions проверили отсутствие дополнительных thumbnail Execute, сохранение PageFrame references и WPF ImageSource references. SQL в этом local-fixture маршруте не используется.
- Шаги0–3 resize/scroll/page navigation вернули управление. Это **не доказательство полного кадра на каждом шаге**: phase snapshots показывают FullFrameReady=false после быстрых переключений.
- Последний checkpoint на9543ms: **ResizeScrollNavigateBegin:4**, Pages48, CurrentPage1, FullFrameReady=false, CanEdit=true, IsLoadingThumbnails=true, executions8, suppressed0, visible3, ready1, failures0. Далее UI heartbeat не обновился; не достигнуты step4 completion, step5 и normal close.
- В сохранённом debug journal:2157 admission5,2158 failure admission0,2159 drain5. Ни retained terminal failure, ни повторный transient rejection этим actual case не воспроизведены. Unit B54 starvation/retry tests прошли, но не заменяют этот gate.
- Deadline210s завершил own job tree:158 наблюдавшихся собственных процессов, все retained Exited=true; WholeTreeProven=true, RetainedSubsetProven=true, PipesDrained=true. **OwnExitProven=false/Success=false** в исходном aggregate из-за deadline; это не переобъявлено normal exit. ForcedCleanup=true, mutex возвращён в finally. Чужие процессы не трогались.

Прогон не повторялся. Причина зависания в этом scope не установлена; связь с конкретным merge defect не доказана, product source corrections не придуманы. Полное исправление/повторная приёмка GUI48 остаётся координатору как точный gate. Новый широкий dispatcher/foreground/corpus audit не запускался.

## Поставка для пользователя

Каталог: `C:\docView_migration\publish\DocView-Native-merge55-4fa7a8ee`.
Запуск: `DocView.exe`.
Архив: `C:\docView_migration\publish\DocView-Native-merge55-4fa7a8ee.zip`.
ZIP bytes282616625, SHA256 `1928E538F63287D9F1A0BF540110027A9249613FAB394FF325701E70DA7C5E1F`.
Manifest SHA256 `4A1DE338F1BF2B2BFD90098E654F139CF72AB0F79973F5C6AEF814DCE9852BA5`.

Windows x64, SDK10.0.401, private shared **.NET10.0.12**, Native libtiff**4.7.2**, ABI1. Distribution≈631MiB, ZIP≈270MiB. Все четыре apphost публикуются Single File, один runtime в `Runtime`; CEF native resources/subprocesses и native DLL остаются физическими файлами. Папку поставки сохранять целиком. DeploymentProbe не включён. Default full-page cacheOFF, production allow-list/defaults и raw/logs/10MiB policy сохранены.

Worker identity из поставки получен framed stdio запросом: Native/ABI1/libtiff4.7.2. Затем actual published-worker probe:12/12 checks — control render, byte/format/page-count integrity, unsupported Wang header, missing/sharing failures и related typed diagnostics. Native DLL статически связывает CRT/codec dependencies. Manifest проверен повторно после smoke; архив и adjacent SHA/backend manifests сохранены. `publish-receipt.SmokeTested=false` не редактировался: full published MainWindow smoke не выполнялся; отдельный worker smoke доказан этим отчётом.

## Provenance и handoff

В Managed сборке Browser.Contracts SHA256 `506CDE21B5FF5E86C75E6E9AB172D6997C1D6B433207EA19FE875DB345BC0B93`, в Native `B4C9488FF9A7AD026981B9A6CD9E3E58F30D1E5B063D11E233C9EE069F20FAD5`; внутри каждого backend bytes одинаковы между WPF probe/CEF/LegacyHost. Разные source informational revisions/backend configs между двумя build этапами не смешивались. Source/package pins и runtime identities — в [report.json](report.json).

Private evidence: `C:\Users\Nick\AppData\Local\Temp\docview-postmerge55-fc0b29054c914abdb17951df29f56fc0`:
`build-managed`, `build-gui`, `tests-managed/merge55.trx`, `sql/sql-proof.json`, `gui48`, `build-native`, `tests-native/merge55.trx`, `publication`, `published-worker`.
Raw SQL/phase logs не перенесены в Git; опубликованы только scalar receipts/hashes. На старте свободно≈2.39GiB RAM/79GiB disk, операции шли последовательно, тяжёлый корпус не запускался.

Остатки первоначального checkpoint: GUI48 freeze/normal close, original dispatcher/domain/foreground/real TIFF acceptance, четыре standalone archive/worker opted-in cases, fax/close122 paused. **GUI48 закрыт новым exact A56 PASS**; остальные внешние/исторические gates сохранены. Прежнее «A56 не начинать» заменено assignment56/2: A56 выполнен на той же ветке. После итогового обычного push — stop for coordinator review; общий SQL optimization Б не начинать.
