# Agent B / Step 02 — immutable Domain model OutputSelection -> OutputPlan

Вход: source-backed Step 01.

Создавай код только в `src/DocView.Domain/DocumentOutput/`.

## Требования

1. Явно различай archive и local registered source.
2. Не выдумывай DocId/ImageId для local source.
3. Не храни path/stream/native handle/pixels.
4. `OutputSelection` и `OutputPlan` — разные immutable concepts.
5. Отдельные rights:
   - Download;
   - Email;
   - Print;
   - дополнительные только если source подтверждает.
6. План фиксирует:
   - items;
   - ordering;
   - pages;
   - fragment;
   - format;
   - annotations/stamps;
   - color mode;
   - transport intent/reason;
   - raw requested name + logical derived basename semantics.
7. Plan не является authorization receipt.
8. Invalid/stale/denied/unsupported должны различаться типизированно.
9. No false-success empty plan.
10. Bounded collections, deterministic processing, избегай O(N²).

Переиспользуй существующие framework-neutral contracts только если dependency уже доступна без правки csproj/existing files.

## Не делать

- Application ports;
- SQL;
- filesystem;
- WPF;
- rendering;
- transport;
- settings/audit;
- tests вне allowed roots.

## Документация

Обнови `implementation-assignment.md` точными созданными invariants/public contracts.

## Exit criteria

- Domain code компилируется в существующей dependency graph;
- semantics source-backed;
- no OS/platform/business integration leak;
- XML docs meaningful;
- diff outside allowed roots = 0;
- checkpoint commit.
