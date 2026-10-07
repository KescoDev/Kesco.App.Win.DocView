# A-DEV-03 — контракт главного workspace до реализации

[Задание координатора](../tasks/agent-a-main-workspace-completion.md), база
`0bc2f64bcd0a09b15d8fada1c49af8126b9d62da`. Это один связный этап:
логика и композиция всех разрешённых областей, затем соразмерные tests/GUI и
один итоговый full suite. Во время выполнения GitHub своей ветки не опрашивается.

## Исходники и передача

MainWindow.cs/Layout.cs/Display.cs/DocumentMenu.cs и frozen LegacyParityVisuals
проверены по exact blobs манифеста shell-metadata-transfer-2026-10-06.json;
Release build полученной рабочей основы прошёл, 0 warnings/errors, 25.82 s.
42 reserved views Б и frozen helper не меняются. B code вне exact передачи
не импортируется, его tools/evidence изучаются read-only из pinned commit
`9d00a6470a7f5e92ef61c0bdb134639611c61c76`. Runtime stand координируется отдельно.

Legacy read-only root `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`:
`Kesco.App.Win.DocView/Forms/MainFormDialog.cs:5198 SetInfoPlace`, Designer
splitContainerMain/Grids/Tree/List/Doc composition, Flow toolbar и status;
`Grids/InfoGrid.cs`, `Kesco.Lib.Win.Document/Controls/DocControl.cs` variantList,
signDocumentPanel/conversationTree и
`Kesco.Lib.Win.DocumentImageEditor/DocumentImageEditorControl.cs` компактные
navigation controls. CP1251 sources остаются неизменными. Matched legacy runtime
не подтверждён: source references и actual WPF evidence разделяются.

## Геометрия, настройки и lifecycle

Сохраняются DIV-052 maximized startup / 25–75 default и пользовательский manual
профиль. Существующая immutable WorkspaceLayoutPreference хранит LeftFraction,
TreeHeight, three message dimensions/placement/visibility. Local display queue
остаётся единственной bounded/coalescing asynchronous persistence, без SQL/timer.

Подтверждённый source defect risk S05: стандартный PreviousAndNext в пятитрековой
сетке выбирает скрытый message track вместо document/list. DragCompleted также
не гарантирует уже пересчитанные Actual dimensions. Реализация должна явно
связывать пары панелей, сохранять их min bounds и star/pixel semantics, не менять
hidden message sizes, фиксировать расположение после actual layout. Один drag
не является PASS: native delta и профиль/reopen обязаны подтвердить результат.

Tree/list и document ratios меняются независимо от message placement. Messages
0/1/2/hidden не сбрасывают прежние dimensions. Restore/resize не записывают
в профиль accidental zero/unrealized tracks. Geometry events не выполняют I/O.
Window Normal→minimum→Maximized→Restore проверяется по native HWND bounds/state.
Причина S04 пока не установлена: baseline/current retained failures изучаются,
проверяется реальное поведение приложения отдельно от asynchronous UIA input.
Не менять minimum/assertion или вводить бесконечные retries для получения PASS.

## Просмотр и сообщения

DocumentContentSurface получает компактные toolbar groups из существующих
Preview/Editor commands и packaged WPF icons. Caption остаётся accessible Name
и коротким tooltip, не обязательным длинным текстом каждой кнопки. Variant list,
page input/first/previous/next/last/zoom/rotate/edit/stamp/DSP/copy и thumbnails
сохраняются с прежними predicates/IDs. Existing signature и conversation
поверхности интегрируются только для реально реализованных capabilities.
Нет eager page/thumbnail loading; native browser/full cache gates неизменны.

MessagePane сохраняет sender/time и recipients/body, bounded virtualized list,
page/status и available actions. Compact paging не скрывает недоступный из-за
clipping текст. Каждая поддерживаемая position даёт читаемую scrollable область;
расширение UI minimum/default message extent документируется как чисто visual
изменение, не изменение persisted DB/business semantics.

## Команды, selection и диагностика

Toolbar/menu/keyboard используют существующий единый AsyncUiCommand и его
CanExecute, без второго handler/registration. Завершить client wiring готовых
new-window/properties/links/view/work commands и relevant status/cancel.
Unavailable scan/print/export/native save остаются disabled и названы в handoff;
не создавать fake capabilities и не активировать B14/browser.

F06 исследуется по полной цепочке folder selection → workspace transition →
shell readiness → SharedAccess command → owned dialog/cancel → restored selection.
Сохраняются owner-only rights и shared/delegated границы. Исправляется лишь
доказанная устаревшая client state/race. Properties menu/toolbar используют одну
existing command; SQL fixture guard только читается. Guard failure — конкретный
BLOCKED, без смены credentials, write/reseed/DDL или ослабления проверки.
Catalog cold-read: retained failure, ordering/startup/lifetime и bounded IPC
проверяются отдельно; successful retry не закрывает finding без причины.

## Проверка и завершение

Все связанные logic/UI изменения делаются до новых tests/GUI. Внутри — build
и targeted regressions при необходимости. Новые meaningful portable tests
проверяют geometry/profile/selection/lifetime contracts, не каждую visual constant.
Связный supervised GUI набор Work/Catalog/Found покрывает реальную navigation,
image commands, messages placement, drag/persist/reopen и native resize, finite
owned exits и actual before/after screenshots. Риск-комбинации преимущественно
contract tests, без повторения Cartesian GUI matrix. Tools А живут только в
`tools/validation/main-workspace/`, shared supervisor bounds сохраняются.

Перед GUI/SQL fresh stand occupancy check; чужие windows/PID не трогать.
Один итоговый unfiltered SQL/save suite с discovery/TRX reconciliation, exact
tested source и private fingerprints. После узкого debug — затронутые checks,
full repeat лишь при документированном широком риске. A-DEV-02 2135/14 не
перезапускается до итогового gate данного всего этапа.

Handoff `docs/audits/agent-a-main-workspace-handoff.md` содержит status S01–S05/F06,
stand guard, причины/доказательства, реализованные маршруты/оставшиеся gates,
точные implementation/tested/report SHA, проверки/известные затраты времени и
stand release. Candidate shell/content paths добавляются в ready-forms inventory,
но whitelist Б не расширяется самостоятельно. Обычный commit/push только своей
ветки после выполнения; затем опрос раз в пять минут. Raw evidence/PNG не Git assets.
