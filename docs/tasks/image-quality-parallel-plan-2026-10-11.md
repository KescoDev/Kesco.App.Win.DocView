# Revision42 — детализация и качество изображений: непересекающиеся задания

Поручение пользователя 11.10.2026 09:52 МСК: оценить приложенные рекомендации и назначить полезные изменения двум агентам без взаимных помех.
Основание: DocView-Agent-Improvement-Prompt.md, SHA256 66695d002c5920cf30017fb117c4f55a5cdaab1bc08469aaaf390482fb1c8941. Это рекомендации по старому срезу ab2a1ee, не доказательство дефектов текущей версии. Исходный сторонний анализ заново не проводился; код ImageEditor не импортировать.

## Оценка актуальности

| Рекомендация | Сверка текущего опубликованного кода | Решение |
| --- | --- | --- |
| Детали источника при zoom вместо растянутого overview | А d022e834: EditorDisplayGeometry ограничивает rendition; EditorPageCanvas показывает один Image со Stretch.Fill. TiffPageDecoder уже принимает Region | Принять как основной новый функционал; использовать существующий ROI/transform pipeline, не писать второй редактор |
| Снижение launch/open расходов редактора | EditingWorkerTransport по-прежнему one-shot; просмотр имеет другой lifecycle | Сначала измерить, затем менять только при доказанном выигрыше |
| Area/coverage downsampling 1-bit/Gray TIFF | В TiffPageDecoder остаётся bilinear resampling | Принять ограниченный по памяти quality path с независимым oracle и измерением цены |
| Совместимость TIFF/PDF/Wang | Native implementation и 91/backend regression уже есть; архивная полнота не доказана | Дополнить пробелы матрицы, не повторять весь выполненный пакет и не снимать лимиты |
| Cache/prefetch/copies | Уже есть bounded caches/virtualization | Только измеряемые изменения; full-page cache по-прежнему OFF |
| Native LibTiff | А уже внедрил альтернативу, два пакета; Б уже получил сравнение | Не создавать второе внедрение/новый runtime switch; продолжить согласованный Managed/Native experiment |

Проверенные remote heads перед публикацией: А d022e8342dbf26248af9599dc9f283a1a8572781; Б 0e0083e11bab0e07ecf9e88f8e07a841878d2e18.
Б уже опубликовал interim revision41: source-path/acceptance/restore fixes и pilot, поиск был ошибкой runner (видимый Menu.FindDocument вместо отсутствующего Archive.FindDocument). Это не финальная приёмка Б; А не должен чинить product search по старому timeout без нового reproducer. Читать immutable intermediate-report.md/json Б.

## Порядок, чтобы не сорвать текущую работу

Revision41 НЕ отменена. А сначала заканчивает A-IMAGE-CORRECTIONS-02 и выпускает immutable correction packages/handoff; затем выполняет A-IMAGE-DETAIL-QUALITY-03 без ожидания окончания измерений Б. Не заменять correction packages следующей сборкой.
Б заканчивает B-GUI-PROFILING-CORRECTIONS-02; подготовку новых quality/geometry/compatibility проверок может выполнять параллельно уже сейчас. Final revision41 series работает только с frozen revision41 packages, независимо от дальнейших изменений А.
После quality handoff А Б выполняет независимую приёмку новых возможностей. Отсутствие будущего package не блокирует разработку проверок и baseline; только final acceptance зависит от handoff.
Новые задачи не разрешают merge. Продолжать текущие ветки:
- А: codex/agent-a-native-libtiff-2026-10-10.
- Б: codex/agent-b-gui-profiling-2026-10-10.
Сохранять local/untracked работу, обычный push только своей ветки; не reset/clean/force/rebase, не merge/cherry-pick чужой source.

## Один файл — один владелец

А — единственный владелец product реализации для revision41+42:
- src/DocView.Imaging/, Imaging.Contracts/, Imaging.Worker/, Imaging.Rasterization/, native/docview-tiff/;
- Infrastructure/Content/, Editing/, EditingWorkerTransport/ и причинно необходимые renderer/session adapters;
- Application/Content/, DocumentEditingSession/ и связанные порты; Presentation.Core/DocumentEditorViewModel/ и связанные current-page/thumbnail ViewModels;
- WPF DocumentEditor/, DocumentEditorSurface/Window и Content/ для viewport/overlay/thumbnail integration;
- необходимые общие build/protocol/packaging changes, product tests в tests/DocView.Tests/, product feature/ADR/DIV документация.
Это добавление к узкому product scope revision41, не право общего рефакторинга. Protected DocumentEditingHostService.cs остаётся read-only; каждый новый изменённый путь связать с пунктом задания.
Новые handoff/audit А: docs/handoffs/image-quality-03/, docs/audits/agent-a-image-quality-03-2026-10-11/.

Б — единственный владелец внешнего измерителя и независимой quality-проверки:
- прежние tools/validation/gui-profiling-01/, tests/DocView.GuiProfiling.Tests/, docs/performance/gui-profiling-01/;
- новые tools/validation/image-quality-03/, tests/DocView.ImageQuality.Validation/, docs/performance/image-quality-03/;
- docs/handoffs/image-quality-validation-03/, docs/audits/agent-b-image-quality-03-2026-10-11/.
Б не меняет product src, общий solution/build/package config, product tests А. Новый standalone validation project подключается собственным скриптом, без редактирования solution. А не меняет tests/tools/reports Б.
AGENTS.md, docs/tasks/, docs/contracts/, START-HERE остаются coordinator-owned. Предложения контрактов публикуются в собственных handoff; никаких двух копий production реализации.
Ресурсы новых validation roots именовать уникально; существующий benchmark corpus не перезаписывать. Общие источники тестов только read-only.

## Передача

А перед реализацией сложной части фиксирует в собственном handoff минимальную additive схему viewport/request identity/quality policy/diagnostics. Реализовать её вместе с рабочим путём, не останавливаться на интерфейсах. Б может заранее написать independent oracle/runner к опубликованному описанию; изменение схемы версионировать.
Обязательные данные пакета: source/tree/dirty=false, backend requested/compiled/actual, binaries/manifests hashes, протокол и version, quality policy/version, pixel format/geometry/DPI/region, budget/limits, known unsupported cases, command для запуска.
Б потребляет pinned package, не moving source. Для source validation — только отдельный read-only exact checkout без публикации combined ветки, по правилам revision41.
Один desktop session не занят двумя GUI drivers одновременно; second primary не создавать. Нет общего stand lock и убийства чужого DocView. Каждый run ограничен собственным supervisor/deadline, cleanup exact PID/starttime/session. При занятом сеансе продолжать независимую source/oracle работу.

## Измерения и набор данных

Три полных повторения одинакового маршрута, три raw значения и arithmetic mean; успешное среднее только при требуемых успешных исходах. Новая задача не возвращает пять/30 прогонов.
Медиану можно показать дополнительно; p95/p99 по трём маршрутам не считать надёжным tail estimate. Для множества individual requests указывать N/метод и raw distribution, не выдавать request samples за независимые полные прогоны.
Раздельно: (1) before/after product изменения; (2) Managed/Native одного source, одного quality algorithm/output geometry. Не смешивать улучшенный downsampling с эффектом другой библиотеки.
Existing corpus: 119/200 pages, существующие 1000-page TIFF/PDF и крупные страницы. Новый performance corpus и регистрация новых архивных rows не нужны. Маленькие детерминированные synthetic correctness fixtures допустимы только в отдельных owned validation/test roots; они не заменяют real-archive и GUI performance evidence.
Однобитный «факс» в рекомендациях означает raster/CCITT codec sample. Fax workflows не включать.
Источник/архив не менять. Temporary export/reopen в owned каталоге допускается с исходными правами/проверками; overwrite архива и ADR0007 запрет не отменять. Production/domain/printer/mail/scanner gates не считать закрытыми локальным стендом.

## Инварианты

Полноразмерный cache default OFF и не включать в основной comparison. Bounded viewport tiles допускаются в явно учтённом общем бюджете; без обхода выключенного full-page cache скрытым хранением всей страницы. Изменение существующих defaults не назначено; их оценка — отдельная рекомендация с цифрами.
Managed default, Native alternative внутри worker, no silent fallback. PDFium не переносить в WPF, не рендерить native прямо в WPF BackBuffer; unsafe zero-copy/shared memory не вводить без отдельного измеренного обоснования.
Fresh rights/revision, server-visible SQL2008R2 patterns, schema/column checks OFF, независимые registry-first DS/no auto DS_buh, SingleInstance и --console policies revision41 сохраняются.
Сохранить PDF text/vector, Wang/OI roundtrip/geometry, atomic validated publication, bounded memory/queues/owned cancellation и stale-result protection.
Fax paused; main/legacy/submodules/tags/protected/local работа неизменна. Ordinary push собственной ветки. Публикация задания не запускает внешних агентов.
