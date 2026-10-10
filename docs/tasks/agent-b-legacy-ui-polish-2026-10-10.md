# B-LEGACY-UI-POLISH-09 — формы, кнопки и сходство с legacy

**ASSIGNED, revision35.** Ветка **codex/agent-b-legacy-ui-polish-2026-10-10**, общая принятая база **ecb5ffbf9990fbf7b1323de16eba82822ac825bb**. [Общий план](non-fax-logic-ui-plan-2026-10-10.md) и [147-path exact whitelist](non-fax-logic-ui-ownership-2026-10-10.json) обязательны. А завершает всю нефаксовую логику, включая твою прежнюю native/backend область. Твоя цель — законченный визуальный слой. **Факсы полностью исключены**, даже если попали в старый57-file UI inventory.

Пользователь прямо отмечает кривые формы, нестилизованные кнопки и сильное отличие от legacy. Нужны реальные исправления и проверенный вид работающих окон. Прежние source-only заключения/число assertions не заменяют визуальную приёмку.

## Б0. Короткая сверка с legacy и список реальных дефектов

Использовать legacy Forms/*.Designer.cs/*.resx и исходные assets, docs/ui-parity/**, старые unification inventory/spec/keyboard/DPI reports как отправную точку, но проверить actual merged version. Составить docs/ui-parity/legacy-polish-09/inventory.csv: source path + каждый class/mode/legacy counterpart/current style/runtime status/finding/evidence. В монолитном файле бывает несколько форм. Охватить все доступные non-fax виды, не ограничиться18 старыми изменёнными файлами.

Видимый приоритет:
1. Save/native archive review/copy/delete/recovery/completion, dialogs выбора страниц/остатка/печатной формы.
2. Print/Mail/Incoming/Scanner и editor/annotations/output; отдельные settings forms и подтверждения.
3. Search/catalog/folders/properties/rights/links/signatures/messages/work, main toolbar/document/editor/thumbnail surfaces.

Сначала лично посмотреть actual WPF windows на синтетических данных, выявить дефекты, затем править. Для legacy парное runtime сравнение если действительно доступно; иначе конкретный Designer/resx/spec reference с пометкой SOURCE_REFERENCE. Не рисовать макеты вместо production windows. Отсутствие запущенного legacy не блокирует исправление очевидного clipping/unstyled buttons.

## Б1. Единое source-derived оформление кнопок

Общие LegacyParityVisuals, LegacyDialogFrame, CompletedDialogVisuals, CommandIcons и VisualConsistency теперь принадлежат тебе. Свести существующие visual helpers к согласованному применению без нового универсального framework и без redesign. Сначала разобраться, где FeatureUi/локальные factories создают голые Button и какие default WPF visuals отличаются от legacy.

Для всех доступных non-fax форм исправить:
- dialog action buttons: legacy font, min size, content alignment, padding/margins, consistent footer alignment/order;
- toolbars/icon-only/text+icon/split/dropdown controls: source artwork, baseline, image size, correct hit area, separation и tooltip;
- normal/hover/pressed/disabled/focused/default visual states, отчётливый keyboard focus и доступный contrast;
- длинные RU/EN/ET надписи, wrapping/рост ширины без обрезания, масштабирование без пиксельного размытия.

Не назначать один размер/цвет всем разным типам кнопок. Использовать source/system colors и исходную семантику; не вводить произвольные rounded cards/brand palette. Стилизацию применять явно в разрешённых нефаксовых views или существующих helper seams; без глобального обхода всех окон и побочных controller/event effects. Если общий helper уже используется факсами, сохранять его API; не менять факсовые вызовы и не расширять работу ради них.

Command/Click/CanExecute/IsEnabled binding/IsDefault/IsCancel/dialog result/dangerous default-No/permission guards/constructor contracts/async cleanup сохранить. Стиль не должен разрешить недоступное действие или потерять handler/binding. Не переводить кнопки в декоративный TextBlock, не скрывать warning за tooltip.

## Б2. Компоновка каждой доступной формы

Визуально довести layout: ширины label/input, выравнивание строк, группировки, межстрочные интервалы, footer, размеры и minimum bounds; достаточное место для lists/grids/preview, корректный scroll длинных сообщений и validation states. Сохранить virtualization. В empty/loading/selected/disabled/error/partial/Unknown видна причина и доступен штатный выход; долгий текст не накрывает кнопки.

Особое внимание Save формы с многими секциями и dialog construction в NativeSaveArchiveWindow/DocumentSaveWindow; editor annotation/output; Print/Mail grids; settings. Не «исправлять» несовпадение с legacy изменением бизнес-полей, команд или включением unsupported features.

MainWindow.Layout.cs, editor/content visual surfaces, splitter и icons тоже в whitelist. Сохранить явные пользовательские отличия от legacy, в частности DIV-052 25/75 movable split, существующие persisted settings и маршруты команд. Source-backed восстановление стиля не означает отмену принятых пользовательских решений.

BGA-020/BUI-S04: адресно проверить repeated maximize/restore/min bounds и геометрию actual HWND. Исправить подтверждённую visual/layout причину в своей области; функциональную причину A-owned window-state передать А с воспроизведением. Не объявлять FIXED только по расчёту bounds.

Смешанный NativeElectronicFormPrintDesktop.cs и другие A-owned host files: посмотреть соответствующую форму и подготовить конкретный minimal style/layout patch в docs/handoffs/legacy-ui-polish-09/. Сам файл не менять. Не оставлять голую фразу «ownership blocker»: указать source SHA/symbol, замену, expected visual result и проверку. Общие helpers/доступные формы доделать независимо.

## Б3. Языки, клавиатура, доступность и DPI

UiTextCatalog.cs: только данные non-fax caption translations RU/EN/ET, без изменения API/translator logic и без новых факсовых ключей. Сохранить прежние переводы (в том числе Back/Tagasi), не переводить user/document/SQL content. Новые строки А получаешь через handoff, не придумывать бизнес-смысл.

Для каждого изменённого шаблона и сложного диалога проверить реальные Tab/ShiftTab/Enter/Esc, focus return after child, combo/multiline/list selection, доступные names/label associations. Existing dangerous action default и command semantics сохраняются. Metadata assertions не называть real OS keyboard/screen-reader proof.

Обычный/min size, длинные тексты и native100/125/150/200% на доступных собственных monitor/VM контекстах. Записывать GetDpiForWindow/DPI-awareness/work area/source SHA. Native DPI недоступен — точный BLOCKED_ENV и пригодная команда будущего запуска; закончить всё остальное. LayoutTransform/RenderTargetBitmap/raster scaling только supplemental, не native PASS. Не менять общий desktop/чужие sessions/display settings и не устанавливать driver ради теста.

Прочитать и лично оценить каждый before/after screenshot заявленного исправления: читаемость, clipping, overlap, плотность, положение/стиль кнопок, сходство с legacy. Без просмотра actual images визуальный пункт не закрыт. Raw PNG вне Git; безопасный manifest/hash/reference для coordinator review.

## Б4. Проверка, дисциплина scope и результат

Готовые isolated WPF probes расширять адресно; использовать реальные constructors/VM с разрешёнными synthetic ports. Не мутировать private VM fields reflection-ом, не эмулировать продукт отдельной картинкой. No real SQL/send/print/delete/signature effects. Только affected build/format и нужные existing checks; новые tests для конкретной регрессии, не для коллекции magic sizes/colors. Не запускать fax/fullsuite/benchmark/merge08 повторно.

Владение на физический файл:147 existing product paths в manifest + свои новые roots. Все остальные production/logic files read-only, даже если в них одна нужная кнопка. Не менять signatures/public contracts/csproj/dependencies/global theme/settings/SQL. Новые helpers C# без XAML в VisualConsistency, совместимые с existing calls. Если нужен asset build inclusion или functional seam — exact handoff, без конкурентной правки A files. Existing icon assets менять лишь с доказанным legacy source и реальной необходимостью.

Итоговые deliverables:
1. Обычные commits своей ветки с реальными UI fixes; exact product SHA/tree/changed paths.
2. docs/ui-parity/legacy-polish-09/{inventory.csv,findings.md,legacy-reference.md,keyboard-accessibility.csv,dpi-matrix.csv,review-index.md}: каждый view/mode → runtime verified / unchanged exact evidence / precise blocker; issue → before/after/fix.
3. docs/audits/agent-b-legacy-ui-polish-2026-10-10/report.md и report.json: build/check commands, hashes/first failures, лично просмотренные images, own exit/mutex release, что остаётся. Отдельно источник legacy reference и actual runtime comparison.
4. docs/handoffs/legacy-ui-polish-09/ — все необходимые A-file patches и functional findings с exact reproduction. Не применять их самостоятельно.
5. Явный итог: какие семейства форм теперь единообразны, где ещё остались нестилизованные controls/другие gaps, почему. SOURCE_REVIEW не равен визуальному PASS.

Работать последовательно до исчерпания доступного scope (ориентир8часов + резерв), не ждать А между формами. После полного доступного пакета — отчёт; merge выполняет координатор.
