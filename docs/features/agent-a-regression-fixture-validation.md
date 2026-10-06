# A-R01 — populated SQL fixture correction

Assignment: `docs/tasks/agent-a-regression-fixture-corrections.md`,
`f5614e1dff8af148258d330e097f87a420e931b4`; starting HEAD
`d1c3ef40e9af383aeede15a2677dd935cf5f600e`. Production code is read-only.

## Findings before implementation

Original TRX: TEMP/docview-agent-a-full-regression/agent-a-full.trx.
Six WorkBatch/WorkHistory cases fail before seeding: activity COUNT expected 0,
observed 1. Two substitution/message cases reject activity before message seeding.
OptionsRead expects globally empty settings/activity rather than their actual
unchanged payload. MessageSend inserts current-SID settings unconditionally and
collides with its existing primary key. These are fixture failures, not evidence
of broken production operations.

Schema source: `01-Документы.schema.sql`, activity table lines 5099–5106,
sp_СообщенияПрочитать lines 15001–15017. That procedure updates only current
SID employee's existing activity timestamp; it does not insert an absent row.
sp_Настройки (12325 onward) can insert/update activity and settings, but no new
call to it is needed for these corrections. Settings has SID key and 25 declared
columns; exact values must survive rollback, including fields not under test.

## Repair designed before code

A-R1: retain SqlDatabaseExecutor and its own real per-operation transactions,
separate connections and commits for Work/History. A narrow test-only executor
decorator surrounds only actual message-read writes with an activity snapshot
and restoration **inside the same production executor transaction**, without any
external/ambient transaction. Lock only the captured current-principal activity
row/range, retain its presence and exact datetime, and restore before commit.
WorkBatch copies/moves with ReadMessages=false bypass this lock, so concurrent
membership tests are not serialized by an artificial global activity lock.
The original command/result/procedure executes unchanged; the supplementary
fixture SQL only prevents its unrelated timestamp escaping into the stand.
Failure/cancellation/timeout rolls back this fixture protection together with
the original operation, while committed work/message effects remain observable
on independent connections. No uncertain committed operation is resent.
Unexpected activity insertion or changed non-owned baseline is refused, not
compensated after commit or overwritten blindly. This is test isolation, not a
production server contract or proof of an externally committed activity timestamp.

A-R2: remove the global activity-empty precondition only. Keep original substitution
grant/revocation calls, captured access checks, savepoints and one rollback-owned
connection/transaction. Capture baseline before opening that scope, verify exact
state after rollback, and dispose resources on partial open/begin/seed failures.
All connection/command/rollback operations have finite deadlines.

A-R3: first verify populated options equals the captured current-SID setting and
that exact settings/activity payloads remain unchanged. Within the already owned
rollback scope prepare an absent current-SID row, assert default 5000, then an
explicit 777 setting, asserting each read changes neither keys nor values.
Deleting the row only inside that rollback scope is not permanent stand cleanup.

A-R4: compare existing messages/queue before/after refused preparation; prepare
absent/default GoToNext=true and explicit false branches within the same rollback
scope. Do not insert over an existing key or change product Load/GetOptions SQL.

## Snapshot and ownership contract

Keep bounded, explicit field snapshots for settings (all 25 fields including SID),
activity (employee/time), messages (ID, document, sender/delivery fields/body),
recipients (message/employee/parent/read time), dispatch queue (message/employee/
processing time), work memberships (keys and all audit/read payload).
Use ordered XML only for deterministic in-memory SHA256 comparison; raw payload
is never logged, written to Git or restored as a table dump. Limits: settings and
activity at most 3 rows; messages/recipients/queue/work at most 2000 rows each.
Retain localhost Developer, operator SID/login/marker, registration and 140-document
guards before initial capture; fixture documents/folders/messages carry per-run
GUID markers and only their proven rows can be removed. Baseline mismatch fails
acceptance and refuses restoration of unrelated rows.
If a creation receipt ID is unavailable, cleanup observes at most three exact
run-marker/number/owner documents; it never repeats creation. Larger sets are
refused. A test deliberately forgets returned IDs to exercise this observation
path; it does not claim a genuine lost network response during fixture creation.

Additional tests must exercise partial setup failure/cancellation and inspect
baseline after disposal; existing post-write failure/cancellation/timeout and
multi-connection concurrency assertions remain. A final unfiltered suite and
affected rerun on the same stand are required. No schema checks, DDL, grants,
runner changes, new opt-outs, or production acceptance promotion.

## Results

Initial snapshot-helper runs failed before fixture mutation: empty XML mapped to
null; a later diagnostic alias needed SQL identifier quoting. The final helper
records explicit cardinality alongside its XML payload, admits null only for
proven zero-row tables and never admits a missing populated payload.
The corrected affected selection executed **22 PASS / 0 FAIL / 0 SKIP, 5s**,
including all ten formerly excluded cases and the partial setup/failure test.
Final focused selection: **23 PASS / 0 FAIL / 0 SKIP, 5s**. New post-read checks
exercise real transactional RAISERROR, cancellation and one-second SQL timeout
after the original read procedure executes. Deleting the locked owned activity
row inside a fault-injected command is refused by protection and the real executor
rolls the whole operation back. All six payload digests match after each fault.
This simulates ownership loss inside a transaction, not an external client's
concurrent edit. Partial setup failure/cancellation and forgotten receipt IDs
also restore exact baseline and original tree without repeated creation.
Focused format + verify PASS; final Release build 0 warnings/errors, 4.54s.
First unfiltered full TRX: **1756 PASS / 0 FAIL / 0 SKIP, 3m58s**. The original
PowerShell Start-Process wrapper did not retain the child exit-code property;
the outer shell exited 0 but that is not substituted for captured native status.
Post-full affected repeat on the same stand: **23 PASS / 0 FAIL / 0 SKIP, 6s**,
native dotnet command exit 0, without reset. Final unfiltered repeat with an
explicitly owned/cached process handle: **1756 PASS / 0 FAIL / 0 SKIP, 3m33s**,
captured native runner exit **0**. This repeat closed only the supervisor evidence
gap; no source or runner configuration changed. Affected repeat after that final
full run: **23 PASS / 0 FAIL / 0 SKIP, 6s**, command exit **0**, same stand/no reset.
All ten original cases are present and passed in the final full TRX. Plan validator
PASS; production code/configuration, coordinator files and all seven Agent B roots
have zero changes. A-R1–A-R4 are implemented/verified, awaiting coordinator review.
Previous native/production/SQL2008R2/B13 gates are unchanged.
