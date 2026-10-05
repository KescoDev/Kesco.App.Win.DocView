# Agent B — START HERE

Рабочая remote ветка: `audit/codex-agent-b-b14-output`.
Локальная ветка может называться `audit/agent-b-b14-output`; переименование не нужно.
B14.01 и B14.02 завершены в изолированных границах на
`51a8f67ff50801bd152cf358c31a18e50c30c16e`.

## Актуальное задание

Продолжать по [B14.03 — filesystem publisher, hardening и тесты, около 8 часов](../../tasks/second-agent-b14-filesystem-hardening-8h.md).
Перед кодом прочитать [независимый review B14.02](../../audits/agent-b-b14-02-review-2026-10-05.md)
и актуальный AGENTS.

Координатор ChatGPT самостоятельно публикует/обновляет задания в GitHub.
По последнему разрешению пользователя Б самостоятельно делает обычный push своих
implementation/test checkpoints и финального handoff только в
`audit/codex-agent-b-b14-output`, без повторного подтверждения.
[Правила публикации](../../tasks/agent-branch-workflow.md); прежний запрет push отменён.
Новая область adapter/tests разрешена актуальным заданием, а не Git-полномочием.

## Область B14.03

- `src/DocView.Domain/DocumentOutput/`
- `src/DocView.Application/DocumentOutput/`
- `src/DocView.Infrastructure/DocumentOutput/`
- `tests/DocView.Tests/DocumentOutput/`
- `docs/features/document-output-planning/`
- `docs/features/document-output-disk/`
- `docs/features/document-output-filesystem/`

Детали и whitelist заданы в B14.03. Presentation, SQL, Imaging, B13, projects/tools
и общие реестры остаются вне области. А работает с B00–B13; его ветка не нужна.

Prompts 01–04 в этом каталоге и `../agent-b-b14-output.md` — исторический контракт
B14.01, не повторять законченный этап и не применять его старые узкие границы к
B14.03. Старые handoff читать как историю фактически выполненных проверок.
