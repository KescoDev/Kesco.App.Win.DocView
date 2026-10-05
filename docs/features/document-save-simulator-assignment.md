# B13 — standalone server-file simulator

Задание05.10.2026 перед реализацией следующего logic-среза. Основной
[save assignment](document-save-assignment.md), existing
[staging/ownership assignment](document-save-artifact-storage.md). Native
master/file implementation не найден; simulator не подменяет его и не меняет SQL.

## Файловый server boundary

1. Separate filesystem-only private worker command, до codec/GPU initialization.
   Trusted marked local/UNC stand root и private SaveArtifacts root — только
   existing protocol allowlist. Shared cross-process artifact lock; exact sealed
   stage ledger/root fingerprint/archive/operation/token/descriptor перед копией.
   Marker/reparse/ACL guards reuse existing owned-file utilities; SMB не создаётся.
2. Immutable canonical file `Saved/{OperationId:N}.PDF/TIF`, без произвольного
   pathname или SQL/native IDs в worker. Filesystem ownership не является
   identity/rights receipt документа. Separate private Commits ledger binding
   operation/archive/root/stage/artifact,Copying/FileCreated/Sealed. Durable record
   предшествует exclusive CreateNew; FileCreated fact после create до streaming.
   Crash в этом промежутке не даёт права удалять случайно существующий target.
3. Stream copy/hash/Flush(true) с pooled128KiB, closed handles, independent
   full bytes/hash verify → Sealed record. Source stage сохраняется как evidence;
   canonical file не исчезает при release staging/private preparation.
   Copying state не достраивается/не replay автоматически. Existing sealed
   operation допускает только exact verified observation; другой descriptor/root
   требует conflict. No filename/date similarity or foreign file cleanup.
4. Read verifies exact own sealed canonical file после restart. Explicit Delete
   only own ledger/FileCreated evidence; absent record permits no target deletion.
   Parent never calls this for unknown dispatch. Each ledger256 records/4GiB,
   file<=1GiB; private+stage+canonical copies have explicit separate disk budgets.
   Shared IO utility remains streaming, no image decode or full-file RAM buffer.
5. Finite private stdio framing (8KiB scalar commands), exact reply/version/action,
   zero process exit, no paths/hash/PII/native exception messages in logs/CLI.
   Copy/read2min, delete10s; parent owns cancellation/teardown, no replay on timeout.

## Canonical simulator catalog и orchestration

Technical durable storage is specified separately in
[private catalog assignment](document-save-private-catalog-assignment.md).
Business authority/mapping and remaining dispatch/reopen steps follow
[catalog owner assignment](document-save-catalog-owner-assignment.md).

- Explicit SimulatorArchive, own positive document/image IDs и canonical
  metadata/rights/persons/link/fax state. Native DB adapters/checkpoint/Work/settings
  никогда не получают эти IDs. Source properties сохраняются только в отдельном
  private simulator catalog, не operational logs или non-PII recovery journal.
- Catalog bounded and durably conditional, operation-bound before file dispatch;
  post-file committed record before success. Private technical record storage не
  содержит Domain/SQL business rules: provider валидирует opaque bounded payload.
  Whole revision conditional publication protects simulator authority/replace;
  immutability нового content + catalog pointer CAS не выдаётся за native in-place CAS.
- New/version/replace/printed/copy routes и source revisions/current review;
  exact independent native reopen по canonical file, source full page/byte/hash
  proof. Never pretend memory-only catalog survives restart. Replay forbidden;
  known operation/IDs recover by exact catalog/file observations, not titles.
- Simulator finalization имеет explicit captured persons/links/fax receipts;
  optional native follow-up service не переиспользуется. Stand UI integration
  выполняется только после всей logic, с явным simulator provenance.
- Fault injection before/after metadata intent, file create/flush/seal/catalog
  publish/output response, each finalization step, optional action and cleanup.
  Unknown retains stage/source/journal; no automatic delete/retry or native success.

## Последующая приёмка

После всей B13 logic/visual: real marked UNC, file/meta consistency/reopen,
100MiB compressed document throughput/memory/disk budgets, partial/crash/ACL/
reparse/lost response/changed root/descriptors/capacity and actual worker exit;
catalog restart/CAS, route permissions/shape, provenance gates, owned cleanup,
finite supervised GUI save/reopen/recovery and owner-close. Source SQL2008R2 /
production archive parity не доказывается stand simulator. Сейчас новые B13
tests не писать; compile/format/existing regressions разрешены.
