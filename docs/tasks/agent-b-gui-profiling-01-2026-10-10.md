# B-GUI-PROFILING-01 — большой воспроизводимый GUI-сценарий

ASSIGNED revision40. Ветка **codex/agent-b-gui-profiling-2026-10-10**.
Общая база d47d9563775bd1ecc4d1447292a8837ec40fb067, продуктовый pin 538610d1e42a8366bf166190b6a40bef83f10aec.
Пользователь поручил создать профилирующий мега GUI-сценарий с замерами для определения лучшего подхода. Это исполняемый набор связанных действий в настоящем DocView с отчётом, не новый продуктовый dashboard и не только microbenchmark decoder.
Прочитать [общий контракт](../contracts/tiff-backend-benchmark-v1.md), [ownership40](tiff-profiling-ownership-2026-10-10.json), post-b20-ui-performance-plan, performance/tiff-100mb.md, testing/stand rules и AGENTS.md.

## 1. Независимое начало и продуктовые границы
Сразу создать harness/corpus/measurement schema и снять честный **Managed baseline** на общей базе. Не ждать Native и не продолжать прежнюю UI-polish/console feature задачу.
Владение Б: новые tools/validation/gui-profiling-01/**, tests/DocView.GuiProfiling.Tests/** (свой standalone csproj), docs/performance/gui-profiling-01/**, docs/handoffs/gui-profiling-01/**, docs/audits/agent-b-gui-profiling-01-2026-10-10/**. Existing src/**, solution/Directory.Build.*, packaging, existing tests/fixtures scripts, shared task/state/ADR/DIV read-only. Нужные product events/UIA hooks оформить узким exact patch/request в собственном handoff, А применяет причинно необходимое; не конкурентные правки.
Своим runner можно ссылаться на существующие библиотеки/скрипты без изменения. Переделывать production ради удобства benchmark, обходить authorization/cache/worker границы или вставлять simulator в production composition нельзя.

## 2. Один удобный запуск, конечные подэтапы
Создать Invoke-DocViewGuiProfile.ps1 (рекомендуемые режимы Smoke, Baseline, Compare, Soak; один Full/Mega orchestration возможен) с paths готовых packages, corpus manifest, output root, seed, iterations, deadlines, trace mode. Удобное локальное меню/launcher допустимо, не заменяет automated mode. Preflight только read-only: verify package/source/backend/hashes, ресурсы, доступность owned GUI context, schema/no destructive writes.
Действия через actual GUI/UIA/keyboard/scroll и проверяемые postconditions; не вызывать ViewModel вместо GUI и называть это E2E. Истинный native TIFF идёт через production worker/codec. Если нужна isolated fixture composition, она подменяет только разрешённую metadata/backend границу и явно отмечается; synthetic painted 1000 pages не доказывают performance TIFF.
Каждый сценарий имеет independent finite supervisor, per-action deadline, owned PID/starttime/SessionId/descendants, unique fixtures/TEMP/invocation. Проверять фактическое окончание, finally drain; никакого общего стендового lock, убийства чужих процессов или управления чужими окнами. В одном пользовательском сеансе production SingleInstance сохраняется: варианты запускать последовательно, own synthetic namespace только через существующий тестовый контракт.
Не слать input, если owned foreground недоступен. BLOCKED_ENV честный результат; не ждать бесконечно и не считать отсутствие окна PASS. Долгие прогоны checkpoints/progress, overall budget и resume по manifest без загрязнения статистики.

## 3. Мега GUI-маршрут
Оркестрировать независимые проверяемые subcases и связанный happy path, чтобы локализовать регрессии:
1. Cold application start → main ready → opening TIFF → first useful visible frame. С --console и без отдельно, full file logging одинаковое.
2. Первый/средний/последний/случайный переход страниц, back/forward, continuous thumbnail scroll, resize one/multiple columns, narrow/wide window. Стендовый синтетический документ119 с реально привязанным TIF — основной case; 200-page stress corpus после проверки manifest и 1000-page metadata/native tiers раздельно.
3. Zoom fit/100%/увеличение, rotate/flip/region, preview/editor, несколько независимых документов/окон, быстрое переключение, устаревшие ответы и cancellation. Check final page/frame and selection.
4. Редактор: selection, rotate one/group, crop, annotation/stamp overlays, undo/redo, неизменённые thumbnails не rerender, изменённые обновляются. Сохранение selection/order/labels.
5. Подготовка/выгрузка selected/all TIFF, TIFF↔PDF и mixed raster, reopen, verified pixels/geometry/DPI/tags/layers/page order. Только свои временные output/controlled save targets; не real archive save/overwrite. DB-backed сценарии только по существующему stand fixture contract, без DDL/grants/options/schema probes.
6. Cancel/close during decode/prepare, owned worker failure и restart, truncated/corrupt/unsupported inputs, slow fixture I/O where supported. No UI hang, no stale frame resurrection, errors typed, originals unchanged, cleanup confirmed.
7. Повторное открытие/закрытие и bounded soak для memory/handles/workers/temp drain; idle и back-to-idle.
8. Общая GUI-проверка вне TIFF: archive lists/search/tree paging, menu/popups/Esc, save/copy dialogs, print chooser без output, web dialog close на контролируемой fixture. SQL/UI/control timings отделить от codec results. PDF/JPEG/PNG/BMP контрольная группа.
Факсы не запускать. Physical print/mail/scanner/production endpoints не включать в обычный run. Недоступные external/DPI/modal/session варианты — отдельные gates, не hidden skips.

## 4. Корпус и корректность
Детерминированный synthetic corpus с seed/generator version/SHA256, source bytes ON DISK, pages/dimensions/bits/compression/layout/orientation/tags и expected outputs. Переиспользовать существующий 116737622-byte /200-page stress corpus при наличии и совпавшем hash; не трогать существующий stand fixture. 100 MB означает сжатый файл на диске, не padded файл и не развернутую память.
Малые correctness cases: strips/tiles, bilevel G3/G4, LZW/Deflate/PackBits/uncompressed, JPEG-in-TIFF если поддержан, gray/palette/RGB/alpha, orientations1–8, endian, DPI, Wang tags. G3/G4 допустимы как codec, это не fax work. Большие cases и гигантский single strip только внутри budgets с ожидаемым безопасным отказом при превышении. BigTIFF capability отдельно, не подмена общего сопоставимого набора.
Уточнение пользователя 10.10.2026 22:19 МСК: **документ119 — синтетический документ на стенде**, не production-документ. Он обязателен как основной тяжёлый GUI case: открыть именно119 штатным GUI на существующем стенде, определить привязанный реальный TIF по существующему fixture manifest/разрешённым native read paths, зафиксировать file hash/bytes/page count и измерить настоящий worker pipeline. Не заменять его 1000-page metadata fixture предыдущего proof. Не пересоздавать и не перезаписывать119, его rows/исходные файлы/registry; save/export только в свои controlled outputs. Если привязка/файл недоступны, назвать точный STAND_FIXTURE119_UNAVAILABLE и продолжить корпус, не объявлять blanket production/domain gate. Полный файловый корпус вне Git.
До скоростного сравнения correctness gate: исходные SHA неизменны, pixels/metadata/page order/annotations равнозначны; lossy tolerance заранее. Не объявлять более быстрым вариант, пропустивший операции/слои, отдавший placeholder или отказавший на файле.

## 5. Метрики и профиль
- End-to-end monotonic wall time до verified visible/useful result и полного окончания, отдельно automation polling/input overhead.
- UI input/Dispatcher response, frame-ready/presented milestone только при реально наблюдаемом событии. UIA latency не равна decode time, 1s heartbeat не измеряет frame latency.
- Worker RPC, очередь, open/metadata/read+decode/transform/annotation/encode при доступных границах; correlation IDs. Unknown = null с причиной; parent/child durations не складывать.
- CPU time, allocations/GC pauses где инструмент доступен, working set/private bytes managed/native/main/ALL child workers, handles/threads, IO bytes/counts, worker starts/restarts, cancel/close latency, render requests/cancelled/stale, queue/cache counters, temporary files.
- Peak sum of simultaneous processes отдельно от суммы их независимых пиков. Sampled maxima не называть true peak. Managed allocations не показывают native heap.
- EventPipe/dotnet-trace/counters, ETW/WPR/PerfView лишь доступными разрешёнными средствами; для поиска native горячих путей нужен профиль native stacks/symbols, иначе ограничение. Не устанавливать драйверы/не менять ОС. Profiling-on и timing-only отдельные серии, измерить profiler overhead; trace collection optional и bounded.
- Raw traces/dumps/screenshots вне Git только на synthetic data; в Git код, schema, hashes и безопасные агрегаты.

## 6. Сравнение и выбор
После immutable handoff А взять **два пакета Managed/Native от одного А product source**, проверить их manifests и runtime backend; обе сборки заново измерить тем же runner/corpus/environment. Старый baseline d47 нельзя напрямую противопоставлять Native нового исходника и приписать весь эффект библиотеке.
Сначала CPU, full-page cache OFF, одинаковые logging/viewport/interpolation/worker limits/compression options/bitness/private runtime. Не менять качество, caches, worker lifetime или parallelism одновременно с backend.
Рандомизированные воспроизводимые парные блоки/ABBA, sequential packages; warmup отделён. Cold process ≠ cold OS file cache; системные caches не очищать. Следить за внешней нагрузкой, contamination помечать/повторять по заранее правилу, не выбирать только удачные результаты.
Для основных коротких действий ориентир ≥30 paired samples при допустимом бюджете; для тяжёлых startup/export минимум5 повторов и честно без устойчивого p95 на таком N. Указывать N, median, p95 когда обоснован, max, variability/CI для paired difference; для long sequences вложенные pages не выдавать за независимые runs.
SLO/memory/cancellation budgets записать ДО сравнения; hard correctness/resource limits из текущих contracts. Итог по сценариям: Native быстрее/Managed быстрее/различия неубедительны/несопоставимо. Рекомендация основана на latency, memory, stability, fidelity и сложности поставки. Дополнительные cache/GPU/concurrency варианты — только уже доступные отдельные experiments, default не менять.
Нет Native package — закончить baseline/harness/report, статус READY_FOR_NATIVE_COMPARISON, победителя не придумывать. По доступному pinned handoff выполнить Compare; автономно не merge ветку А и не собирать moving ref.

## 7. Сдача
docs/audits/agent-b-gui-profiling-01-2026-10-10/report.md + report.json.
Готовый runner с коротким README/командами, synthetic corpus generator/manifest, machine-readable per-run JSONL/CSV schema, агрегатор и самостоятельный HTML report: summary, timeline/flamegraph link where available, tables by scenario/backend, failures/gates, hotspots и конкретные предложения А. Значимые выводы со source/package/corpus/runner pins; отчет открывается локально, без внешнего сервиса.
Проверить сам harness на известной задержке/ошибке/timeout/cancel/backend mismatch, чтобы обнаружить ложные PASS и измерение только UI automation. End-to-end прогон на текущей Managed базе обязателен при доступном стенде.
Обычный commit/push только новой Б ветки. Факсы/защищённые файлы/schema/cache default/SQL patterns и чужие процессы не трогать. Никакого продуктового tuning до доказанной причины и отдельного владения; передать findings, не исправлять чужой src.
