# План56, revision2 — А внедряет миниатюры сейчас, Б оптимизирует остальные SQL позже
Уточнение пользователя: 12.10.2026 22:25 МСК. Этот порядок заменяет распределение22:16 и прежнее ожидание отдельной ветки для исправлений миниатюр.

## Сейчас
**А ACTIVE A-POSTMERGE-55 + A-THUMBNAIL-SQL-56**, непосредственно в **codex/docview-rewrite**. Новую ветку для А не создавать. Включить [исправления миниатюр](agent-a-thumbnail-sql-56-2026-10-12.md) в текущую проверку/доработку merge и проверить итоговый код вместе с A55. Это прямо разрешённое расширение product scope A55, не только исправление дефектов самого объединения.
**Б WAIT_POSTMERGE55**, product/новые проверки пока не начинает.

## Следующий этап
После отчёта А по объединению с thumbnail исправлениями, review и принятия итогового integration состояния координатор выделяет Б отдельную ветку от точного принятого SHA и активирует [B-SQL-OPTIMIZATION-56](agent-b-sql-optimization-56-2026-10-12.md).
Планируемая ветка: codex/agent-b-sql-optimization-56; пока не создана. Исходный merge fc66573c уже выполнен; условие следующего этапа — принятие его проверки и новых исправлений А, а не повторное объединение старых веток.
Будущее задание А этим поручением не назначено. Прежние планируемые codex/agent-a-sql-optimization-56 и codex/agent-b-thumbnail-sql-56 не создавать по старому плану.

## Владение
Сейчас А единственный исполнитель причинно необходимых thumbnail image-load/session/cache/scheduler, Application/Content, Core/Content/PreviewViewModel, Persistence/Content, viewer/editor/WPF wiring и targeted tests. Это прежний B56 пакет целиком, включая необходимые composition стыки; handoff к ожидающему Б для этих правок не нужен.
Общий DatabaseAwareDeadline/DatabaseActivity/DatabaseWaitCursor frozen. Protected src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs не читать/изменять; он исключён из любого scope.
После активации Б его задача — остальные SQL обращения; готовый thumbnail/image-load путь А read-only для этой задачи, найденные дополнительные проблемы перечислить в отчёте. До следующего назначения А не начинает конкурирующие product правки. Один physical file — один исполнитель; coordinator docs/общие реестры ведёт координатор.

## Обязательный контракт миниатюр
Проверки доступа в выбранном разделе, актуальности изображения и архивных копий только при загрузке изображения. Никаких повторных проверок при отрисовке миниатюр, до/после каждой страницы или каждой видимой группы.
Повороты — одна ограниченная выборка недостающих видимых страниц, затем переиспользование в image-load session. При известных данных render/cache-hit без SQL. Resize неизменной группы без SQL/decode/замены кадров.
Это прямое уточнение пользователя заменяет прежние per-thumbnail revalidation требования. Разрешено необходимое read-only пакетное получение поворотов из существующих данных с SQL2008R2. Другие права/серверные эффекты, writes/receipts/full-view контракты не менять.

## Проверки и ограничения
А завершает A55 и scoped thumbnail проверки из A56 на итоговой согласованной сборке. Уже завершённые проверки неизменённых частей не повторять без причины; после исправлений проверять затронутые стыки. Короткие5повторов до/после из A56 разрешены как измерение конкретного изменения, не новый Full/profiler/soak/corpus. Сохранять отдельно baseline merge и post-fix evidence, exact commits/tree/runtime. Не заявлять готовность всей миграции.
Central CommandTimeout120 только в executor, Connect Timeout отдельный; фактический DB batch сопровождается общим wait cursor до cleanup. SchemaOFF, default Managed/full-page cacheOFF, base-only miniatures без наложенных stamps/annotations; full-view/print/export/save со слоями.
Факсы/close122 paused. Main/legacy/submodules/tags read-only, local/untracked сохранить; no reset/clean/force/rebase. Не выполнять DDL/production writes ради проверки; не менять write contracts/uncertain outcomes. Console/SingleInstance/logging policies прежние.
Публикация задания не запускает внешнего агента. А публикует обычные commits в integration с сохранением coordinator docs; при продвижении remote использовать безопасное согласование истории без force/reset. Б получает разрешение на обычные push только своей новой ветки после активации.
