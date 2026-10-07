# A-IMG-PERF-01 — Document Image Editor Performance Boost Audit

**ACTIVE, агент А**, `codex/agent-a-b15-b18`. Пользователь поручил этот аудит после приёмки текущей работы; [A-B15-B18-R1 принят](../audits/agent-a-b15-b18-review-fixes-acceptance-2026-10-07.md). Начать сейчас, выполнить весь аудит одним пакетом. Не ждать B20: это отдельный ранний аудит редактора, не закрытие общего post-B20 performance/UI audit.

## Цель и результат

Найти измеренные причины задержек и избыточной памяти Document Image Editor нового DocView, сопоставить существенные пути с legacy и выдать приоритетный, технически конкретный план ускорения. **Аудит, измерения и рекомендации; реализация продуктовых оптимизаций отдельным заданием после review.** Не обещать проценты ускорения без эксперимента.

## База и владение

- Product baseline: `2c02b540d599e7bebb695ae05d3bc891da826570` (валидированный code ancestor `0a078c63`). Свежий task commit добавляет только документы. Записать exact checkout SHA, product tree, Release binary hashes и конфигурацию.
- Оставаться в своей ветке; сохранить незакоммиченную/untracked работу, особенно пользовательский root `DocumentEditingHostService.cs`. Ни reset/clean/force, ни переключения чужого checkout.
- Читать любой относящийся source; писать только **новые** `docs/audits/document-image-editor-performance/**` и `tools/performance/document-image-editor/**`. Новый автономный measurement project внутри tools разрешён; существующие csproj/solution/product/Guard/config/tests не менять.
- Б продолжает B13/B14/shared wiring и владеет существующими editor/artifact/worker/save/output файлами. Они для А read-only. Измерять сохранённый baseline в отдельном каталоге output, не сборки/каталоги работающего Б; не объединять движущуюся Б-ветку ради аудита.
- Возможные изменения существующих файлов перечислить как future patch plan с точными paths/владельцем/риском. Benchmark-local эксперимент допустим в собственном harness, но не выдаётся за ускорение production UI.
- Обычный push только `HEAD:refs/heads/codex/agent-a-b15-b18`. Старые ветки и refs не менять. Координационные файлы — координатор.

## 1. Карта исполнения и исходные ограничения

Прочитать AGENTS, docs/agent-reference/architecture-runtime.md, testing.md, docs/features/document-page-cache.md, docs/performance/tiff-100mb.md, docs/audits/post-b20-ui-performance-plan.md и релевантные content/editing/annotations assignments. Прежние цифры — исторические, не новый baseline.

Проследить UI action → VM/session → queue/lease/IPC → codec/render → pixel copies → Dispatcher/display → cleanup:
- `src/DocView.Presentation.Wpf/DocumentEditor/`, `Content/`;
- `src/DocView.Presentation.Core/DocumentEditorViewModel/`, `Content/`;
- `src/DocView.Application/DocumentEditingSession/`, `Content/`;
- `src/DocView.Infrastructure/ProcessEditingArtifactProvider/`, `EditingWorkerTransport/`, `Content/`;
- `src/DocView.Imaging*/`, renderer/cache/annotation/stamp paths и existing measurement tools.
Сверить legacy `Kesco.Lib.Win.DocumentImageEditor` по доступному исходнику/подмодулю read-only. Не считать одинаково названные классы одним runtime путём. Отдельно viewer vs editor draft path, thumbnails vs current displayed frame vs full-page cache; перечислить фактически подключённые и недоступные paths.

## 2. Воспроизводимый baseline и корпус

Release x64; записать ОС/.NET, CPU/RAM, VM limits, storage, GPU/driver/fallback, process/job/queue limits, effective cache/log settings, DPI и размеры viewport. **Full-page cache OFF, CPU baseline**; thumbnail cache и displayed frame учитывать отдельно. Не менять defaults, лимиты, GC, права, драйверы/ОС. GPU или cache-ON только отдельный явно подписанный процессный эксперимент, если уже поддержаны штатными настройками; они не подменяют обязательный OFF baseline.

Использовать существующий синтетический TIFF 116737622 bytes / 200 pages из tiff-100mb.md, проверить hash и доступность. Если отсутствует — создать воспроизводимый аналог в личном TEMP; сравнения обозначить новым корпусом. Размер «100 MB» относится к сжатому файлу на диске. Добавить небольшой TIFF, поддерживаемый многостраничный PDF и вариант с annotations/stamps; размеры страниц/форматы/число слоёв/страниц и seed/hash занести в manifest. Большой единичный растр/повреждённый файл — bounded negative case только в существующих limits. Не регистрировать fixtures в общих SQL/archive и не менять чужие документы.

Разделять process-cold/JIT, warm и файловый cache ОС. Не называть новый процесс cold disk и не сбрасывать системный cache. Выполнить достаточные повторы для median/max; p95 только при разумной выборке (рекомендуемо N≥20 для коротких операций), явно указать N и методику. Длительные сценарии — небольшой конечный N с честным разбросом. Stop criteria и deadlines задать до запуска.

## 3. Сквозные сценарии и метрики

Проверить применимые пути:
1. Открытие → первая полезная страница; первая/последняя/средняя/возврат; несколько независимых открытых документов.
2. Быстрая смена страниц и scrolling thumbnails: virtualization/recycling, visible/prefetch, отмена устаревшего render, поздние результаты и количество реально созданных элементов.
3. Zoom/pan/rotate/crop, annotations/stamps, undo/redo: отдельно edit state и pixel/render latency; повторный decode, пересоздание bitmap, layout/invalidation.
4. Подготовка edit output/save/export — только read-only анализ стыков и изолированный synthetic preparation, если это не пишет общие данные. Не захватывать реализацию B13/B14.
5. Cancel/close во время decode; worker failure/restart по существующему контролируемому механизму; серия open/close для возврата памяти, handles, streams и temp files.

Измерять user-visible latency и Dispatcher/input stall, wall time, CPU, allocated/retained managed bytes, GC/LOH, peak или sampled private bytes/working set **parent и всех workers**, handles/threads, queued/stale work, число decodes/IPC и объём копий/IO. Sampled maxima не называть непрерывным peak. Не путать UI Automation wait с временем продукта.

По доступности снять EventPipe/dotnet-trace/counters/ETW профили CPU/allocations/waits/IO на синтетических данных. Профилированный и обычный прогон разделить. Если метрику/профиль получить нельзя — обозначить Unavailable с конкретной причиной, продолжить доступные сценарии. Не рисовать чисел по source-only предположению.

## 4. Причины и план performance boost

Каждое наблюдение: сценарий и размер → измерение → profile/source evidence с exact file/method → причина → рекомендуемое изменение → expected effect (measured либо hypothesis) → fidelity/ownership/cancel/memory риск → проверка → объём работы/приоритет/владелец файлов.

Особое внимание: sync waits/Dispatcher work; повторный TIFF directory scan/PDF open; лишние BGRA/bitmap/stream copies; allocations и LOH; native process startup/IPC; render coalescing и bounded backpressure; stale work; кэш-ключи/инвалидация; thumbnail virtualization; annotations/stamps invalidating весь кадр; lifetime/retained resources. Не удалять проверки прав/revision/leases ради скорости и не включать full-size cache по умолчанию.

Выдать top 5–10 реально обоснованных улучшений либо меньше, если evidence не поддерживает больше. Разделить быстрые локальные правки и архитектурные варианты; назвать ожидаемый потолок по профилю, зависимости от Б и рекомендуемый первый implementation batch. Для CPU/GPU/SIMD/tiling/pooling обсуждать только относящиеся к измеренному bottleneck варианты. Новый renderer/зависимость не устанавливать и не внедрять в этом задании.

## Проверки и завершение

Это не полный suite и не повтор MERGE-VAL/B15–B18. Для новых measurement tools — целевая сборка и минимальная проверка точности таймера/учёта ресурсов; correctness/fidelity применимых изображений проверять по исходным hash/page geometry и независимому результату там, где он доступен. Все GUI/native runs — finite supervisor и неизменённый Guard438ee53, только собственные processes. Local session lease не разрешает параллельную mutation общего SQL/archive; использовать личный corpus и согласованное свободное окно нагрузки. Тяжёлые замеры не совмещать с нагрузкой Б; при занятом стенде закончить source/harness часть, явно указать измерения, ожидающие стенда.

Опубликовать:
- `docs/audits/document-image-editor-performance/report.md`: итог, карта pipeline, baseline, evidence, hotspots, приоритетный план, ограничения;
- `baseline.csv` и `receipt.json`: безопасные числа/units/N, source/binary/corpus hashes, окружение, команды, exits, test/tool versions, PASS/FAIL/Unavailable и actual cleanup;
- README/код воспроизведения в своём tools-каталоге, если нужен новый harness.

Raw traces/dumps/PNG/большие TIFF/PDF/TRX — вне Git; не включать содержимое документов, credentials или необработанные логи. Handoff должен позволять повторить замеры и принять конкретный implementation batch. Не объявлять продукт ускоренным по одному аудиту, не закрывать B20 или production parity. После полного push ждать review.
