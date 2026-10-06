# B-UI-02 — готовые свойства, права и связи документа; завершение диалогов

Ветка: `codex/agent-b-legacy-ui`. Предыдущая correction принята ограниченно: [review](../audits/agent-b-ui-corrections-review-2026-10-06.md). Весь B-UI-01 и shell НЕ объявлены визуально принятыми.
Задание — связный визуальный пакет законченных форм, без нового функционала. Исправить реальные отличия, а не ограничиться inventory/tests.

## Передача ownership
Четыре MainWindow files теперь у А для A-DEV-03. **Не изменять никакие MainWindow/Content/Messages/DocumentEditor, команды/VM/общие resources.**
42 разрешённых view files перечислены в revision3 [whitelist](ui-parity-initial-whitelist.json). Прежние 36 сохраняются; добавлены:
- `src/DocView.Presentation.Wpf/DocumentProperties/DocumentPropertiesWindow.cs`
- `src/DocView.Presentation.Wpf/DocumentProperties/DocumentPropertyDecisionWindow.cs`
- `src/DocView.Presentation.Wpf/DocumentLinks/DocumentLinksWindow.cs`
- `src/DocView.Presentation.Wpf/DocumentLinks/DocumentLinkRoleWindow.cs`
- `src/DocView.Presentation.Wpf/DocumentLinks/SimilarDocumentsWindow.cs`
- `src/DocView.Presentation.Wpf/DocumentRights/DocumentRightsWindow.cs`
Их exact blobs совпадают в общей принятой development-базе `0e0ffd32`, нынешних A/B; [манифест](shell-metadata-transfer-2026-10-06.json). А эти views замораживает. `LegacyParityVisuals.cs` — неизменяемый shared helper: можно вызвать, нельзя править. Existing B screenshots остаются в B branch и не идут в итоговое integration/main tree.

## Цель и порядок
1. **Свойства + подтверждения + права.** Привести расположение групп реквизитов, описания, лиц, защиты/audit/кнопок, окна предупреждений и readonly списка прав к реальному legacy source. Работать с уже готовыми read/edit/busy/validation/long-content состояниями; сохранить pager, restricted disclosure и все existing bindings/commands. Не реализовывать новые поля/роли/права.
2. **Связи + роль + похожие документы.** Привести готовый popup/дерево, кнопки, направленность/цвета и role chooser, списки/фильтры/командную область к source reference. Выбор похожего документа возвращает прежнее решение; не реализовывать merge или превращать его в новый save route. Сохранить popup focus/deactivation/owner lifecycle, виртуализацию и bounded paging.
3. **Закрыть оставшиеся существенные отличия прежних 36 окон.** Включая 12 READY_FOR_VISUAL вторичных состояний inventory, длинные captions и minimum geometry. BUI-V04 из нового review: в rule-editor-minimum-long-name.png правый край chooser-кнопок тесен/частично обрезан возле scrollbar; проверить и исправить геометрию в FolderRuleEditorWindow с сохранением inherited enabled и native Tab. Не пересоздавать уже достаточные снимки неизменённых состояний.
4. Убедиться, что matched legacy reference учитывает Designer/resx + runtime/inheritance, а не только внешний размер. Нет matched executable — оставить SOURCE_REFERENCE_ONLY; не реконструировать картинку под видом legacy. Уже найденный legacy exe без подтверждения source и разрешённой startup config не запускать на произвольной БД.
5. Недостающая функция, новый binding/IsEnabled/handler, недоступный native workflow — конкретный запрос А/координатору; не чинить самостоятельно. F01–F05 не становятся готовыми из-за наличия path в whitelist. Для FolderMove/stand warnings допустимо сохранить безопасный существующий replacement с явным отличием; не изобретать подтверждённый legacy-экран.

## Доступ к состояниям и проверка
Properties SQL guard сейчас BLOCKED_STAND_GUARD, Allowed=0. Не менять guard/fixture/schema/config ради PASS. Разрешён локальный synthetic visual host в твоём `tools/validation/ui-parity/`, который использует настоящие unchanged views и существующие public controllers/ports с синтетическими зависимостями (как RuleEditorStateProbe). Обозначать HOST_SYNTHETIC отдельно от application/SQL route; это не доказательство production behavior. Если отдельное состояние требует нового production кода — blocked только оно, остальные формы продолжить.
Новые tools только для недоступных нужных визуальных состояний; не строить новый общий framework. Не менять shared supervisors/драйверы и не обходить admission. А отдельно разбирает причину stand guard и shell readiness.
После всей визуальной реализации: focused build/format, существующие regressions только для реально затронутого поведения, один компактный GUI/visual pass на изменённые формы с репрезентативными normal/minimum/long/busy states и keyboard. Полный suite проекта не нужен для visual-only. Не умножать GUI комбинации без риска и не повторять tests после docs-only изменений.
Просмотреть реальные before/after images. Сравнивать одинаковые state/client size/native DPI; native DPI недоступен — ограничение, не эмуляция масштабированием скриншотов.
Стандарт завершения: существенные необъяснённые отличия в готовых разрешённых областях закрыты, без clipping и потери кнопок; известные ownership/reference blockers перечислены отдельно. Зеленые функциональные тесты не заменяют визуальный результат.

## Evidence и публикация
`docs/ui-parity/metadata/handoff.md`, краткая таблица legacy/before/after/difference, обновление inventory без подмены coordinator acceptance. Exact source/test/report SHA, inspected image paths/hashes и ограничения.
Скриншоты synthetic/privacy-reviewed остаются в B evidence; manifest отделяет их от product assets. Внешние ссылки на старые evidence фиксировать commit/path. В integration они будут исключены до merge publication; историю не переписывать.
Сохранить прежние отчёты/первые failures. Общий desktop/fixture последовательно с А, фактический release указать. Обычный push только в B branch, затем review. Не менять coordinator state/whitelist самостоятельно.
