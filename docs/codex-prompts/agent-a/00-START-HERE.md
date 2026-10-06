# Agent A — START HERE

Рабочая ветка: audit/codex-agent-a-remediation.

## Текущее задание: B13-FBR — finished artifact borrow seam

Выполни [agent-a-b13-finished-artifact-borrow](../../tasks/agent-a-b13-finished-artifact-borrow.md).
B13-RD принят по [review](../../audits/agent-a-b13-recovery-desktop-review-2026-10-06.md)
на completion `f68a1e9186335a20929c787ff2264a4f0f7d1d53`. Source/diff/ownership checks
выполнены координатором; Windows/SQL/GUI runtime результаты остаются явно
executor-reported, не независимо перезапущенными координатором.

Новый узкий A-owned slice создаёт internal one-shot borrow уже готового sealed
B13 artifact: opened async read-only handle, exact length и owner hold/release.
Никаких B14 wiring, filesystem publisher, UI/startup, release facts, SQL/audit,
нового store или server-visible access pattern. Ориентир 6–8 часов.

Expected handoff:
`docs/audits/agent-a-b13-finished-artifact-borrow-handoff.md`.
Assignment SHA/статус: [coordination-state](../../tasks/coordination-state.json).

Перед работой прочитать AGENTS, [branch workflow](../../tasks/agent-branch-workflow.md),
актуальный state, accepted review и exact source dependencies задания. Обычный
push только своей ветки; updates своей origin branch fast-forward/merge.
Coordinator-owned START-HERE/tasks/state не менять. После handoff ждать review.

## Границы Agent B

Agent B B14.03-C1 принят, но остаётся на
`docs/tasks/agent-b-b14-integration-gate.md` без implementation whitelist.
Семь roots B строго read-only: `src/DocView.Domain/DocumentOutput/`,
`src/DocView.Application/DocumentOutput/`,
`src/DocView.Infrastructure/DocumentOutput/`,
`tests/DocView.Tests/DocumentOutput/`,
`docs/features/document-output-planning/`,
`docs/features/document-output-disk/`,
`docs/features/document-output-filesystem/`.

Текущий slice закрывает только первый technical prerequisite. Fresh release facts,
archive admission/audit, shared DIV и production composition остаются named gates.
Не импортировать ветку B, не активировать её и не начинать следующий этап после
собственного handoff.
