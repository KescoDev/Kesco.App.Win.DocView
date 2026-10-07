Publication receipt: package `5d3c17a97655e7a3c87b43e5f093107330d2308f` pushed and verified only in
`codex/agent-b-legacy-ui`. [Receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5d3c17a97655e7a3c87b43e5f093107330d2308f/docs/ui-parity/workspace/handoff.md) links the published handoff;
actual command/remote verification is recorded in `docs/ui-parity/workspace/publication.json`.

# B-UI-03 — главное окно, просмотр и сообщения

Визуальные правки и ограниченные проверки завершены; пакет готов к review
координатора. Полная legacy parity и production acceptance не подтверждены.
Рабочая ветка — `codex/agent-b-legacy-ui`; другие ветки не изменялись.

Основа — координаторский `3fc7077f4a20fc98387452d221c7d825df1b571b`.
Все 12 переданных product blobs точно совпали с manifest из
`5e262653d370c693ed9058e07718f8f022eedff9`; DocumentMenu тоже совпал.
Исходные поведенческие проверки А остаются отдельными от этого нового прогона.
Финальный product/tool checkpoint — `62d0aedbedfde84e22dd644d295c617f6f82c392`.
Точные fingerprints содержатся в [source-fingerprints](../evidence/b-ui-03-workspace-20261006/source-fingerprints.json).
Immutable evidence commit — `f0c661bb099907029cb563f138022db7e5475716`; [commit-pinned review URLs](review-links.csv).
Remote publication verified:5d3c17a; см. publication.json.

Изменены только три разрешённых View. DocumentContentSurface получил источник
шрифта Microsoft Sans Serif 11, компактные промежутки между группами viewer
кнопок и плоскую существующую кнопку «Копия». MessagePane сохранил все bindings
и readonly TextBox, но ограничивает левую колонку 80 DIP и половиной доступной
ширины, чтобы узкое боковое размещение оставляло место телу сообщения.
DocumentSignaturesPane получил белую панель с границей и кнопки высотой 23 без
прежних фиксированных минимальных ширин. На native client 434×321 они помещаются
в один ряд, оставляя больше места изображению. Это визуальная адаптация размеров,
не изменение форматов данных, действий или подписания.

Четыре MainWindow View просмотрены в общей композиции, но дополнительная правка
принятой основы А не понадобилась. Core, CommandIcons, Startup, WorkspacePanelSplitter,
LegacyParityVisuals и остальные partials/ресурсы остались byte/blob unchanged.
Все commands, bindings, IsEnabled, visibility semantics, AutomationIds и порядок
кнопок сохранены; input routing, загрузка, SQL, save, ownership, startup и
capture/restore не менялись. Новые tools принадлежат только B; общий supervisor
и driver не редактировались. B-UI-02 и его receipt `770ff09a` сохранены.

## Проверка и реальные снимки

[Матрица](comparison.csv) содержит 20 состояний: 18 before/after пар при одинаковом
native client, DPI96 и сценарии, плюс два состояния ручного профиля только как
регрессионные доказательства. Размеры client: maximized1920×1009,
normal1016×491, minimum704×391, child984×661; synthetic viewer host634×431 и434×321.
PNG не масштабировались для имитации DPI. [Сопоставление и открытые отличия](comparison.md)
объясняют ограничения каждой группы.

Вручную просмотрены все 16 baseline состояний и все 16 состояний полного after
прогона. После обнаруженного слишком дробного переноса отправителя в варианте
40% отдельно просмотрены шесть окончательных message placements при 50%.
Также просмотрены обе busy картинки и все шесть viewer/signatures host картинок.
В curated пакете сохранены 40 итоговых before/after PNG и две отвергнутые картинки
узких сообщений. [Manifest](../evidence/b-ui-03-workspace-20261006/manifest.json)
содержит путь, SHA256, Git blob, источник фактической сборки и отметку просмотра
для каждого из 42 PNG. Изображения содержат синтетические имена, сообщения и
сетки страниц; реальные документы, credentials, raw logs/TRX не публикуются.

| Проверка | Фактический результат / tested source |
| --- | --- |
| Переданная основа | 12 exact blobs + DocumentMenu; Release0 warnings/errors до правок |
| Focused dotnet format + verify | Три изменённые View и собственный ViewerEdgeProbe; PASS |
| Release после исправлений | `7291a63` и `62d0aed`:0 warnings/errors |
| Существующие portable regressions | 84/84,0 failed/skip при `7291a63` |
| MessageTests после последней правки | 12/12,0 failed/skip при `62d0aed` |
| Полный normal application GUI before | 16 состояний при чистом tracked `d394fad`; normal exits0/0 |
| Полный normal application GUI after | 16 состояний при чистом tracked `7291a63`; normal exits0/0 |
| Финальные message placements | 6 состояний при чистом tracked `62d0aed`; normal exit0 |
| Held busy render before/after | Оригинальные disabled predicates, отмена закрытием; оба exit0 |
| Viewer/signatures public-port host | Реальные View, collapsed/expanded/long/minimum; по одному чтению и0 writes; оба exit0 |
| SQL signatures admission | Allowed0; приложение не запущено, guard/данные/схема не менялись |

Полный after GUI при `7291a63` проверил actual native splitter drag, сохранение и
повторное открытие профиля, текущую страницу2, три размещения сообщений, hidden,
child viewer и thumbnails. После изменения только отношения колонок выполнен
соразмерный повтор шести затронутых states и12 тестов; whole suite и предыдущие
26 B-UI-02 states не повторялись. Точные TRX hashes/counters сохранены отдельно.
Последняя версия ContentSurface/SignaturesPane идентична проверенной в `7291a63`.

Before edges/busy выполнены из ещё не заменённых Release binaries: их WPF DLL
точно совпадает с чистым baseline полного before прогона. Recorder честно отметил
dirty tracked working tree в момент этих двух capture. Это доказательство
pre-edit binary, не притворная чистая сборка working tree и не новая legacy runtime
проверка. After edges/busy — чистый tracked `62d0aed` и его actual DLL hashes.

Ручные доли двух независимых native drag различаются: before0.2897489539748954,
after0.28556485355648537. Внутри каждого прогона изменение сохранилось и
восстановилось с tolerance.01; остальные manual размеры проверены с tolerance2.
Поэтому два manual состояния не выдаются за одинаковую cross-run геометрию.
Default maximized25/75, safety160document/80list/64messages, deferred capture и
fitting сохранены. Случайный PASS не закрывает исторические S04/F06/cold reads.

## Сохранённые неудачи и ограничения

[Original failures](../evidence/b-ui-03-workspace-20261006/original-failures.json)
содержат первоначальные ошибки без raw exception text: PS parser до GUI (BOM и
структура wrapper), rejected employee fixture>200, первый build75af197 с
CS0118/CS0103, unchanged SQL admission0 и rejected40% visual candidate.
Employee исправлен до180 в fixture; provider contract не расширялся. Неверный
DockPanel font API исправлен WPF attached properties в `7291a63`.
Провал SQL guard остаётся BLOCKED_STAND_GUARD; synthetic port host не закрывает его.

Legacy — SOURCE_REFERENCE_ONLY: сопоставлены MainFormDialog, DocControl,
DocumentImageEditorControl, InfoGrid/InfoStyle, SignDocumentPanel и resx.
Все источники readonly, SHA256/component HEAD в отдельном manifest. Проверяемый
legacy executable/build/config для matched runtime не предоставлен; запуск
legacy и native125/150/200% не выполнены. Не изменены DPI/OS policy, runtime
configuration, fixture guards, production URLs, schema/column checks или cache.
Production SQL2008R2 и бизнес-parity не выводятся из этих синтетических PASS.

Передача существенных оставшихся отличий координатору/А перечислена в
[comparison.md](comparison.md): верхняя общая viewer toolbar, верхняя правая
source панель подписей, source message color context и BUI-M01 formats/cards.
Эти различия требуют разрешённого owner contract либо review решения; B не
добавлял handlers/VM facts и не выдаёт их за исправленные.

## Освобождение стенда и интеграция

Оба конечных supervisor подтверждают фактический выход своих процессов; все
девять успешных запусков завершились0. Проверка после последнего GUI не обнаружила
оставшихся DocView/driver/probe. Foreign процессы не завершались. Временные
profiles/settings/logs принадлежат только этим сценариям и не входят в Git.

[Exact exclusions](../integration-exclusions.csv) должны исключить все новые
42 review PNG из итогового integration/main tree **до публикации**. Исторические
130 exclusions и их pinned commits сохраняются, итого172. Реальные product icons
не исключаются. B evidence надо сохранить до приёмки; отчёты/manifest могут
остаться с immutable review URLs. Это передача на review, не самостоятельное
закрытие coordinator state, B19/B20 или всех окон по проценту сходства.
