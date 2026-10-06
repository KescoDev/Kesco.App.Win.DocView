# MERGE-VAL-01 — coordinator source/evidence review, 2026-10-06

Reviewed checkpoint: `0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64`, baseline `8da6d3a18045e0b3f805866e83f8a917b9a61bd9`.
Disposition: accepted as the combined development checkpoint for the next scoped assignments; not full production/visual/B14 acceptance.

Independently inspected GitHub comparison, four production-file corrections in 5322752, related regression changes, cc34d2d test isolation, 97ad3bd GUI assertion correction, full/targeted evidence reconciliation, handoff and retirement records. No blocking defect found in these inspected changes.
- Full selector URL is allowlist-checked before reducing to origin; negative unknown-origin/credentials tests added.
- Thumbnail selection follows committed preview state with event feedback guard.
- Row refresh adds snapshot identity while selection is reconciled by existing source ID; regression test preserves selection and rejects retired row objects.
- Opening diagnostics retain exception type/HResult only.
- Process-wide performance tests and real worker tests are isolated without dropping cases or memory bounds.
- EditorConflict accepts exactly two existing safe conflict messages and retains freeze/dirty/cancel/discard/reopen assertions.

Executor reports 2068/2068 full unfiltered cases (2042 definitions +26 deferred expansions), 367/367 repeat, zero failures/skips; 53 GUI scenarios have final success evidence, comprising 52/53 batch plus explicit corrected EditorConflict repeat. Original failed batch remains exit 1. Compiled source cc34d2d unchanged by tool-only 97ad3bd/doc-only final commit. These Windows/SQL/native/GUI results and binary hashes were NOT independently rerun here; raw TEMP/TRX/screenshots not available to this coordinator. This review does not independently certify visual matching.

Provenance caveat: handoff says historical direct user scope permitted corrections on rewrite; remote presently contains them at the reviewed SHA. Old A branch remains at 8da6d3a. New assignments restore separate executor branches. No inference that old read-only task alone authorized production edits.

Preservation: old A input reachable from combined ancestry. B browser experiment is separate at 0d9bd4b with preservation tip 7830f87c; not incorporated or accepted. Retain old branches until preserved work is safely archived/reachable and local work checks complete. A reports pre-existing untracked DocumentEditingHostService.cs; preserve it. New branches can start safely from this checkpoint without deleting old ones.
Production SQL2008R2, hardware GPU, devices, SMTP/EWS, real selector HTML, full visual parity and end-to-end B14 remain gates. New user role split supersedes combined hold for the exact next assignments.
