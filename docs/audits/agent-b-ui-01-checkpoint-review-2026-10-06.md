# B-UI-01 — review сохранённого dialog checkpoint, 06.10.2026

## Решение
**NOT_ACCEPTED / corrections_and_evidence_required.** Это review первого dialog checkpoint, не отказ от SHELL и не новый batch. Продолжить текущий B-UI-01 revision 2 с приоритетом готового главного окна. Сохранить весь опубликованный результат и историю.

Проверенный B HEAD: `5e0659429fadc45292d8128a9b2d7c3cf3956ae0`; implementation `95b0229df60b9c95bd485a2158e3b3f10759d63e`; tooling `976f1dec2f5eace40e61d2755d120c4560778dd7`; report `0d537e8e700e2cf020a4bf163efd0b9cc8319781`. Сравнение с `b2932ba0212052392787758ba763191a73214175`.
А проверен по промежуточному handoff на `2f7009a44fca110b9c815aba461107400caf6744`: A-DEV-01 ещё выполняется; финальная local/UNC GUI-матрица и full unfiltered suite не опубликованы. Новые формы А не переданы. Независимой приёмки его реализации этот документ не выполняет.

## Независимая проверка исходников и provenance
- Просмотрен полный production diff Б: десять назначенных dialog views и локальный LegacyParityVisuals. Четыре MainWindow-файла пока не изменены; SHELL evidence/package ещё отсутствует.
- Нет изменений Domain/Core/Application/Infrastructure/Persistence, проектов, общих ресурсов или существующих shared tests/tools. Координационные изменения пришли из assignment merge, а не выдаются за реализацию Б.
- Все 13 GitBlob в source-fingerprints.csv для исходников/новых tools совпали с деревом проверенного B HEAD. Это подтверждает содержимое опубликованных файлов, но не identity исторических исполняемых сборок.
- Diff А не затрагивает 40 зарезервированных view files Б.
- В просмотренном diff обработчики/команды/SQL не переписаны. Однако есть конкретное расширение binding wiring, требующее исправления границы ниже. Полной функциональной приёмки это не даёт.

## Замечания
### BUI-R01 — функциональная binding-связь вне разрешения Б
В `src/DocView.Presentation.Wpf/Folders/FolderRuleEditorWindow.cs` добавлено:
`nameSection.SetBinding(IsEnabledProperty, new Binding(nameof(IsEnabled)) { Source = heading });`.
Это новая связь состояния enabled после переноса nameSection из heading. Намерение сохранить busy/chooser disabling обоснованно, но правила Б запрещают менять bindings; простой whitelist файла этого не разрешает. Дефект поведения по одному diff не доказан.
Исправить визуальную структуру с сохранением исходного наследования disabled-state без новой функциональной связи либо оформить точный запрос координатору на передачу функциональной части А. **Не просто удалить binding, оставив поле доступным при busy/chooser; не заменять её ручным синхронизатором/handler.** Проверить idle/busy/open chooser и исходный Tab-порядок. Новая display-only DataTemplate для переноса подписи рассматривается отдельно как локальный визуальный helper; она не разрешает расширять model/state bindings.

### BUI-R02 — недоступные изображения и неполная runtime provenance
Манифест содержит относительные пути и SHA256, сами PNG/receipts находятся только в приватном TEMP `docview-b-ui-01-20261006`. Координатор эти изображения не видел. Запись ACTUALLY_INSPECTED означает просмотр исполнителем, не независимый visual review.
Предоставить доступные координатору безопасные synthetic evidence для изменённых диалогов и SHELL согласно заданию. Можно curated private repository bundle исключительно с синтетическими данными, после проверки отсутствия персональных данных/секретов; не публиковать raw production screenshots. Сохранить старые receipts.
Исторические GUI receipts записаны на baseline HEAD с dirty working tree, historical binary hashes отсутствуют. Это честно описано и не превращается в exact committed run. После исправления R01 выполнить focused post-commit Release build и затронутые GUI/layout checks с clean-source SHA, binary/tool fingerprints, session/PID, временем, exit/cleanup receipts; не переписывать старые результаты. Полный повтор всех незатронутых сценариев только ради количества не нужен.
Matched legacy runtime отсутствует; SOURCE_REFERENCE_ONLY остаётся пределом вывода. Native 125/150/200% остаются BLOCKED, не PASS. Для полной visual parity нужны эквивалентные legacy/before/after и фактический просмотр.

### BUI-R03 — handoff устарел после расширения назначения
В handoff ещё сказано «commits remain local / no-push», хотя checkpoint опубликован, и предложен следующий batch. Уточнить publication SHA и отдельные статусы DIALOG_CHECKPOINT / SHELL_IN_PROGRESS. Следующий batch не назначен; 40 файлов остаются в резерве Б.

### BUI-F06 — открытая нестабильность SharedAccess
В baseline и final batch сохранён `Menu disabled Menu.SharedAccess`; отдельные повторы успешны. Нельзя считать проблему устранённой успешным retry или утверждать причину по отчёту. Зафиксировать открытый функциональный запрос А: bounded воспроизведение и диагностика selection/command readiness на чистом SHA, с failed + successful receipts. Б не исправляет predicate/handler. Если исправление потребует одного из четырёх frozen MainWindow files — сначала точечная передача координатором, без одновременного редактирования.

## Что сообщено исполнителем, но здесь не воспроизведено
214 portable regressions; успешные evidence для 11 existing GUI scenarios с сохранёнными failures/excluded concurrent runs; шесть layout groups и 12 просмотренных исполнителем current screenshots. Регрессии предшествуют последней WPF grid/focus правке. Windows/SQL/GUI здесь не запускались. Эти сведения не равны full visual parity или production acceptance.

## Дальше
Б: [исправления и evidence](../tasks/agent-b-ui-01-checkpoint-corrections.md), затем продолжение текущего [SHELL](../tasks/agent-b-main-window-legacy-ui.md), без нового функционала.
А: завершить A-DEV-01 и его обязательные проверки; BUI-F06 зарегистрирован как открытая диагностика, не разрешение нового основного этапа или изменения frozen files.
Integration production source, accepted_source_sha, B14/browser gates, main/submodules и старые refs не меняются.
