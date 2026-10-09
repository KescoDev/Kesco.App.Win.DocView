# MERGE-ONLY-06 — PASS_MERGE_ONLY

**0 merge defects found; 0 remaining merge defects.** Mandatory scoped build,
regressions and actual WPF seams passed. This is merge-only acceptance, not B19/B20,
production, full UI/performance or native domain acceptance.

Task e82af1d195c1abc9201f26b4e9de007574c0583e, ownership29.
Tested merged product **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree
**aa89a12832c90609378ca56a74c052a448d6790c**. Parents: integration4bfef4d,
Ad5cf871, B5d11596. The later coordinator commits changed documents only;
before testing, `git diff 5109c92 HEAD -- src tests tools` was empty.
All results below are this agent's new executions on the merged code, not prior
agent receipts transferred to the merge.

## Checks and conflict seams

| Check | Result | Private TEMP evidence directory |
|---|---|---|
| Exact merged WPF managed build | 0 warnings/errors | DocView-MergeOnly06-build-d176d617e79f4578ac2d8595ac62b884 |
| Existing focused regressions | 84 PASS /0FAIL /0SKIP | DocView-MergeOnly06-tests-5d2beab6adfb41c49b7017085b082be6 |
| Disjoint shell/startup predicates | 3 PASS /0FAIL /0SKIP | DocView-MergeOnly06-shell-tests-dadd118041a1489bb2c8a9ba43915213 |
| Actual main/child/preferences/captured-message/initial-close WPF smoke | 25 checks PASS; own windows0 | DocView-MergeOnly06-smoke-7908985150024c489320346803f7ec70 |

The existing tests cover ArchiveInteraction, CapturedMessageSelection,
MessageReadViewModel, MessageSettings, MessageSendViewModel, WorkspaceComposition,
DocumentLoadPreference and the three actual shell startup/NewWindow/owner predicates.
No SQL stand/full suite/benchmark/publication was run.

Program's positional constructor call builds with both B contextSendFactory/
messageSelectionAuthority and A language argument. The actual MainWindow smoke
supplies all three simultaneously; language reload and profile initialization complete
before navigation. Empty selection disables Send; Work enables SendAndDel; captured
Catalog/Document child permits Send while keeping work removal disabled. One explicitly
synthetic fixture send completes and cannot be repeated from the actual composer.
No native/internal/external message was sent.

The child restores A's SubWindowMessagePlacement=2, load-first and thumbnail defaults
through the same language presentation scope used by Program. Initial loading awaits
preference work; loaded barrier signals actual Loaded. B captured composer owns the
child context, drains on child close and does not gain Work authority. Closing a second
child while its actual initial metadata read is pending cancels/drains that read;
ApplyLaunchSelection waits for initial completion and rejects the closed viewer.
Preference subscriptions detach and root close completes. None of these retained
semantics required a product correction.

Actual merged WPF assembly SHA256
**9A66200A45B602DAD5F1A1308CBF9E2073D682A9F5BFE34E3D7ED33790A46FB2**.
Synthetic captured-catalog composer screenshot inspected outside Git;
catalog-composer.png SHA256
78C4336663EE8728B3BA2F2731658A442E52BC31A1536DB7E50B59DF89F2186F.
This is not paired legacy or a full visual audit.

## Separate user-directed change: DocView.exe

During validation the user explicitly requested naming the main executable
**DocView.exe**. This is **not a merge defect/correction** and is isolated in product
commit **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree
**03bedd15f022cb20de4cea73b64061bd11fa49fb**. Only product csproj apphost/build/
publish/run filename metadata changes; managed assembly/resource identities remain
DocView.Presentation.Wpf. Stand/publish launch paths, receipt, README and deployment
examples updated mechanically. UIA permits the two explicit current/historical names
and matches the receipt to the selected filename; sealed old packages remain compatible.
No old package is renamed or relabelled.

Additional build DocView-MergeOnly06-rename-build-a93387b061334765bd95c619d9ae2671:
0 warnings/errors. MSBuild FileListAbsolute records DocView.exe as its generated output.
Actual renamed apphost launch from independent TEMP cwd, explicit demo/cacheOFF and
private profile/logs: **6 checks PASS**, native DPI96, correct WPF main AutomationId,
controls available, normal owned close and unchanged managed DLL bytes. Evidence
DocView-MergeOnly06-renamed-main-8756423bffde40308ee57e1f4b688763.
Main apphost SHA256
**E4F7788286CB993C8B88FC15947CB357A7C6C54DA232E2CA83FED963A18F0C05**.

Final proof/updated UIAutomation tool builds passed,0 warnings/errors;68 changed/new
PowerShell scripts parsed and git diff whitespace checks passed. New publish filename
metadata is implemented but **actual publication remains USER_DEFERRED and untested**.
No SDK/runtime-isolation or clean-machine package acceptance follows from developer launch.

## First failures and ownership

New validation proof initially failed compilation: ambiguous imaging/domain PageRequest,
then two nonexistent public Preview property names. **TEST_HARNESS**, fixed with the
actual domain type/property and readonly observation before any GUI launch. Failed
proof build receipts retained outside Git; product baseline WPF build never failed.
The initial filter contained a nonexistent ArchiveShellTests label;84 real cases still
ran. Located the actual shell tests in MainWorkspaceCompletionTests/MvvmTests and ran
three disjoint methods. **TEST_SELECTION**, not a product failure. No runtime failure
occurred and no parent rebuild/comparison was required to attribute a merge defect.

Every final invocation exited normally: retained PID/starttime/session identities,
owned job whole tree zero, pipes drained, no forced/foreign cleanup, unique Local mutex
returned. Exact per-case ownership records are in JSON/private receipts. No shared
stand queue. Protected user DocumentEditingHostService.cs untouched, hash unchanged:
3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA.

## Existing gaps and next action

M09E-01–07 remain existing composition/settings/forms/validation/documentation gaps;
they are not merge regressions and were not implemented here. The original10 PARTIAL
BGA plus ordinary domain/SQL2008R2/SMB/native save/external endpoints/native DPI150/200/
post-B20 UI-performance gates remain open. No repeated SQL/DS_buh probe, native write,
schema/column check, new publication or domain deployment. Cache default remains OFF.

Exact original focused filters (the nonexistent ArchiveShellTests term is retained
for faithful reproduction; the separate three methods supply shell coverage):

```powershell
$filter='(FullyQualifiedName~ArchiveInteractionTests|FullyQualifiedName~ArchiveShellTests|FullyQualifiedName~CapturedMessageSelectionTests|FullyQualifiedName~MessageReadViewModelTests|FullyQualifiedName~MessageSettingsTests|FullyQualifiedName~MessageSendViewModelTests|FullyQualifiedName~WorkspaceCompositionTests|FullyQualifiedName~DocumentLoadPreferenceTests)&FullyQualifiedName!~SqlStand'
$shellFilter='FullyQualifiedName~StartupAdmissionRejectsActionsAndRestoresOwnerOnlyCapabilitiesAfterCompletion|FullyQualifiedName~NewWindowCommandRequiresCurrentCardAndRejectsDialogAndClearedSelection|FullyQualifiedName~ShellPolicyUpdatesOnPortableStateAndKeepsSubstitutionCreationOwnerOnly'
$artifact=Join-Path $env:TEMP ('DocView-MergeOnly06-review-'+[guid]::NewGuid().ToString('N'))
& ./tools/validation/b19-b20/Invoke-ScopedCommand.ps1 -Case Tests -Filter $filter -ArtifactDirectory $artifact -DeadlineSeconds 300
```

For the three shell methods use shellFilter with a separate fresh ArtifactDirectory.
Reproduce from the final source: build WPF with the existing finite
tools/validation/b19-b20/Invoke-ScopedCommand.ps1; build the new proof via
tools/validation/merge-only-2026-10-09/Invoke-MergeOnlyProof.ps1 -Case Build with a
new private TEMP ArtifactDirectory. Then Case Smoke or HostName with the built proof's
ExpectedProofSha256. The proof builds without rebuilding project references; establish
the WPF build first. One finite smoke owns all synthetic views/processes.

Publish report to codex/docview-rewrite, then stop as the task requires.
Coordinator reviews **PASS_MERGE_ONLY** and creates/activates the planned independent
A/B branches. Those future packages were not begun by this agent.
