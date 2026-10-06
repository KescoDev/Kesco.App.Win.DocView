# B-UI-01 validation, 2026-10-06

Current correction/testing is described in [corrections](corrections.md): productecf8550,
final clean tested source7b2ad12, actual busy/chooser/native Tab and24 rule regressions.
The original results below are historical and remain unchanged. Curated images
and safe current receipts are in [the repository bundle](evidence/b-ui-01-corrections-20261006/README.md),
published in B's branch at98afd3d; coordinator review is pending. The subsequent
[integration exclusion handoff](integration-exclusions.md) changes metadata/links
only, without rerunning builds or GUI suites.

Final application source: `95b0229df60b9c95bd485a2158e3b3f10759d63e`.
Final validation/inventory tooling: `976f1dec2f5eace40e61d2755d120c4560778dd7`.
Baseline: `b2932ba0212052392787758ba763191a73214175`.
Results prove the supported synthetic stand scope, not production or matched
legacy runtime parity. Review status is not coordinator acceptance.

## Build and portable regressions

Focused whitespace format and subsequent `--verify-no-changes` passed for the
ten changed assigned views and the new explicitly scoped visual helper. Release
solution build passed with zero warnings/errors after the final keyboard-order
layout correction. Both new PowerShell scripts parse and execute successfully.
`git diff --check` passed. No project, package, shared resource, functional test,
driver, command handler, SQL path or schema-check configuration was changed.

Existing focused regressions: **214 passed, zero failed/skipped**. The first
190 cover catalog/domain/view model/lookups, folder create/rename/delete/rules/
coordination/partial deletion, source search drafts/directories/local workflows/
lookup lifetime and saved queries. A separate disjoint 24 cover SharedFolder,
SharedFolderCoordination and SharedMembershipBoundary tests. Private TRX:
`regressions-final/ui-parity-final.trx` and
`regressions-shared/ui-parity-shared.trx`.

The regression runs preceded the last WPF-only grid/focus correction. That
correction changes none of the tested portable assemblies or business paths;
the final Release build and real rule/native keyboard runs validate its effects.
Tests are not reclassified as production SQL2008R2 permission or external selector
verification. No database fixture/schema/column inspection was invoked.

## Existing GUI scenarios, assertions unchanged

| Scenario | Final usable private evidence | Result |
| --- | --- | --- |
| Catalog | final/Catalog | PASS, 11 checks, native exit0 |
| TypeLookup | final/TypeLookup | PASS, 5 checks, native exit0 |
| SourceEditors | final/SourceEditors | PASS, 15 checks, native exit0 |
| SourceSearch | final/SourceSearch | PASS, 8 checks, native exit0 |
| SavedQueryTree | final/SavedQueryTree | PASS, 7 checks, native exit0 |
| FolderCreate | final/FolderCreate | PASS, 6 checks, native exit0 |
| FolderDelete | final/FolderDelete | PASS, 7 checks, native exit0 |
| FolderRename | final/FolderRename | PASS, 6 checks, native exit0 |
| FolderMove | final/FolderMove | PASS, 6 checks; unchanged accessible replacement |
| FolderRules | focus-preserved/FolderRules | PASS, 10 checks, native exit0 after final grid/focus edit |
| SharedFolders | corrective-serial/SharedFolders | PASS, 11 checks, native exit0 with current grant layout |

All eleven have successful evidence; this is **not** a claim that the final full
batch was wholly green. Baseline `before` and later `final` batches each have ten
successes and one SharedFolders failure before constructing the grant dialog:
`Menu disabled Menu.SharedAccess`. The intervening `after` full batch passed all
eleven unchanged scenarios. Later serial SharedFolders repeat passed with current
layout. BUI-F06 transfers that intermittent selection/menu-readiness issue to A.

One additional minimum-size run overlapped a SharedFolders corrective run because
of an orchestration error. `layouts-final` and the overlapped
`corrective/SharedFolders` results are EXCLUDED_CONCURRENT, regardless of their
reported success. Subsequent `corrective-serial`, `focus-preserved`, and all final
layout runs were sequential. Cleanup targeted only owned PID/start-time receipts.

Initial new-tool attempts failed on a former toolbar selector and an empty key
selector; the local tool was corrected to use existing canonical menu routing
and optional keyboard targeting. `layouts-delivery` later timed out on its first
command at the unchanged ten-second action deadline; its owned process tree was
terminated. `layouts-delivery-retry` and final `layouts-handoff` passed without
loosening deadlines or shared assertions. Failures remain private evidence.

## Native layout/keyboard and actual inspection

`layouts-handoff`: **six check groups passed**, native application exit0, twelve
real screenshots individually inspected. Create blank/oversize validation,
Tab→Create and Escape; normal/read-only search minimum528×456; detached SaveAs
empty/disabled and long-name cancellation; print picker minimum256×279 with both
scope rows; empty rule list, rule minimum630×460 with name below conditions,
native Tab name→direction and no chooser/scrollbar overlap; apply minimum320×390
disabled/preview; shared grant minimum330×330 with all actions accessible.
Only owned synthetic demo state was used; no SaveAs/create write was performed.
The rule scenario intentionally creates one synthetic in-memory rule for preview.

Native GetDpiForWindow reports **96 / 100%**. Native125/150/200% remain
BLOCKED_NO_MATCHING_MONITOR_OR_AUTHORIZED_PER_WINDOW_DPI_SETUP. Desktop DPI was
not changed. `result.json` deliberately still says VisualInspection=pending;
the separate sanitized manifest records the subsequent actual image inspection.
Rectangle assertions/PNG existence are not themselves visual acceptance.

The evidence manifest contains only actually inspected images, private relative
paths, SHA256, source attribution, reproduction and named findings. Raw PNG,
TRX, logs, dialog/document contents and absolute user paths remain outside Git.
Source fingerprints cover the final code/tool files with normalized LF SHA256.
The current application DLL fingerprint was observed at handoff; historical
binary hashes were not captured and are not retroactively invented.

Existing combined receipts record baseline Git HEAD while running a dirty working
tree. The reviewed changes were subsequently committed as the source SHAs above.
Their receipts are not rewritten to claim post-commit builds. The compiled
informational version may still identify baseline HEAD. Unchanged per-view source
and the current final-grid repeat are explicitly distinguished in the manifest.

## Reproduce and limits

From the repository, with a free dedicated DocView demo desktop, run sequentially:

```powershell
$paths = @(git diff b2932ba0212052392787758ba763191a73214175 --name-only -- '*.cs')
dotnet format '.\Архив документов.sln' whitespace --no-restore --include $paths --verify-no-changes
dotnet build '.\Архив документов.sln' -c Release --no-restore
& tools/validation/combined/Invoke-CombinedGui.ps1 -ArtifactDirectory $privateGui -Only Catalog,TypeLookup,SourceEditors,SourceSearch,SavedQueryTree,FolderCreate,FolderDelete,FolderRename,FolderMove,FolderRules,SharedFolders
& tools/validation/ui-parity/Test-AssignedLayouts.ps1 -ArtifactDirectory $privateLayouts
```

The exact disjoint portable test filters are:

```powershell
$families = @('CatalogDomainTests','CatalogViewModelTests','CatalogLookupTests','DocumentTypeLookupTests','FolderCreateTests','FolderRenameTests','FolderDeleteTests','FolderRuleTests','FolderRuleCoordinationTests','FolderRulePartialDeletionTests','SourceSearchEditorDraftTests','SourceSearchDirectoryTests','SourceSearchLocalWorkflowTests','SourceLookupLifetimeTests','SavedQueryTests')
$filter = ($families | ForEach-Object { 'FullyQualifiedName~' + $_ }) -join '|'
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --filter $filter
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~SharedFolderTests|FullyQualifiedName~SharedFolderCoordinationTests|FullyQualifiedName~SharedMembershipBoundaryTests'
```

Use fresh private artifact paths, and inspect images before assigning visual
review. The inventory generator recreates preflight rows; rerunning it overwrites
review metadata and requires reapplying evidence-based statuses.
Uncaptured secondary states remain READY_FOR_VISUAL, rather than reviewed: type
chooser without search flags, employee inline hints, date equal/range, numeric
equality, wholly empty type directory, find-id search and several decision variants. Five main forms remain
withheld as described in functional-blockers-for-a.md. A-owned embedded content
and production windows are inventory entries, not newly accepted B visuals.
