# Agent A — A-R01: исправить SQL-fixtures и закрыть полный regression

Дата: 06.10.2026. Ветка: `audit/codex-agent-a-remediation`.
Это **correction-only** задание по [review](../audits/agent-a-remediation-review-2026-10-06.md)
опубликованной работы на `24ade1113d4c2a0f9646c2cc7d23c63aa29d9beb`.

Цель: вернуть десять исключённых SQL cases в реальный зелёный full regression на
текущем populated synthetic stand, сохранив существующие данные и смысл тестов.
Новый функциональный этап миграции не начинай. Ориентир — существенный рабочий
цикл диагностики/isolation/проверок, до 6–8 часов при необходимости; не заполняй
время искусственно и не заканчивай на ещё одном filtered PASS.

## 0. Контекст и исходная точка

1. Получи updates только своей origin branch обычным fast-forward/merge, сохрани
   локальную работу и оба histories. Прочитай AGENTS, START-HERE и branch workflow.
2. Проверь git status. Не импортируй Б и не меняй чужие незакоммиченные файлы.
3. Прочитай review, старый remediation handoff, testing guidance, docs/test-stand-data.md,
   guarded fixture contracts и source SQL уже используемых message/work procedures.
4. Запиши starting HEAD и assignment SHA:
   `git log -1 --format=%H -- docs/tasks/agent-a-regression-fixture-corrections.md`.
   coordinator state — read-only, current_task_assignment_sha содержит assignment commit.
5. Выведи по старому TRX точный список ten failures; укажи failing statement/assertion,
   expected/observed condition, product path reached или fixture failed before it.
   Не публикуй credentials, raw документные/персональные данные или полный SQL dump.

## 1. Границы

Основной whitelist:

- tests/DocView.Tests/WorkBatchSqlStandTests.cs
- tests/DocView.Tests/WorkHistorySqlStandTests.cs
- tests/DocView.Tests/SubstitutionSqlStandTests.cs
- tests/DocView.Tests/MessageSqlStandTests.cs
- tests/DocView.Tests/MessageReadSqlStandTests.cs
- tests/DocView.Tests/MessageSendSqlStandTests.cs
- новый узкий test-only helper в tests/DocView.Tests/SqlStand/
- docs/audits/agent-a-regression-fixture-handoff.md
- docs/features/agent-a-regression-fixture-validation.md
- docs/test-stand-data.md — только точное описание обновлённого fixture contract
- docs/migration-progress.csv — только evidence/remaining действительно затронутых сценариев

Read-only: production src, DataAccess/executors, UI/imaging/B13 runtime, existing
fixture seed, project/solution/build/test-runner configuration и схемы. Если
после исправления setup тест докажет **реальный production defect**, сначала
запиши exact reproduction и legacy/source evidence в validation doc. Разрешено
минимальное исправление этого конкретного уже существующего Work/Message сценария
только в src/DocView.Application/Work/, src/DocView.Application/Messages/,
src/DocView.Persistence.SqlServer/Work/ или src/DocView.Persistence.SqlServer/Messages/
с исходными server-visible calls; отражай каждый такой файл и причину в handoff.
Это исключение не разрешает рефакторинг, новые capabilities или contract changes.
Если defect требует других roots/неизвестного контракта — зафиксируй blocker,
другую область самостоятельно не расширяй.

Семь roots Б абсолютно read-only, включая tests/DocumentOutput и все три feature roots.
Не менять AGENTS, START-HERE, tasks или coordination-state: ими владеет координатор.

## 2. Спроектировать fixture correction до изменения кода

В validation doc заранее опиши решение для A-R1–A-R4:

- Какие existing synthetic settings/activity/recipients/work rows могут быть
  затронуты actual procedures/triggers; используй ключи и весь значимый payload,
  не только COUNT(*). Контракт снимка должен быть явным и ограниченным.
- Какие mutations могут исполняться внутри test-owned rollback scope, а какие
  tests обязаны использовать настоящий multi-connection commit/concurrency path.
- Как будут восстановлены ровно свои изменения при PASS, assertion failure,
  cancellation и timeout. Unknown outcome не означает разрешение повторить mutation.
- Как fixture откажется от чужого/currently changed baseline при cleanup.
- Какие guards доказывают dedicated localhost Developer/synthetic stand и current
  principal; existing 140-document/marker/registration/authorization guards сохраняются.

Нельзя очищать settings/activity tables, постоянно удалять/перезаписывать ранее
существовавшую строку, переинициализировать стенд или менять baseline/seed для зелёного запуска.
Rollback-owned настройка существующей **synthetic** строки для отдельной проверки
допустима в предусмотренном fixture scope; после scope исходные значения сохранены.
Для unavoidable committed effects нужна доказанная, ограниченная fixture стратегия
восстановления exact synthetic baseline, проверка ownership/concurrency и refusal
при изменившемся чужом состоянии. Не вводи generic table dump/restore или blind overwrite.
Если existing contract не позволяет безопасно сохранить baseline — конкретный BLOCKED,
а не удаление guard и запуск наугад. Никакого DDL, trigger/procedure changes,
schema/column verification или новых DB/login grants.

## 3. Исправить A-R1 и A-R2

WorkBatch/WorkHistory не должны требовать глобально пустую activity table. При этом
сохрани actual production executor в tests атомарности, конкуренции, timeout и
post-write rollback; test-only outer transaction не доказывает эти свойства.

Substitution SeedMessage не должен отвергать unrelated pre-existing activity.
Сохрани настоящие granting/revocation procedures, captured-owner access checks,
проверку чужих recipients и cleanup/savepoint semantics.

Сделай подготовку/восстановление shared helper минимальными. Каждый connection,
transaction и fixture-owned row имеет owner и конечный deadline, в том числе если
Create/BeginTransaction/seed частично завершились. Ошибка cleanup наблюдаема.
Переход к следующему case не должен скрывать невосстановленный baseline.

## 4. Исправить A-R3 и A-R4 без ослабления assertions

OptionsRead:
- provable absent/default branch по-прежнему даёт 5000;
- existing explicit settings branch возвращает именно настройку;
- чтение не создаёт/не изменяет settings и activity: сравни actual before/after
  values/keys, не глобальное COUNT=0 и не условие Count>=0.

MessageSend:
- existing current-SID settings row не должна приводить к duplicate INSERT;
- default GoToNext=true и explicit value=0 остаются двумя проверенными ветками
  с подготовленным fixture-owned state;
- missing recipient/hidden document продолжают давать zero new message/queue writes;
- baseline unrelated messages, queue, preferences и activity сохраняется.

Не менять product SQL/GetOptions/guards ради удобства fixture. Не отключать тесты,
не добавлять env opt-outs, skips, expected-failure или ten-name exclusion filter.
SqlStandCollection и runner concurrency configuration не меняй для сокрытия сбоя.

## 5. Проверить воспроизводимость

1. Focused dotnet format изменённых C# files, затем verify.
2. Release build solution по актуальной build policy; schema guard остаётся отключён.
3. С DOCVIEW_TEST_SQL=1 выполни все six affected classes, включая десять cases
   из review. Сохрани original failures/results вне Git.
4. На том же guarded stand докажи работу с pre-existing synthetic activity и
   settings без reset/clean table. Для formerly empty default branch используй
   достоверный test-owned rollback fixture scope либо узкий boundary fake пустого
   read result; последнее обозначай pure evidence, а populated SQL before/after
   выполняй реально. Не удаляй baseline постоянно.
5. Проверь preservation после успешного теста и injected fixture/action failure,
   cancellation/timeout: original rows/values не потеряны, свои markers очищены.
   Assertions по concurrent/atomic behavior/partial outcomes не ослаблены.
6. Выполни **полный DocView.Tests без --filter** с DOCVIEW_TEST_SQL=1 и
   DOCVIEW_TEST_SAVE_STAND=1, конечным hang supervisor и TRX вне Git.
   Нулевые FAIL/неожиданные SKIP; discovered/executed counts должны объясняться,
   нельзя вернуть зелёный результат удалением cases.
7. После full run повтори affected selection на том же стенде без reset:
   это проверяет fixture residue/order dependence. Не повторяй suite бессистемно.
8. Test-DocViewMigrationPlan.ps1 и точные diff/ownership checks.
   GUI не расширяется: если product src не менялся, эти fixture правки сами по
   себе не требуют повторять все desktop walkthroughs.

Команду full run записать в handoff целиком с фактическими env opt-ins,
конечным supervisor/timeout, exit code и discovered/pass/fail/skip counts.
Если среда или fixture baseline не позволяет выполнить проверку — BLOCKED
с exact condition-to-close; выборочный PASS не заменяет этот результат.

## 6. Handoff и публикация

Создай docs/audits/agent-a-regression-fixture-handoff.md:

- task path, assignment SHA, starting/code-validation HEAD и локальные commits;
- A-R1–A-R4: source finding, выбранный repair, exact tests, closed/unclosed verdict;
- before/after preservation summary для settings/activity и остальных затронутых
  synthetic rows, включая failure/cancellation cleanup и отказ от чужого изменения;
- какие проверки actual production-commit, какие rollback-only, какие pure;
- точные executed commands/results, full unfiltered test counts;
- traceability каждого из десяти cases; runner TRX path остаётся локальным,
  в Git только безопасный summary, без credentials и полных raw logs;
- список changed files, **0 changes в семи roots Б**;
- отдельный список прежних native/SQL2008R2/B13/GUI gates, их статус не повышать.

Не переписывай старый handoff как будто его десять failures никогда не было.
Не повышай широкие StandVerified/ParityVerified лишь из-за новой suite count.
Опубликуй code/tests/docs/handoff обычным push только своей ветки и проверь remote SHA.
Финальный self-containing commit hash не выдумывай: сообщи его после git rev-parse HEAD.

После публикации жди review и новое задание по существующему branch workflow.
Не начинай B13 развитие/B14/B15 автоматически. Координатор сначала проверит
исправления и отсутствие residual failures.

## Definition of Done

- A-R1–A-R4 устранены. Remaining FAIL/BLOCKED означает, что приёмка не закрыта.
- Все десять formerly excluded cases реально выполнены, смысл checks сохранён.
- Полный unfiltered regression зелёный; affected rerun не требует очистки стенда.
- Baseline/guards/production SQL patterns сохранены, чужие rows не затёрты.
- Изменения и cleanup bounded/owned; ошибки не спрятаны.
- Handoff опубликован; Б не затронут; новая функциональность не добавлена.

Если любой обязательный пункт остаётся FAIL/BLOCKED, не объявляй эту correction
принятой: опубликуй фактический результат для повторного задания на исправление.
