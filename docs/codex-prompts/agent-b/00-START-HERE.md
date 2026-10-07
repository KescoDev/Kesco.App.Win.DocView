# Agent B — START HERE

**ACTIVE: MERGE-VAL-03.** После merge проверку выполняет Б по прямому поручению пользователя. [Задание и команды](../../tasks/post-merge-guard-validation-2026-10-07.md).

Tested source строго e83cb9abffdc8103ef4ddd39bf558238281129d5, tree 34752a7af1c712e7219aae8be5b126b829325e8e, clean detached validation worktree. Рабочая/reporting ветка codex/agent-b-merge-fixes. Бывший 438ee53 — приоритетная версия Guard, но НЕ цель post-merge проверки. А ждёт; shared SQL/archive сценарии последовательно, Local/session guards сохраняются.

Fresh build, один full run и применимые native/SQL/UNC/IE regression gates; не менять исходники или ослаблять проверки ради PASS. Отчёт docs/audits/merge-validation-2026-10-07/agent-b-merged-guard-validation.md + .json. Обычный push HEAD:refs/heads/codex/agent-b-merge-fixes. Не push integration/main/старые refs, не reset/clean/force.

После SUCCESS и review — новая ветка и единый пакет B13–B14. До проверки его не начинать.
