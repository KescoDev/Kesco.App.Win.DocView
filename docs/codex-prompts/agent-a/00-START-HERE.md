# Agent A — START HERE

Рабочая ветка: audit/codex-agent-a-remediation.

## Текущее задание: B14-IG1 — release gate evidence

Выполни [agent-a-b14-release-gate-evidence](../../tasks/agent-a-b14-release-gate-evidence.md).
B13-FBR принят по
[review](../../audits/agent-a-b13-finished-artifact-borrow-review-2026-10-06.md)
на completion `7b22e056a2eac3ec099cf8b8b89b225f1ddd04d0`.
Source/diff/ownership проверены координатором; Windows/native/full regression
результаты остаются executor-reported и координатором не перезапускались.

Новый docs-only slice устанавливает exact current release-facts read pattern,
archive LogDownload/audit/mark admission, shared DIV decisions и будущую
composition ownership. Production code, SQL, wiring и Agent B activation запрещены.

Expected handoff:
`docs/audits/agent-a-b14-release-gate-evidence-handoff.md`.
Assignment SHA/статус: [coordination-state](../../tasks/coordination-state.json).

Перед работой прочитать AGENTS, [branch workflow](../../tasks/agent-branch-workflow.md),
актуальный state, accepted review и все pinned sources текущего task. Обычный push
только своей ветки; updates своей origin branch fast-forward/merge.
Coordinator-owned START-HERE/tasks/state/reviews не менять. После handoff ждать review.

## Границы Agent B

Agent B B14.03-C1 принят, но остаётся на
`docs/tasks/agent-b-b14-integration-gate.md` с пустым implementation whitelist.
Его семь roots строго read-only: `src/DocView.Domain/DocumentOutput/`,
`src/DocView.Application/DocumentOutput/`,
`src/DocView.Infrastructure/DocumentOutput/`,
`tests/DocView.Tests/DocumentOutput/`,
`docs/features/document-output-planning/`,
`docs/features/document-output-disk/`,
`docs/features/document-output-filesystem/`.

Не создавать B handoff и не считать evidence activation. Предложенные будущие
tasks выполняются только после отдельного coordinator review/assignment.
