# Текущее владение — revision22

09.10.2026: А ACTIVE MERGE-VAL-05: [задание](agent-a-merge-validation-2026-10-09.md), exact source `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`. Product/Guard/legacy read-only; собственный worktree, focused Windows build/UI/lifetime checks и свой отчёт. Б WAIT_VALIDATION, завершённый product пакет не расширять. Координатор владеет integration/tasks/state. Общего lock/очереди стенда нет; уникальный invocation и owned cleanup обязательны. Все внешние USER_DEFERRED gates сохраняются.

## Исторические границы

# Текущее владение — revision 21

08.10.2026 22:05 МСК: **А ACTIVE A-UI-UNIFY-02**, [доводка и runtime-проверка](agent-a-ui-unification-followup-2026-10-08.md). Б продолжает B-COMPLETE-1314 независимо. Revision20 ниже сохраняет границы57-file whitelist; дополнительно А может исправлять local presentation metadata (Automation Name/LabeledBy/Label.Target/focus/TabIndex) по узким правилам нового задания. Commands/handlers/default/cancel/constructor contracts и функциональная логика не передаются. MailHistory cleanup callback Б сохранить при последующем merge. Старый report961f930 сохранён; source review позволяет продолжить, но не даёт global UI/native acceptance или разрешения на движущийся merge. Новые reports отдельные. Главный редактор и UI-THUMB-EMPTY остаются у Б. Нет общей блокировки стенда.

## Предыдущие границы (действуют с уточнениями выше)

# Текущее владение — revision 20

Поручение пользователя 08.10.2026 20:14 МСК: **А ACTIVE A-UI-UNIFY-01; Б продолжает B-COMPLETE-1314 и функциональную интеграцию.**

- А: [задание](agent-a-ui-unification-2026-10-08.md), [57 точных existing views и новые roots](ui-unification-a-whitelist-2026-10-08.json). Только визуал в existing files; functional consumers A завершены отдельным пакетом f7dd2b0. Legacy read-only. Остальное UI инвентаризируется, shared изменения описываются для Б.
- Б: прежний функциональный scope по [completion task](agent-b-b13-b14-completion-2026-10-08.md). Program/MainWindow, DocumentSave/Output/Editor/Window, ElectronicForms/WebSelection, shared Controls/config/csproj/Guard/registry/DIV остаются у Б. Временно не менять визуальные части 57 views А; функциональную необходимость в тех же файлах выделить отдельно для согласования, не переписывать конкурентный визуальный diff.
- Б интегрирует exact прежний final А f7dd2b059a8e73c9fddd56f1fa962d9ab41deea6. Новый визуальный пакет не является условием завершения текущей интеграции; отдельный merge после review, не движущийся A ref.
- Обе текущие ветки сохраняются. Координатор владеет tasks/AGENTS/START-HERE/state и публикацией integration/main.
- Общая блокировка/очередь стенда отменена пользователем полностью; только собственные invocation/PID/starttime/SessionId/descendants/fixtures, finite supervisor и owned cleanup. Исторический Guard438ee53 не восстанавливать поверх нового указания.
- Cache OFF, schema checks OFF, серверные DB patterns и privacy сохраняются. Визуальная унификация не закрывает native/production gates. Только focused checks.
