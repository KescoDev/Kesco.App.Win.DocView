# Agent A — START HERE

ACTIVE: **[A-IMG-PERF-01 — Document Image Editor Performance Boost Audit](../../tasks/agent-a-document-image-editor-performance-boost-audit.md)** в существующей `codex/agent-a-b15-b18`.

[A-B15-B18-R1 принят](../../audits/agent-a-b15-b18-review-fixes-acceptance-2026-10-07.md) для трёх исправлений. Б интегрирует точный продуктовый результат `2c02b540d599e7bebb695ae05d3bc891da826570`; следующие audit commits не меняют этот handoff.

Сейчас: аудит pipeline редактора, воспроизводимые замеры TIFF/PDF/UI/памяти и план ускорения. Product/editor/worker/shared code read-only; новые audit docs и отдельные measurement tools по точному whitelist. Full-page cache OFF; никаких автоматических оптимизаций, новых зависимостей или полного suite. Б сохраняет B13/B14/shared ownership.

Результат: `docs/audits/document-image-editor-performance/report.md`, `baseline.csv`, `receipt.json`; инструмент воспроизведения при необходимости. Обычный push только `HEAD:refs/heads/codex/agent-a-b15-b18`. Сохранить local/untracked и пользовательский DocumentEditingHostService.cs.
