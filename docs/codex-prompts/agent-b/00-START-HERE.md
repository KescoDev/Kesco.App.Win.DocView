# Agent B — START HERE

Рабочая remote ветка: audit/codex-agent-b-b14-output.
Локальное имя ветки может отличаться; переименование не нужно.

## Текущее задание: B14.03-C1 — только corrections

Прочитай [source review B14.03](../../audits/agent-b-b14-03-review-2026-10-06.md)
completion 95464ffb300c64f56ecb0b114344b0977d48da1c.
Выполни [lifetime/timeout corrections](../../tasks/agent-b-b14-03-lifetime-timeout-corrections.md):
B-R1 validation-before-workers; B-R2 internal job timeout provenance.
B14.03 ещё не принят. Новый этап/production wiring/B15/B16 не начинать.

Expected handoff: docs/features/document-output-filesystem/correction-handoff.md.
Original filesystem handoff сохранить как историю, не переиспользовать как
завершение corrections. Assignment SHA и статус — в
[coordination-state](../../tasks/coordination-state.json).

Перед работой AGENTS, git status, [branch workflow](../../tasks/agent-branch-workflow.md).
Обычный push только своей ветки, updates именно своей origin branch
fast-forward/обычный merge; no force/import чужого агента.
START-HERE/tasks/state coordinator-owned, исполнитель их не меняет.

## Границы

Whitelist correction task ограничен existing Infrastructure/DocumentOutput,
tests/DocumentOutput и filesystem correction docs. Семь прежних B roots
сохраняют ownership; whitelist этой задачи уже всей B14.03 области.

А продолжает B13 desktop recovery/stand completion в своих Core/Wpf/save roots.
Presentation, SQL, Imaging, DocumentSave, startup/projects/tools/shared DIV/реестры
вне области Б. Actual native artifact pin/audit/rights/fidelity, UI и B14 integration
не включать; reported local NTFS tests не production parity.

Historical tasks B14.01/02/03 читать как контекст. После correction handoff ждать
повторного review, затем новое задание координатора.
