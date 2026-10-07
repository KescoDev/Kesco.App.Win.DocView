# MERGE-VAL-03 — только затронутые последним merge изменения

Уточнение пользователя 07.10.2026: Б проверяет только изменения последнего merge; полный прогон отменён. По поручению 20:01 МСК это первое из двух заданий Б в новой ветке codex/agent-b-b13-b14. Второе — [B-B13-B14-01](agent-b-b13-b14.md). А уже может выполнять B15–B18, независимую от общего стенда работу.

## Версия и охват
Исходный TestedSha e83cb9abffdc8103ef4ddd39bf558238281129d5, tree 34752a7af1c712e7219aae8be5b126b829325e8e. Diff от предыдущей integration b1224940733146cb166a91cbbe311966d37605de включает обе ветки и разрешение конфликтов, а не только coordinator edits.
Проверять исходный merge в clean detached worktree. Сохранить фактически уже выполненные успешные результаты exact SHA/binaries/tools — не запускать заново ради нового задания. Последующие исправления проверять под их новым честным TestedSha, не выдавать за неизменный merge.
Core Guard priority438ee5392d9394294ae77020039fe8a1b55f81d8, manifest guard-priority-merge-manifest-2026-10-07.json. No Global lease regression, foreign-session exclusion до metadata; current/unknown unreadable остаётся отказом.

## Выполнить
1. Сверить SHA/tree/guard manifest, определить изменённые contracts и минимальный набор checks. В отчёте связь «изменённый файл/поведение → проверка».
2. Собрать затронутые WPF/browser/LegacyHost/test/validation projects с dependencies. Whole solution build допустим для проверки wiring, но не влечёт full suite. Schema/column checks OFF.
3. Целевые cases Test-GuardSessionScope, Test-CompletedDialogStandGuard, Test-StandLeaseGuard и Test-OwnedProcessScope для session classification/acquire/preflight/owned exits. Проверить IE Guard pin LF/CRLF и NativeTextReachability с B classifier.
4. Изменённое закрытие DocumentWindow: прежний hang после page switching, normal/owner-close и error/cleanup observation. Использовать минимальные подходящие existing lifecycle tests и supervised DemoChildConsistency/Shutdown cases.
5. Изменённая UI Automation/process/UNC обвязка: короткие репрезентативные checks admission/release/actual own exit, без полного imaging/save/delete набора. Local/UNC только если проверяется изменённый путь.
6. Отфильтрованные LegacyBrowserConfigurationTests и связанные изменённые contracts; нужные Host/Runtime proof cases: default Chromium, missing Legacy без fallback, blocked Navigate, cleanup. Real IE navigation/resource-policy/IWA ограничения сохранить; не снимать gate ради PASS и не повторять нетронутое исследование ресурсов.

Не запускать unfiltered suite или -Case FullTests; все семь CombinedGui, полные ImageFullLocal/ImageFullUnc, LostSave/LostDelete и старая матрица форм не обязательны. Включать конкретный case только по связи с изменением. Незатронутое OUT_OF_SCOPE не FAILED/BLOCKED. Широкий уже запущенный прогон завершать/останавливать только штатно с cleanup своих процессов, новые несвязанные сценарии не добавлять.

## Исправления, стенд и отчёт
Минимальные fixes найденных merge regressions разрешены Б в DocumentWindow lifecycle и validation/Guard tooling; не менять посторонние функции. Сохранить принцип Guard priority438ee53, для необходимого исправления записать точный diff/причину/regression; IE resource gate не отключать.
Finite independent supervisors, фактический exit и release, никаких foreign kills/ACL bypass/ослаблений таймаутов/retry-until-green. Shared SQL/archive writes последовательно; Local session guard не изоляция данных. Нет DDL/reseed/importer/production writes, full-size cache OFF.
Опубликовать docs/audits/merge-validation-2026-10-07/agent-b-merged-guard-validation.md и .json: task, actual TestedSha/tree/tools/binaries, выбранные проверки и результаты, OUT_OF_SCOPE, первый failure, actual exits/cleanup, limitations. Старые receipts не переписывать, private evidence не выдавать за осмотренное координатором. Raw TRX/PNG вне Git.
SUCCESS относится только к согласованному merge scope. FAILED/BLOCKED затронутого обязательного пути не закрывать; продолжать независимые части второго задания. После успешной узкой проверки продолжить B13–B14 без ожидания новой команды. [Локальное объединение и push](parallel-b13-b18-2026-10-07.md).
