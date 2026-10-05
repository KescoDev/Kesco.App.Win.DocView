# B13 — trusted standalone fax fixture composition

Assignment05.10.2026 before code, under
[fax source contract](document-save-fax-assignment.md) and
[runtime lifetime](document-save-runtime-assignment.md). Existing CP1251 source
AddDBDocDialog70–110/174–191/222–223 establishes acquisition defaults after template
and separate transfer date. This fixture adapter does not alter that business rule.

1. Infrastructure-owned explicit test-stand service borrows actual runtime context/
   boundary/provider. Input: unassociated synthetic facts, caller-pinned source GUID,
   trusted absolute TIF/PDF fixture path. No normal user action, native path discovery,
   image-ID fabrication or picker fallback.
2. One active/sixteen waiting, five-minute deadline including queue wait, tracked
   tasks and cancel/drain. Runtime closes it before temporary provider teardown.
   Refused root close retains accepted tasks; no reuse of disposed primitives.
   Logs contain only closed outcome/time, not paths/facts/fingerprints.
3. Register immutable facts under current actor/catalog/directory CAS; reject current
   association before preparation. Already sealed source is verified/returned with
   original descriptor, without reading input path. Different source GUID conflicts.
   Existing unsealed source is unavailable, not indistinguishable from no source;
   never retry copy or reset its identity.
4. With no source, acquire one-shot provider import registration and independently
   inspected working TIF/PDF lease. Derive descriptor from actual format/pages/bytes/
   hash and call existing intent-before-copy/seal registration. Dispose only owned
   registration/working lease after observation. Original fixture/persistent evidence
   stay intact. Late cancellation never discards durable source evidence.
5. Temporary cleanup failure does not erase successful source acknowledgment: log
   closed cleanup status; existing provider cleanup protocol retains responsibility.
   No replacement GUID, delete, reset or automatic copy retry.
6. Runtime exposes service. Existing typed dialog composition receives returned
   AcquiredFaxDocumentSaveSource. No Presentation/SQL/Work/mail/contact dependency.

Whole-stage tests/GUI after logic/visual: actual inspection; repeat/restart without
touching missing/changed input; pending-copy refusal; foreign identity/revocation/
association; queue/close; worker/copy/seal/cleanup faults; large TIFF/PDF/UNC.
Compilation and existing regressions are not fixture/runtime acceptance.
