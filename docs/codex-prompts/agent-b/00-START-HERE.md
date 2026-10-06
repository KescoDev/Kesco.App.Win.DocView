# Agent B — START HERE

Рабочая remote ветка: `audit/codex-agent-b-b14-output`.

## Активное задание: WEB-EVAL-01 — browser footprint / privacy evaluation

Выполнить [задание](../../tasks/agent-b-browser-engine-evaluation.md)
на 6–8 часов: source-backed требования, inventory, alternatives/privacy matrix,
изолированный WebView2 prototype, проверки и измерения.
[Основание координатора](../../audits/browser-engine-evaluation-assignment-2026-10-06.md).

Whitelist только:
- `docs/features/browser-engine-evaluation/`;
- `experiments/browser-engine-evaluation/`.

Expected handoff: `docs/features/browser-engine-evaluation/handoff.md`.
SHA/статус: [coordination-state](../../tasks/coordination-state.json).
Production engine switch не разрешён; полное отключение telemetry у WebView2
не подтверждено. Не выдавать уменьшение пакета за выполнение privacy requirement.

B14.03-C1 принят на `25dc81831cf1a670d4563da38574d349ee3b102a`.
[B14 integration gate](../../tasks/agent-b-b14-integration-gate.md) остаётся
закрытым для B14, но не блокирует этот независимый experimental task.
Семь B14 roots и все существующие src/tests/tools/projects — read-only.
Agent A продолжает B14-IG2 в своих roots; два новых roots зарезервированы за B.

Прочитать AGENTS, [branch workflow](../../tasks/agent-branch-workflow.md), state
и полное задание. Coordinator-owned tasks/state/START-HERE/reviews не менять.
Получать updates своей ветки; обычный commit/push только в неё.
No force/main/tags/submodules/other-agent import. После handoff ждать review,
самостоятельно не переключать production browser и не открывать B14 gate.
