# A-IMG-PERF-01 — текущие алгоритмы, TIFF/PDF и скорость UI

08.10.2026, агент А, `codex/agent-a-b15-b18`. Измеренный product baseline: `2c02b540d599e7bebb695ae05d3bc891da826570`. Результат — воспроизводимый аудит и отдельные проверенные алгоритмические эксперименты. Product/editor/worker/shared файлы не изменены: по [заданию координатора](../../tasks/agent-a-document-image-editor-performance-boost-audit.md) они остаются read-only у А. Предложенный production batch принадлежит владельцу Б. Альтернативные библиотеки по последнему указанию пользователя отложены.

## Результат

Самый большой подтверждённый выигрыш дают устранение чужой thumbnail-инвалидации и работа непосредственно с grayscale strips. Текущий LRU и virtualization уже существуют; увеличивать кэш/конкуренцию для компенсации лишних запросов не нужно. Полноразмерный кэш остаётся OFF по умолчанию. По уточнению пользователя добавлены отдельный ON-прогон и общий retention contract ёмкости1/n: [точная модель](common-page-retention.md). Их новые runtime-проверки пока pending: свободная RAM VM ниже заранее заданных2.5GiB. Аудит не объявлен завершённым и не опубликован в GitHub до этих проверок.

- На 1000 TIFF/PDF страниц реализуются только 5 видимых WPF rows. Но rotate/crop/undo/redo/annotation текущей страницы инвалидируют все 5: четыре чужих native decode и пять новых BitmapSource.
- Benchmark-local per-page thumbnail key убрал чужие decode до нуля. Rotate→готовые видимые pixels: TIFF1000 **1725→713 мс**, PDF1000 **1298→444 мс**, TIFF192MP **7521→2484 мс**; N=3 в каждом варианте. Сам compiled WPF продолжает пересоздавать 5 bitmap — источник следующей правки UI.
- В отдельном WPF presentation эксперименте стабильные строки и bounded frozen-bitmap LRU заменяют ровно **1 bitmap вместо 5**. Это UI-only experiment, не оптимизированный production editor; сравнение stage timings и allocations находится в receipt.
- TIFF192MP→полный вписанный кадр 1200×1600: штатный viewer decode в среднем **910 мс**, прямой gray strip **612 мс**, offset/range LZW + gray sampling **303 мс**, median **294 мс**, N=3. У последнего варианта **86 одинаковых frame hashes, 27 одинаковых полных strips / 8 294 400 bytes**, два независимых известных LZW stream и пять malformed refusal cases.
- PDF877MB/8×192MP: editor source preparation отказывает в исходном коде; viewer выводит кадр. Повторное открытие PDFium document для каждой страницы с тем же `PdfNativeGeometry.Read` проходит под **512 MiB**, median **359 мс** для всех восьми страниц, N=3. Size-only обход ~2 мс не сохраняет весь контракт geometry и не рекомендован как замена.

Числа алгоритмического TIFF эксперимента относятся к decode без IPC/UI; числа thumbnail reuse относятся к реально compiled WPF с подменой только renderer reuse; числа presentation experiment — к отдельному presenter. Эти выигрыши нельзя перемножать и объявлять достигнутой production производительностью.

Полные безопасные числа, N, units, hashes, runtime/lease exits и ошибки: [baseline.csv](baseline.csv), [receipt.json](receipt.json). Протокол: [methodology.md](methodology.md). Практики и первичные интернет-источники: [research.md](research.md). Воспроизведение: [tools README](../../../tools/performance/document-image-editor/README.md).

## Окружение и тяжёлые кейсы

Windows 11 Pro 10.0.26200; .NET SDK10.0.401/runtime10.0.12, Release win-x64. QEMU Q35 VM, AMD Ryzen7 5700G, 8 logical CPU, RAM17 109 000 192 bytes. QEMU SCSI disk161 059 207 680 bytes. Microsoft Remote Display Adapter10.0.26100.9278/Basic Display10.0.26100.1; выбран CPU backend, GPU не измерен. Реальная WPF window1200×800 DIP, DpiScale **1.0**, lane150 DIP, 5 видимых rows.

Перед каждым native run: свободная RAM>=2.5 GiB, C:>=10 GiB, unchanged Guard438ee53 и `Local\DocView.AgentAB.StandLease`. Весь собственный subtree<=1 GiB commit/16 processes; каждый исходный worker и TIFF/PDF-local experiment<=512 MiB/1 process. При нехватке ресурсов запуск отвергается, bounds не повышаются. Сборки baseline идут из private `git archive`, не из moving ветки/каталога Б.

| Corpus | Страницы / размеры | Сжатый размер, bytes | Назначение |
| --- | --- | ---: | --- |
| scan-200.tif | 200×1200×1600, Gray8/LZW | 116737622 | Исторический corpus, SHA проверен |
| scan-1000.tif | 1000×1200×1600, Gray8/LZW | 583949642 | Навигация, thumbnails, virtualization |
| mega-8.tif | 8×12000×16000, 192 MP/page, Gray8/LZW, 64-row strip | 458490818 | Большое разрешение без полного исходного BGRA |
| vector-1000.pdf | 1000×600×800 points, 1500 rectangles/page | 50829781 | Многостраничная PDF-навигация |
| mega-8.pdf | 8×600×800 points, внутри каждой 12000×16000 Gray8/Flate image | 877338012 | Большие raster resources и memory/lifetime |
| small/color.tif | 3×1200×1600 RGB, 300 DPI | 174466 | Независимое WIC pixel comparison |
| small/document.pdf | 3×600×800 points | 6565 | Notes/output/compose |
| small/malformed.tif | Повреждённый header, 8 bytes | 8 | Bounded negative |

Генерация построчная, xorshift32 seed0x6D2B79F5. Все файлы<1 GiB/source. Ни fixtures, ни SQL/archive registrations не публикуются. Повторы используют hard links на immutable private corpus; source hash проверяется до/после применимых сценариев. Полный исходный BGRA192MP потребовал бы 768MB только для pixels и не выделяется: «full page» здесь означает весь extent страницы в bounded displayed frame, не оригинальный 192MP bitmap.

Legacy DPI сохранён: TIFF source150 DPI (noise) /300 DPI (colour); PDF view200 DPI, thumbnail18 DPI. Для PDF600×800 points отдельные requests150×200 и1666×2222, fit1666×2221. Legacy уменьшает PDFview DPI выше24 inches; данный PDF этого порога не достигает. Внутренние96 DPI BitmapSource — metadata дисплейной копии, не замена native density/legacy request. OS/RDP DPI не менялся.

## Фактический pipeline

```mermaid
flowchart LR
    A[WPF input / viewport] --> B[Core VM / immutable page graph]
    B --> C[Application owner queue / rights / revision]
    C --> D[Artifact seal / bounded renderer gate]
    D --> E[Worker IPC / native codec / strips]
    E --> F[BGRA bounded frame]
    F --> G[Core publication / stale checks]
    G --> H[Frozen WPF bitmap / layout / composition]
    H --> I[Owned close / actual exits / private cleanup]
```

| Путь | Реально подключён / ограничения |
| --- | --- |
| Viewer | `ProcessPageRenderer` держит процесс; `PageDecoder` заново открывает TIFF/PDF внутри каждого request. IPC один bounded BGRA frame; actual cancellation/restart измерены |
| Editor draft | `DocumentEditingSession` очередь8 waiting+1 active; session права/revision; `ProcessEditingArtifactProvider` 1 render+8 waits и1 prepare+8 waits; `EditingWorkerTransport.RunAsync` новый worker на каждый request |
| Thumbnail | `EditingRenditionCache` 16 MiB/64 LRU, independent purpose; VM latest viewport<=32 ID, WPF5 rows; cache key включает revision всего graph |
| Current displayed frame | Независимый bounded frame<=4 MP; старое намерение не публикуется после page/revision/access changes; WPF создаёт свою frozen copy |
| Full-page cache | Baseline и завершённые эксперименты OFF; новый явно отдельный ON harness подготовлен, runtime pending из-за RAM. Default не меняется |
| Preparation | Private source copy/hash/flush, readonly seal, source<=1 GiB, provider retained<=4 GiB/64 artifacts; application initial/history<=16 artifacts |
| Annotation/stamp/save | Small synthetic note preparation/reopen и stamp compositor реально вызваны. Реальный SQL save/export/output archive — read-only source analysis, не performance/parity proof |

Legacy `docView_old/Kesco.Lib.Win.DocumentImageEditor`: `ImageModel` thumb110×110/PDF18/200DPI; `PageModel` лениво хранит собственные view/thumbnail, при Colorize инвалидирует свою миниатюру. Legacy runtime не собирался и не замерялся: это source reference, не сравнительные timings. Его whole-document bytes/forced GC/thread patterns не предлагаются к переносу.

## Baseline, UI и ограниченные отказы

| Сценарий | TIFF1000 | PDF1000 vector | TIFF192MP | PDF8 raster192MP |
| --- | ---: | ---: | ---: | ---: |
| Viewer page1600, median ms / N | 38.34 /20 | 13.28 /20 | 917.45 /3 | 481.08 /3 |
| Editor one-shot page1600, median ms / N | 298.79 /20 | 211.21 /20 | 1311.77 /3 | Unavailable: source preparation FAIL |
| Editor thumbnail320, median ms / N | 267.13 /20 | 217.50 /20 | 1213.25 /3 | Unavailable: source preparation FAIL |
| WPF first current-frame publication + composition callback, ms / N | 3009.86 /1 | 3113.31 /1 | 2963.10 /1 | Unavailable: source preparation FAIL |
| WPF active scroll30×20ms + final settle, ms / N | 2302.15 /1 | 1980.75 /1 | Этот burst не применим8 pages | Не открыт editor |

First current frame не ждёт всех thumbnails; rotate timings выше ждут их. Для repeat-ui-baseline current-frame publication при rotate: TIFF1000≈367ms, PDF1000≈239ms, megaTIFF≈1254ms. Per-page cache меняет primarily thumbnail settlement, а не эти current-frame времена. На zoom один page decode и ноль thumbnail decode/bitmap замен; pan decode не вызывает.

30 scroll demands приводят к34 renderer calls, несмотря на capacity-one wakeups. Это не34 успешных pixels: вызовы включают отменяемую работу. Частая отмена всего thumbnail batch запускает лишние one-shot workers. Cache-only эксперимент эту цифру не улучшил. Stale-visible identity check=0; это проверка PageId в graph, не полный proof качества каждого позднего кадра.

Dispatcher Input probe в primary baseline: TIFF1000 p95 **3.207ms**, max **617.791ms**; PDF1000 p95 **1.645ms**, max **47.533ms**; megaTIFF p95 **0.260ms**, max **47.981ms**. Cache-only trial тоже имеет TIFF startup outlier≈600ms. Нельзя объявлять UI всегда мгновенным по одному p95; нужен отдельный startup/layout/bitmap профиль. Probe — задержка конкретной Dispatcher операции, не hardware input latency.

PDF mega source preparation имеет четыре повторённых positive FAIL (originalN1+ lifecycleN3). Исходный `SourcePreparationDecoder.InspectPdf` грузит все8 pages в одном native document. Exited worker достигает примерно558MB peak commit, затем bounded failure и private deletion; точная причина native allocation/termination не доказана stack profile. Reopen-per-page эксперимент уменьшает наблюдаемую native-document lifetime, проходит с той же geometry; process sampled private max≈119MB. Для production требуется целевой memory regression, не увеличение decoder bound.

Дополнительные two-window/rapid-selection trials имеют сохранённые FAIL и отдельные cleanup receipts. Final owned-events trial подтвердил: при A→B→A frame отсутствует более90s, окно не закрыто, CanEdit=true, Availability=Available, viewport idle, attemptedPage==desired.Page. Никакого render/viewport error нет. Явный Refresh восстанавливает кадр; после него оба независимых окна штатно закрыты, private files0 и actual owned processes0. Причина — `NeedsWork` помнит попытку прежнего кадра A, хотя navigation очистила `renderedPage`. Неудачный earlier diagnostic trial пересёкся с попыткой пересборки locked harness и поздним закрытием окон; он не используется для сравнения. Final trial наблюдает Closing/Closed events и различает requested close от остальных событий.

Независимый WIC native-grid TIFF comparisonPASS×3, source hashes unchanged; small TIF/PDF note prepare/reopen и stamp compositionPASS. Viewer cancel-after-flush и retained owned-worker kill/restartPASS. Repeated native open/inspect/closeN3 на всех7valid corpora (кроме указанного megaPDF refusal), post-close private files0. Forced GC только в явно подписанном post-close checkpoint. Рост handles в warmup не назван доказанным leak или доказанным его отсутствием.

Отдельный `ui-navigation-fix` эксперимент после завершения отменённой работы выдаёт один явный Refresh при отсутствующем кадре:20rapid bursts PASS, по10 на TIFF/PDF. Median574.858ms для малого TIFF и416.393ms для малого PDF; p95 приN10 не приводится. Это подтверждает diagnosis attempted/completed, но не меняет production coordinator и не предлагается как timer/retry loop. Actual normal exit/remaining0/lease PASS и private files0 подтверждены отдельно.

## Приоритетный production patch plan — владелец Б

| Приоритет / размер | Exact files/methods | Evidence → изменение | Риск и проверка |
| --- | --- | --- | --- |
| P0, небольшой совместный batch Core/Application/WPF | `src/DocView.Application/DocumentEditingSession/EditingRenditionCache.cs: Capture/Key`; `src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.cs: ApplyAsync`; `.Thumbnails.cs: InvalidateThumbnails`; `src/DocView.Presentation.Wpf/DocumentEditor/EditorThumbnailLane.cs: Update/PageItem.Bind` | 4 unrelated decode/5bitmap copies → per-page rendition generation, delta invalidation, стабильные PageId rows/ItemsSource, сохранить чужие frame/Image.Source. Current frame refresh оставить независимым | Права и whole-graph expected revision перед/после остаются. Проверить rotate/crop/color/notes/undo/redo/delete/reorder/filter/source revoke; edit одной страницы =1 thumbnail, чужих decode/copy0. Full-page cache OFF |
| P0, небольшой корректностный batch после diagnosis | `EditorViewportLoadCoordinator.cs: Capture/Reconcile/NeedsWork/ConsumeAsync`; `DocumentEditorViewModel.Annotations.cs: LoadActiveAnnotationsAsync`; `DocumentEditingHostService.cs` lifetime/leave | Rapid page navigation/owned-events trials → выяснить cancellation, availability и закрытие. completed rendition и attempted request учитывать отдельно; cancelled request не считать rendered | Сначала воспроизвести с captured Closed/Closing/CanEdit/availability; при реальном close никакой автопубликации. A→B→A, hidden/reopen и Close during pending render. Нельзя маскировать refusal авто-refresh loop |
| P1, средний Core scheduler batch | `EditorViewportLoadCoordinator.cs: Reconcile/ConsumeAsync`; `DocumentEditorViewModel.Thumbnails.cs: SetThumbnailViewportAsync` | 30 scroll→34 calls → single latest desired range, keyed queued/in-flight work, приоритет current/visible, обновление очереди без отмены всего batch на каждый scroll | Сохранить finite deadline/1 native render/8 waits. Final viewport не голодает; scroll продолжается во времяdecode, нет offscreen queued decode, точная late-result revision/page validation. Prefetch позже |
| P1, небольшой TIFF fast path | `src/DocView.Imaging/Tiff/TiffPageDecoder.cs: Render/strip sampling` | 910→612ms gray-only → raw gray strip вместо RGBA; X taps заранее, strip lookup один раз на output row, exact-grid expansion без bilinear | Guard Gray8/MINISBLACK/TOPLEFT/known predictor/layout; RGBA/color/tile/orientation fallback. Bytes/geometry/density/annotations/crop проверять отдельно. Полный native raster не выделять |
| P1, средний codec experiment promotion | `TiffPageDecoder.cs` + новый собственный bounded strip codec в Imaging (по отдельному заданию Б) | 612→303ms в ownexperiment → LZW range dictionary, reuse small arrays/strip buffers, packed BGRA writes | Сначала расширить corpus на dictionary clear/full/KwKwK/width transitions/truncated/EOI/predictor/fill order. Не считать86synthetic hashes полной TIFF совместимостью; malformed input не должен выходить за512MiB/timeout. Fallback обязателен |
| P1, небольшой PDF memory batch | `src/DocView.Imaging/Preparation/SourcePreparationDecoder.cs: InspectPdf`; `src/DocView.Imaging/Pdf/PdfNativeGeometry.cs: Read` | MegaPDF opening отказ → ограничить lifetime native doc/loaded page; измеренный reopen-per-page359ms/8pages | Сохранить Media/Crop boxes, rotation/inheritance/effective geometry, permissions и source seal. Size-only≈2ms не заменяет Read. Большой/обычный/vector/rotated/cropped PDF, 512MiB unchanged, cancellation/actualClose |
| P2, небольшой UI batch после P0 | `EditorThumbnailLane.cs: Changed/Update/PageItem.Refresh`; `DocumentEditorSurface.cs: Changed/Refresh`; `EditorFrameImage.cs: Create`; `EditorPageCanvas.cs: Refresh` | Global notifications, recreated bitmap/toolbar updates, startup617msoutlier → targeted change notifications, cached frozen thumbnail, background bitmap preparation, минимальная Dispatcher publication | Bounds BGRA+native bitmap вместе; cache retire/access revocation/close; hit testing/accessibility/selection unchanged. Измерять stage/input/layout/containers, не только composition callback |
| P2, архитектурный worker batch | `src/DocView.Infrastructure/EditingWorkerTransport/EditingWorkerTransport.cs: RunAsync`; `ProcessEditingArtifactProvider` gates; Worker protocol | One-shot TIFFthumbnail267ms при decode100ms, PDF211ms при decode38ms → worker reuse и sealed decoder context/index | Выигрыш ~150–180ms/request — наблюдаемая разница, не обещание. Protocol/source seal/resident native memory/crash recovery/exclusive PDFium thread нужен новый контракт. Job/process/queue bounds не увеличивать |
| P3, отдельный rendering contract | `PageDecoder.cs`, TIFF/PDF render и `EditorPageCanvas` display geometry | Whole-page extent4MP и большойzoom → ROI/tiles/progressive native slices; annotations overlay без повторного base decode | Пока hypothesis. Exact crop/rotation/text/unknown appearance/export fidelity и cancellation native callbacks. Никакого automatic full-size cache/GPU/default DPI change |

Первый рекомендуемый batch: P0 per-page cache identity + VM delta + stable WPF rows как одна законченная правка; она проверяется по одному замеру «изменена только текущая thumbnail» и не требует worker protocol/new library. Затем latest-viewport scheduler, TIFF gray fast path и PDF memory lifetime. Продвижение экспериментального LZW в production — только после отдельного corpus/fuzz контрактного этапа.

## Ограничения и оставшиеся проверки

Часть private files старых принудительно завершённых неуспешных trials сохранена вне Git. Автоматическая approval review отклонила рекурсивное удаление с причиной `blocked by policy`; безопасная read-only inventory записана в receipt. Это не active processes и не cleanup0 для всей истории: успешные завершённые прогоны имеют свои фактические cleanup proofs, остаток не скрыт. Новые ON/capacity/native-session/self-check/presentation прогоны подготовлены, focused format/verify/Release build обоих tools PASS без warnings/errors, runtime pending. Пользователь указал: расширение RAM после рестарта VM; до него завершить независимую подготовку. `Invoke-FinalValidation.ps1` повторит OFF/ON в одной новой boot/RAM epoch, сравнит46warm pixel hashes, сохранит native call counts и actual cleanup. Final publication после анализа этой новой серии; defaults OFF, product read-only, библиотеки отложены.

Это CPU/VM/OS-cache-warm baseline, не cold disk и не production acceptance. Native short cases20requests, но first viewer thumbnail отдельноprocess-cold, поэтому persistent thumbnail warmN19 (для hugeN2); p95 приN<20 не публикуется. LongN3, WPF firstopen/burstN1. Quantized worker CPU и25ms samples дополняют друг друга; sampled maxima не continuous peaks. LastGcLoh — состояние последнегоGC, не peakLOH. IO job totals включают файлы и pipes, не только диск.

EventPipe/ETW CPU/alloc/waits stacksUnavailable: dotnet-trace/counters отсутствуют, stack profiler не запускался. GPU, legacyruntime performance, SQL, production stamps/output/save/browser gates не измерены. Source-only причины помечены hypothesis. Fullsuite/B15–B18matrix/schema checks не запускались. Финальные проверки ограничены собственными measurement projects, formatting, timer/resource self-check, frame/strip fidelity и actual owned cleanup. Все raw JSONL/traces/corpus остаются вне Git.

Initial build binary capture сохранён, но первые corpus/self-check/measure/UI runs не имеют собственного prelaunch manifest. Их exact harness binary attributionUnavailable; нельзя подставлять initial hash как доказанный hash каждого запуска. Пinned product source/worker/imaging identity, корпус и frame reference сохранены, последующие runs имеют собственные prelaunch manifests. Post-restart pipeline фиксирует все DLLs/EXEs measurement/supervisor/worker и runtime перед каждым run. Первые raw receipts остаются полезным измерением, но эта граница воспроизводимости явно сохранена.
