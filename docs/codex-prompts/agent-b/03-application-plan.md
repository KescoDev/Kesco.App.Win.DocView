# Agent B / Step 03 — Application plan/review slice

Создавай код только в `src/DocView.Application/DocumentOutput/`.

Делай этот слой **только если** source-backed plan требует orchestration/fresh facts.

## Допустимо

- narrow neutral facts port;
- plan builder/review service;
- typed result/refusal;
- source freshness/review semantics;
- cancellation/deadline для настоящего external async facts read;
- safe structured ILogger events без PII/paths/content.

## Запрещено

- Persistence/DataAccess;
- file IO;
- render/export;
- Email/Print/Disk transport;
- WPF;
- timers/background service;
- `Task.Run` для чистой CPU-логики;
- B13 coordinators;
- settings writes;
- DB audit writes.

## Mandatory behavior

- exact immutable snapshot in -> plan/refusal out;
- current facts and chosen transport evaluated distinctly;
- mixed/revoked rights preserve source semantics;
- cancellation before effect = cancellation;
- no output side effect exists in this slice;
- no retry semantics invented.

Если Application слой реально не нужен — зафиксируй это решением и не создавай искусственную service abstraction.

## Exit criteria

- minimal necessary Application surface only;
- no dependency violation;
- no external side effects;
- diff outside allowed roots = 0;
- checkpoint commit.
