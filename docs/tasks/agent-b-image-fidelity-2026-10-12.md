# B-IMAGE-FIDELITY-47 — независимая проверка качества TIFF/PDF и выходных файлов

Рабочая ветка **codex/agent-b-image-fidelity-2026-10-12**. [Общий план/ownership](archive-replacement-image-fidelity-plan-2026-10-12.md), AGENTS.md обязательны. Новое назначение снимает паузу только для этого scope. Product baseline **d39c8cd35c4390089772b71376e85e2453d15c8a**, не moving branch А. Цель — закрыть конкретные пробелы пункта6, не возобновить Full performance campaign/close122.

## B1. Повторное использование и точные версии

Прочитать revision45-final/current-status, финальный quality03 handoff/quality-contract и свои independent oracle/compatibility reports. Сохранить прежние отрицательные результаты. TIFF→PDF по шести cases, area162/162 и Wang616709 pixels — уже существующее ограниченное доказательство, не новый общий PASS и не повод повторить все старые серии.

Проверять неизменённый baseline на Managed и Native с одной quality policy/cacheOFF. Разрешена локальная сборка обоих вариантов по существующим MSBuild инструкциям в отдельных output/bin/obj; src/build/solution не менять. Зафиксировать product source/tree, backend runtime identity, binary inventories, runner/route/corpus/reference hashes. Старые5639573d packages можно использовать только как отдельный явно подписанный baseline; результаты нельзя приписать d39c8cd35c4390089772b71376e85e2453d15c8a.

Переиспользовать existing tools/validation/image-quality-03. При необходимости отдельного test project создать tests/DocView.ImageQuality.Validation в своём scope без изменения общей solution. Новый orchestration/UI proof — tools/validation/image-fidelity-47. Existing GUI profiler/GuiProof/supervisor использовать read-only или через новый тонкий caller; не создавать второй несовместимый lifecycle framework. Если общий helper требует правки вне ownership — exact patch proposal, не самовольный edit. Не ждать новых пакетов А: его archive replacement — другая задача.

## B2. Матрица и независимый эталон

Подготовить компактную matrix.csv: формат/структура/операция/expected preservation/source/reference/backend/outcome. Использовать существующие corpus inputs; маленькие deterministic synthetic fixtures разрешены для математической correctness/негативных контролей в своих roots, не новый performance corpus/SQL документы.

Для каждого oracle указать происхождение, независимость от product algorithm/library и лицензию. Собственный вывод продукта не является эталоном самому себе. При общей библиотеке явно common-mode risk и дополнительная независимая аналитическая/структурная проверка. Порог сравнения объявить до запуска, не подбирать после результата. Проверить чувствительность oracle намеренно испорченным result: пропавшая annotation, page reorder, wrong polarity, scale/DPI, clip, partial output — всё в own copies.

Обязательное покрытие:
- TIFF: bitonal/gray/RGB и имеющиеся supported planar/palette; MINISWHITE/MINISBLACK, strips/tiles, fractional/anisotropic scaling, нестандартный X/Y DPI, orientation/rotation/flip/crop, большие и многостраничные existing files.
- PDF: text/vector geometry, мелкий текст/тонкие линии, embedded/substituted fonts и Cyrillic при наличии fixtures, page order, MediaBox/CropBox/rotation/physical size, прозрачность/layers/annotations по действительному product contract.
- Wang: имеющиеся типы bitmap/text/line/rectangle/note и supported flags/fonts/transparency; их retention/positions после crop/rotation/flip/reorder/save/reopen. Не сводить всё к одному coloured bitmap case.
- Недопустимые/повреждённые/неподдержанные варианты: typed correct refusal и сохранность исходника; это не PASS поддержки.

Не требовать text/vector retention у явно документированного rasterized output. Для каждого режима сначала определить обещанный результат: lossless/preserved structure/intentional rasterization/unsupported. Не объявлять разницу DPI дефектом только по сравнению TIFF300dpi с PDF render200dpi; сравнивать samples и physical geometry в согласованной сетке.

## B3. Actual display и round-trip

На реально созданных WPF main preview/child editor/inline shared surface, с настоящими workers, проверить overview→detail, zoom/pan/edge crop, overlay alignment, hidden/all annotations, переключение страницы/документа, edit/undo/redo. Измерять действительно назначенный bitmap/viewport и независимые pixels/geometry, не только metadata/screenshot existence.

Для PDF отдельно структура text/vector и displayed raster; нужны оба там, где контракт обещает оба. Для Wang доказать отсутствие двойной отрисовки/потери/перемещения и сохранение прочих страниц. Physical compositor/input не подтверждены assigned BitmapSource — пометить уровень проверки. Если нет foreground/DPI среды, не бесконечно перехватывать focus, сохранить конкретный BLOCKED_ENV и продолжить независимые случаи.

Round-trip: existing supported TIFF→TIFF/PDF→PDF/TIFF→PDF, reorder/delete/rotate/flip/crop и annotations/marks; read-edit-prepare-export-reopen в own paths. Page count недостаточно: samples/порядок/physical size/structure/annotation semantics/source hash. Actual GUI export с недоступным правом — отдельный blocked case; controlled artifact output его не подменяет.

## B4. Независимая матрица сбоев выходного файла

Проверить в собственном disposable output directory: отмена до/во время подготовки, controlled worker crash, failed write/final publication, existing target/collision, locked source/target и ACL-denied там, где это возможно без изменения системных прав. Short writes/space exhaustion моделировать конечным тестовым sink/fault port; не заполнять системный диск и не менять общие ACL/сетевые настройки.

После каждого сбоя independently проверить hash исходника/существующей цели, отсутствие опубликованного partial как Success, корректный outcome, состояние temporary resources и finite worker drain. Политика local output может обещать atomic replace, архивный SQL+file save — не распределённую атомарность; не переносить утверждение между ними. Б не выполняет archive replacement и не меняет БД. Не внедрять production fault switches ради теста: использовать existing seams или представить точный недостающий seam как предложение.

Потеря ответа не разрешает повторную отправку. Cleanup должен относиться только к own paths/PID/start/session; исходный failure сохраняется даже при последующем успешном cleanup.

## B5. Объём, дефекты и завершение

Это correctness-пакет: один полный детерминированный проход каждой объявленной applicable matrix на обоих backend; целевые повторы нужны для конкретного race/failure либо проверки исправления. Не запускать старые Full3×backend/новые stress/soak серии. Время и peak memory фиксировать как вспомогательные наблюдения с scope, не выводить победителя TIFF-библиотек и не объявлять full application benchmark.

Product findings классифицировать отдельно от fixture/oracle/automation/environment errors. Каждый confirmed finding: severity, user-visible effect, exact pins, минимальный reproducer, expected/actual, evidence/hash, suspected source с явной гипотезой, требуемый regression. Исправлять собственный toolkit и перепроверять. Product source read-only; handoff координатору в docs/handoffs/image-fidelity-47/findings.md. Не передавать А неограниченный список imaging fixes поверх его текущей задачи и не ждать его ветку.

Результаты: docs/audits/agent-b-image-fidelity-2026-10-12/report.md + report.json; docs/performance/image-fidelity-47/matrix.csv и findings.csv; воспроизводимые команды/versions/ожидаемые outcomes; сводка поддержано/неподдержано/дефект/непроверено отдельно по двум backend. Старые successes не выдавать за сегодняшние проверки. Updated standalone toolkit со своим hash и finite smoke, без пользовательского product deployment/SDK/секретов/реальных документов в ZIP или Git.

Полный handoff означает закрытую объявленную matrix или поимённые оставшиеся gates, не обещание всей PDF/Wang specification. Exact failures и отсутствующее покрытие сохранить. Обычный commit/push своей ветки; после сдачи ожидать координатора. Факсы, close122, новые SQL rights/fixtures, default cache/backend и продукт А вне задания.
