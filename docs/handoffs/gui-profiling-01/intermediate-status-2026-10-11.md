# B intermediate handoff — revision41/revision42

Status: IN_PROGRESS, not full GUI or production acceptance. User requested publication of the current intermediate result after resuming work. Fetch found no new coordinator commits in the assigned B branch; its remote tip before this push was 554d471d2dd7fbd4cbeaa9c2735a8a4d29719b67. Local product/shared source has not been imported from A.

## Delivered

- Profiler fixes through 967fe1346ce7dfa4b58b4820e03fda0e6591650a: unobstructed keyboard routes, bounded PDF publication/drain verification, thumbnail selection/scroll restoration checks, owned HWND identity and cleanup, actual Escape injection, temporary owned topmost scope with restoration, main position normalization and geometry receipt.
- Real own-HWND regression verifies restoration after an exception, stale process-start rejection and preservation of an existing topmost style. Runner b822f75e builds against pinned product 8ddc8aa09a3b87a355f65acb995b1d7df30431ee without product edits. Latest physical-input changes and main position normalization still need actual full-route validation.
- Self-contained latest automation ZIP: `C:\docView_migration\artifacts\AgentB-GuiProfile\Corrections02\DocView-GuiProfile-Automation-577f91c736c744c29a80f39bfdb2fb65.zip`, SHA256 `B27D78927E6D9D0D59E7C666E134C177B5F56C45B2A6541DAD049B2CCC812968`. Source 967fe134; includes neither DocView nor documents/credentials and requires no domain SDK.
- Final Managed pilot verified temporary PDF publication, reopen, bounded pixel hash/geometry parity and virtual print chooser/cancel, with physical submission disabled. Primary-close timed out; subsequent runner fixes are separate evidence, not retroactive pilot PASS.
- Correlated own-GUI backend identity exporter and selected TIFF stage diagnostics with normalized parent/request GUID joins. Whole-action library percentage and cross-process clock subtraction remain UNKNOWN.
- Independent quality toolkit, 162 frozen worker observations / 54 groups of three, exact area/geometry oracle and tiny fixtures; report and CSV are in `docs/audits/agent-b-image-quality-03-2026-10-11/`. This frozen bilinear baseline does not validate A's future revision42 quality implementation.

## Completed diagnostic series

Both packages are pinned to A product 8ddc8aa0 / tree 4d8e3d180ad6918e867795586703248431570fb4 from handoff 54ea74b7. Series used older runner 6a8d6395, before later physical-input corrections.

| Backend | Attempt durations, ms | Full comparable routes | Verified own cleanup receipts |
| --- | --- | --- | --- |
| Managed | 288386.3048; 99709.7164; 537726.6164 | 0 / 3 | 87 / 87 |
| Native | 297733.0185; 40103.57; 44060.4989 | 0 / 3 | 54 / 54 |

All six result receipts say Passed=false, Comparable=false, CompletedRoute=false and OwnedPrimaryExited=true. Failed resize/restoration attempts stop the route. These durations must not be averaged into an accepted backend comparison. Raw steps, failures, missing coverage and CSV remain immutable outside Git:

- Managed: `C:\docView_migration\artifacts\AgentB-GuiProfile\Corrections02\FinalSeriesManaged\DocView-GuiProfile-0bc53ad2c69e45e09d645144945771bd`.
- Native: `C:\docView_migration\artifacts\AgentB-GuiProfile\Corrections02\FinalSeriesNative\DocView-GuiProfile-163b4ebdc2b244269a76868d2f7806aa`.

## Diagnosis correction

The earlier revision41-pinned-update.md overstates the terminal's topmost status. The rejected hit-test target belongs to WindowsTerminal in the same session, but its subsequently measured WS_EX_TOPMOST flag was false. Overlap/foreground/DPI root cause is not yet established. Temporary elevation of only the owned HWND is a defensive mitigation, not proof of that diagnosis. No foreign process/window was changed.

## Remaining

1. Validate current physical input, Escape, geometry and thumbnail state restoration; obtain three complete comparable routes per pinned backend, with arithmetic means only for eligible observations.
2. Complete uncovered forms/actions and review slow or failing UI operations with reproducible evidence. Existing failures need separation into automation setup versus product defects before assigning blame.
3. Validate revision42 immutable quality/detail package when supplied, including actual displayed viewport/publication contract; worker raster alone does not establish WPF detail/stale-generation correctness. Complete outstanding compatibility, geometry, crash/resource and export checks.
4. Exhaustive image-library share remains unavailable with selected TIFF events alone; report UNKNOWN rather than inventing percentages. Real-domain SQL/SMB latency, EWS and equipment remain USER_DEFERRED.

Protected DocumentEditingHostService.cs blob remains abf9a00dd0f61be53ee2f8530d805368d6b83e76. Untracked experiments/ is preserved. Current handoff does not close revision41/revision42.

## Status erratum — 2026-10-11, revision43

This historical report keeps its original pins and raw observations. Current status and superseding evidence: [canonical Agent B index](current-status.md). The prior package-wait and terminal-topmost hypotheses are superseded there; historical failed runs remain failed.
