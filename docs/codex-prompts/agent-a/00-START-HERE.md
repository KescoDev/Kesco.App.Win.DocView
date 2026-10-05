# Agent A — START HERE

Рабочая ветка: `audit/codex-agent-a-remediation`.

## Текущее задание: A-R01, только исправления regression

Прочитай и выполни:
[agent-a-regression-fixture-corrections](../../tasks/agent-a-regression-fixture-corrections.md).

Основание:
[review опубликованного remediation HEAD 24ade111](../../audits/agent-a-remediation-review-2026-10-06.md).

Основные server-contract исправления подтверждаются source review, но десять
SQL cases исключены из последнего зелёного regression. Сначала исправить fixtures
и выполнить полный unfiltered run; затем handoff и повторная проверка координатора.
Новое функциональное развитие не начинать.

Ожидаемый отчёт:
`docs/audits/agent-a-regression-fixture-handoff.md`.
Assignment SHA указан в coordinator-owned
[coordination-state.json](../../tasks/coordination-state.json); дополнительно
определяется через git log по task path.

Перед работой перечитай AGENTS и git status. Публикация:
[branch workflow](../../tasks/agent-branch-workflow.md), обычный push только своей
ветки; updates этой же origin branch допускают fast-forward/обычный merge.
Не reset/rebase/force и не импортировать Б.

## История

Первое задание [agent-a-remediation](../agent-a-remediation.md), prompts 01–04,
имеет [handoff](../../audits/agent-a-remediation-handoff.md) и теперь проверено.
Его известные native/production/SQL2008R2 gates не сняты. Не повторяй весь
первоначальный аудит вместо текущих исправлений.

## Границы Б

Б выполняет B14.03. Запрещено создавать/менять/форматировать семь roots:

- `src/DocView.Domain/DocumentOutput/`
- `src/DocView.Application/DocumentOutput/`
- `src/DocView.Infrastructure/DocumentOutput/`
- `tests/DocView.Tests/DocumentOutput/`
- `docs/features/document-output-planning/`
- `docs/features/document-output-disk/`
- `docs/features/document-output-filesystem/`

Whitelist текущей correction task уже прежней общей области B00–B13.
Не начинать B14+ и не интегрировать filesystem publisher Б.
