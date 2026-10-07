# Agent A — START HERE

**Сейчас MERGE-PRE-02: короткая проверка точного объединённого кандидата.**
A06-R1/R2 закрыты по source review; прежнее указание исправлять их завершено.

Прочитать [новое задание](../../tasks/merge-candidate-validation-2026-10-07.md) и [review](../../audits/pre-merge-review-2026-10-07.md).
Candidate `c206046d17ea06974bea32bbd89d40ec3561682d` проверять в clean detached worktree. Новых веток не создавать. Release build, один affected test batch, final B native AFTER и owner/child smoke; полный suite здесь не повторять. При недоступном стенде — честный BLOCKED и доступные независимые проверки.

Handoff: `docs/audits/merge-validation-2026-10-07/candidate-agent-a-handoff.md`; ordinary push только `codex/agent-a-development`. Product integration ещё не опубликована. Б ждёт.
После успешной проверки кандидата координатор выполнит merge, затем выдаст обязательный **MERGE-VAL-02** с полным прогоном exact опубликованного integration SHA. Только после его SUCCESS и review — новые рабочие ветки/независимые задания. Local/untracked work сохранить; reset/clean/force запрещены.
