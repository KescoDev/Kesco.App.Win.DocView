# Review A-DEV-04 publication / B-UI-03 — 2026-10-06

## Решение

А: на момент проверки remote codex/agent-a-development остаётся df4efbd1420488b203aa3d9a3f9b715dfb1550a3 — координаторское назначение A-DEV-04. Новых commits относительно этого назначения нет; docs/audits/agent-a-image-workflow-handoff.md отсутствует. Это отсутствие опубликованного результата, а не доказательство отсутствия локальной работы. A-DEV-04 остаётся текущим заданием; прежний A-DEV-03 повторно не тестировать.

Б: scoped visual improvements принимаются по source review и выборке изображений. B-UI-03 в целом / полное соответствие главного окна legacy НЕ принято: существенные различия композиции остаются открытыми. Продукт в integration/main этим review не переносится.

## Проверенная публикация

- Assignment base: 3fc7077f4a20fc98387452d221c7d825df1b571b.
- Reviewed remote head: a0373987caa689c2b2055286e9316269e18a1b7b; семь commits.
- Final product/tool: 62d0aedbedfde84e22dd644d295c617f6f82c392.
- [Handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/a0373987caa689c2b2055286e9316269e18a1b7b/docs/ui-parity/workspace/handoff.md).
- [Comparison](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/a0373987caa689c2b2055286e9316269e18a1b7b/docs/ui-parity/workspace/comparison.md).
- [Pinned images](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/a0373987caa689c2b2055286e9316269e18a1b7b/docs/ui-parity/workspace/review-links.csv); evidence f0c661bb099907029cb563f138022db7e5475716.

В diff только три product Views: DocumentContentSurface.cs (шрифт/отступы/Копия), MessagePane.cs (Grid, колонка отправителя максимум80 DIP/половина ширины), DocumentSignaturesPane.cs (рамка/фон/размеры кнопок). Проверены точные изменения; команды, bindings, guards и lifecycle в этих изменениях сохранены. Core и frozen support, остальные MainWindow Views не изменены. Новые инструменты только tools/validation/ui-parity.

Координатор реально просмотрел 12 из42 PNG: before/after normal-selected, maximized-selected, minimum-messages-1, child-viewer, viewer-long-expanded, viewer-minimum-expanded. В минимальном viewer кнопки подписей помещаются в одну строку; у сообщения уменьшился дробный перенос тела. Длинные слова и имена в узком пространстве по-прежнему плохо читаются. Это выборочная визуальная приёмка конкретных улучшений при96 DPI, не просмотр всех состояний и не runtime legacy comparison.

## Проверки и границы доказательств

По опубликованным validation.json/regressions.json:84/84 targeted при7291a63ee76e4674df08b627dc932c387838c126; после окончательной ширины сообщений12/12 MessageTests при62d0aed. Эти12 — повтор поднабора, не96 уникальных тестов. Whole GUI16 states до/после при соответствующих source, затем6 final message placements; final Content/Signatures не менялись после whole test. Полный2141 suite для визуальной правки обоснованно не повторялся.

GUI/сборка/Windows/SQL остаются отчётом исполнителя, независимо здесь не запускались; raw TRX не опубликован.18 matched before/after pairs плюс2 manual regression-only states,42PNG включают2 rejected candidates. Разные ручные доли нельзя выдавать за одинаковую cross-run геометрию. Nine successful exits0 и освобождение desktop подтверждены опубликованным receipt исполнителя. SQL signatures guard Allowed0: реального SQL signatures GUI нет, synthetic public-port host его не заменяет. Legacy SOURCE_REFERENCE_ONLY и native high DPI остаются открытыми.

## Остаток и указания

| Finding | Решение |
| --- | --- |
| BUI-W01 | OPEN owner A: общая верхняя toolbar ещё не реализована. Нужен готовый контракт размещения/владения и сохранения command/input/lifecycle для embedded и child host. |
| BUI-W02 | OPEN coordinator/A: page combo/набор navigation controls отличается. Согласовать готовое поведение и композицию; Б не удаляет доступные команды ради сходства. |
| BUI-W03 | OPEN owner A: variants/signatures должны получить согласованную верхнюю композицию; нижний expander не закрывает legacy parity. |
| BUI-W04 | Bounded adaptation принята в просмотренном минимальном состоянии; остаточная читаемость длинных имён остаётся открытой, не требовать нового full suite ради этого review. |
| BUI-W05 | OPEN owner A: display facts для цвета сообщений отсутствуют. Не вычислять business semantics внутри View и не считать bold-only полной parity. |
| BUI-M01 | OPEN owner A: согласованный date/user-card contract остаётся в backlog. |
| S04/F06/cold reads | Прежний OPEN/NOT REPRODUCED; эти GUI PASS не устанавливают причину и не закрывают findings. |

А: сохранить локальную работу, сверить назначенную remote branch и закончить/опубликовать A-DEV-04 с ожидаемым handoff. Если результат уже локально готов — обычный push в свою ветку и remote verification; не повторять успешные проверки ради получения этого docs-only review. W01/W02/W03/W05/M01 — связный queued composition/display-contract backlog после review A-DEV-04, НЕ немедленное назначение и НЕ разрешение менять49 reserved Views.

Б: результат review получен; сохранить product/evidence, не повторять выполненный цикл. Пакет ограниченных визуальных правок зафиксирован; следующая функционально готовая передача ещё не выдана. Не начинать reparenting, добавление facts/handlers или новый batch самостоятельно.49-view reservation и frozen support сохраняются до явной передачи координатором. Следующий составной этап А требует отдельного exact transfer принятых B blobs и освобождения нужных файлов; не перезаписывать их старой A-базой.

## Интеграция

В integration-exclusions.csv173 строки с заголовком:172 evidence paths, из них42 новых. При будущей интеграции исключить реальные review PNG и контейнеры с ними из итогового дерева ДО публикации; сохранить pinned evidence в истории/ветке Б. Product assets автоматически не исключать. Этот review меняет только coordination documents. Production merge, B14/native/browser activation, schema/server-visible DB patterns не разрешены.
