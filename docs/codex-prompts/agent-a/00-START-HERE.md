# Agent A — START HERE

ACTIVE: [A-B15-B18-R1 — исправления review](../../tasks/agent-a-b15-b18-review-fixes-2026-10-07.md) в `codex/agent-a-b15-b18`.

[Review результата b7fa8e16](../../audits/agent-a-b15-b18-coordinator-review-2026-10-07.md): CHANGES_REQUESTED. Исправить три пункта одним пакетом: повторный импорт после Unknown, восстановление print/fax после NotStarted, потерянное пробуждение при overflow. Только focused regressions/сборка и короткие затронутые GUI-сценарии, без полного прогона.

Новый handoff: `docs/audits/agent-a-b15-b18-review-fixes.md` и `.json`. Push только `HEAD:refs/heads/codex/agent-a-b15-b18`; сохранить local/untracked, Guard и границы Б.

Следующее задание пользователя — **Document Image Editor Performance Boost Audit**, но условие «если всё нормально» пока не выполнено. Начало после coordinator review исправлений; редактор/worker/cache сейчас не менять. Б продолжает B13/B14 и wiring по [действующему разделению](../../tasks/parallel-b13-b18-2026-10-07.md).
