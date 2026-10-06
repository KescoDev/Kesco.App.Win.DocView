# CODEX Agent A — аудит и исправление уже перенесённого DocView (B00–B13)

Дата аудита: 2026-10-05  
Базовая ветка: `codex/docview-rewrite`  
Проверенный HEAD перед созданием этой ветки: `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`  
Рабочая ветка агента: `audit/codex-agent-a-remediation`

## Роль

Ты — **Agent A / Remediation**. Твоя задача — не начинать новые B14+ подсистемы, а
независимо проверить и исправить уже сделанную миграцию B00–B13, довести текущий
B13 настолько, насколько это подтверждается legacy/source и доступными стендами,
и привести документацию/статусы к реально доказанному состоянию.

Не доверяй словам `StandVerified`, числу PASS или существующему audit-тексту как
доказательству корректности. Используй их как указатели, но перепроверяй active
call path и legacy source.

## Жёсткая граница с Agent B

По обновлённому заданию B14.03 Agent B владеет следующими семью roots:

- `src/DocView.Domain/DocumentOutput/`
- `src/DocView.Application/DocumentOutput/`
- `src/DocView.Infrastructure/DocumentOutput/`
- `tests/DocView.Tests/DocumentOutput/`
- `docs/features/document-output-planning/`
- `docs/features/document-output-disk/`
- `docs/features/document-output-filesystem/`

**Никогда не создавай, не меняй, не форматируй и не удаляй файлы в этих семи
каталогах, даже если они пока отсутствуют в checkout А.** Не интегрируй их в B13, WPF, SQL или solution. Не cherry-pick/rebase
ветку Agent B. Если они появились после будущего merge — только читать, не менять.

Все остальные существующие B00–B13 файлы разрешены при необходимости этого
задания. Минимизируй область каждого изменения.

## Обязательные правила перед работой

1. Прочитай текущие:
   - `AGENTS.md`;
   - `docs/migration-progress.csv`;
   - `docs/migration-agent-plan.md`;
   - `docs/audits/div-dataaccess-contracts.md`;
   - `docs/audits/div-dataaccess-contracts.csv`;
   - `docs/audits/mvvm-intermediate.md`;
   - `docs/features/document-save-progress.md`.
2. Legacy — источник поведения. Используй read-only checkout
   `C:\docView_migration\docView_old`/baseline `cda8bc4...`, либо точные
   gitlinks/baseline, если локальный путь отличается.
3. Не менять схему БД, triggers/procedures/views, не возвращать schema/column
   checks в build, не переснимать DB baseline.
4. **Server-visible DataAccess pattern DocView не менять**: procedure/query target,
   параметры/SQL-типы/размеры/NULL/default, return/output values, result sets,
   порядок вызовов, autocommit/transaction boundaries и server side effects
   сохраняются, если нет прямого более позднего указания пользователя.
5. Новый async/MVVM/receipt/reconciliation разрешён только поверх исходного
   server contract. Не превращай client preflight/CAS в новую SQL-атомарность.
6. Unknown/partial outcome не ретраить автоматически и не изображать rollback.
7. Не выдумывать недоступные master/file/EWS/UDC/fax/scanner contracts.
8. По последнему прямому разрешению пользователя самостоятельно делать обычный
   push своих checkpoints и финального handoff только в
   `audit/codex-agent-a-remediation`, без повторного подтверждения.
   Читать `docs/tasks/agent-branch-workflow.md`; прежний запрет push отменён.
   Merge/rebase/cherry-pick чужой ветки и переписывание опубликованной истории
   запрещены. Updates собственной origin branch можно объединять обычным merge.

---

# Шаг 0. Зафиксировать исходную точку

Перед любыми правками:

- `git status --short` должен быть понятен;
- зафиксируй branch/head в handoff;
- сравни `HEAD` с `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`;
- не удаляй незнакомые изменения;
- проверь, что семь roots Agent B не затрагиваются твоим diff.

Сначала выполни Release build и текущий быстрый набор существующих architecture/
migration-plan tests. Это baseline, а не критерий parity.

---

# Шаг 1. Исправить ложную/устаревшую документацию текущего состояния

Проверь документы против фактического кода. Уже найденные противоречия, которые
нельзя оставлять:

- корневой `README.md` всё ещё пишет про **MVC controllers**, тогда как текущая
  архитектура и AGENTS требуют **MVVM**;
- корневой `README.md` утверждает, что schema guard автоматически выполняется
  при каждой сборке и full DDL-check доступен, тогда как текущий AGENTS и
  `Directory.Build.targets` говорят обратное: build schema/column guard удалён,
  полная проверка схемы отключена;
- root README содержит ранние статусы функций ("изменение документов ... ещё не
  реализовано"), хотя B10–B13 уже существенно реализованы;
- любые аналогичные claims в `docs/README.md`, feature docs и progress должны
  различать: Implemented / Stand tested / GUI tested / production parity /
  SQL2008R2 parity.

Не переписывай историю. Исправляй только фактически устаревшие утверждения.

---

# Шаг 2. Провести независимый server-contract audit активного кода

Существующий audit сам признаёт, что прежний `StandVerified` не доказывает
сохранение DataAccess contract.

## 2.1. Обязательно закрыть все 21 `NeedsContractEvidence`

Проверить по legacy **active call path**, а не по похожему SQL:

- B08/search: `DIV-025, 026, 027, 029, 030, 039, 042, 044, 047`;
- catalog/workspace/shared/notifications/properties:
  `DIV-035, 036, 046, 053, 060, 066, 070, 071, 079, 099, 100, 122`.

Для каждого ID зафиксируй:

1. legacy caller → DALC/procedure/query;
2. exact input parameters: name/order/type/size/null/default;
3. result sets/return/output codes и порядок чтения;
4. transaction/autocommit boundary;
5. trigger/default/activity/replication/audit side effects;
6. active new implementation path;
7. текущий verdict:
   - `Preserved`;
   - `Violation`;
   - `BlockedByUnavailableNativeBoundary`;
8. конкретное evidence: source paths/methods и focused test.

Не считать client-side projection/filtering нарушением, если server contract
остался исходным. Не считать одинаковый результат достаточным, если процедура/
параметры/side effects изменены.

## 2.2. Повторно проверить 17 исторических `ConfirmedContractChange`

Не предполагай, что текст "исправлено" означает, что active path действительно
исправлен. Повторно source-review текущего HEAD:

`DIV-028, 031, 032, 033, 034, 057, 058, 059, 061, 063, 067, 073, 074, 075, 076, 077, 078`.

Особое внимание:

- `DIV-058` — убедись, что CRUD/receipt не оставил новую client transaction или
  новые write targets;
- `DIV-063` — enabled path должен сохранять original Wait/input-output/side
  effects; disabled capability не означает восстановленную production parity;
- `DIV-031/032` — original catalog procedures/limits/settings effects;
- `DIV-067/076` — properties и persons остаются отдельными source operations;
- `DIV-073/077` — financial/signature boundaries не объединены;
- `DIV-075/078` — original preflight/write boundaries, без внешней atomic
  transaction.

Если active path расходится — исправить до продолжения B13.

## 2.3. Pending native boundaries

Отдельно вести:

- `DIV-080`;
- `DIV-121`;
- `DIV-123`;
- `DIV-122` как guard, зависящий от реального delete/master contract.

Если native contract физически недоступен — не эмулируй его как production.
Оставь capability disabled/blocked и точный condition-to-close.

## 2.4. Формат audit-результата

Не уничтожай историческую классификацию CSV. Если она нужна для истории,
добавь/обнови явное текущее disposition/evidence так, чтобы было невозможно
прочитать старый `ConfirmedContractChange` как "ошибка всё ещё активна" или
старый `StandVerified` как production PASS.

---

# Шаг 3. Исправлять нарушения по одному, не массовым рефакторингом

Для каждого доказанного нарушения:

1. сначала дополни source-based assignment/decision;
2. восстанови original server-visible call pattern;
3. адаптируй Application/MVVM к реальному partial/unknown outcome;
4. не добавляй новую outer transaction "для надёжности";
5. не добавляй writes в server-owned/default/audit поля;
6. не подменяй stored procedure похожим SELECT/DML;
7. не вводи silent retry;
8. focused tests должны проверять **wire contract**, а не только итоговое состояние;
9. только после focused verification обновляй audit/progress.

Каждая исправленная группа — отдельный локальный commit с узким diff и обычный
push в свою назначенную audit-ветку после проверок checkpoint.

---

# Шаг 4. Довести текущий B13, не перескакивая на B14

После contract remediation продолжай **только B13.01/B13.02**.

Исходное состояние на базовом HEAD:

- `B13.01` — `InProgress`;
- `B13.02` — `InProgress`;
- standalone save desktop уже скомпонован;
- acquisition editing и SaveAll transfer частично подключены;
- runtime/GUI проверки последних B13 изменений ещё не выполнены;
- concrete native master/file boundary остаётся ограничением.

Работай по `docs/features/document-save-progress.md` и source assignments.

Порядок:

1. Проверить latest standalone `--demo-save` / `--demo-save-unc` composition:
   ownership, shutdown, cancellation, no leaked child windows/workers.
2. Закрыть source-backed local/stand routes:
   new document, acquired fax, existing printed-form replacement,
   SaveAll/SavePart/remainder/review/recovery — только там, где contract уже
   подтверждён.
3. Для `CopyImage`, merge, image/document/form delete:
   сначала доказать original native call/parameters/effects; неизвестный master
   contract не активировать.
4. Post-save Work/message/link/navigation выполнять через существующие B04/B06/B11
   use cases; late failure не превращать в "save failed".
5. Проверить crash/lost-response boundaries:
   NotStarted/Prepared/Committed/Rejected/OutcomeUnknown; no duplicate dispatch.
6. Не создавать B14 output pipeline и не менять каталоги Agent B.

B13 считается завершённым только в поддерживаемой capability. Если production
native boundary отсутствует, строка progress должна честно это показывать.

---

# Шаг 5. Проверки после каждой законченной группы

Минимум:

- focused `dotnet format` только изменённых файлов;
- `dotnet build 'Архив документов.sln' -c Release --no-restore -m:1 -v:q`;
- соответствующие unit/application/provider tests;
- SQL stand только на guarded synthetic stand;
- для server-contract fixes — test exact parameters/return/result/order/effects;
- GUI — только отдельным finite supervisor, фактический process exit обязателен;
- никаких screenshot/artifact commits;
- SQL2022 compatibility level 100 не выдавать за SQL Server 2008 R2 evidence.

Если GUI не может получить foreground или external integration отсутствует —
запиши FAIL/BLOCKED с причиной; не повышай статус.

---

# Шаг 6. Привести реестр к доказанному уровню

После кода и проверок:

- обнови `docs/migration-progress.csv`;
- `StandVerified` оставляй только там, где текущий active code действительно
  проверен на стенде;
- в `Remaining` явно писать незакрытые:
  production parity, SQL2008R2, GUI, native boundary, external integration;
- `ParityEvidence` не заполнять build/test ссылкой без фактического legacy
  runtime comparison;
- не скрывать 21+3 открытых contract items суммарным числом PASS.

Запусти `tools/Test-DocViewMigrationPlan.ps1`.

---

# Шаг 7. Финальный regression и handoff

Создай и опубликуй обычным push в свою назначенную ветку:

`docs/audits/agent-a-remediation-handoff.md`

В handoff обязательно:

- base/head SHA и список локальных commits;
- какие из 21 `NeedsContractEvidence` получили `Preserved/Violation fixed/Blocked`;
- повторный итог по 17 historical `ConfirmedContractChange`;
- B13: что реализовано, что runtime/GUI подтверждено, что blocked native;
- точные executed commands/results;
- известные FAIL/BLOCKED и condition-to-close;
- список изменённых файлов;
- подтверждение: **0 изменений** в семи roots Agent B;
- следующий безопасный шаг для main integrator.

## Definition of Done Agent A

Работа завершена, когда:

1. нет известного доказанного server-contract violation в активном B00–B13 path;
2. все 21 `NeedsContractEvidence` имеют текущий verdict/evidence;
3. 17 исторических contract changes перепроверены по текущему коду;
4. B13 supported scope приведён к честному стабильному состоянию;
5. документация не противоречит фактической архитектуре/build policy;
6. build/focused/full regressions проходят либо failures честно зафиксированы;
7. production/SQL2008R2/external boundaries не выданы за проверенные;
8. diff не пересекается с областью Agent B.
