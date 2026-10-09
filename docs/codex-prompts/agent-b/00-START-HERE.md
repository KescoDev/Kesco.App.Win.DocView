# Agent B — START HERE

**ACTIVE B-B01-B18-GAP-AUDIT-01**, новая ветка `codex/agent-b-b01-b18-gap-audit-2026-10-09`.

MERGE-VAL-05 принят scoped. Прежний пакет завершён, его не возобновлять. Сохранить local/untracked/user files; fetch origin и создать отдельный собственный worktree новой ветки, не reset/clean старого. Task-файлы и branch rules текущие; старые имена в historical docs не использовать.

1. Прочитать [полное задание](../../tasks/agent-b-b01-b18-gap-audit-2026-10-09.md) и [ownership revision23](../../tasks/development-ui-ownership.md).
2. Зафиксировать task HEAD; исходный product `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`. Проаудировать все B01–B18 на pinned базе; product read-only, findings/coverage/backlog в собственных roots.
3. Уникальные invocation/owned cleanup, без общей очереди стенда; cache/schema checks OFF. Внешние USER_DEFERRED сохраняются.
4. Выполнить весь доступный пакет и focused проверки, опубликовать handoff из задания обычным push только `HEAD:refs/heads/codex/agent-b-b01-b18-gap-audit-2026-10-09`.
5. Передать exact SHA/results/gates координатору и ждать review. Integration/main/чужую ветку не менять.
