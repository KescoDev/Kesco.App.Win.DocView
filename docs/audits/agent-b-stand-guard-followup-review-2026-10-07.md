# B-UI-04 — review follow-up B04-R1, 07.10.2026

Проверен head `d04926889c10ef784ec16b5156b8d311d1d755ea` относительно coordinator
`52915a389cfe70b8425d0f2014b323e51b709156`: пять commits, изменения только
в `tools/validation/ui-parity/**` и `docs/ui-parity/dialogs-final/**`.
Product `651c11c597447a40b71d83008df420515fe89bf0`, все31 View, C# probe,
evidence `2192fce73b03a1d5ab7afdb2814574dcc4be38af`, shared supervisor/driver,
projects и coordinator files не изменялись.

## B04-R1 — CLOSED по source review

Проверенный source:
- guard implementation `4698d2e876d59cb3ce9cf1f174fc6bd7ef36d55a`;
- final native-PID regression `e520dc15dec6d84a5643ada131931f32ea9d470c`;
- tested tool/test source `466d6120f6074235daf8d3fc5c2b1565dd058359`;
- report `aee4fe97ad368931b08b374358ddff928fe35fa8`;
- verified publication `d04926889c10ef784ec16b5156b8d311d1d755ea`.

`Enter-CompletedDialogStandLease` теперь делает новый fail-closed inventory
после любого successful normal/new/abandoned acquire и до supervisor/case.
Недоступное чтение ownership, поздний runner или занятый stand не запускают case.
Wrapper не завершает чужие процессы, не меняет ACL и не ожидает с занятым UI.

Worker ведёт atomic ledger точных CIM identity (PID, creation time, session),
обнаруживает собственных descendants, проверяет driver до/после действия и
требует finite actual exit probe. Перед release root повторно читает ledger и
inventory; `Success` возможен только при успешном case и reusable stand.
Возврат mutex записан отдельно и не превращает failed/unreadable case в PASS.
Первый failure сохраняется до release cleanup.

Исполнитель сообщил 14/14 focused PASS, 0 FAIL на source466d612, четыре созданных
test child фактически завершились, final native PID slice пуст. Coordinator
просмотрел guard, wrapper, test и receipts. Windows regression самостоятельно не
перезапускался; shared production lease, GUI, SQL и старые 31-state captures в
этом follow-up не использовались.

Первый native smoke корректно отказал `STAND_INVENTORY_UNREADABLE` из-за
недоступной command line чужого generic PowerShell процесса. Время первоначального
наблюдения не выдумано, GUI/SQL не стартовали, процесс не завершался. Повторный
read-only inventory также denied. Это подтверждает fail-closed поведение, но не
сертифицирует текущую доступность общего стенда и не переаттестует исторические GUI.

## Итог пакета Б

B04-R1 закрыт. Исполнительская часть B-UI-04 завершена и принята в ранее
установленном 96-DPI SOURCE_REFERENCE_ONLY visual scope. Это не full legacy,
higher-DPI, production/SQL2008R2/native/B14/browser acceptance и не product
integration.

Открыт только внешний functional finding BUI04-A-CLOSE-01. Принятый B blob
`SearchDocumentPickerWindow.cs` остаётся frozen; Б его не меняет, А не меняет
до отдельной exact source transfer. Автоматизация production source не переносит.
Нового задания Б нет.

Все236 evidence PNG остаются только в B branch и исключаются из
integration/main. Coordinator Windows/SQL/GUI не запускал.
