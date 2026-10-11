# B-IMAGE-QUALITY-VALIDATION-03 — независимая приёмка деталей, TIFF quality и latency

Ветка codex/agent-b-gui-profiling-2026-10-10. Прочитать [план revision42](image-quality-parallel-plan-2026-10-11.md), AGENTS.md. Продолжить corrections-02; новые независимые проверки готовить параллельно. Product source/build/solution и tests/DocView.Tests/ не менять.

Твой результат — работающий внешний validation toolkit, independent quality/geometry oracles, дополнения к GUI route и отчёт по exact packages А. Не второй вариант renderer/decoder продукта. Текущие correction packages и новая image-quality серия раздельны.

## 1. Использовать уже сделанное

На 0e0083e исправлены runner output path, required outcome acceptance, restore и найдена причина ID search timeout в automation entry. Не переделывать их по старому списку: завершить предусмотренную приёмку revision41 и сохранить interim evidence.
Использовать существующий supervisor, package verification, identity/correlation/CSV aggregation. Не создавать второй несовместимый GUI runner или отдельный logger.
Новые независимые проверки/fixtures: tools/validation/image-quality-03/, tests/DocView.ImageQuality.Validation/; результаты docs/performance/image-quality-03/. Общий runner меняешь только ты. Новые standalone projects собирать собственным скриптом без общих solution/props edits.
Обсуждаемые production diagnostics/viewport contract передавать А через собственный handoff docs/handoffs/image-quality-validation-03/, не менять его исходники.

## 2. Подготовка oracle и матрицы без ожидания А

Инвентаризировать существующие high-resolution/multipage TIFF/PDF, 1-bit/Gray8/MINISWHITE/planar RGB/Wang cases. Existing performance corpus сохранить, новые DB rows не создавать.
Для математической correctness разрешены только небольшие deterministic synthetic fixtures в собственных roots, без персональных данных. Записать generator/seed/hash и ожидаемое значение; это не новый GUI performance corpus и не доказательство archive compatibility.
Сделать independent area/coverage reference для маленьких binary/gray images: точные/высокоточные веса пересечения source pixels с output footprint, включая non-integer ratios, X≠Y, MINISWHITE, edges, line at varied phase. Не вызывать production downsampler внутри oracle.
Создать проверки logical/source/view geometry (DPI X/Y, rotation/flip/crop/scroll) на известных координатах. Не копировать формулу А как единственное доказательство.
Для rendered source-region reference использовать подходящий независимый декодер/render либо заведомо известный synthetic pattern. Если reference использует ту же библиотеку, назвать common-mode risk и дополнить аналитическими checks. Сначала проверить лицензии при новых зависимостях/коде; исходники стороннего ImageEditor не переносить.
Совместимость представлять по tags/structure × read/overview/detail/thumbnail/edit/export/reopen; outcome supported/corrupt/unsupported/resource limit/unverified с причиной. Не считать корректный отказ поддержкой. Если форма недоступна, отдельный gate.

## 3. Actual GUI детализация и актуальность

Дополнить существующий маршрут после фиксированного handoff А:
- TIFF и PDF с мелким текстом/тонкими линиями: большой zoom и pan к разным областям. Доказать появление исходных деталей сравнением actual rendered viewport/crop с source-region reference; один непустой rectangle, metadata или screenshot без сравнения недостаточны.
- Сравнить с прежним увеличенным overview при одинаковой geometry/output size. Предварительно объявить tolerances для растра/antialiasing и сохранить различия; не подобрать threshold после результата.
- Crop/rotation/flip/DPI change, annotations/selection alignment, переход overview→detail, отсутствие двойных аннотаций.
- Rapid zoom/scroll/page switch/doc A→B, правки и undo/redo: late result не подменяет current content. Проверять displayed revision/operation correlation и фактические различимые pixels/patterns.
- Приоритет текущего viewport на фоне длинной ленты; bounded pending work/memory. При close render ожидания завершаются и own processes/resources освобождаются.
- Если А менял transport: контролируемая авария только своего worker, конечный outcome, работающий GUI, корректный restart/новая сессия без stale source. Не завершать процессы по одному имени.

Screenshots/pixel diffs/private traces хранить вне Git в persistent evidence; в репозиторий — safe metrics, hashes, воспроизводимые команды и маленькие synthetic expected outputs по правилам проекта.

## 4. Качество уменьшения

Сравнить baseline bilinear и новый area path на одинаковом source/output geometry/photometric settings: single-pixel lines, thin tables, small text, Gray8/MINISWHITE, non-integer и неодинаковое X/Y уменьшение.
Report: coverage/intensity error против independent oracle, line retention/contrast на известных patterns, visual differences на existing сканах, elapsed/peak memory. Не использовать один PSNR как единственное доказательство читаемости, не обещать OCR quality без OCR эксперимента.
1:1/upscale и цветные/palette/planar cases не должны ошибочно заходить в новый mono fast path. Повреждённые/oversize inputs не вызывают out-of-bounds, ложный успех или обход лимитов.
В обоих backends должна быть одна quality policy; допустимые rounding/antialiasing различия обосновать, не скрыть. Старый Managed bilinear против нового Native area не является сравнением библиотек.

## 5. Сквозная сохранность и latency

Применимые temporary export/reopen сценарии: TIFF/Wang read-edit-write-read, PDF reorder/delete/crop с независимой проверкой text/vector/page geometry; failed preparation/write сохраняет существующий output, не публикует partial. Не трогать archive overwrite/production. Использовать существующие независимые инструменты, не переносить tests А себе с фиктивной независимостью.
Следить за реальными black-on-white semantics, annotation positions и output pixels/структурой, не только page count.
Измерять launch/ready, open/init, decode/render, downsample, IPC, request→actual publication из доступных событий с корреляцией. Неразделимые стадии подписать combined. UI observation overhead видим.
Показывать process-cold и warm-session раздельно, OS caches не сбрасывать. Worker/Main memory, process start count, output dimensions, bytes, cache hit/miss, pending/cancelled/stale requests если доступны; missing = UNKNOWN.
Сценарии: sequential pages, back/forward, revisit нескольким страницам, fast long-thumbnail scroll, документ сменился/отредактирован. Full-page cache OFF в основной серии, не включать hidden experiment самостоятельно.
Оценить рекомендации А по session worker/cache/copies по измерениям, а не C vs C# или названию API.

## 6. Серии и handoff

До появления новых пакетов закончить toolkit/oracle, снять подходящий bounded baseline на frozen существующем package, дать А failure reproducers и ожидаемую схему.
Corrections-02 final series не задерживать ради всех новых возможностей: выполнить её на соответствующих frozen packages. Quality-03 — отдельный versioned route/series. Изменение сценария требует нового hash и новой полной серии.
Для финального нового общего маршрута — три полных прогона Managed и три Native одного product source/tree, одного runner/corpus/quality/settings. Не добавлять ещё одну идентичную серию, если уже есть exact соответствующая. Каждая попытка/outcome сохранена; successful mean только из трёх успешных required outcomes, failures отдельно. Пилот/2 наблюдения не baseline.
Arithmetic mean — основной итог; median дополнительна. Не объявлять p95 по трём runs устойчивым tail показателем. Для request-level distribution явно N и группировка, исключить смешение unrelated операций.
Если package/telemetry отсутствует: сообщить конкретный dependent gate, продолжить независимые проверки, не объявлять всю работу DONE и не создавать заглушки с PASS.

Отчёт docs/audits/agent-b-image-quality-03-2026-10-11/report.md + report.json: реализация toolkit/tests, fixed inputs/reference provenance, product/runner/route hashes, quality and compatibility matrices, individual times/mean, resource/lifecycle results, gaps и рекомендации. Self-contained bundle + hash + smoke command, без SDK если это поддержано текущим toolkit.
Обычный commit/push своей ветки. Production fixes только handoff А. Не merge, не запускать факсы и не менять output/cache policies ради хороших цифр.
