# Agent A / Step 01 — доказательный аудит DataAccess B00–B13

Цель этого запуска: **ничего массово не исправлять**. Получить воспроизводимый verdict по всем ещё сомнительным server-visible контрактам.

## Перед началом

Прочитай:

- `AGENTS.md`;
- `docs/audits/div-dataaccess-contracts.md`;
- `docs/audits/div-dataaccess-contracts.csv`;
- `docs/migration-progress.csv`;
- legacy baseline `cda8bc4...`.

Не доверяй существующему статусу без чтения active new-code path.

## Обязательный объём

### A. Все 21 NeedsContractEvidence

Проверь:
`025,026,027,029,030,035,036,039,042,044,046,047,053,060,066,070,071,079,099,100,122`.

Для каждого DIV составь evidence row:

- legacy caller;
- legacy DALC/SP/query;
- exact parameter names/order/SQL type/size/null/default;
- return/output/result sets;
- autocommit/transaction scope;
- trigger/default/activity/replication/audit effects;
- active new caller/provider;
- current verdict: `Preserved | Violation | Blocked`;
- source paths/methods;
- test gap.

### B. Повторная проверка 17 historical ConfirmedContractChange

Проверь текущий active path:
`028,031,032,033,034,057,058,059,061,063,067,073,074,075,076,077,078`.

Цель — доказать, что уже описанные restoration fixes действительно активны, а не только присутствуют в docs/tests.

### C. Native boundary

Отдельно:
`080,121,123`, плюс `122`.

Не симулируй production contract при отсутствии source/master capability.

## Выходной артефакт

Создай/обнови отдельный audit-файл в `docs/audits/`, например
`dataaccess-current-disposition.md`, с таблицей всех проверенных DIV и текущим verdict.
Не переписывай исторические факты так, будто их не было.

**В этом шаге допустимы только минимальные исправления очевидной документационной ошибки. Код поведения не менять.**

## Exit criteria

- 21/21 NeedsContractEvidence имеют verdict.
- 17/17 historical changes перепроверены.
- 3 pending native boundaries описаны.
- Каждый verdict имеет source evidence.
- Не изменён ни один каталог Agent B.
- Локальный checkpoint commit создан.
