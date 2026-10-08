# A-UI-UNIFY-02 — закончить проверку и доводку доступных форм

**ACTIVE. Агент А, поручение пользователя 08.10.2026 22:05 МСК.**
Ветка остаётся `codex/agent-a-b15-b18-completion-2026-10-08`; база `961f9304426bbfea17e2cc6262a94debbce2167d` плюс этот task commit. Б продолжает своё задание независимо. Выполнить весь доступный пакет, без пауз после отдельных окон и без ожидания Б.

## Почему следующий пакет

В A-UI-UNIFY-01 изменены 18 разрешённых файлов/19 типов окон, 39 existing files оставлены после source review; наблюдался native96DPI, но runtime проверка оставшихся форм, реальное управление клавиатурой и native high-DPI не закончены. Координатор просмотрел production diff: явные visual helpers и разрешённые views, без обнаруженного нового source blocker в просмотренных правках. Это **source review для продолжения**, не окончательная визуальная/Windows-приёмка: координатор не запускал Windows и не видел локальные PNG.

Не начинать новый redesign и не повторять 76 принятых тестов без изменения их зависимостей. Цель — найти и исправить реальные оставшиеся UI-дефекты в доступных формах, закончить проверку использования клавиатуры и предоставить пригодный для приёмки результат. Формальное увеличение числа screenshots/tests не является результатом.

## 1. Закрыть runtime-пробел оставшихся форм

Использовать существующие inventory.csv, visual-spec.md, messages.csv, 57-file whitelist и готовый isolated probe. Составить явный список 39 source-only файлов и содержащихся в них типов/режимов. Файл может содержать несколько окон или встроенную панель: считать классы/режимы, а не объявлять 39 окон автоматически.

Для каждого доступного типа:
- создать реальную production View через её constructor с синтетическими разрешёнными ports/ViewModel; pane показывать в собственном test host без правки production shell;
- открыть, проверить обычный и объявленный минимальный размер, длинные русские подписи/значения, disabled/empty/selected states по смыслу;
- лично просмотреть снимок, проверить читаемость, доступность обязательных полей/кнопок, отсутствие наложений, корректный scroll и восстановление размеров;
- закрыть через реальный штатный путь и подтвердить завершение собственных процессов;
- исправить найденный дефект в этом же пакете и повторить только затронутый сценарий.

Сначала search/catalog/folders; затем properties/rights/links/signatures; затем messages/work/workspace. Не менять визуал уже соответствующей формы только ради diff. Reuse точного прежнего runtime evidence допустим для неизменённого класса/состояния при доказанно одинаковых зависимостях; новая надпись SOURCE_REVIEW без открытия не закрывает этот пункт.

Если форму невозможно достоверно создать без B shared wiring или внешнего сервиса — указать конкретный constructor/port и missing dependency, продолжить остальные. Не заполнять приватные поля reflection-ом, не патчить ViewModel state и не представлять нарисованный mockup как окно продукта. Read-only reflection для существующего test construction допустим в собственном probe, если он вызывает реальный constructor с корректными публичными контрактами.

## 2. Клавиатура, focus и доступные подписи

Для реальных типов из whitelist проверить:
- Tab/Shift+Tab: осмысленная последовательность, видимый focus, достижимость всех доступных полей/действий, отсутствие ловушки или попадания на скрытый/disabled элемент;
- Enter/Esc в разных контекстах: обычное поле, multiline, combo popup, list/grid и диалог. Сохранить текущий выбор default/cancel и отсутствие неожиданных опасных действий;
- Space/стрелки и доступные accelerators для checkbox, radio, combo, list/grid; текст не превращается в команду;
- доступные имена, связь label→input, название action-only icon, выбранное/недоступное состояние в UI Automation;
- focus после validation и закрытия child, возврат владельцу, длинный текст предупреждения доступен без мыши.

Особое внимание изменённым компоновкам MailHistory/Print/Scanner/Fax и кнопкам SignatureEmployeeChoice: равенство обработчиков в Roslyn не доказывает сохранение порядка focus после переноса детей в другие containers.

Разрешается узкое дополнение presentation metadata: AutomationProperties.Name/LabeledBy, Label.Target, local TabIndex, отображение focus, scrolling/wrapping. Только существующий смысл/связь/порядок действий; AutomationId сохранять. Не менять IsDefault/IsCancel, command/handler, result, modality, бизнес-state, async/lifetime, permission checks или SQL. Если выявлена проблема, требующая этих изменений — отдельный functional finding с воспроизведением для владельца, не маскировать её новой подписью.

UI Automation assertions не называть проверкой screen reader. Если доступен reader в собственном контексте — отдельный smoke; отсутствие reader не блокирует остальной пакет. В fixture опасные команды направлять только в in-memory recording ports с явным счётчиком вызовов. Настоящие send/print/delete/save/signature/DB действия не выполнять.

## 3. Масштабирование и длинные сообщения

При доступном собственном test monitor/RDP/VM context проверить native125/150/200% на представителе каждого изменённого шаблона и всех новых сложных исправлениях. Сначала установить фактическую доступность контекста; не тратить весь пакет на обходы окружения. Системный DPI/разрешение/тему чужого или общего desktop не менять. Не устанавливать виртуальные display drivers, не отключать сеансы и не перезапускать Explorer.

Для каждого native run записать GetDpiForWindow, DPI-awareness, work area, actual dimensions и source SHA. Raster scaling/RenderTargetBitmap/LayoutTransform/ручной WM_DPICHANGED не заменяют native acceptance. Если доступен лишь96DPI — закончить все остальные пункты; подготовить в своём probe воспроизводимую параметризованную команду для недостающих native режимов, статус BLOCKED_ENV с точной причиной. Проверка параметра должна отклонять несовпадение ожидаемого/фактического DPI вместо ложного PASS.

В доступных режимах отдельно проверить сообщения/confirmation на длинных synthetic текстах и маленьком собственном окне: существенный текст полностью читаем, кнопки доступны, warning/partial/Unknown/denied различимы, tooltip не единственный способ прочитать критическое предупреждение. Растерные supplementary checks допустимы, но явно отдельно.

## 4. Исходники и границы с Б

Действует тот же [57-file whitelist](ui-unification-a-whitelist-2026-10-08.json). Дополнительно разрешены перечисленные выше presentation metadata в нём, собственный VisualConsistency/** и существующие tools/validation/ui-unification/** / tests/DocView.Tests/UiUnification/**. Новые документы — docs/ui-parity/unification-followup-2026-10-08/**; финальные reports ниже. Общие Controls, Program/MainWindow, DocumentSave/Output/Editor/Window, ElectronicForms/WebSelection, production csproj/config, Core/Application/Infrastructure/Persistence, shared Guard, registry/DIV остаются read-only.

B уже добавил функциональный cleanup callback в MailHistoryWindow. А **не меняет constructors/callbacks/handlers** и не импортирует движущуюся ветку Б; визуальный diff должен позволять сохранить более новый callback при последующем merge. Если B публикует новый функциональный seam в другом whitelisted view — зафиксировать точный SHA/конфликт, продолжать остальные; не переписывать обе стороны.

UI-THUMB-EMPTY остаётся у Б в editor/shell. Проверять наличие ответа/implementation только при handoff, не ждать и не делать конкурентный patch. UI-FAX-DISPLAY: source-backed таблицу legacy status/boolean/date и точный presentation proposal можно дополнить в integration-request, но не внедрять функциональную mapping до передачи этого scope; Б сейчас развивает native fax.

Legacy read-only. Сохранить пользовательские настройки, реальные сообщения/документы, protected untracked DocumentEditingHostService.cs. Schema checks/cache OFF. Общего mutex/stand admission нет даже внутри одного сеанса; уникальные invocation, свои PID/starttime/SessionId/потомки/fixtures и bounded supervisor/owned cleanup. Никаких чужих процессов, raw private content и production endpoints.

## 5. Критерий и итог

Не создавать новый универсальный GUI-framework. Расширять готовый probe только под конкретные обнаруженные пробелы. Новые regression assertions — для реального дефекта или поведения, которое нужно доказать; не тестировать набор констант оформления. Affected build/format/verify после изменений, affected existing tests; без full suite/performance повторов.

Выдать:
1. coverage.csv: все57 paths и все содержащиеся types/modes → inherited exact evidence / new runtime verification / concrete blocker; 39 source-only решений сопоставить с новым фактом.
2. findings.md: реальные дефекты, severity, воспроизведение, before/after, fix SHA или точная причина передачи Б. Нулевое число найденных дефектов допустимо; не придумывать их.
3. keyboard-accessibility.csv: фактические маршруты Tab/ShiftTab/Enter/Esc/labels/UIA и сохранённая семантика; непроверенное отдельно.
4. DPI matrix: измеренный native DPI, environment gates, явно supplemental результаты.
5. docs/audits/agent-a-ui-unification-followup-2026-10-08.md и .json: exact source/tree, builds/results/first failures, changed paths, actual own exit, что сделано и что осталось. Старый report961f930 не переписывать и задним числом не дополнять новой приёмкой.
6. Review index с manifest/hash и путём каждого лично просмотренного before/after checkpoint. Raw PNG/TRX держать в evidence на стенде, вне Git; никаких автоматически закоммиченных bundles/private screenshots.

Завершение доступного scope означает, что все разрешённые достижимые формы проверены и исправлены; BLOCKED_ENV DPI/legacy и B shared остаток перечислены отдельно. Не объявлять весь DocView готовым. Если проблема стенда блокирует один раздел — выполнить остальное, не уходить в WAIT на первом препятствии.

Публиковать обычными commits/push только свою A completion ветку. Exact итоговый SHA сообщить после всего доступного пакета; затем review. Не создавать новые refs, не force/reset/clean, не писать integration/main/Б. Б не должен ждать этот пакет; будущий UI merge отдельный и pinned.
