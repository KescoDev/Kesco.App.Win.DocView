# Stale-file cleanup inventory — 09.10.2026

User requested inspection and a PS1, not execution of cleanup on real data.
Delivered standalone script: `C:\docView_migration\Remove-DocViewStaleFiles.ps1`.
Versioned source: `tools/maintenance/Remove-DocViewStaleFiles.ps1`.
SHA256: `FDDFB708FDB3E634CE8FD6074418374D8239C289E8AEEB161871FE0BE34AE1A7`.

Read-only inventory found user TEMP8.25GiB/20,587 files and migration32.11GiB/
61,424 files excluding Git-directory contents. These are logical byte estimates;
one inaccessible entry in TestStandDeployment was not measured. Windows TEMP was
inaccessible to this context and was not included in the deletion plan.

| Area | GiB | Treatment |
|---|---:|---|
| Other agent checkout |11.619| Source preserved; optional build inventory refused Git ownership |
| Main checkout |5.404| Source/user files preserved; only explicit bin/obj opt-in |
| publish |4.975| Delivered bb2640f/4fdb22f kept; exact cancelled a338468 candidate only |
| TEMP performance root |4.382| Entire root retained, including corpus/source/corpus.zip |
| TestStandDeployment |2.625| Dependencies/install packages and evidence retained |
| dv-mv05 |2.597| Worktree retained; bin/obj subject to opt-in, age and activity checks |
| dv-b19-a |2.538| Current worktree retained |
| Release |1.441| Existing delivery retained |
| TEMP old IE binary copies |1.231| Two aged disposable copies included |
| TestArchive/TestCorpus/legacy/addons |varies| Retained |

Default preview:3,597 targets,2.185GiB logical bytes: exact cancelled publication
and existing sidecars0.953GiB; old IE temporary binary copies1.231GiB;3,585 empty
random compiler folders and7 aged MSBuild scratch folders. Recent/nonempty random
TEMP folders and unrelated application/.net caches remain untouched. Default age
is24h and includes descendant creation/write times. The exact known cancelled
publication is identified by directory name and source receipt; its cancellation
is already recorded in the B19/B20 report and does not depend on age alone.

Optional bin/obj preview:3,601 targets,still2.185GiB. No extra build bytes qualified
in the current context;10 targets referenced by active processes and one checkout
without readable Git inventory were skipped. No Git trust/ACL/process changes.
Plans/CSV/skips under `C:\docView_migration\cleanup-reports`, outside targets.
Private inventory: TEMP `DocView-stale-inventory-9020704bd38241488fbfd607810e6f8b`.
Default preview: `cleanup-reports/20261009-140537-d2962056`;
optional preview: `cleanup-reports/20261009-141247-7ef514ee`.

The script starts in preview, requires explicit `-Apply`, supports `-WhatIf`, checks
absolute containment and every ancestor/tree for reparse/Git/user-source entries,
rechecks identity/bytes/counts/times before literal removal, skips live referenced
targets across visible sessions and never stops processes. Unknown foreign-session
shells do not create a global stand admission block; inaccessible relevant processes
and unknown current-session shells conservatively retain applicable targets.

PS5 isolated selftest passed14 checks: preview/WhatIf preserve candidates; actual
synthetic scratch/empty/bin/obj removal; Unicode+space tracked path, protected
source, recent descendant, nonempty random data, corpus, root/nested junction
outside targets and Git metadata retained; live-referenced folder retained;
finite own helper exited normally. Fixture:
TEMP `DocViewCleanup-selftest-c77920eacc0d46f68084c94cf6d9d663`.
No real cleanup executed. Original user DocumentEditingHostService.cs hash remains
`3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA`.

First issues retained: initial unknown foreign-session shell incorrectly skipped
all candidates (fixed to per-target matching/current-session fallback); sidecar
array concatenation split suffix strings (parentheses corrected before deletion);
PS5 Git NativeCommandError aborted optional inventory on ownership refusal (now
caught and skips that repo). Reports remain written in WhatIf mode while deletion
stays disabled. Final optional preview passed after that Git-handling correction.

```powershell
& 'C:\docView_migration\Remove-DocViewStaleFiles.ps1'
& 'C:\docView_migration\Remove-DocViewStaleFiles.ps1' -Apply

# Optional: inspect older bin/obj as well; default does not clear them.
& 'C:\docView_migration\Remove-DocViewStaleFiles.ps1' -IncludeBuildOutputs
& 'C:\docView_migration\Remove-DocViewStaleFiles.ps1' -IncludeBuildOutputs -Apply
```

No publication, source changes, corpus removal, DB operations or global guard.
