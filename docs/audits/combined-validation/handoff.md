# MERGE-VAL-01 combined rewrite validation

Status: combined stand regression complete; ready for coordinator review.

User task: switch to the combined rewrite branch, rebuild, execute all tests and
fix errors. Actual branch is `codex/docview-rewrite`; latest direct user scope
supersedes the historical Agent A-only branch/read-only validation whitelist.
No push, source branch retirement, new migration stage or B14 production wiring.

Baseline: `8da6d3a18045e0b3f805866e83f8a917b9a61bd9`.
Combined merge: `2a4796342fcc26ad53d46a5ccd6809bc3ff0f320`.
Final compiled/tested source: `cc34d2d06d0cb3d44d2f4a8a698b60baafcb0d61`.
A input `2d1df26636a7ebcf31fc975616333bc9a8530120` and B input
`416a31360218c9f3bbd8035f140e0b6a2e8d913a` are confirmed ancestors (exit 0).

## Verified results

- Clean Release solution build: zero warnings/errors, 37.85 seconds. Fresh Debug
  UI driver: zero warnings/errors, 2.14 seconds. Focused format verification and
  changed PowerShell parsing passed.
- Full unfiltered regression: **2068/2068 passed**, failures/skips 0, native exit 0,
  536.56 seconds; discovery 2042 definitions/unique IDs, deferred data +26 cases.
- Same-stand critical repeat: **367/367 passed**, failures/skips 0, native exit 0,
  291.61 seconds. Real SQL/native opt-ins active; no reset/reseed between runs.
- All 146 DocumentOutput cases, actual default two-minute timeout, streaming
  32 MiB/512 MiB/1 GiB, reopened hash/length and clean ownership counters passed.
- Referenced SchemaGuard DLL matches its clean tool output before/after full and
  risk repeat. Parser unit tests query no SQL; no schema/column/import check runs.
- Guarded stand receipt: 140 documents/work rows/rights, three fixture employees,
  zero notification registrations. Fixture-specific tests validate captured
  settings/activity/read marks and their own cleanup, rather than assuming emptiness.
- All 53 required GUI scenarios have successful final evidence: the complete
  batch passed 52/53 and EditorConflict passed its explicit corrected-tool repeat.
  The first failure is retained; no failed batch is reported as exit zero.
- Supplemental real native Space-key read-mark scenario passed, 30.75 seconds.
- Final stand counts remain 140 documents/work rows/rights, three employees and
  zero notification registrations; all 85 recorded GUI process receipts are dead.
- All six final compiled binary hashes are unchanged after GUI validation.
  Compiled source is cc34d2d; final scenario-tool source is 97ad3bd (one PS file).

## Corrections and evidence

Local correction commits: 5322752, cc34d2d and 97ad3bd; final evidence commit changes
only documentation. Four production files correct page/thumbnail synchronization,
full-page URL to strict-origin registration, safe selector-opening diagnostics,
and distinct row-refresh snapshot equality so selected UIA peers stay connected
to actual checkboxes. Database-neutral selection uses the existing AutomationId.
No SQL contracts, schema, package versions, full-page cache defaults or transport
security requirements change. Tests retain thresholds/deadlines; process-wide
benchmarks and real save-worker cases have proper nonparallel collections.

[Environment and binary hashes](environment.md), [automatic tests and measurements](automated-tests.md),
[GUI matrix and invocation/evidence](gui-matrix.md), [first failures and correction limits](findings.md),
[branch preservation](retirement-readiness.md).

Raw TRX, process receipts, commands, first failures, screenshots, benchmark JSON
and the damaged copied artifact remain privately under
`%TEMP%\docview-combined-8da6d3a-224790d5`; no raw logs/screenshots/secrets committed.

## Limits

The corruption's external cause and original sharing-lock/scheduling delay are
not proven. Final healthy reference hashes and tests establish the tested state,
not a general hardware/antivirus diagnosis. The previous foreground refusal is
not specifically diagnosed as lock/minimization/policy; successful native input
returned after the user's session confirmation, without settings/source changes.

Production SQL Server 2008 R2, hardware GPU, printers/scanners, production
SMTP/EWS, production selector HTML and end-to-end B14 output remain named gates.
Actual synthetic CefSharp transports and local UNC tests do not prove those
production integrations. Screenshot inspection verifies actual rendering and
selected source-style layouts; it is not the complete matched legacy UI audit.
Pre-existing root DocumentEditingHostService.cs is untouched/unstaged. No legacy
checkout, Git submodule, tag or remote branch is modified or deleted.
