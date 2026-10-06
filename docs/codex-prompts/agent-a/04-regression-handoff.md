# Agent A / Step 04 — regression, truthfulness и handoff

Цель: проверить весь результат Agent A и подготовить merge-ready handoff.

## Проверки

1. Focused `dotnet format` только затронутых файлов и verify.
2. Release build всей solution.
3. Relevant focused tests всех remediation/B13 групп.
4. Full `DocView.Tests` regression, если текущий стенд позволяет.
5. `tools/Test-DocViewMigrationPlan.ps1`.
6. SQL stand — только предусмотренные guarded scenarios.
7. GUI — только уже относящиеся к изменённым supported capabilities.

Зафиксируй реальные PASS/FAIL/SKIP/BLOCKED. Не превращай отсутствие среды в PASS.

## Truthfulness audit

Проверь:

- root `README.md`: MVVM, а не MVC;
- schema/column checks не заявлены частью build;
- feature-status соответствует коду;
- `StandVerified` не маскирует production parity;
- SQL2022 compat=100 не называется SQL2008R2 runtime;
- `ParityEvidence` содержит только фактическое legacy runtime comparison;
- не осталось старого текста, который противоречит текущему AGENTS.

## Handoff

Создай `docs/audits/agent-a-remediation-handoff.md`:

- base/head SHA;
- commits;
- 21 NeedsContractEvidence disposition;
- 17 historical change recheck result;
- native-boundary blockers;
- B13 implemented/tested/blocked matrix;
- commands + results;
- known failures;
- changed files;
- next integration step;
- подтверждение 0 изменений в Agent B roots.

После handoff остановись. Не начинай B14/B15.
