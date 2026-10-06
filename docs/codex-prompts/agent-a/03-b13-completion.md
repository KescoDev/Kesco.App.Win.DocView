# Agent A / Step 03 — доведение B13.01/B13.02

Начинай только после Step 02.

Цель: продолжить текущую B13 миграцию без захода в B14.

Прочитай `docs/features/document-save-progress.md` и все связанные save assignments.

## Последовательность

1. Проверить runtime ownership последнего standalone save slice:
   - `--demo-save`;
   - `--demo-save-unc`;
   - child windows;
   - editor/runtime ownership;
   - cancellation/shutdown;
   - no orphan workers/tasks.

2. Довести source-backed stand/local routes:
   - new document;
   - acquired fax;
   - printed-form replacement;
   - SaveAll;
   - SavePart;
   - remainder decision/copy;
   - reviewed continuation;
   - recovery.

3. Для CopyImage / merge / image-delete / document-delete / form-delete:
   - сначала exact legacy native call/effects;
   - затем только подтверждённый adapter;
   - неизвестный master contract оставлять disabled.

4. Post-save Work/message/link/navigation/forms:
   - только через существующие B04/B06/B11 use cases;
   - поздняя ошибка не означает, что уже committed save "не состоялся";
   - no implicit retry.

5. Fault boundaries:
   `NotStarted / Prepared / Committed / Rejected / OutcomeUnknown`.
   Проверить lost response, cancellation, restart/reconciliation и duplicate submit.

## GUI и tests

Только после законченной логики/визуала текущего B13 slice:

- focused unit/application/provider tests;
- guarded SQL stand;
- finite supervised GUI;
- actual process exit required;
- foreground/UIA failure = FAIL/BLOCKED, не PASS.

Не называй simulator native-production parity.

## Запрет

Не создавать/менять `DocumentOutput` и вообще не выполнять B14.

## Exit criteria

- Supported B13 scope имеет ясный implementation/runtime/GUI status.
- Unknown native boundaries перечислены отдельно.
- Нет повторной отправки при OutcomeUnknown.
- Original document/source ownership не теряется.
- `migration-progress.csv` отражает реальность.
- Diff Agent B roots = 0.
