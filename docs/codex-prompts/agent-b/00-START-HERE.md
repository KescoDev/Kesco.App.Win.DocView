# Agent B — START HERE

Рабочая ветка: `audit/codex-agent-b-b14-output`  
Base DocView HEAD: `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`.

Полный контракт задания: `../agent-b-b14-output.md`.

Выполняй prompts строго по порядку:

1. `01-legacy-analysis.md`
2. `02-domain-model.md`
3. `03-application-plan.md`
4. `04-validation-handoff.md`

Жёсткая область записи:

- `src/DocView.Domain/DocumentOutput/`
- `src/DocView.Application/DocumentOutput/`
- `docs/features/document-output-planning/`

Ни один другой файл менять нельзя. Если для следующего шага нужна правка вне этих roots — фиксируй blocker в handoff, не расширяй scope.

Agent A параллельно меняет B00–B13. Не rebase/cherry-pick его ветку.
