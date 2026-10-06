# Agent B / Step 04 — acceptance matrix, build и handoff

## Acceptance matrix

Создай `docs/features/document-output-planning/acceptance-matrix.md`.

Покрой как минимум:

- single/multi document;
- ordering;
- multiple images;
- page subsets/duplicates/no pages;
- fragment;
- PDF/TIF;
- mono/color;
- annotations/stamps;
- archive/local source combinations if source permits;
- linked docs;
- mixed/revoked Download/Email/Print rights;
- raw/output names/extensions/index collision;
- invalid enum/ranges;
- oversized selection;
- stale facts;
- cancellation/facts failure;
- immutable deterministic snapshot.

Для каждого: source evidence, input, expected plan/refusal, future test layer, external/native dependency.

## Existing verification

Не меняя tests/tools:

- focused format только своих .cs;
- Release build;
- existing ArchitectureTests;
- existing relevant Domain/editing tests, если применимы.

Не считай отсутствие новых tests доказательством parity — это intentionally isolated pre-integration slice.

## Handoff

Создай `docs/features/document-output-planning/handoff.md`:

- base/head/commits;
- files/contracts;
- source map;
- implemented semantics;
- decision candidates;
- acceptance matrix summary;
- build/regression results;
- complexity/bounds;
- integration notes для будущих WPF/Imaging/transport adapters;
- blockers;
- `git diff --name-only <base>...HEAD` и подтверждение, что каждый путь начинается только с одного из трёх allowed roots (кроме файлов prompts, уже существовавших на branch до начала Agent B работы).

После handoff остановись. Не начинать B14 transport/B15/B16.
