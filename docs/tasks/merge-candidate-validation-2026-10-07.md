# MERGE-PRE-02 — короткая проверка подготовленного объединения

А: выполнить сейчас. Б: WAITING_FOR_MERGE, без новых изменений/GUI.
Это обязательная проверка кандидата по пункту5 [порядка merge](merge-and-branch-rotation-2026-10-07.md), не новый большой этап. A06-R1/R2 закрыты по [review](../audits/pre-merge-review-2026-10-07.md). Не возвращаться к прежнему correction assignment.

## Точная база и получение

Candidate **`c206046d17ea06974bea32bbd89d40ec3561682d`**, tree **`f43729c7e52ccd418e2762b8ecaa0583a542e936`**.
Родители: integration b24003c74b19483adadc3cced2d36a66fd5c527b, А a0dc45fb5bd3745b615ab24d25960925e564a810, Б5e1e54a6effbdc1d1550bd01af5d3d2465b9f096. [Manifest](merge-candidate-manifest-2026-10-07.json) задаёт точные resolutions и exclusions.
Это commit-object кандидата, **ещё не опубликованный product HEAD codex/docview-rewrite**. Он удерживается дополнительным parent текущего docs-only задания в существующей ветке А. Новых рабочих веток не создано.

Сначала сохранить все local/untracked work; DocumentEditingHostService.cs/experiments/browser checkpoints не включать в проверку. Не reset/clean/stash apply и не удалять старую рабочую копию. Из существующего репозитория:

```powershell
git status --short
git fetch origin codex/agent-a-development
git fetch origin c206046d17ea06974bea32bbd89d40ec3561682d
$candidateSha = 'c206046d17ea06974bea32bbd89d40ec3561682d'
$validationPath = Join-Path (Split-Path (Get-Location).Path -Parent) ('docview-mpre02-' + [guid]::NewGuid().ToString('N').Substring(0,8))
git worktree add --detach $validationPath $candidateSha
Set-Location $validationPath
git rev-parse HEAD
git rev-parse 'HEAD^{tree}'
git status --short
```

Проверять только этот clean candidate, не старые A binaries. Source/test/tool SHA и hashes build outputs фиксировать. Нет права push в integration/B, создавать новую рабочую ветку, менять submodules/tags/историю. Использовать существующую авторизованную Windows/.NET10 среду; не менять ACL/DPI/OS для допуска.

## Проверка до публикации merge

1. Прочитать AGENTS, docs/agent-reference/testing.md и канонические команды workspace-decisions.md; review/manifest из текущего назначения имеют приоритет над историческим START-HERE внутри candidate. Неполный self-referential candidate SHA в его state не команда тестировать другую базу: использовать точный SHA выше.
2. Один Release build всего solution из candidate, с restore при необходимости: `dotnet build '.\Архив документов.sln' -c Release -v:q`. Выполнять под finite owned-process supervisor по действующему контракту; сохранить команду, native exit, errors/warnings и actual exit. Schema/column checks OFF; references на SchemaGuard не разрешают его запуск. Не форматировать весь проект и не менять code ради проверки.
3. Один affected test run в Release из новых binaries через `tools/validation/search-workflow/Invoke-SearchWorkflowTests.ps1` (`-Filter`, private fresh TEMP, finite deadline): **OwnedWindowLifetimeTests, SearchWorkflowShutdownTests, DocumentWorkTests, SharedFolderCoordinationTests, SourceLookupLifetimeTests** плюс **девять семейств из `docs/ui-parity/dialog-adaptation/portable-tests.json`**. Построить один OR filter из точных FullNames/семейств, устранить дубли; сравнить discovered/executed/skipped с требуемым набором. Нетests/skip обязательного case — не PASS. Это риск объединения A lifecycle и B Visuals/FolderName/SourceSearch, не повторение old full-suite. Считать skips по UnitTestResult, не только Counters.notExecuted. Полный unfiltered прогон здесь не запускать: он обязателен после опубликованного merge.
4. Один финальный native **AFTER** изменённых B-UI-05 состояний в уже существующем `tools/validation/ui-parity/Test-CompletedDialogs-Adaptation.ps1 -Mode after -SourceRepository <candidate worktree> -BinaryDirectory <candidate Release directory> -ArtifactDirectory <fresh TEMP>`. Read source/guard beforehand; скрипт HOST_SYNTHETIC, не SQL и не production. Проверить фактические native controls, длинные captions, tooltip width/wrapping/доступ к полному тексту и scroll-to-last-line; не объявлять detached raster доказательством hover/input. Не повторять historical BEFORE и старую31-state матрицу. Если имеющийся after script не покрывает hover/последнюю строку, добавить только конечный read-only scoped шаг в собственный validation tool, отдельно от frozen candidate, зафиксировав tool SHA/diff. Нельзя ослаблять утверждения/условия допуска.
5. Один `tools/validation/search-workflow/Test-SearchOwnerCorrections.ps1 -ArtifactDirectory <fresh TEMP>` на тех же candidate binaries: Membership close → DocumentWork user close → повторное открытие → owner close с FolderName. Это совместимость A lifecycle с final B FolderName/общими ресурсами. По уже успешному A сценарию при других binaries не заявлять результат этого кандидата.
6. GUI строго последовательно по `Global\DocView.AgentAB.StandLease`, fresh fail-closed inventory после каждого acquire, независимый finite supervisor, actual own child/application exits до success/release. Б ждёт. При BUSY/UNREADABLE сохранить refusal и **BLOCKED**, не повторять неизменный отказ/матрицы, не завершать чужой процесс и не менять ACL/guard. Продолжить независимую сборку/portable tests, если они допустимы. Закрытие mutex само по себе не успех.

## Публикация результата

В существующей `codex/agent-a-development` опубликовать только:
- `docs/audits/merge-validation-2026-10-07/candidate-agent-a-handoff.md`;
- `docs/audits/merge-validation-2026-10-07/candidate-agent-a-receipt.json`;
- при необходимости отдельный минимальный validation-only tool под `tools/validation/merge-candidate/` с объяснением, не product changes.

В detached candidate не делать product commits. Для доставки документов использовать отдельный clean worktree существующей A-ветки либо обычный forward-safe commit в своей чистой ветке; local/untracked пользователя сохранять. Не переносить целиком старое A дерево поверх кандидата. При дефекте — причина, воспроизведение, точный путь и минимальный proposed correction; координатор назначит/перенесёт correction и даст новый candidate SHA.

Отчёт: source SHA/tree, tool SHA/diff, clean status, Windows/.NET/interactive session без персональных данных, точные команды, binary hashes, PASS/FAIL/skips и причины, finite deadlines, actual exits, stand receipts, first failure сохранён. GUI PNG оставить приватно/во внешнем доступном evidence с pin; **не включать PNG/embedded images/архивы в merged дерево**. Raw exceptions/SQL/credentials/персональные command lines не публиковать. Итог SUCCESS / FAILED / BLOCKED; unfinished native after — BLOCKED. Координатор не запускал Windows и не приписывает reported results собственным проверкам.

После handoff обычный push только А, проверить remote и ждать решения. Нового большого задания нет. F06/real catalog-worker/production/high-DPI/legacy-runtime backlog не закрывать этим scoped run и не расширять пакет на него.

## Следующий обязательный шаг

После принятого SUCCESS координатор обновляет codex/docview-rewrite проверенным merge с fresh-head lease. **Затем отдельная команда MERGE-VAL-02 на опубликованный integration SHA: полный текущий набор тестов и применимые обязательные gates.** Эта предварительная проверка не заменяет требование пользователя. Новые две рабочие ветки — только после post-merge SUCCESS и coordinator review. Б ждёт всё это время.
