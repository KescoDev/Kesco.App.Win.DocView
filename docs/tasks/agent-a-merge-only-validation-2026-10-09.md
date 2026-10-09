# Статус: завершено, PASS_MERGE_ONLY принят координатором

0 найденных/оставшихся merge defects. [Приёмка](../audits/merge-only-2026-10-09/coordinator-acceptance.md). Право А на merge-only push в integration завершено; перейти к своему активному A-RUNTIME-SETTINGS-07 в новой ветке. Нижеследующий текст — завершённое задание, повторно его не выполнять.

# MERGE-ONLY-06 — А: только ошибки, внесённые merge

Последнее указание пользователя: **09.10.2026 19:49 МСК**. Это задание заменяет A-POST-MERGE-06. Рабочая ветка А сейчас **codex/docview-rewrite**. Б ждёт; старые agent branches не являются рабочими для новых исправлений.

## Единственная цель

Проверить объединённый product **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c**, и исправить **только дефекты, появившиеся из-за объединения веток**. Позднейшие coordinator commits могут менять документы; проверяемый source/tree указывать точно.

Исходники: А d5cf8710482b5416dfc022d40d8faaf78312af61; Б 5d115962ac465dcf778cb209b0969ec5a839ffdd; прежняя integration 4bfef4d3d5a0f8f8bb136e915141a2c0652a7784. Истории сохранены в parents merge. [Source review](../audits/merge-2026-10-09-evening/coordinator-review.md) не является runtime PASS.

**M09E-01–07 и 10 PARTIAL BGA сами по себе не являются ошибками merge.** Не подключать здесь DS roles/logging/splash, не завершать forms/settings/native mutation и не улучшать UI/производительность. Это прежние незавершённые функции; они уйдут в две новые ветки после проверки. Если конкретное пересечение действительно сломало существовавший в одном из родителей сценарий, доказать причинную связь и исправить только её.

## Порядок

1. Проверить Git status и получить свежий origin/codex/docview-rewrite. Сохранить чужие/local/untracked файлы. При конфликтах с пользовательскими данными — отдельный worktree, без reset/clean. Protected DocumentEditingHostService.cs read-only. На время этого задания пользователь разрешил А обычные commits/push **в codex/docview-rewrite только для merge correction и своего отчёта**. Main, submodules, старые agent branches и чужие ветки не менять.
2. Выполнить один managed WPF build точной объединённой версии штатным scoped wrapper, schema/column checks OFF. Проверить compiler/analyzer/constructor integration; full suite и publication не запускать.
3. Проверить пересечения адресными существующими regressions: ArchiveShell command predicates/captured send, MessageRead/preferences, DocumentWindow initialization/message action/loaded barrier/close, MainWindow startup. Если существующий тест не покрывает конкретную найденную merge ошибку, добавить один подходящий regression.
4. Один конечный actual WPF smoke затронутых seams: main startup в явном demo fixture, child document с preferences, captured message action и parent/child close. No live SQL/send/print требуются для доказательства merge seams. Использовать независимый supervisor, свои PID/starttime/session/fixtures; подтвердить actual exit/drain. Не повторять принятые не затронутые матрицы.
5. При failure классифицировать: MERGE_REGRESSION / PRE_EXISTING / TEST_HARNESS / ENVIRONMENT / UNDETERMINED. Для MERGE_REGRESSION дать строки родителей и merge, конкретную утраченную/несогласованную семантику и проверку. При необходимости сравнить один затронутый сценарий с подходящим parent в отдельном worktree, не пересобирать оба проекта полностью без причины.
6. Исправить только MERGE_REGRESSION, focused format/verify и повтор затронутого теста. Прежние gaps перечислить отдельно без исправлений. Не маскировать ошибки задержками/увеличением timeout/retry.
7. Если merge ошибок нет или они исправлены и адресная проверка прошла, закончить **PASS_MERGE_ONLY**. Если обязательный seam нельзя проверить — **INCONCLUSIVE** с конкретной причиной; если остался доказанный merge defect — **FAILED_MERGE**. Не обещать отсутствие всех ошибок продукта.

## Особое внимание к разрешённым конфликтам

- Program/MainWindow: в общем constructor сохранены contextSendFactory + messageSelectionAuthority Б и language А; проверить реальный вызов и reflection probes, если ими пользуются.
- DocumentWindow: InitializeWithPreferencesAsync + loaded.TrySetResult + await initial; общий close отменяет actionLifetime и placementUpdates и сохраняет обе цепочки drain. Проверить закрытие до завершения initial и owned message action.
- Автоматически объединённые ArchiveShellViewModel, DocumentWindowViewModel, MessageReadViewModel, MainWindow.Layout/Startup и MessageRead tests: не должны потеряться ни prefs А, ни captured-context semantics Б.
- DIV/logging docs: объединены обе группы; это не разрешение функциональных исправлений существующих gaps.

## Результат

Создать **docs/audits/merge-only-2026-10-09/agent-a-report.md** и **agent-a-report.json**. JSON: task_id=MERGE-ONLY-06, status, tested_source_sha/tree, product_changes_since_baseline, merge_defects (id/cause/parent_evidence/fix_commit/check), pre_existing_findings, checks с actual results и binaries, first_failures, owned_cleanup, remaining_merge_defects, complete=true/false.

В отчёте явно указать 0 либо число найденных ошибок merge. При 0 не делать product commit ради активности. Честно разделить собственные build/test/GUI и прежние чужие receipts. Частные screenshots/raw logs вне Git, в отчёте hash и scope.

Обычный push результата в **codex/docview-rewrite**, затем остановиться. После review PASS_MERGE_ONLY координатор **без нового согласования** создаёт две ветки от проверенного exact product и публикует большие независимые задания по [плану разделения](post-merge-parallel-plan-2026-10-09.md). А сам ветки не создаёт и будущие пакеты в integration не начинает. Б пока остаётся WAIT_MERGE_ONLY.

Cache OFF, .NET10/WPF C#/MVVM, SQL patterns, credentials protection, USER_DEFERRED publication/domain/external endpoints, отсутствие общего stand lock и protected file неизменны.
