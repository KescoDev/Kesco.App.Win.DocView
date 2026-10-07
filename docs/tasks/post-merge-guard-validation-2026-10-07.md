# MERGE-VAL-03 — Б проверяет объединение IE / исправлений / Guard

**ACTIVE: агент Б. Агент А WAITING_FOR_B_MERGE_VALIDATION.** Последнее поручение пользователя 07.10.2026 18:58 МСК заменяет все прежние назначения проверки агенту А. Это проверка после merge; B13–B14 и B15–B18 пока не начинать.

## Точная версия
Integration: codex/docview-rewrite. Проверить **e83cb9abffdc8103ef4ddd39bf558238281129d5**, tree **34752a7af1c712e7219aae8be5b126b829325e8e**. Последующие coordinator-only документы не меняют src/tests/tools/projects. Не подменять этот SHA бывшим B head 438ee53 или текущим docs-carrier HEAD.
Guard priority: 438ee5392d9394294ae77020039fe8a1b55f81d8. [Manifest](guard-priority-merge-manifest-2026-10-07.json), [review](../audits/merge-validation-2026-10-07/guard-priority-merge-review.md). Два core guards должны совпасть по blob с manifest. Не применять исторический CompletedDialogStandGuard-session.patch и не возвращать Global lease.

## Получение и права
Сначала прочитать это задание, актуальные START-HERE/ownership и правила testing/stand-data. Оно приоритетно над историческими поручениями внутри точного merge SHA.

```powershell
git status --short
git fetch origin codex/docview-rewrite codex/agent-b-merge-fixes
$mergeSha = 'e83cb9abffdc8103ef4ddd39bf558238281129d5'
$validationPath = Join-Path (Split-Path (Get-Location).Path -Parent) ('docview-mval03-' + [guid]::NewGuid().ToString('N').Substring(0,8))
git worktree add --detach $validationPath $mergeSha
Set-Location $validationPath
git rev-parse HEAD
git rev-parse 'HEAD^{tree}'
git status --short
```
Не сбрасывать рабочую копию, не удалять untracked, не force/rebase/reset/clean и не менять submodules/main/integration. Новой рабочей ветки пока нет: отдельный detached worktree для проверки. Отчёт публиковать в существующую codex/agent-b-merge-fixes через отдельную чистую reporting-копию; обычный push HEAD:refs/heads/codex/agent-b-merge-fixes. Старые удалённые refs не воссоздавать.

## Порядок проверки — один связный проход
1. Сверить exact source/tree/guard blobs и clean worktree. Собрать Release solution, Debug tools/DocView.UiAutomation (если native launcher требует Debug), три tools/validation/legacy-ie proof projects. Использовать имеющиеся finite supervisors/точные команды из README. Schema/column checks OFF. Записать SDK/OS, warnings/errors, binary hashes, фактическое завершение.
2. До GUI выполнить Test-GuardSessionScope.ps1, Test-CompletedDialogStandGuard.ps1, Test-StandLeaseGuard.ps1, Test-OwnedProcessScope.ps1. Подтвердить известную foreign session до чтения metadata; current/unknown unreadable runner отказ; normal/new/abandoned preflight; PID reuse; whole-tree exit; nonzero/forced cleanup не PASS. Проверить обновлённый IE pin на неизменённом B guard, включая нормальную Git EOL-конверсию. NativeTextReachability должен проходить через B classifier без устаревшего требования двойного snapshot.
3. **Один полный unfiltered automated run** с существующими SQL/save stand opt-ins на новых binaries через Invoke-PostMergeStandCase.ps1 -Case FullTests -ExpectedSourceSha $mergeSha. Перед запуском проверить текущего SID/fixture-контракт: исторические тесты employee1 не объявлять admin-compatible. Использовать уже разрешённую соответствующую тестовую identity; не менять tests/права/seed, чтобы получить зелёный результат. Если prerequisite недоступен — точный BLOCKED. Сохранить discovery/TRX definitions/cases/PASS/FAIL/skipped и реальные opt-in paths; старые 2220 PASS не результат нового merge.
4. Проверить пять Test-DocumentShutdown.ps1 cases, connected Demo/SqlChild/DemoChildConsistency и поиск/owner-close на exact binaries; обычное закрытие и injected failure должны завершать собственные окна/процессы с наблюдаемым результатом. Использовать существующий ChildConsistencySnapshot, не возвращать PNG в Git.
5. Через текущую B обвязку: ImageFullLocal, ImageFullUnc и применимые LostSave/LostDelete; CombinedGui семь сценариев ui-self-test, shell, archive-sql, archive-sql-notifications, NativeContent, EditorConflict, SaveRecovery. NativeTextReachability и затронутый after layout/text/tooltip scope; не повторять всю историческую 31-form before/after матрицу. Таблица applicability обязательна: required пропуск => BLOCKED.
6. IE/Chromium: portable LegacyBrowserConfigurationTests входят в full run; native Host proof и Runtime proof из tools/validation/legacy-ie — свежая сборка, новый Guard, native normal exits и отсутствие своих survivors. Проверить Chromium default/selectors, missing Legacy no fallback, blocked Legacy Navigate. **Ожидаемый resource-policy failure отдельного отрицательного POC и real-form/IWA BLOCKED сохранить как известные ограничения**. Не требовать успешной реальной IE-навигации и не отключать resource gate ради SUCCESS. Успех integration regression не означает завершение A-IE-01 или production compatibility. Staging endpoint не выдумывать.

Пример полного запуска (после prerequisites/build/guard regression, из exact worktree):
```powershell
$fullEvidence = Join-Path $env:TEMP ('docview-mval03-full-' + [guid]::NewGuid().ToString('N'))
& tools/validation/post-merge/Invoke-PostMergeStandCase.ps1 -Repository $validationPath -ArtifactDirectory $fullEvidence -Case FullTests -ExpectedSourceSha $mergeSha
```
Для остальных wrappers сначала прочитать реальные параметры; везде где предусмотрен ExpectedSourceSha передавать этот SHA. Не создавать outer-held mutex вокруг entry, уже владеющего lease.

## Stand / сохранность
Б единственный исполнитель этого пакета; А стенд не занимает. Все mutating shared SQL/archive сценарии последовательно. Local mutex и session filter не изолируют shared data. Не чинить это возвратом Global guard: версия 438ee53 приоритетна по прямому указанию пользователя.
Fail-closed admission после каждого acquire, независимый bounded supervisor, retained handles/job whole-tree exit, конечный drain, никаких foreign kills/ACL bypass/timeout relaxation/retry-until-green. Сохранить первый отказ и cleanup proof. Имеющийся admin/operator fixture сохранять; initializer/reseed/importer/DDL/новые rights не запускать. Full-size cache OFF, server-visible DB patterns без изменений. Existing fixture writes только в утверждённых сценариях, не production.

## Результат и ошибки
Опубликовать docs/audits/merge-validation-2026-10-07/agent-b-merged-guard-validation.md и agent-b-merged-guard-validation.json: Task MERGE-VAL-03; TestedSha e83cb9abffdc8103ef4ddd39bf558238281129d5; tree; checkout/tool/binary hashes; каждый gate/команда/результат; skips; first failures; actual exits/release; pre/post fixture integrity; limitations; SUCCESS/FAILED/BLOCKED.
Raw TRX/PNG/logs/bundles вне Git; только безопасные текстовые summaries/hashes/ссылки. Не редактировать старые receipts задним числом. Не выдавать private evidence за независимо просмотренные координатором.
При дефекте — точный repro/source/сценарий и минимальная correction. Frozen merge не менять и не тестировать другой код под этим SHA. При необходимости validation-only исправления оформить отдельным коммитом своей ветки с точным diff, новый TestedSha и запросить coordinator integration; product/Guard изменения требуют адресного correction-поручения. Не повторять уже успешный full suite ради документов или узкого tool fix без затронутого контракта.
После отчёта ждать review. Только после принятой проверки координатор создаёт новые ветки от общей проверенной базы и выдаёт одним пакетом Б B13–B14, А B15–B18, с предварительно закреплёнными контрактами B13/B14 и владением файлами.
