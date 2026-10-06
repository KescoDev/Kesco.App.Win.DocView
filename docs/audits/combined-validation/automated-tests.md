# MERGE-VAL-01 automated regression

Final compiled source: `cc34d2d06d0cb3d44d2f4a8a698b60baafcb0d61` on
codex/docview-rewrite. Binary identities: [environment](environment.md).
Original failures, investigation and correction limits: [findings](findings.md).

## Builds and commands

```powershell
dotnet clean 'Архив документов.sln' -c Release -m:1 -v:q
dotnet build 'Архив документов.sln' -c Release -m:1 -v:q
dotnet build tools/DocView.UiAutomation/DocView.UiAutomation.csproj -c Debug -m:1 -v:q
& tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory $privateEvidence -RunName combined-full-5
```

Final clean Release build: 37.85 seconds, zero errors/warnings; Debug driver:
2.14 seconds, zero errors/warnings. Focused whitespace format plus verification
and PowerShell parsing passed. No unrelated formatting, dependency or schema changes.

The finite runner enables `DOCVIEW_TEST_SQL=1` and `DOCVIEW_TEST_SAVE_STAND=1`
in its owned child, invokes Release `dotnet test --no-build --no-restore`, TRX,
`--blame-hang-timeout 300s --blame-hang-dump-type mini`, TreatNoTestsAsError=true
and TestSessionTimeout=1800000. Its separate outer limit is 1860 seconds. Full
runs have NO filter. Raw process/exits/command/timing receipts remain privately.
No stand reset/reseed occurs between full and risk-repeat runs.

## Actual coverage and discovery

Final discovery: **2042 definitions**, matching **2042 distinct TRX test IDs**;
**2068 actual cases**. Three deferred MemberData definitions in
DocumentReleasePersistenceTests expand to 26 additional executed cases; that
class executes 57. This is current discovery reconciliation, not addition of
historical A/B totals. Full-5 passed **2068/2068**, failed 0, skipped 0, exit 0,
536.56 seconds. It includes all 146 DocumentOutput cases (including both real
performance cases), 229 cases whose class name ends SqlStandTests, and the
opted-in real native save tests. Pure in-memory SchemaGuard parser tests execute
without running a schema/column check or importer against SQL.

| Run | Cases | Pass | Fail | Skip | Exit | Elapsed seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| combined-full-1, initial baseline | 2063 | 2062 | 1 | 0 | 1 | 395.27 |
| web-selection-isolated-1, unchanged | 16 | 16 | 0 | 0 | 0 | 2.71 |
| web-selection-corrected-1 | 16 | 16 | 0 | 0 | 0 | 19.05 |
| combined-full-2 | 2063 | 2062 | 1 | 0 | 1 | 313.09 |
| skia-isolated-1, unchanged | 7 | 7 | 0 | 0 | 0 | 2.72 |
| combined-full-3, before later GUI fixes | 2063 | 2063 | 0 | 0 | 0 | 312.76 |
| combined-risk-repeat-1 | 363 | 363 | 0 | 0 | 0 | 160.06 |
| combined-full-4, five new regression cases | 2068 | 2064 | 4 | 0 | 1 | 360.96 |
| combined-new-failures-isolated-1, unchanged binary | 10 | 8 | 2 | 0 | 1 | 166.67 |
| **combined-full-5, final clean build** | **2068** | **2068** | **0** | **0** | **0** | **536.56** |
| **combined-risk-repeat-2, same final build/stand** | **367** | **367** | **0** | **0** | **0** | **291.61** |

Risk-repeat filter supplements the full run: OR of DocumentOutput; WorkBatch,
WorkHistory, Substitution, Message, MessageRead, MessageSend SQL stand classes;
DocumentSave; DocumentRelease; DesktopWebSelectionTests; SkiaPreviewRendererTests.
Final repeat passed 367/367 in 291.61 seconds, failed/skipped 0, native exit 0. The genuine
production-default two-minute timeout and all benchmark sizes remain enabled.

## Final full-run performance evidence

DefaultInternalJobDeadlineReleasesFirstItemAndPublishesSecondWhileWholeBatchIsLive
passed in **120.037 seconds**: first item Failed/TimedOut, second Published, caller
live, owner Ready, counters clean. No shortened deadline or simulation substitute.
Streaming full case: 21.322 seconds; cancellation/collision case: 1.001 seconds.
Process-wide measurements are isolated from unrelated xUnit collections; all
original bounds remain. Source/reopened output SHA256 and exact length match.

| Local NTFS input | Publish ms | MiB/s | Verify ms | Allocated bytes | Managed live delta bytes |
| --- | ---: | ---: | ---: | ---: | ---: |
| 32 MiB | 86.708 | 369.056 | 63.844 | 126880 | 143048 |
| 512 MiB | 2550.506 | 200.744 | 3401.906 | 868392 | 892776 |
| 1 GiB | 5682.252 | 180.210 | 7950.554 | 1716544 | 1741488 |

65,536-byte streaming buffer; maximum active lease 1; peak reserved stage <= input
size. Cancellation at 1 MiB of a 512 MiB source cleans in 23.260 ms with zero final
files. Concurrent collision: two writers, 64 MiB, 95.348 ms, three final guard
reads. Completion counters: active leases, reserved staging bytes, admitted jobs,
staging files and uncertain commits all zero. These local NTFS measurements
include test instrumentation and cached I/O; they do not establish cold-disk,
UNC/cloud, production codec or UI performance. B14 remains isolated, without
production output wiring or end-to-end acceptance.

The repeat's real default timeout case took 00:02:00.0232591. The referenced parser DLL matched its clean tool hash before full-5, after full-5 and after the repeat; the earlier artifact corruption did not recur. Successful results do not establish the original corruption/Windows sharing-lock cause. Private final-repeat-performance.json retains per-size/cancellation/resource receipts.

## Identity after final GUI correction

The later 97ad3bd commit changes only one PowerShell GUI assertion. No C# source,
project, test assembly or compiled binary changed; all six final hashes remain
unchanged. The completed unfiltered 2068/2068 and repeat 367/367 runs therefore
validate the same binaries used for the final GUI batch and corrected repeat.
