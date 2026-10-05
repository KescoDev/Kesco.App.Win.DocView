# B13 — private durable standalone catalog storage

Assignment05.10.2026 before this implementation slice, refining the
[server-file simulator](document-save-simulator-assignment.md). Native master/CAS
is unavailable; this is private technical stand storage, not a new SQL workflow.

- Separate filesystem-only worker command before codec/GPU initialization. Root
  allowlist: per-user LocalApplicationData/DocView/SaveSimulator or unique owned
  TEMP/docview-save-simulator-GUID. Never UNC, executable/log directory, arbitrary
  path or existing nonempty unmarked directory. Exact marker, private inherited
  permissions, reparse/ancestor guards and cross-process exclusive file lock.
- One opaque catalog payload, <=2MiB; business fields/IDs/rights/operation states
  are owned and strictly mapped by the future standalone save boundary, not the
  technical worker. No document bytes, SQL types, replayable dispatch or logging
  of catalog content. Base64 framing <=4MiB with exact request identity/version,
  strict JSON, EOF and actual zero process exit. Safe default object formatting.
- Read observes full exact payload/digest or explicit missing. Conditional Write
  compares entire previous SHA256 (NULL requires missing), writes one exclusive
  same-directory temporary file, Flush(true), then conditional same-directory
  replacement under the held lock. No blind overwrite/retry/merge or delete API.
  Interrupted own temporary files remain bounded (32) and never auto-swept.
  This is simulator whole-record CAS, not production image-file in-place CAS.
- Parent owns one active/32waiting metadata jobs, finite queue+process deadlines
  and observed teardown. Opaque UTF8 snapshot/hash remains Infrastructure-private;
  payload validation/transition/stand binding belongs to the forthcoming business
  catalog owner. Lost response requires exact reread/reconciliation, never replay.
- Subsequent owner must durably allocate its own positive IDs and record intent
  before canonical publication; publish committed state only after independent
  file/reopen evidence. Native IDs/checkpoint/DB/settings remain isolated. This
  technical slice alone grants no document rights, save success or dirty reset.

After whole B13 logic/visual: actual worker IO/exit/limits, initial read/create,
two-owner CAS, lost response, truncated/invalid payload, process interruption,
retained temporary capacity, private ACL/reparse guards and restart semantics.
File/meta/UNC consistency and GUI stay in the same whole-stage test phase. Do not
write new B13 functional tests yet; compile/format/existing regressions allowed.
Power-loss durability of directory rename and production parity remain explicit
deployment validation; a normal fsync/file acknowledgement does not prove them.

Validation of this technical slice: focused format/verify passed, final full Release0warnings/errors6.27s; existing architecture regressions4PASS/0SKIP19ms; plan21areas/42scenarios consistent. No new B13 functional/worker/crash/UNC/GUI tests or production parity claimed. Next: strict mapped business catalog, simulator provenance and durable identity/intent/publication/reopen/finalization.
