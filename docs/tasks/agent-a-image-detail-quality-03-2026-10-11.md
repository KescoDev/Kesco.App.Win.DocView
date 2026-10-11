# A-IMAGE-DETAIL-QUALITY-03 — детализация и качество рендера

Ветка codex/agent-a-native-libtiff-2026-10-10. Прочитать [план revision42](image-quality-parallel-plan-2026-10-11.md) и AGENTS.md.
Сначала закончить и передать immutable revision41 correction packages. Затем выполнить это задание в той же ветке; Б продолжит проверять frozen correction packages. Не ждать его итогового отчёта для независимой разработки. Merge запрещён, факсы paused.

## 1. Актуальность и исходные измерения

Сверить уже начатую/локальную реализацию с рекомендациями: EditorDisplayGeometry/Canvas, TiffPageDecoder.Region, PageRequest, просмотр ProcessPageRenderer, EditingWorkerTransport, caches. Для каждого пункта — актуален / частично / уже закрыт с path/commit и доказательством; закрытое повторно не реализовывать.
Снять до изменений render/worker transport измерения существующей диагностикой: launch/ready, open/init, decode/render, downsample (если отделим), IPC, request→актуальная UI publication; main/worker memory, dimensions, bytes/copies если измеримы, cache hit/miss и число запусков. Combined stages так и назвать; clock correlation и loss честные.
Использовать handoff revision41, не делать второй logger/instrumentation stack. Не задерживать corrections-02 ради этой подготовки.

## 2. Главный результат: источник деталей в видимой области

Реализовать один законченный путь overview + source-derived viewport ROI либо detail tiles, опираясь на существующий Region/transform pipeline. Не требуется одновременно ROI и отдельный tile engine.
- Overview доступен сразу и остаётся при ожидании деталей; при zoom, где его разрешения недостаточно, запросить исходные детали видимой области.
- Детали не получаются апскейлом overview. TIFF не обещает информацию выше native pixels; PDF рендерит источник в нужном масштабе.
- Явная геометрия source pixels / PDF points / page coordinates / WPF DIP / monitor scaling. Корректно учесть crop, rotation, flip, разные DPI X/Y и scroll. Использовать существующие pure mapping модели; не вводить дубли с разными правилами.
- Overlay/selection/annotations остаются в логической геометрии страницы, а detail frame размещается по соответствующей области. Нельзя сдвигать инструменты при переключении overview/detail или рисовать аннотации дважды.
- Ключ актуальности включает document/source revision, editing generation, page identity, crop/rotation/region, scale/output dimensions, relevant color/annotation/render policy. Проверять непосредственно перед UI publication после Dispatcher scheduling.
- При смене документа/прав/редактирования инвалидировать результаты и caches; late reply не возвращает отозванное содержимое.
- Current viewport имеет приоритет перед thumbnails; bounded очереди, dedup/coalesce latest requests, отмена устаревшей работы без starvation и бесконечных retry.
- Ограничить aggregate memory overview + pending + displayed detail + native scratch/cache + UI copies, а не только один tile. Указать budgets/caps.
- Не выполнять decode/I/O из getter/Measure/Render и не ждать worker на UI. Не увеличивать общий pixel cap ради zoom на полную страницу.
- Протянуть до редактора и штатного preview там, где та же проблема подтверждена; в отчёте указать фактическое покрытие обоих. Не переписывать ThumbnailTilePanel.

Для strip TIFF отметить реально прочитанные/декодированные bytes/blocks: output ROI не означает local source access. Ограничения больших strips сохранить либо реализовать bounded поддержку с доказательством.

Приёмка: high-resolution TIFF/PDF при zoom показывают реальные мелкие детали, совпадают с независимым source-region reference; crop/rotate/scroll и overlay совпадают; rapid zoom/page/doc switch не публикует stale frames; память bounded; основное окно отзывчиво.

## 3. Сократить только доказанные расходы worker/open

После baseline сравнить one-shot editor с существующим preview lifecycle. Если launch/open существенно влияют на representative requests, внедрить session-owned render worker, переиспользовав существующие transport/supervision primitives. Preparation/export с отдельными safety boundaries не обязаны становиться session worker.
Требуются bounded queue и current-viewport priority, явные source/version ownership, PDFium serialization, конечные waits, cleanup при close/cancel, crash result и контролируемый restart при следующем запросе. Не dispose native document во время render. Отмена одного запроса не теряет tracking других; принудительное завершение worker даёт определённый outcome всем затронутым ожиданиям.
Protected DocumentEditingHostService.cs не менять, не переносить его код для обхода запрета. Реализовать в разрешённых transport/session seams; если без protected изменения корректного пути нет, описать точную блокировку и закончить независимые пункты.
Если measured overhead мал — текущий lifecycle допустимо сохранить с исходными цифрами и объяснением, не создавать pool ради архитектуры.

## 4. Area/coverage downsampling однобитных и серых TIFF

Реализовать ограниченный по памяти качественный путь сильного уменьшения для поддерживаемых 1-bit/Gray8 изображений, с использованием фактических TIFF tags/sample semantics. Не копировать код ImageEditor.
Строковое/блочное накопление покрытия, дробные границы пикселей, некратные/анизотропные масштабы, края и отмена. MINISWHITE/MINISBLACK правильные; native/managed дают согласованный результат.
Не выделять full-resolution BGRA. Проверять read counts/stride/overflow/buffer bounds, бюджет source blocks + accumulators + output. Блочная последовательность не должна многократно декодировать полосы из-за случайных четырёхточечных обращений.
Color/planar/palette/alpha/16-bit идут по корректному existing path либо явному unsupported, не по числу channels. Не менять неожиданно content export/bit depth ради display quality.
Зафиксировать quality policy/version, применимость и reference. А пишет product regression на границы/семантику; Б независимый маленький area oracle в своих roots.
Сравнить мелкий текст, single-pixel lines/table, Gray8, MINISWHITE, ratios 3.7/10 и X≠Y или эквивалентные безопасные примеры. Не обещать одновременно улучшение качества и ускорение: измерить цену прохода.
Приёмка: сохранение покрытия тонких деталей относительно bilinear, корректная фотометрия/границы, bounded memory, measured time на existing large pages.

## 5. Совместимость, кеши и копии

Сохранить existing TIFF matrix/Native tests; заполнить только новые пробелы: preview/details/thumb/edit/temp export/reopen, valid unsupported vs corrupt vs resource limit. Новую поддержку выбирать по реально нужному доступному архивному варианту, а не снимать все ограничения BigTIFF/large strips/annotations заранее.
PDF reorder/delete/crop — сохранить text/vector и независимые проверки; Wang roundtrip/geometry и отказ непредставимых координат; failed page/write не публикует partial и сохраняет прежний output.
Viewport cache ограничить bytes + entries, ключом состояния и owned lifetime; full-page cache OFF не обходить. Предзагрузка небольшая, bounded и ниже current viewport; отменять offscreen stale work.
Новые default cache limits не менять. Обоснованные tuning/copy предложения с before/after вынести в отчёт. Внутрипроцессные лишние copies можно устранить при доказанном выигрыше и сохранённом lifetime; не переносить native в UI и не вводить новую shared-memory архитектуру без отдельного решения.

## 6. Проверка, пакеты, завершение

Содержательные product tests для geometry/limits/fractional area/stale publish/session lifecycle; focused existing TIFF/PDF/Wang/publication regressions для изменённых путей. Не дублировать всю suite при неизменном коде.
Actual Windows GUI: zoom source detail TIFF/PDF; rapid scroll/zoom/pages/doc A→B; crop/rotation/annotation alignment; close during render; controlled owned-worker crash если transport менялся. Unit pass не заменяет эти сценарии.
По завершённым этапам давать Б immutable handoff/package, не перезаписывать прежние. Final Managed/Native от одного clean source/tree и одного quality algorithm/settings с hashes/actual identity/capabilities/known limits. Default Managed не менять.
Отчёт docs/audits/agent-a-image-quality-03-2026-10-11/report.md + report.json; handoff docs/handoffs/image-quality-03/. Включить source/code map, checked observations, implemented behavior, baseline/after stage timings, budgets/cache policy, lifecycle result, compatibility, команды/результаты/gates.
Это implementation task: план/интерфейс/feature flag без работающего overview→source detail и quality path не считается выполнением. Native comparison и независимые quality conclusions делает Б, собственные correctness проверки А обязательны.
Обычный push собственной ветки; никаких правок profiler/validation roots Б и merge.
