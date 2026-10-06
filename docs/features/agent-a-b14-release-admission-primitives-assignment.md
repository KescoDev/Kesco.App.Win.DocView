# B14-IG2 — pre-code contract

Task: [release admission primitives](../tasks/agent-a-b14-release-admission-primitives.md).
Starting SHA `39a7770b43dedf6590a831acd3b094f4eaa0b55b`.
Assignment SHA `6a10c6e4f1283c7f882807fcdab7996b52cfbf5d`.
Accepted IG1 `890fe34e2e4b423ef53bfb0cc3055a6d6c2a1db1`; source mapping:
[IG1 assignment](agent-a-b14-release-gate-evidence-assignment.md),
[validation](agent-a-b14-release-gate-evidence-validation.md),
[handoff](../audits/agent-a-b14-release-gate-evidence-handoff.md).

Created before production edits, 06.10.2026. No B references/copies, startup,
output, mark, source/version registry, audit compensation or native permission
preparation. Exact task whitelist: six new production C# files, three new test
files and three own docs. Existing executors/projects/config/schema/DIV/progress/
seven B roots/coordinator files read-only. Tests are written after all six
production files; this slice adds no UI, so visual/GUI N/A, not simulator PASS.

## Source and unchanged server patterns

Read-only legacy pins: main cda8bc4eb27e7c72189ed40781b1d10cbebf1537,
Data e04c55a34e04b207020138eadbacd9336fee0159,
Document cde65781b44a50b6abeef150baec2e23688e6cbd.
Per-file source encodings/ranges already audited in IG1: DocumentDALC134/1487–1526
and SearchOptionsHandler746–774 CP1251; SendRightsHolder1–251,
LogDownloadDALC50–79 and CreateDownloadControl364–523 UTF8.
Schema snapshot source declares rights function RETURNS int404–405, audit machine
varchar50/path nvarchar500/reason nvarchar300; not a new schema query/test.

| Source → SQL | Parameters | Outcome | Failure |
| --- | --- | --- | --- |
| DocumentDALC single scalar → `SELECT dbo.fn_ПраваНаОтправкуДокументаИзАрхива(@КодДокумента) AS Value;` | One nullable Int32; positive document ID or explicit DBNull for unsaved | One raw SQL Int32 mask0..7, independent bits Email1/Download2/Print4 | Invalid ID rejected; missing/null/multiple/non-int/unknown-bit row ProtocolFailure; never captured fallback |
| SearchOptionsHandler → `SELECT Инвентаризация.dbo.fn_SplitWords(Инвентаризация.dbo.fn_ReplaceKeySymbols(@text)) AS Value;` | One NVarChar trimmed input; original raw text retained separately | One string, nonblank, <=300 chars, no silent trim/repair of projected result | Invalid trimmed input(<2) rejected; absent/multiple/non-string/null/oversize result refused; SQL failure never raw success |
| LogDownloadDALC single overload → INSERT logSaveDisk five fields then SELECT SCOPE_IDENTITY AS Value | DocID/ImageID Int32; CompName/Path/Reason NVarChar; no actor/time params | Exactly one positive integral identity <=Int32.MaxValue; audit only, not mark/output receipt | Predispatch invalid input/cancel/context refusal; postdispatch malformed/missing identity or ambiguous exception Unknown; no retry/readback/delete |

No joins/cache/batch/new object/function/view/column/readback/transaction. SELECT
aliases are mapping only. Writer uses `INonTransactionalDatabaseExecutor`, reads
use `IDatabaseExecutor`; no Application dependency on DataAccess. B11 employee
rights-list and editing authorization remain separate and unchanged.

## Proposed exact public signatures

All new A-owned types are in DocView.Application / DocumentRelease, independent
of B facts/leases/workflow. Factories validate mutually exclusive success/failure
states; they are trusted provider values, not authorization capabilities.

- `DocumentReleaseRightsObservation`: immutable RawMask, CanEmail/CanDownload/CanPrint;
  validates mask0..7, no default All/captured permission.
- `DocumentReleaseProjectedReason`: immutable RawValue and AuditValue; successful
  projector creates it after shape/bounds validation. ToString never prints values.
- `DocumentReleaseReadResult<T>`: completed Value or safe DocumentReleaseIssue;
  no exception text/SQL/input in diagnostics, no successful null.
- `DocumentReleaseAuditRequest`: immutable positive IDs, machine, captured directory,
  **DocumentReleaseProjectedReason**, not raw string. Validation before dispatch;
  machine1..50, nonblank directory<=500, projected reason nonblank<=300, no truncation.
- `DocumentReleaseAuditResult`: Admitted with positive AdmissionId, Failed before
  proven dispatch, or Unknown after possible effect; safe issue retained separately.
- `IDocumentReleaseRightsReader.ReadAsync(int? documentId,CancellationToken)` →
  `Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>>`.
- `IDocumentReleaseReasonProjector.ProjectAsync(string rawReason,CancellationToken)` →
  `Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>>`.
- `IArchiveDownloadAuditWriter.WriteAsync(DocumentReleaseAuditRequest,CancellationToken)` →
  `Task<DocumentReleaseAuditResult>`.
- `DocumentReleaseAdmission` owns finite observation/projection/admission tasks;
  methods ReadRightsAsync, ProjectReasonAsync and AdmitArchiveAsync (captured IDs,
  machine, directory, raw reason, CancellationToken). Admission projects reason
  first, then calls audit once only on success. It deliberately does not add a
  rights SELECT to the write path; server trigger owns write authorization.

Provider scalar result uses an internal parameterless object-valued mapping row
to detect malformed values rather than Dapper converting text into an int/string.
Actual rights SQL returns Int32; SCOPE_IDENTITY returns Decimal, accepted only if
integral/positive/in-range (equivalent checked conversion of valid legacy identity).
Fake integer identities may be accepted if integral/in-range; floats/text are not.

## Ownership, deadlines and uncertainty

Application constructor borrows three immutable ports/logger and a positive finite
default10s operation deadline (maximum2min). No background queue/cache/registry,
Task.Run/WaitAsync abandonment, UI context or persistent permission state. Calls
may overlap; all state is local and caller owns/awaits each task. Linked deadline
token propagates to provider/executor; actual SqlDatabaseExecutor additionally owns
finite native connection/command deadlines. A nonconforming port ignoring tokens
cannot be forcibly stopped; do not report a deadline as stopped native work.

| State/event | Outcome | Executor calls / retry |
| --- | --- | --- |
| Bad shape/bounds or already cancelled before dispatch | Failed/InvalidInput or preserved caller cancellation before any operation | 0 writes |
| Read caller cancellation | OperationCanceledException with caller token | No audit |
| Read own deadline / DB timeout | TimedOut safe result | No audit |
| Read denied/unavailable/execution/protocol failure | Safe classified failure, no fallback row | No audit |
| Reason projection failed or cancellation before audit | Failure/cancellation; raw reason not successful projected value | 0 writes |
| Writer detects invalid request, cancelled token or ambient transaction before executor | Known Failed, no SQL dispatch | 0 writes |
| DatabaseFailureException with CommitOutcomeUnknown=false | Known failure: existing executor establishes no non-atomic dispatch yet | 1 executor entry, no automatic retry |
| DatabaseFailureException with CommitOutcomeUnknown=true | Unknown with safe dependency/timeout issue | 1 entry, no retry |
| Cancellation or other unclassified exception from started non-atomic port/call | Conservative Unknown; cannot infer rollback/open-stage from OCE alone | 1 entry, no retry |
| Missing/multiple/null/zero/negative/fractional/out-of-range identity after call | Unknown/ProtocolFailure, no invented receipt | 1 entry, no readback/retry |
| One confirmed positive identity, including late cancellation | Admitted; keep actual receipt | 1 entry; no compensation even after later failure |

Important existing executor detail: SqlDatabaseExecutor sets committing before
non-atomic QueryAsync, preserves CommitOutcomeUnknown on DatabaseFailureException,
but caller OCE exposes no dispatch stage. Do not change DataAccess to narrow that
uncertainty. Application treats unexpected post-writer-entry exceptions conservatively,
and does not check late cancellation after a confirmed admitted result.

## Privacy and validation plan

Common ILogger logs fixed operation names, correlation GUID, safe issue/outcome,
elapsed/thread diagnostics only. No raw exception/message/SQL/IDs/machine/path/reason
or request ToString payload. Logging failure cannot replace operation outcome.
Caller/runtime owns any later output/mark; these primitives grant neither.

After implementation: contract/service tests with private ports; provider tests
capture exact SQL/typed parameters/executor choice/count, all mask/row/identity
anomalies, pre/post-dispatch cancellation/timeout/Unknown and no retry/compensation.
Architecture tests on this subsystem's surfaces: no B/WPF/Imaging/DataAccess in
Application contracts; Application assembly's pre-existing Imaging.Contracts edge
is not new and is not rewritten. Existing ArchitectureTests/MvvmTests run unchanged.
SQL tests use unchanged exact synthetic SID/Developer/140-doc guard; rights and one
harmless synthetic reason read only, no actual IDs/reason in output and **no audit
INSERT/rights preparation/reseed**. Positive native audit/trigger/SQL2008R2 blocked.

Focused format/verify six production and three test files; Release build; focused
tests plus architecture/MVVM; full unfiltered regression with SQL/save opt-ins under
finite supervisor, retain all red evidence. Whitelist/server-pattern diff/links and
plan checks; own handoff then ordinary own-branch push and five-minute polling.
