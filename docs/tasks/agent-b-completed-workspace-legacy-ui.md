# B-UI-03 — визуально закончить готовое главное окно, просмотр и сообщения

Ветка `codex/agent-b-legacy-ui`. [B-UI-02 review](../audits/agent-b-metadata-review-2026-10-06.md): приняты ограниченные визуальные улучшения; полная legacy parity не подтверждена.
Приоритет — целое главное рабочее окно, не очередной отчёт по отдельным диалогам.

## Рабочая база

Координатор переносит **12 точных product blobs А** из `5e262653d370c693ed9058e07718f8f022eedff9`, см. [manifest](workspace-visual-transfer-2026-10-06.json). Девять существовавших B-файлов перед переносом совпадали с базой A-DEV-03; три новых отсутствовали. MainWindow.DocumentMenu и LegacyParityVisuals уже совпадают.
Это основа для visual work, не merge всех веток и не независимо собранная координатором программа. Получить свою ветку, проверить manifest и обычную сборку перед изменениями. Не импортировать остальной A, save engine или private artifacts.
Функционально проверенные А состояния описаны в [pinned handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5e262653d370c693ed9058e07718f8f022eedff9/docs/ui-handoff/agent-a-ready-forms.md). Reported Windows/GUI — не ваша новая проверка.

## Законченный визуальный пакет

1. Сопоставить legacy MainFormDialog/DocControl/DocumentImageEditorControl/InfoGrid с текущими готовыми состояниями. Основная композиция: menu/toolbar → дерево/список слева → документ справа → сообщения в трёх позициях/hidden, статус, варианты/миниатюры и готовые signatures. Исправить существенные отличия расположения, плотности, групп кнопок, размеров, отступов, подписи/иконки и clipping.
2. Довести viewer целиком в пределах существующих capabilities: компактные page/zoom/rotate/copy/edit/stamp controls, variants, thumbnail lane, читабельные сообщения/pager. Сохранить работающие действия, Names/IDs, клавиатуру и текущие command predicates. Никаких fake conversation/scan/print/export/save controls или новых handlers.
3. Сохранить default maximized, 25/75 и ручной профиль. Не менять explicit splitter pairs/алгоритм, min safety constraints 160 document/80 list/64 messages, deferred capture, viewport fitting и восстановление. Это уже принятая логика А. Визуальная цель не разрешает вернуться к сломанному PreviousAndNext либо подменить manual intent.
4. Normal/minimum/maximized, длинные подписи, message positions, selected/empty/busy, child viewer и signatures collapsed/expanded должны иметь читаемые готовые элементы. Не делать exhaustive Cartesian matrix; выбрать состояния, затронутые реальными правками.
5. Сохранить metadata/dialog улучшения B-UI-02, закрыть оставшиеся чисто визуальные замечания в готовых формах. Публикационный статус evidence уже исправлен в770ff09a; сохранить это дополнение, повторный runtime не нужен. BUI-M01 dates/card — owner backlog: не менять bindings/форматы/handlers без отдельного контракта А.
6. Для каждого существенного оставшегося отличия указать exact область/причину и owner. Источник-only можно использовать для обоснования геометрии, но он не доказывает визуального совпадения с запущенным legacy. Не закрывать все окна по “80%”, зелёным GUI или наличию PNG.

## Строгие границы

49 exact view paths по revision4 [whitelist](ui-parity-initial-whitelist.json): прежние42 + MainWindow.cs/Layout/Display/DocumentMenu, DocumentContentSurface.cs, MessagePane.cs, DocumentSignaturesPane.cs.
**В этих mixed files разрешены только visual expressions**. Handlers/commands/model bindings, availability/visibility semantics, async/cancel/ownership, source selection, startup, persistence, capture/restore и splitter logic остаются неизменны.
Шесть transferred support files и LegacyParityVisuals frozen: Core, CommandIcons, MainWindow.Startup, WorkspacePanelSplitter. Остальные MainWindow/Content/Editor partials не разрешены. Не менять public VM contracts, SQL, native/B14/browser/full-page-cache gates, common resources или общие supervisor tools.
Необходим новый функционал/ресурс вне whitelist — exact request координатору/А и продолжение независимой части, не самовольное расширение. А в этом этапе работает только над stand image workflows, эти49 Views зарезервированы от его изменений.

## Проверка и отчёт

Focused format/build, релевантные существующие regressions и **один компактный visual/GUI проход** по изменённым областям. Не запускать full2141 suite ради visual-only и не повторять B-UI-02 все26 states после docs-only.
Нужны действительно просмотренные **before/after в одинаковом client size/DPI/state**. Legacy runtime только при проверяемом соответствии build/config; иначе SOURCE_REFERENCE_ONLY и named remaining gate. Native higher-DPI выполнять только если доступен разрешённый стенд, не масштабировать PNG как “DPI evidence”.
Проверить один representative native drag/persist/reopen после visual изменений, чтобы не вернуть дефект; сохранённые manual values, текущая страница, доступность кнопок и actual normal exits. S04/F06/cold reads не объявлять закрытыми случайным PASS; функциональный дефект адресовать А.
Finite supervisors, общий desktop последовательно с А, только owned cleanup. Product icons остаются assets; review screenshots/embedded bundles — только evidence Б, **не в итоговом integration/main tree**. Обновить exact exclusions и commit-pinned ссылки.
Итог `docs/ui-parity/workspace/handoff.md`: code/tested/evidence SHA, before/after matrix, реальные viewed изображения, существенные отличия, original failures/limits, освобождение стенда. Обновить inventory, обычный commit/push своей ветки и remote HEAD; ждать review. Coordinator state/whitelist не редактировать.
