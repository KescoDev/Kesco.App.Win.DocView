# Agent A — START HERE

Рабочая ветка: audit/codex-agent-a-remediation.

## Текущее задание: B13-RD — recovery / explicit completion desktop

Выполни [agent-a-b13-recovery-desktop](../../tasks/agent-a-b13-recovery-desktop.md).
A-R01 принят по [повторному review](../../audits/agent-a-regression-fixture-review-2026-10-06.md)
completion 541242b658f11c0572b05d6b1ed0009d84226a27; source checks и reported
Windows/SQL runtime results в review разделены.

Существующие recovery/stand completion coordinator и portable VM надо подключить
к concrete owned WPF окнам и explicit stand root, сохраняя exact saved operation,
read-only recovery, fresh explicit approval и one content publication.
Ориентир 6–8 часов; native completion/SQL workflow не расширяется.

Expected handoff: docs/audits/agent-a-b13-recovery-desktop-handoff.md.
Assignment SHA/статус: [coordination-state](../../tasks/coordination-state.json).
Не повторять A-R01 или выдавать старый remediation handoff за новое completion.

Перед работой AGENTS, git status и [branch workflow](../../tasks/agent-branch-workflow.md).
Обычный push только своей ветки; updates своей origin branch fast-forward/merge.
Coordinator-owned START-HERE/tasks/state не менять; после handoff ждать review.

## Границы Б

Б исправляет B14.03 B-R1/B-R2. Его filesystem slice ещё не принят для integration.
Семь roots read-only: src/DocView.Domain/DocumentOutput/,
src/DocView.Application/DocumentOutput/, src/DocView.Infrastructure/DocumentOutput/,
tests/DocView.Tests/DocumentOutput/, docs/features/document-output-planning/,
docs/features/document-output-disk/, docs/features/document-output-filesystem/.
Не импортировать Б, не wire publisher и не начинать B14+.
Whitelist текущего task уже общей области B00–B13.

B13.01/.02 InProgress; native master/file CAS/merge/delete/SQL2008R2/external
selectors/production parity gates сохраняются. 1756 reported PASS их не снимают.
