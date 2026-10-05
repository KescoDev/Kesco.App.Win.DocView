# Agent B — START HERE

Рабочая remote ветка: audit/codex-agent-b-b14-output.
Локальное имя ветки может отличаться; переименование не нужно.

## Текущий статус: B14.03 принят, integration gate закрыт

Coordinator source review принят completion
`25dc81831cf1a670d4563da38574d349ee3b102a` и закрыл B-R1/B-R2.
Прочитай
[repeat review](../../audits/agent-b-b14-03-correction-review-2026-10-06.md).

Текущее назначение:
[integration gate / coordination hold](../../tasks/agent-b-b14-integration-gate.md).
Это не активный implementation slice: до отдельной activation не менять код,
tests или docs и не создавать handoff. Reserved expected path:
`docs/features/document-output-filesystem/integration-gate-handoff.md`.

Причина: следующий production integration шаг зависит от A-owned finished-byte
reader/hold seam B12/B13, real release facts/audit contract, shared DIV и
composition whitelist. Один новый A/B HEAD или simulator API gate не открывает.

Перед любым действием читать актуальные AGENTS,
[branch workflow](../../tasks/agent-branch-workflow.md) и
[coordination-state](../../tasks/coordination-state.json).
Coordinator-owned START-HERE/tasks/state/reviews исполнитель не меняет.

## Границы

Семь B roots сохраняют ownership, но текущий task даёт пустой whitelist до
activation. Не начинать B15/B16, Email/Print, UI/startup, SQL, Imaging, B13,
shared DIV/registry или production deployment. Не добавлять duplicate store,
path reopen/ReadAllBytes, новый DB workflow, UNC/long-path/crash contract.

Agent A продолжает B13 desktop recovery/stand completion в своих roots.
Не импортировать его ветку и не синхронизировать код вручную.

Получать только updates своей origin branch обычным fast-forward/merge,
push только своей ветки, no force/history rewrite/main/tags/submodules.
Пока activation нет — правильное действие: без commit/push ждать нового task.
