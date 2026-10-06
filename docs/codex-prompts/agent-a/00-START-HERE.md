# Agent A — START HERE

Рабочая ветка: audit/codex-agent-a-remediation.

## Текущее задание: B14-IG2 — release admission provider primitives

B14-IG1 evidence принят на completion
`890fe34e2e4b423ef53bfb0cc3055a6d6c2a1db1` по
[review](../../audits/agent-a-b14-release-gate-evidence-review-2026-10-06.md).

Выполни
[agent-a-b14-release-admission-primitives](../../tasks/agent-a-b14-release-admission-primitives.md):
реализуй только A-owned exact send-rights read, reason projection и пятиколоночный
archive audit admission. Это B-independent provider slice без output wiring.

Expected handoff:
`docs/audits/agent-a-b14-release-admission-primitives-handoff.md`.
Assignment SHA/статус: [coordination-state](../../tasks/coordination-state.json).

Перед работой прочитать актуальные AGENTS, branch workflow, state, accepted review,
B14-IG1 assignment/validation/handoff и DIV-134–136. Сначала pre-code contract.
Coordinator-owned START-HERE/tasks/state/reviews read-only.

## Запреты текущего slice

Не менять или копировать Agent B contracts/roots; не создавать B-shaped facts,
artifact bridge, mark writer, source registry, destination publisher, workflow,
startup/UI activation или local-source owner. Не менять schema/server pattern,
DataAccess executors, existing DocumentRights/B13 owners, project/package/config,
DIV/progress/plan. На SQL stand только guarded read-only rights/reason probes;
`logSaveDisk` не писать и права не подготавливать.

Agent B остаётся на B14 integration hold. Отдельно активирован WEB-EVAL-01:
исследование browser footprint/privacy и изолированный prototype. За B закреплены
`docs/features/browser-engine-evaluation/` и `experiments/browser-engine-evaluation/`;
Agent A их не меняет. Production browser/общие project files не переданы B.
Это не активация B14 и не смена текущего задания A.
Обычный push только своей ветки, no force/main/tags/submodules/other-agent import.
После completion handoff ждать повторного coordinator review и не начинать mark,
bridge/activation или startup самостоятельно.
