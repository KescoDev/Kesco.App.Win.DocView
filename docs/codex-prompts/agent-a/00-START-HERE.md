# Agent A — START HERE

Рабочая ветка: `audit/codex-agent-a-remediation`  
Base DocView HEAD: `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`.

Полный контракт задания: `../agent-a-remediation.md`.
[Актуальная публикация checkpoints и handoff](../../tasks/agent-branch-workflow.md):
обычный push только в `audit/codex-agent-a-remediation` теперь разрешён исполнителю.

Выполняй следующие prompts **строго последовательно**, каждый отдельным рабочим циклом и локальным commit checkpoint:

1. `01-contract-audit.md`
2. `02-contract-remediation.md`
3. `03-b13-completion.md`
4. `04-regression-handoff.md`

Не начинай следующий prompt, пока exit criteria предыдущего не выполнены или явно не зафиксирован BLOCKED с condition-to-close.

Параллельно работает Agent B, теперь по B14.03 с отдельным filesystem adapter
и tests. Даже если новые roots отсутствуют в checkout А, запрещено менять:

- `src/DocView.Domain/DocumentOutput/`
- `src/DocView.Application/DocumentOutput/`
- `src/DocView.Infrastructure/DocumentOutput/`
- `tests/DocView.Tests/DocumentOutput/`
- `docs/features/document-output-planning/`
- `docs/features/document-output-disk/`
- `docs/features/document-output-filesystem/`

До начала каждого шага перечитывай актуальный `AGENTS.md` и проверяй `git status --short`.
