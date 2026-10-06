# B-UI-01 — исправления dialog checkpoint и evidence

Основание: [review 06.10.2026](../audits/agent-b-ui-01-checkpoint-review-2026-10-06.md), B HEAD `5e0659429fadc45292d8128a9b2d7c3cf3956ae0`.
Текущий task остаётся **B-UI-01 revision 2 / SHELL**. Нового batch нет, завершённость/приёмка не заявлены.

1. Сохранить опубликованный dialog checkpoint. Исправить устаревшие no-push/next-batch утверждения в handoff; разделить исходный dialog result и SHELL_IN_PROGRESS.
2. Закрыть **BUI-R01** только визуальной перестройкой, сохраняющей исходное наследование disabled-state и Tab, без новой функциональной binding/handler связи. Если это невозможно в visual scope, оформить exact path/строки/контракт передачи А; данный диалог оставить BLOCKED, продолжать SHELL. Не оставлять имя доступным при busy или открытом chooser.
3. Закрыть **BUI-R02**: доступный координатору curated synthetic evidence + manifest (source/legacy/tool SHA, binary SHA256, data/profile/DPI/client-area, screenshot hashes, actual inspection). Старые raw TEMP данные не копировать без проверки. Отсутствующий legacy runtime явно SOURCE_REFERENCE_ONLY; не реконструировать legacy картинку и не выдавать её за запуск.
4. После R01 дать focused clean committed source Release build, rule editor layout/native Tab/busy/chooser и затронутые регрессии с конечными deadlines/cleanup; сохранить первые failures. Не перезапускать незатронутые тесты без конкретной причины.
5. Приоритет оставшейся реализации — [четыре MainWindow файла](agent-b-main-window-legacy-ui.md): панели/существующие меню/кнопки, DIV-052, сравнительная карта и реальные evidence. Это продолжение назначенной работы; диалоговые блокировки не требуют простоя.
6. BUI-F06 оставить открытым функциональным запросом А; predicates, readiness и shared tests не менять. В handoff указать только свои session/PID и окончание GUI reservation; общий desktop/SQL стенд использовать последовательно.

Границы: текущие 40 view files и ранее разрешённые локальные helper/docs/tools; никаких новых model/command/binding/SQL contract изменений. Внешние ссылки на evidence должны быть реально доступны координатору. Результат — обновлённый handoff с done/blocked, exact source/report SHA, затем review. Обычный push только в `codex/agent-b-legacy-ui`.
