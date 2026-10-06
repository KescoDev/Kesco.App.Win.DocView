# Agent A — MERGE-VAL-01: combined Windows/SQL and GUI validation

Assigned by the coordinator on 2026-10-06 following the user's explicit sequence:
merge A+B into codex/docview-rewrite → one executor validates tests and GUI → coordinator audits → rotate agent branches from accepted combined code.

## Exact baseline and work branch
- Combined source merge: `2a4796342fcc26ad53d46a5ccd6809bc3ff0f320`.
- Parents: rewrite `0e1ab2c451bb8f5d52337e15f0f8c1f1e378ad58` and B `416a31360218c9f3bbd8035f140e0b6a2e8d913a`.
- Existing A completion and accepted B14.03-C1 are both in this ancestry.
- Your publication branch remains `audit/codex-agent-a-remediation`. The coordinator fast-forwards this branch to the combined assignment; obtain ordinary updates of YOUR branch. This brings the merged code to you without a manual cross-agent merge.
- Do not push to rewrite/main, delete branches, rebase, force-push or alter submodules/tags.
- Check status first. Preserve any local/unpushed work; report divergence instead of reset/clean/stash. Use a clean worktree from your assigned remote ref if needed. Never discard local changes.
- Record actual tested HEAD, source merge, assignment commit, SDK/runtime/OS/architecture, configuration and stand identities without credentials. Confirm both input tips are ancestors.
- Assignment/START-HERE/coordination-state are coordinator-owned. This task supersedes the old “await integration assignment” operational state. Read AGENTS and applicable testing/stand/GUI rules.

## Scope
Validate the ACTUAL COMBINED source, not separate A and B binaries. No new migration stage, B14 production wiring, browser replacement, packaging redesign or general refactoring.
B14 remains an isolated Domain/Application/filesystem component. Passing its tests is not an end-to-end production output acceptance. Preserve the existing named gates.
WEB-EVAL-01 is paused for this checkpoint; no claim about an unpublished browser prototype.

Initial executor whitelist:
- `docs/audits/combined-validation/`: handoff.md, automated-tests.md, gui-matrix.md, environment.md, findings.md, retirement-readiness.md and sanitized small evidence summaries.
- `tools/validation/combined/`: only if needed, finite supervised orchestration of EXISTING checks; no test exclusions, replacement assertions or production changes.
Source/tests/fixtures/project files stay unchanged during this initial validation task. Report reproducible failures; the coordinator assigns narrowly scoped corrections before any new feature task.
No acknowledgement-only commit. A final blocked report with real executed checks is useful; fabricated PASS is not.

## 1. Preflight and corpus
Read `docs/agent-reference/testing.md`, testing-strategy, stand-data, `docs/test-stand-data.md`, tools/README, workspace-decisions canonical commands, B13 recovery and B14 filesystem validation/correction handoffs.
Inventory the solution/projects, tests and all `tools/Test-DocView*.ps1` scripts. Classify GUI, static, environment/stand-mutating and unsafe/inapplicable commands; do not blindly execute every script.
Use only the approved synthetic Windows/SQL stand. Preserve pre-existing data. Record fixture-owned row/file identities and cleanup checks. Do not enable schema/column verification or run schema-import/DDL tools. No production connections or external sends.
Verify local NTFS and native worker/browser prerequisites, free disk and an unlocked interactive desktop. Missing prerequisites mean named BLOCKED results, never a fallback fake.
Use the existing finite supervisor/deadlines. Never change machine-wide firewall/driver/configuration or target unrelated windows/processes.

## 2. Fresh builds and full test run
Run clean baseline restore/build in the isolated checkout with Release configuration; avoid stale binaries copied from another branch.
Canonical commands (adapt only environment paths, retaining scope):
```powershell
dotnet build 'Архив документов.sln' -c Release -m:1
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --logger 'trx;LogFileName=combined-full.trx' --results-directory <private-evidence-directory> -- RunConfiguration.TreatNoTestsAsError=true RunConfiguration.TestSessionTimeout=1800000
```
Resolve the placeholder to a private local directory; do not paste it literally. Capture command, timestamps, native exit code and discovered/executed/pass/fail/skip counts. Keep raw artifacts outside Git; include sanitized per-test evidence and checksums/locations usable by the coordinator. No secrets, document content or private paths.
The full run has NO filter excluding SQL, DocumentOutput or performance. Check for tests that silently early-return on missing environment: prove their prerequisites were present and the intended SQL/native paths actually executed.
Historical A=1917 and B=144 quick +2 performance are not the combined expected total; derive counts from current discovery. Reconcile every discovered test and every category; zero tests is failure.
If the repository uses required opt-in stand variables, enable the existing documented options without printing credential values. Report any unavailable mandatory test as BLOCKED. Skipped tests cannot silently count as success.
After a failure preserve the first evidence. A green retry does not erase it: investigate, name the cause and report unresolved flakes (including the two previous timeout failures mentioned in PR #2).

## 3. Targeted combined regressions
In addition to full regression, repeat the risky groups once on the SAME stand to detect fixture contamination:
- A-R01 SQL fixture repeatability/data preservation, B13 recovery + finished artifact borrow/release, B14 fresh rights/reason/audit-admission primitives.
- B14 DocumentOutput plan/workflow/native publisher/lifetime-timeout correction tests. Confirm the REAL default two-minute timeout case executes, workers drain, cleanup and protocol-violation stop policies hold.
- B14 performance cases at 32 MiB/512 MiB and 1 GiB when the existing test requires it: content hash/length, streaming memory, cancel cleanup and collision evidence. Record local filesystem and resource counters; do not generalize to UNC/cloud.
Keep finite outer deadlines long enough for the genuine two-minute case and cleanup. No fake shortened substitute for required default-timeout evidence.
Any targeted filter here supplements, never replaces, the full run.

## 4. GUI scenarios against the combined build
Run serially under independent finite supervision in an interactive Windows session. Verify the launched executable/worker paths and source SHA. Inspect checkpoints for real rendering, not merely screenshot API success.
Build a matrix with every existing GUI script/scenario, prerequisites, exact invocation, expected/observed outcome, elapsed/deadline, exit code, screenshot checkpoint and evidence location.
Mandatory coverage for implemented functionality:
- UI tool self-test and supervised runner timeout/unexpected-state cleanup.
- Shell/startup/shutdown; archive, search editor/results/saved queries, catalog/type lookup.
- Work/folders/shared folders/substitution/properties; message viewing and approved local simulator workflows.
- TIFF/PDF/native preview: lazy loading, navigation/zoom/rotation, fast switching, close/cancel, large-file responsiveness.
- Editor/annotations/stamps/save/conflict paths; `Test-DocViewSaveRecovery.ps1` and B13 partial-save recovery/reconciliation/confirmed outcomes.
- Existing CefSharp BrowserHost electronic-form rendering/JavaScript/message bridge using local synthetic pages. No external production selection URL, no WebView2 activation.
- Existing notification/logging scenarios on their approved simulator, shutdown and no orphan owned worker processes.
Use the existing specific scripts where available; document manual/local synthetic coverage where there is no script. A responsive open window or unfinished dialog is NOT PASS.
Separate absent production integrations (already documented gates) from a missing required stand GUI scenario. Any mandatory implemented stand scenario left unexecuted blocks this checkpoint. Do not use merge validation as permission to implement missing B14 UI/real output paths.
No concurrent GUI input, destructive/global process cleanup, production Email/Print/EWS calls. Cleanup only the test-owned process tree and fixture resources.

## 5. Report
Publish a single coherent completion at `docs/audits/combined-validation/handoff.md`, task id MERGE-VAL-01 and tested SHA.
Include:
1. Environment/prerequisites, exact commands and full discovery/result reconciliation.
2. GUI matrix and evidence proving expected states, rendering and actual bounded completion.
3. First-run failures, retries, reproduction and unresolved defects/gates; distinguish PASS/FAIL/BLOCKED/NOT APPLICABLE explicitly.
4. Data/file/process cleanup verification; repeatability on the same stand.
5. Git diff/whitelist and code identity: no production changes relative to the source merge, except later explicit correction assignments if any.
6. A retirement-readiness statement: local unpushed commits/uncommitted work and whether all valuable work is preserved. Never reset or delete the old branch yourself.
7. Overall result “ready for coordinator review” or “blocked”; not “production B14 accepted”.

Commit and ordinary push only to your existing A branch. The coordinator audits before acceptance. On defects or insufficient evidence, next task is correction/verification only.
After accepted fixes, the coordinator consolidates final code/evidence back into rewrite and checks the FINAL tested source. Code changes after the successful run invalidate acceptance until covered by a new run.
Old branches remain until acceptance AND A/B preservation checks. Then new agent branches are created from one identical accepted rewrite SHA before old refs are retired.
