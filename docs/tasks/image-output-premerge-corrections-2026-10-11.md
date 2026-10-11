# Revision45 — review R44 и исправления перед merge

Основание: поручение пользователя 11.10.2026 19:35 МСК «Оба агента отписались. Проверяй и действуем по утвержденному плану».
Решение координатора: **CHANGES_REQUIRED, merge не выполняется**. Условие «если всё хорошо» не выполнено из-за отказов обязательного TIFF→PDF export и незакрытой Full matrix. Это продолжение текущего image workflow, не новый функциональный пакет.

## Проверенные версии и границы review

- А: 1010c7edfff03aa33f11e4423377e97d447d2466.
- Б: 8d8cbb18034bb3ed2df330c7fea3064a4143c2aa.
- Product pair: 6f7dde074093c17384d3c4422380e16ebbcdfd9d, tree48af091cc9cf57c71ad2f95dbf16f971729214ef.
- Integration: ab2a1eeb1bd70571f74c5a8977672d640da7a303, остаётся без изменений.
- Final matrix runner: 2ab25ddd9afdedb964e3a90b236cb7cf498c29b0.

Координатор сверил изменения, исходники cancellation/menu/worker preparation и raw receipts/CSV в Git. Windows runtime самостоятельно не повторял; локальные опубликованные ZIP не перехешировал. Runtime результаты ниже — проверенные отчётные свидетельства агентов, с их exact pins.

## Что принимается в своей области

1. R44-1: CancelablePreviewGridSplitter сначала отменяет framework resize, затем завершает Thumb; два прежних preview interception пути устранены. Есть actual-WPF event-sequence proofs (49 checks на вариант) и независимые опубликованные preview/editor physical pilots для обоих backend. Старый дефект commit-on-Escape закрыт в проверенной области PDF pilots, не объявлять доказанным every-heavy-document lifecycle.
2. R44-2: owned context menus Page/Thumbnail, Download/Print Selected/All, empty selection и cleanup реализованы и проверены. Published-main stale scope закрывается; отдельный exact-source WPF fixture с simulated ports проверяет восемь disabled leaves и reopen. Не выдавать fixture за real-domain acceptance.
3. CoreGui 3/3 Managed и 3/3 Native на новой паре: средние 88547.854533 и 88555.020200 мс. Разница около7 мс не доказывает преимущество backend. Это inclusive GUI route, не время чистого codec.
4. Исправленная проверка layout preferences обосновывает допуск не более одного физического пикселя через реальные ширину/DPI и отдельно проверяет geometry. Исходные неуспешные попытки сохранены.
5. Protected DocumentEditingHostService.cs в обеих ветках: abf9a00dd0f61be53ee2f8530d805368d6b83e76. Б product source не менял.

## Что мешает merge

Full Managed завершил одну попытку за718477.8771 мс: 270 PASS, 7 ERROR, 3 TIMEOUT; это не успешная серия и не среднее.
Подтверждено по steps.csv и receipts:
- 119,37314,37315,122: local TIFF→PDF export не создал PDF; Unsupported и SourceAcquire. На Native119 отдельно повторён тот же отказ.
- 123,121: PDF создан, но строгий rendered-hash oracle не совпал.
- editor124/121 и preview122: последующий drag после cancel timeout.
- preview37317: reverse width-restoration изменил selection.
Короткие Native gesture probes прошли; они не стирают длинные failures. Полная Native серия и оставшиеся Full повторы разумно остановлены до устранения воспроизводимого отказа.

Источники в ветке Б:
- docs/handoffs/gui-profiling-01/revision44-final.md и current-status.json.
- docs/audits/agent-b-gui-profiling-corrections-02-2026-10-11/revision44-full-managed/steps.csv, source-acquire-errors.json, run-1-receipts/.
- .../revision44-source-acquire-native/source-acquire-errors.json и report.md.
- .../revision44-targeted/targeted-results.json; final-output-managed/native отдельные более поздние menu receipts.

### Уточнение причины: ещё не доказано, что сломан held-source copy

ProcessEditingArtifactProvider.RunPreparationAsync использует один catch SourcePreparationFailureException и текст «Editing source preparation ended» как для PrepareArtifact, так и для PrepareNativeOutput.
NativeOutputHost тоже сворачивает NotSupportedException в Unsupported; наружный SourceAcquire — этап IDiskOutputArtifactSource.AcquireAsync, включающий output preparation.
Следовательно, эти два сообщения не локализуют отказ в PrepareHeldAsync или выборе TIFF backend.

Просмотренный PdfTiffSource.Validate проверяет DPI и pixel budget; Create допускает ограниченный набор PixelTags. PdfRasterSource содержит MaximumPagePixels=12_000_000 и MaximumIncludedPixels=24_000_000. Это направления диагностики, а не установленный конкретный диагноз119.
Нужны исходный structured Operation/RequestId и точный worker mode/typed refusal reason. Не назначать переписывание held-source transport на основании одного имени стадии.

Receipt123 показывает source2400×3200/300DPI, а rendered PDF frame1600×2133/200DPI и gray133→132. Это может быть различие растеризации/масштабирования. Данные описывают worker render, а не извлечённый embedded image PDF; не утверждать потерю исходного разрешения в файле без проверки его image object и physical page box.

## Агент А — A-OUTPUT-CORRECTIONS-45

Та же ветка codex/agent-a-native-libtiff-2026-10-10. Единственный владелец product/related tests/build.
1. На exact pair воспроизвести119 (200 страниц, не1000): editor Page → Download Selected → одна страница → уникальная локальная папка → PDF → подтвердить local destination. Без archive save. Затем119/37314/37315/122 проверить отдельно по фактическим отличиям source tags/geometry/DPI/формата. Существующий корпус не заменять более простым.
2. Локализовать конкретную failing stage/guard: preparation/copy, native conversion admission, metadata/layers, raster budget, final verification. Передать короткую причинную таблицу document→stage→condition→fix. Добавить минимальные typed diagnostic reasons/correlation при необходимости; существующие raw-console/protected-file правила сохранить. Не исправлять неустановленную причину.
3. Исправить пользовательский экспорт для существующих поддерживаемых источников, сохранив исходные байты и physical geometry/layers. Если проблема — общий whole-page allocation budget, реализовать ограниченный worker путь с освобождением ресурсов, а не просто увеличить константы/квоты. Если отказ связан с metadata, различать безвредные описательные теги и значимые profiles/orientation/Wang: не удалять все неизвестные данные и не обходить integrity/rights guards. Обоснование изменения capability/DIV записать по действующим полномочиям.
4. Если конкретная возможность объективно остаётся неподдержанной и её нельзя безопасно реализовать в текущем scope, зафиксировать точные свойства и корректное объяснение пользователю; это остаётся OPEN/BLOCKED, не основание вычеркнуть документ из обязательного маршрута или объявить весь экспорт готовым.
5. Для123/121 предоставить Б factual output contract: embedded pixel dimensions/samples, MediaBox/CropBox/physical size, crop/rotation/color/layer intent. Предпочитать сохранение исходных samples, если это контракт текущего writer. Не подгонять product под побитовое равенство разных preview renderers.
6. Выполнить regression actual worker→output→independent reopen: Selected/All, исходные хеши, pages/geometry/content/layers, cancellation/close/partial cleanup; affected TIFF/PDF/PNG/JPG/BMP cases по изменённым контрактам. Проверки должны выявлять wrong-page/blank/cropped/lost-layer output, а не только существование файла.
7. Выпустить новую immutable Managed/Native pair одного clean source/tree с R44 fix и текущим UI. Exact inventory/runtime identity, changed-file→tests, typed refusal/capability map и output contract передать Б. Старую pair6f7dde07 и её evidence не переписывать.
8. Performance follow-up пока ограничить причинным разбором тех же export/lifecycle путей: где observed время приходится на очередь, SQL/SMB/worker, ожидание runner или UI. Из отчёта Б не делать вывод о codec bottleneck. Отдельно объяснить повторные Signature.Read по call sites/OperationId; не убирать требуемые server-visible reads и не вводить cache ради зелёного замера. Выявленный sync-over-async/redundant reload исправлять только с воспроизведением/проверкой; широкий рефакторинг до pair запрещён.
9. Не начинать отложенные console filters, не менять profiler Б или protected DocumentEditingHostService.cs. Если корень требует protected file, опубликовать точный минимальный proposal координатору, не обходить запрет альтернативным host.

Handoff: docs/handoffs/image-output-corrections-45/agent-a.md и report.json с cause/fix/pins/checks/open gates.

## Агент Б — B-FULL-VALIDATION-45

Та же ветка codex/agent-b-gui-profiling-2026-10-10. Только external runner/oracles/reports; product source read-only.
1. Сохранить все R44 PASS/FAIL immutable. Пока А исправляет export, независимо разобраться с remaining physical failures и conversion oracle. Не запускать бесконечно весь12-минутный маршрут на известном отказе.
2. Для gestures разделить forward release, held Escape, следующий drag и reverse restoration. Проверять exact foreground/start/session, hit target, keyboard focus и capture после mouse-down, до move. Если setup не соответствует контракту — отдельный SETUP_BLOCKED/runner defect, не product timing и не молчаливый retry до PASS. При допустимом setup и ошибке — короткий causal reproducer А. В long route проверить те же editor124/121,preview122/37317; standalone PASS не закрывает order-dependent failure.
3. Reverse restoration — отдельный проверяемый шаг. Selection/anchor до/после каждого жеста фиксировать ДО compensation. Cleanup не может превращать failed assertion в PASS. Поправить только доказанно неверный oracle/input route, все первоначальные результаты оставить.
4. По TIFF123/121 отделить два доказательства: сохранность embedded pixels/physical geometry в PDF и fidelity его displayed/rendered представления. Использовать независимый readback/reference по factual contract А; сравнивать согласованные координаты/размер/цвет/DPI. Не снижать порог постфактум, не выдавать source300 vs PDF-render200 за потерю resolution encoded image. Обоснованный resampling-aware критерий зафиксировать ДО новой приёмки и снабдить negative controls (wrong page, смещение/crop, gray bias/loss of stroke/layer). Старый strict hash FAIL остаётся историческим фактом.
5. Сохраняются ранее назначенные independent displayed-WPF PDF/text/overlay/latest-publication, Wang и atomic-output gates. Продолжить их в доступном scoped виде; каждое отсутствие evidence явно отражать. Worker-only oracle не заменяет displayed-WPF proof. Это старый scope, не новый performance corpus.
6. По новой pair А сначала короткие functional export pilots на119/37314/37315/122, quality cases123/121 и затронутые gestures на обоих backend. Успех реального main GUI, файлов и cleanup, а не только fixture. Предварительно сверить source/tree/package hashes/runtime identity.
7. После targeted PASS — завершить Full matrix по3 успешных полных сравнимых повтора каждого backend, существующие11 документов и1000-page сценарии сохранить. При новом воспроизводимом дефекте остановить длинные повторы и передать reproducer. Core отдельно; unchanged Core evidence можно сохранить только с точными labels, изменённые маршруты проверить заново. Failed/blocked не входят в успешные means.
8. Measurement reports: отдельные длительности product spans, runner waits, intentional holds и cleanup, где реально измерены. Top slow actions объяснить по correlation; parent/child inclusive не складывать и не вычитать как exclusive CPU. Не объявлять полноту вызовов без dropped-event counters. User/domain deferred gates не пытаться закрыть simulator grants.
9. После изменения runner новый hash/ZIP/readme и self-contained invocation. Сохранить отсутствие SDK/документов/credentials в передаваемом bundle. No fake green, no source bypass, no archive overwrite, никаких изменений прав стенда.

Handoff: docs/handoffs/gui-profiling-01/revision45-final.md и актуальный current-status.md/json, pins/results/remaining gates; источник каждого вывода явный.

## Порядок завершения

А и Б продолжают непересекающиеся задачи в текущих ветках. А выпускает исправленную pair; Б независимо принимает. Обычный push только своей ветки, никаких agent merge/force/reset/clean/rebase/импорта moving sibling. Факсы paused; no shared stand lock; finite supervisors, cleanup только own PID/start/session. Protected/cache/SQL/schema/SingleInstance/console/ADR0007 ограничения сохраняются.

Координатор затем повторно проверяет точные финальные heads и закрытие required gates. Только после успешной проверки — merge в codex/docview-rewrite, отдельная рабочая ветка А от exact merge SHA, исходная проверка merge, затем уже утверждённый A-POSTMERGE-CONSOLE-FILTERS-01 отдельными коммитами. Задание фильтров сохранено QUEUED_AFTER_MERGE; этот review его не отменяет и не активирует.
Публикация docs не запускает внешние процессы агентов.
