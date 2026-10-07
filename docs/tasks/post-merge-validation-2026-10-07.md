# MERGE-VAL-02 — проверка опубликованного объединения

**А: выполнить сейчас. Б: WAITING_FOR_POST_MERGE_VALIDATION. Новые рабочие ветки/большие этапы запрещены до SUCCESS и coordinator review.**

Merge уже опубликован в `codex/docview-rewrite`: **`00a1dec5a33d4965c636c0ff0abdc625ad71341b`**, tree `71faf53856ca97d00ede6f1b06d2196e5828a011`.
Это exact source SHA данного задания. Более поздние coordinator-only документы не меняют проверяемые binaries. Не подменять его текущей A-веткой или прежним candidate c206046d.
[Принятый предварительный review](../audits/merge-validation-2026-10-07/candidate-coordinator-review.md) не заменяет этот отдельный прогон после публикации merge.

## Получение без потери локальной работы
Сначала прочитать текущие state/ownership, AGENTS, testing.md/testing-strategy.md, stand-data.md, test-stand-data.md, tools/README и canonical commands в workspace-decisions.md. Последнее назначение здесь имеет приоритет над историческим START-HERE внутри merge.

```powershell
git status --short
git fetch origin codex/docview-rewrite
git fetch origin codex/agent-a-development
$mergeSha = '00a1dec5a33d4965c636c0ff0abdc625ad71341b'
git cat-file -e ($mergeSha + '^{commit}')
$validationPath = Join-Path (Split-Path (Get-Location).Path -Parent) ('docview-mval02-' + [guid]::NewGuid().ToString('N').Substring(0,8))
git worktree add --detach $validationPath $mergeSha
Set-Location $validationPath
git rev-parse HEAD
git rev-parse 'HEAD^{tree}'
git status --short
```

Новая рабочая ветка не создаётся: это detached worktree проверки. Не переключать/сбрасывать основную пользовательскую копию и не трогать untracked DocumentEditingHostService.cs, browser checkpoints и старые refs. Нет reset/clean/force/rebase/stash apply.
Source/tests/projects/frozen B30/helper неизменны. Нет права push в integration/B/main или менять tags/submodules.

## 1. Exact Release build и полный текущий набор тестов
Один fresh build в авторизованной Windows/.NET10 среде под finite owned-process supervisor:
```powershell
dotnet build 'Архив документов.sln' -c Release -m:1 -v:q --disable-build-servers /p:UseSharedCompilation=false
```
Сохранить actual source/tree, SDK/OS, exit/errors/warnings, бинарные SHA256, фактические exits. Если launcher требует Debug UIAutomation, собрать его из того же SHA либо явно подтвердить byte-identical свежую Release-копию в ignored Debug path; старые binaries не использовать.

**Обязателен один полный unfiltered run с действующими SQL/save stand opt-ins**, а не portable-only wrapper с отключённой БД:
```powershell
$fullEvidence = Join-Path $env:TEMP ('docview-mval02-full-' + [guid]::NewGuid().ToString('N'))
& tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory $fullEvidence -RunName mval02-full -DeadlineSeconds 1860
```
Этот runner сам не владеет Global lease: вызывать ТОЛЬКО внутри корректного внешнего lease/finite owned-process harness по следующему разделу. До запуска проверить безопасный синтетический stand и documented prerequisites; команда выше не разрешает setup/reseed/schema/production. Runner включает DOCVIEW_TEST_SQL и DOCVIEW_TEST_SAVE_STAND только для своего child. Полный run не имеет -Filter; включает текущие Domain/Application/SQL/native save/DocumentOutput/performance tests и настоящий default timeout. Не исключать неудобные семейства, не заменять реальные контракты fake.

Перед запуском сверить discovery текущей сборки; после — definitions/cases/TRX IDs, PASS/FAIL/skipped, data-driven expansion и признаки реально выполненных opt-in путей. Skips считать по UnitTestResult, не только Counters.notExecuted. Исторические количества1965/2068/2170/165 не ожидаемый total. Любой пропуск обязательного теста/отсутствие stand prerequisite — BLOCKED, не SUCCESS. Portable-only независимый прогон допустим как частичный результат при отказе стенда, но не закрывает задание.
Не повторять уже успешный полный прогон ради документов; при сбое сохранить first failure и назначение причины, без retry до случайного PASS.

## 2. Общий стенд, процессы, сохранность
Все SQL/GUI строго последовательно под `Global\\DocView.AgentAB.StandLease`. Использовать существующий StandLeaseGuard и его fail-closed inventory после КАЖДОГО normal/new/abandoned acquire. До release-success доказать actual exits собственного launcher/testhost/application/worker дерева; возврат mutex сам по себе недостаточен.
Скрипты, которые уже владеют lease, запускать отдельно последовательно, без внешнего held lease, блокирующего собственный child. Legacy combined tests/GUI и image-workflow без lease оборачивать через существующий guard/finite supervisor; guard/ACL/assertions не менять. Разрешён минимальный validation-only harness ниже.
BUSY/UNREADABLE — честный BLOCKED, неизменный отказ не повторять и не обходить. Не завершать чужие процессы, не менять global DPI/ACL/OS.
Только существующий DOCVIEW synthetic fixture; фиксировать pre/post собственные rows/files/registrations и cleanup. Schema/column checks полностью OFF; не запускать importer/DDL/reset/reseed. Не менять server-visible read/write patterns, SQL2008R2 contracts, save engine/физическое удаление архива. Существующие guarded test fixture writes не разрешают production operations.

## 3. Обязательные применимые GUI/regression gates на новых merge binaries
Это post-merge validation изменённых integrated workflows. Не повторять историческую BEFORE/31-state visual matrix. Выполнить последовательно по одному разу:

| Риск объединения | Существующий инструмент / scope |
| --- | --- |
| Поиск → выбор → просмотр/возврат → close | `tools/validation/search-workflow/Test-SearchWorkflow.ps1` |
| Membership/DocumentWork/owner close с final B FolderName | `tools/validation/search-workflow/Test-SearchOwnerCorrections.ps1` |
| Workspace, navigation, messages/audit, child page consistency | `tools/validation/workspace-composition/Test-WorkspaceComposition.ps1`, Cases Demo,Sql,SqlChild,DemoChildConsistency |
| A-DEV-04 edit/save/replacement/recovery и реальные local/UNC fixture файлы | `tools/validation/image-workflow/Test-DocViewImageWorkflow.ps1`: Full local, Full approved UNC, LostSave local, LostDelete local; только его существующие guarded synthetic routes |
| Final B native layout/tooltip/input в объединённой программе | `tools/validation/ui-parity/Test-CompletedDialogs-Adaptation.ps1 -Mode after -SourceRepository <exact worktree> -BinaryDirectory <fresh Release> -ArtifactDirectory <fresh TEMP>` |
| Release shell/archive/SQL notifications/native viewer/conflict/recovery | `tools/validation/combined/Invoke-CombinedGui.ps1` с `-Only @('ui-self-test','shell','archive-sql','archive-sql-notifications','NativeContent','EditorConflict','SaveRecovery')`, через внешний guard |

Для каждого actual command, source/tool/binary hashes, finite overall/step deadlines, expected/observed states, normal exit и proof of own-process absence. Сначала читать script: не терять существующие prerequisite/assertions при адаптации paths. Осмотреть реальные rendering checkpoints. B AFTER включает hover/full text/scroll; если необходим supplement last-line, перенести read-only проверку из pinned `4b7b606` в собственный validation harness, явно заменить только exact target SHA на текущий merge и зафиксировать diff/hash. Старый script hardcodes candidate и не запускается на merge без такого явного обновления; не объявлять прежний результат новым.
Эти scoped GUI проверки дополняют полный automated suite. Инвентаризировать прочие существующие сценарии и назвать applicability: неизменённые исторические матрицы не запускать автоматически без конкретного remaining risk. Отсутствующий обязательный gate таблицы означает BLOCKED. Новую функциональность, повторный весь legacy UI audit и исторический backlog здесь не реализовывать.

F06, real catalog-worker cold-read, production/legacy/high-DPI/native transport/B14/browser остаются отдельными незакрытыми gates. Synthetic focus успех не закрывает F06. Это не разрешение новой активации/замены browser, внешних отправок, нового save/delete workflow или acceptance production parity.

## 4. Доставка результата и defects
Только существующая `codex/agent-a-development`, обычный push через отдельный clean reporting worktree:
- `docs/audits/merge-validation-2026-10-07/agent-a-handoff.md`;
- `docs/audits/merge-validation-2026-10-07/agent-a-receipt.json`;
- при необходимости небольшие текстовые environment/test/gui/findings summaries в этом каталоге;
- минимальный validation-only `tools/validation/post-merge/**` для безопасной orchestration существующих проверок/last-line supplement. Не менять существующие shared guards, supervisors, tests, product files/принятые assertions. Запускать supplement вне frozen tracked source (ignored snapshot), указать tool SHA, hash и способ загрузки exact merge binaries.

Отчёт: Task MERGE-VAL-02, SourceSha/TestedSha **00a1dec5a33d4965c636c0ff0abdc625ad71341b**, tree, чистота checkout до/после, build/full discovery/results/skips, SQL/native path proof, GUI matrix, first failures, finite exits/lease/fixture cleanup, безопасные hashes/pinned evidence, ограничения, SUCCESS/FAILED/BLOCKED. Raw TRX/PNG/ZIP/PDF/HTML/base64 остаются вне Git; при доступной внешней доставке дать точные ссылки. Никаких credentials/raw SQL/private content.
Product defect — report/repro/exact files/minimal proposed correction; координатор отдельно назначает correction и переносит в integration. Не исправлять произвольно frozen source и не тестировать другой SHA под прежним receipt. Изменения требуют нового exact integration target и только соразмерной повторной проверки.
После публикации проверить remote и ждать review. Новые ветки/задачи выдаст координатор ТОЛЬКО после принятого post-merge SUCCESS.
