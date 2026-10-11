# B corrections-02 — final scoped validation handoff

Status: DELIVERED_WITH_FAILED_ACCEPTANCE_GATES. This closes the available diagnostic handoff, not full GUI/product acceptance or revision42. Product/shared source remains read-only. No merge was performed.

## Executed evidence

Three Managed and three Native attempts used immutable product 8ddc8aa09a3b87a355f65acb995b1d7df30431ee, tree 4d8e3d180ad6918e867795586703248431570fb4, the same runner af307e0a, existing 11-document corpus and route SHA256 7C414BBAA061D89264BDA66E7A31944A428069630543CF3D12FC17E30DC8E1A3. Runner executable SHA256 968936430B475FE9C42763330C7CAE2C1889F1D24C9FFD7B7CE72D0B0592C639; assembly 1CFE1D66EFBEDDC97FD611C0834F45C031991E9BECA6C255668DD6064BED9200. Order: Managed then Native, sequential own primaries, OS cache unchanged, full-page cache OFF, DOCVIEW_CODEC_INTERVALS=1, virtual printer chooser only, physical submission disabled. External WM_NULL sampling is not paint/FPS latency.

| Backend | Attempt 1 ms | Attempt 2 ms | Attempt 3 ms | Completed comparable routes | All required passed |
| --- | ---: | ---: | ---: | --- | --- |
| Managed | 708004.0969 | 739309.1877 | 200001.4964 | 2 / 3 | 0 / 3 |
| Native | 668534.0032 | 680095.1536 | 684298.3212 | 3 / 3 | 0 / 3 |

Managed attempt3 stops after 97 observed steps on preview geometry restoration, document121. Native and the first two Managed routes reach primary-close with 278 observed steps each. CompletedRoute does not imply PASS. Neither package receives whole-route acceptance or an accepted whole-backend speedup. Native observed scenario mean is 677642.4926666667 ms, including cleanup; the separate GUI-route interval mean is 677540.8334 ms. Both are failed-route observations, not successful performance acceptance or supervisor wall time. Managed's incomplete third attempt must not be compared as a shorter whole route.

Generated [Managed report](managed-current/report.md), [Native report](native-current/report.md), their JSON, steps/averages and sorted-actions CSV derive from immutable receipts. Successful means require three successful comparable observations; missing/incomparable results remain blank. Every individual observation and outcome is retained. Original older 6a8d6395 series and failed pilots remain separate and unchanged.

Actual GUI runtime identity is established for all six attempts: Managed 590/609/234 correlated own events; Native 603/603/595; no malformed or invalid backend events. Each matches the expected own job worker executable hash. This establishes backend identity, not exhaustive codec instrumentation. Eleven explicit source files are unchanged before/after each series; no new archive rows/corpus or archive overwrites.

Cleanup: Managed253 receipts, three originally unverified metadata observations, zero unverified after the separate postmortem; Native311 receipts, zero original/postmortem unverified. Every primary result confirms exit. Original outcomes are preserved. [Resource observations](resources.csv) include sampled own worker/main CPU, memory and handles with missing observations retained. Own worker observed counts 239/241/62 Managed versus 227/218/221 Native are samples, not exhaustive process-start counts. Peaks miss short-lived processes; sampled CPU excludes work before the first sample; job committed memory is not working set or codec CPU. Worker hashing and the 250ms observer have overhead.

Persistent evidence roots under C:\docView_migration\artifacts\AgentB-GuiProfile\Corrections02:

- StateSeriesManaged/DocView-GuiProfile-2fdd26d3fa5f4ce68cf968aba709130b.
- StateSeriesNative/DocView-GuiProfile-dfdb2be973084b64b914a407cbfb2464.
- VerifiedTargetPilot: subsequent runner06441b37, actual precise splitter hit validation and focused Escape; a distinct pilot, not a baseline.

## Profiler implementation and validation

Delivered explicit owned runner resolution/source hashes, manifest-based required/optional/negative outcomes, false-PASS/missing-step checks, finite deadlines, independent exact own cleanup, main keyboard/physical geometry restoration, bounded physical correction after release/layout settles, thumbnail selection/scroll snapshots and recovery, own HWND temporary elevation/restoration, physical Escape key down/up and splitter focus request, exact UIA splitter target admission before pressing, main geometry normalization, actual temporary PDF publication/drain/reopen/frame checks, runtime backend correlation and selected TIFF diagnostic exporter.

Acceptance, cleanup and real-HWND exception/stale-identity regressions pass. Current runner publishes under exact frozen A Directory.Build.props into bin/tiff/Managed in a detached validation checkout without product/shared build changes, and its acceptance source smoke passes. Self-contained runtime smoke passes with dotnet removed from PATH and an unavailable external DOTNET_ROOT. Protected DocumentEditingHostService.cs blob remains abf9a00dd0f61be53ee2f8530d805368d6b83e76; user experiments/ preserved.

Latest bundle is automation only, requires no domain SDK, contains no DocView/documents/credentials:
`C:\docView_migration\artifacts\AgentB-GuiProfile\Corrections02\DocView-GuiProfile-Automation-7866dd6102de4694b29b37310753b694.zip`, SHA256 C61B9A3F862B0A4CB547502CAEAA1FD86E8BF8C960D4B132107CDB6929AC41FC.

The latest source fixes are not retroactively applied to af307e0a series. VerifiedTargetPilot reaches the end, Comparable=true, 89716.5923ms, all eleven own cleanup receipts verified, runtime identity76 own events established. Only preview/editor Escape assertions fail; physical release/restoration, main splitter/frame gestures, search/settings, mutations/undo-redo, PDF temporary export/reopen and virtual print chooser/cancel pass. This is one three-page PDF pilot, not proof of the full physical matrix. Initial UIA hit matches the actual owned splitter; successful SendInput and a focus request do not independently prove WPF handler delivery. Escape timeouts are reproducible candidates for coordinator investigation, not an established library defect.

Correction to earlier narrative: the rejected foreign hit was WindowsTerminal in this session, but its measured topmost flag was false. Foreground/overlap root cause remains unresolved; own elevation is defensive. Foreign windows/processes were not changed. The earlier failed physical-main pilot left geometry434 versus initial361; subsequent restoration evidence restores each new invocation's captured geometry, not that earlier lost snapshot. This historical failure is retained, not represented as successful cleanup of layout preferences.

## Findings and requested coordinator corrections

1. Escape does not restore preview/editor lane geometry within the declared5s predicate on existing PDF125 even with precise splitter admission, actual key injection and focus request. Reproducer: VerifiedTargetPilot mouse-cancel receipts; final bounded cleanup restores width124. Please inspect WPF input/capture/resize lifecycle and instrument actual focus, capture and Escape handler delivery before assigning the cause.
2. Preview selection/scroll sometimes changes during resize; original selection is explicitly restored but the assertion remains ERROR. Managed third attempt on TIFF121 additionally fails geometry restoration and stops. Inspect input coordinates, clamps, capture and reflow/selection interactions; distinguish automation recovery from product preservation.
3. Existing TIFF119/37314/37315/122 conversion can drain without publishing PDF; other TIFF conversions can differ in geometry/orientation/exact bounded raster hashes. Private output status and traces are retained. Investigate typed refusal/export policy; do not approve pixel tolerance after observing failures. Successful PDF reopen does not prove text/vector preservation or atomic failure semantics.
4. Native successful three-observation means highlight temporary PDF1000 export/reopen18.173s, mega PDF13.802s, TIFF119 thumbnail reflow/scroll/restore10.610s, PDF1000 editor open9.497s, PDF1000 reflow8.328s. These compound routes merit implementation review for UI-thread blocking, repeated initialization, redundant SQL/SMB/IPC requests, dispatcher queues and cancellation. Four rotations are four turns, not one. Compare precise stages before attributing work to PDFium/libtiff or exclusive WPF.
5. Preserve lightweight drag feedback while held; defer/coalesce expensive resize work until release and cancel stale generations. Please assign the previously proposed resize lifecycle work after analyzing these reproductions. Counts of resize-attributable expensive requests and actual publication remain UNKNOWN where the frozen package lacks generation telemetry.

Whole-library share remains UNKNOWN: selected TIFF intervals/callback occupancy are not exhaustive image-library coverage or pure CPU, and cross-process clock subtraction is unverified. Do not invent percentages from inclusive worker time.

## Remaining acceptance gates

Frozen correction acceptance remains FAILED: the failures above, incomplete Managed third route, full precise-target/focused-Escape three-run matrix, lost capture/close, native DPI variants, annotations/crop/stamps on authorized cases, independent PDF vector/text/atomic-export validation and archive/Wang/color/planar compatibility require additional evidence or remediation. These are coverage gaps, not PASS and not all external dependencies.

Revision42 toolkit/oracle and frozen162-request baseline are delivered separately. A b56bb161 checkpoint is explicitly nonfinal: normal preview detail, independent PDF region reference and immutable final Managed/Native quality packages are still pending. Actual displayed viewport/publication contract and latest-source quality/stale-content/worker-crash matrix remain dependent gates. Real-domain SQL/SMB latency, EWS and equipment remain USER_DEFERRED. Overall revision41/revision42 is not DONE; coordinator can assign the next corrections from this handoff.

Domain command from the unpacked automation bundle:

```powershell
$env:DOCVIEW_CODEC_INTERVALS = '1'
$env:DOCVIEW_NATIVE_PRINT_ENABLED = '0'
$env:DOCVIEW_NATIVE_PRINTER = 'Microsoft Print to PDF'
.\Invoke-DocViewGuiProfile.ps1 -PackageDirectory 'C:\PinnedDocView' -RouteConfiguration 'C:\PrivateProfile\domain-route.json' -EvidenceDirectory 'C:\PrivateProfile\Evidence' -RequestedBackend Managed -RunDeadlineSeconds 900
```

Use only authorized existing domain IDs/files and read-only source integrity manifest where supplied; domain connection/SMB configuration is inherited registry-first under that operator. Full physical/quality acceptance is not established by this command's existence.

## Status erratum — 2026-10-11, revision43

This historical report keeps its original pins and raw observations. Current status and superseding evidence: [canonical Agent B index](../../handoffs/gui-profiling-01/current-status.md). The prior package-wait and terminal-topmost hypotheses are superseded there; historical failed runs remain failed.
