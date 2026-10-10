# Агент Б — ACTIVE revision37

**B-UI-COMPLETE-R2**, только **codex/agent-b-legacy-ui-polish-2026-10-10**. MERGE-ONLY-09 отменён, integration push запрещён; Б больше не WAIT. Уже опубликованный merge не импортировать и не использовать базой.

1. Прочитать AGENTS.md revision37, [общий план](../../tasks/non-fax-completion-r2-plan-2026-10-10.md), [ownership37](../../tasks/non-fax-completion-r2-ownership-2026-10-10.json).
2. Сохранить local/untracked/protected/experiments; безопасно вернуться/остаться в своей указанной ветке, fetch ordinary updates, worktree при необходимости. No reset/clean/force/rebase/moving imports. Если начата прежняя merge validation — только собственный finite cancel/drain, diagnostics сохранить.
3. Выполнить [новое полное задание](../../tasks/agent-b-ui-completion-r2-2026-10-10.md) до конца доступного scope. Теперь сам исправляешь H03 web close, H02 своих диалогов и H01 print chooser; закончить style/localization/accessibility/evidence gaps.
4. Факсы не трогать; минимальный fix только для доказанного non-fax blocker делает А по общему плану.
5. Обычные commits/push своей ветки; R2 report.md/json, exact product SHA/tree/actual checks/остатки. Затем остановка для review; никаких merge/merge-only/new refs. Main/legacy/submodules/tags/protected host не менять. Процессы автоматически не запускались.
