# Agent A / Step 02 — исправление доказанных contract violations

Вход: завершённый Step 01 с актуальным disposition.

Цель: исправить **только** строки Step 01 с verdict `Violation`. Не рефакторить соседний код ради красоты.

## Для каждого нарушения

1. До кода запиши source-backed assignment/decision.
2. Восстанови original server-visible pattern:
   - объект/procedure/query;
   - параметры и их SQL descriptors;
   - return/output/result set;
   - порядок вызовов;
   - original transaction/autocommit boundary;
   - обязательные server effects.
3. Client preflight/receipt/reconciliation оставляй client-side.
4. Не добавляй outer transaction, CAS write, retry или новые column writes.
5. Partial/unknown effects должны доходить до Application/MVVM как partial/unknown, а не как rollback.
6. Existing direct user instructions имеют приоритет только там, где они действительно явно разрешают отличающееся поведение.

## Проверка каждой группы

Добавь/исправь focused tests только после restoration:

- exact parameter type/size/order/null/default;
- return/output/results;
- call order;
- no extra DB writes;
- original side effects;
- lost response / cancellation after possible commit;
- no retry.

SQL stand использовать только guarded/rollback fixture, если процедура не имеет внешнего необратимого effect.

Каждая логическая restoration-group — отдельный commit.

## Документация

Обновляй:

- текущий disposition;
- соответствующий feature assignment;
- `docs/audits/div-dataaccess-contracts.md/csv` только так, чтобы история и current state различались;
- `migration-progress.csv` только после доказательной проверки.

Не повышай production/SQL2008R2 parity.

## Exit criteria

- Все Step 01 `Violation` либо исправлены и проверены, либо переведены в честный BLOCKED с condition-to-close.
- Нет известного активного server-contract violation в B00–B13 supported path.
- Release build проходит или конкретный независимый blocker записан.
- Diff по каталогам Agent B = 0.
- Локальные commits завершены.
