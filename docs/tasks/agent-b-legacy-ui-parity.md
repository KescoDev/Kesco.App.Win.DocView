# B-UI-01 — визуал готовых форм и окон по legacy

> Уточнение 06.10.2026: [B-UI-01-SHELL](agent-b-main-window-legacy-ui.md) расширяет текущее задание и задаёт приоритет главного окна. Сохранить текущий результат по диалогам, затем выполнить shell. Это не приёмка первого результата.

Ветка `codex/agent-b-legacy-ui`; исходный checkpoint `0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64`.
Цель роли Б: последовательно привести **все завершённые формы и окна** к соответствующему макету legacy. Работа — в реальном C# WPF приложении, не отдельный HTML/рисунок. Новый функционал, недостающие окна, bindings/команды/модели и исправления поведения выполняет А.

## 1. Инвентаризация всех окон
Прочитать AGENTS, [ownership](development-ui-ownership.md), [initial whitelist](ui-parity-initial-whitelist.json), docs/legacy-ui-composition.md, wpf-command-images, B19/план, MERGE-VAL GUI matrix.
Создать `docs/ui-parity/window-inventory.csv`: стабильный ID, новая форма/варианты/вложенные диалоги/меню, точный legacy class+Designer+resx+runtime layout+SHA, new view paths, функциональная готовность/сценарий+SHA, owner, визуальный статус, отличия, evidence.
Включить MainWindow/document surface, поиск/каталог/папки, work/messages, свойства/права/связи, editor/annotations/stamps, save/recovery, browser host/window и все найденные окна; не ограничиваться верхнеуровневыми Window-классами. Системные file dialogs пометить OS-owned, не подменять.
Статусы: READY_FOR_VISUAL / IN_VISUAL / REVIEW / ACCEPTED / WAITING_COMPLETION / A_OWNED / BLOCKED_REFERENCE. Inventory не даёт права менять невыделенные файлы.

## 2. Исходный batch — законченные каталог, папки и поиск
Исходные 36 view files перечислены в JSON whitelist; теперь он также содержит четыре MainWindow files из SHELL-уточнения. Все 40 зарезервированы за Б. Исходный порядок диалогов: Catalog preferences/current organization/type lookup/storage/printed form, затем Folders, затем законченные Search editors и Search host.
Для КАЖДОЙ формы сначала подтвердить, что соответствующий текущий сценарий уже функционален по коду и имеющейся GUI evidence. Форма может быть готова в поддерживаемом stand scope при открытом production gate. Если нужного поведения/окна нет — WAITING_COMPLETION и задача А; не дорисовывать fake/inert элементы.
Изучить весь legacy inheritance/runtime layout, не только Designer. Фиксировать windows client area, DPI/font scaling, язык, data state, пользовательские splitter preferences. Legacy pin из существующих docs `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`; записать фактические submodule SHAs, legacy checkout не менять.

## 3. Реализация только визуала
Привести к legacy порядок/взаимное положение областей, меню и уже существующих команд, группировку, подписи того же смысла, размеры/пропорции, отступы, шрифты, цвета/границы, иконки, положение buttons/columns, resize/min-size.
Сохранить public/internal signatures, DataContext/bindings, commands/handlers, доступность/visibility predicates, validation, IsDefault/IsCancel, focus semantics, AutomationId, ownership/cancellation/lifetime, virtualization. Переставить существующий контрол можно; сменить его бизнес-действие — нельзя.
Не переносить WinForms/DoEvents, не добавлять XAML; MVVM/C# WPF остаются.
Не возвращать legacy-ошибки и не удалять approved safety status/prompt ради совпадения. Отличия по DIV явно перечислять; DIV самостоятельно не менять.
Не считать субъективные «80%» критерием закрытия: существенные визуальные отличия должны быть устранены либо поимённо обоснованы.
Разрешён новый локальный helper `Controls/LegacyParityVisuals.cs`, используемый только текущими assigned views, без глобальных implicit styles/побочных изменений других окон. Существующие shared controls, глобальные ресурсы, icon registry, проекты/пакеты остаются у А. Нужные shared изменения описывать отдельно.
Никаких изменений Domain/Application/Infrastructure/Persistence/Presentation.Core, BrowserHost/CEF/WebView2, функциональных tests или B14. Исследование браузера сохранено в старой ветке и не продолжается этим заданием.

## 4. Визуальная и функциональная проверка
Для каждой исправленной формы получить реальный rendered screenshot «до/после» и legacy reference в эквивалентном состоянии/DPI/языке. Когда legacy runtime недоступен — явно SOURCE_REFERENCE_ONLY, сопоставить Designer/resx/runtime layout с просмотренным новым screenshot; не выдавать это за runtime-match.
Проверить минимум 100/125/150/200% DPI через доступный разрешённый test setup без самовольной смены глобальных настроек. Недоступный вариант честно BLOCKED. Нормальный/минимальный размер, длинные русские подписи, заполненные/пустые/error/disabled состояния, отсутствие clipping/overlap, доступность кнопок. DPI нужен для usability, не механическое равенство WinForms px и WPF DIP.
Повторить существующие затронутые GUI-сценарии без изменения assertions ради зелёного результата: Catalog/TypeLookup, FolderCreate/Delete/Rename/Move/Rules/SharedFolders, SourceEditors/SourceSearch/SavedQueryTree — по реально затронутому batch.
Новые visual assertions/scripts допустимы только в `tools/validation/ui-parity/` поверх существующего finite supervisor. Существующие общие scripts/driver не менять. Native клавиатура, tab/Enter/Escape, owner close и command semantics должны остаться работоспособны.
Focused format/verify, Release build и соответствующие существующие regression tests. Полный suite потребуется при последующей интеграции; не расширять его бессмысленно на каждом отступе.
Raw screenshots/TRX/логи в private evidence; в Git — sanitized manifest с SHA256, source SHA, путём/командой воспроизведения и результатом **фактического просмотра**, без личных данных. Не заявлять visual PASS по наличию файла/ненулевому PNG.
А и Б не управляют одновременно одним desktop/SQL-fixture стендом.

## 5. Результат
- `docs/ui-parity/window-inventory.csv` — полное покрытие всех форм, включая ожидающие А.
- `docs/ui-parity/legacy-reference-map.md`, `visual-comparison.md`, `validation.md`, `functional-blockers-for-a.md`.
- `docs/ui-parity/handoff.md`: task B-UI-01, exact baseline/final SHA, завершённые формы/variants, changed files, before/after evidence, tests, известные отличия и что осталось.
- Проверить diff по точному whitelist и по смыслу: нет functional edits даже внутри разрешённого view file.
Довести активный готовый batch до проверенного результата, не останавливаться на инвентаризации. Если часть заблокирована — выполнить остальные готовые формы, описать конкретный остаток, не выдавать всё за принятое.
Обычный commit/push только в свою новую ветку. После handoff — review; далее координатор передаст следующий набор завершённых окон. Главное окно разрешено только в четырёх переданных файлах и визуальном scope SHELL-уточнения. Остальные MainWindow/editor/save/new UI А запрещены.
