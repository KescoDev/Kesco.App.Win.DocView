# Agent A — postmerge INCIDENT-48, non-GUI validation and requested publication

Status: **PASS_MERGE_NON_GUI_SCOPED**. Portable tests157/157, no failures/skips;
headless diagnostic checks12/12 for each built backend and12/12 for the published
Native worker. WPF Managed/Native and the complete browser build set passed.
Correction source bfc27059ee5d3c48a10cb7551a1b694c531a9dad, tree
363d958149e715ec63f4879d90a9f5ca34cf7a0e. No new checks failed or required
forced cleanup; all owned invocations exited normally and returned their mutexes.

Exact merge a5a30042281f5bee84a4ed264a7a8f772d6e0204, tree
97ecf5cece5d00b59d8cecbd52a2ca722fde8c00; parents A27dcf19e and
B986ae8bf retained. Coordinator docs e0fd450f contain no product changes.
Tested correction source, hashes, commands, exit codes and package are in
agent-a-report.json. GUI acceptance is **NOT_RUN_BY_USER_REQUEST**.

## Minimal corrections

- **M48-01:** LocalFileNavigationNode now maps to existing packaged artwork:
  closed/open system directory icons0/1 and existing document/type icon13 for
  files. Pure portable mapping regression covers both expansion states. No
  disk scan, new artwork or change to archive/shared/catalog mappings.
- **M48-02:** Main close no longer repeatedly awaits an already faulted external
  opening Task as a new failure. ExternalFileOpenDrain observes terminal errors
  already reported by the opener; it still refuses to pretend unfinished cleanup
  completed when closing cancellation expires. Dirty-state review and actual
  previous editor ownership/drain remain unchanged. Source comparison confirms
  the faulted-task close problem existed in parent B, rather than being created by
  textual merge conflict resolution. Regression covers failed/cancelled opening,
  deadline with unfinished cleanup and later completion.

Source review retains A read-state glyph/tree/captions/pager and B external editor
menu/navigation/workspace guards. External local context has no fabricated SQL
document/image identity; Shared.Roots remain absent. Local Save draft is still
not implemented and is not inferred from menu captions. Surface drains visual
resources separately from the model/lifetime, whose disposal is idempotent.

Browser contracts, WPF client, Chromium host and Legacy host are built together;
CookieResponseOnly is retained end-to-end. Browsers are not launched.
AnnotationAuthor, StampCatalog, StampOverlay and Signature readers use the common
executor with DatabaseActivity. Read/write/autocommit/bounded-reader/stamp batch,
workstation discovery and connection-test raw paths retain activity through
reader/transaction/connection disposal. Source and unit coverage do not constitute
GUI cursor acceptance or proof of every compound mutation workflow.

Managed and Native worker builds and the headless diagnostic harness verify
typed failure bounds, backend/error code and identity/correlation, metadata
mismatches, unsupported Wang envelope, missing file/sharing failure, preserved
stamp primary causes and source fixture immutability. No annotation/integrity
checks were disabled to obtain a passing result.

## Publication scope

The latest direct user request authorizes a new Native package in
C:\docView_migration\publish, overriding only the coordinator task's prohibition
on publishing. It does not authorize GUI, external deployment, SQL writes or
registry changes. All components use the standard single-file/private shared
.NET runtime packaging; DeploymentProbe is excluded. Existing publications are
preserved. Package manifests/checksums are verified without starting DocView.
Publication is not production acceptance or GUI smoke testing.
Package: C:\docView_migration\publish\DocView-Native-20261012-133531,
with adjacent .zip and checksum sidecars. Private shared runtime10.0.12 has exactly
one coreclr copy; requested/compiled TIFF backend is Native libtiff4.7.2.
Package manifest and ZIP hash verification passed. All four owned application
components are included; DeploymentProbe is absent. Existing publication retained.

## Existing backlog retained

Archive replacement47 still requires an explicit ADR guarantee decision and actual
native implementation of all three paths. Stamp compositor SourceEvidence
contradiction and native typed stage/layer transport remain open. Real TIFF cases,
original deployment/crash/PDF failure, full fidelity/roundtrip/output faults,
remote domain/IWA/form save, complete GUI focus/DPI/navigation/cursor acceptance
and local-editor Save remain unverified or incomplete. Fax and close122 remain
deferred. No GUI/profiler/soak/benchmark/real-domain/native-write checks were run.

The separate codex/rewrite logging commits7bec2b23/274cbefe are not in this merge
and were not imported by a merge-only validation. Thus the current merged package
retains this branch's logging behavior; old raw-log/logs-subfolder improvements
must be integrated separately, not reported as included in this publication.

Protected host object metadata remains abf9a00dd0f61be53ee2f8530d805368d6b83e76;
its source contents were not inspected/modified/hashed. User untracked files and
foreign processes untouched. Each check has finite owned-process supervision,
its own Local mutex/private TEMP and finally release; safe hashes are recorded,
raw logs/files remain outside Git. No shared stand lock.
