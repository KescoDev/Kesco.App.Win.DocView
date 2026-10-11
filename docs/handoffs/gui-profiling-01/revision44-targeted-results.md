# Agent B — revision44 targeted published-main checks

Status: **PHYSICAL_PILOTS_PASS_OUTPUT_REVISION_GATE_OPEN**. Overall task and merge acceptance remain false.

A handoff `1010c7edfff03aa33f11e4423377e97d447d2466` arrived after the preparation report. Both new immutable package archive and inventory hashes were independently checked; the runner also verified every inventory/backend file before execution. Exact product is `6f7dde074093c17384d3c4422380e16ebbcdfd9d`, tree `48af091cc9cf57c71ad2f95dbf16f971729214ef`. No moving A source was imported.

| Backend | New archive SHA256 |
|---|---|
| Managed | 45A44CB274F27DF867936720B770AB2906796D5A4685C8468BD07CE3366F2F98 |
| Native | A850386A20637014C14DF10799C5164A63AE731A6C37C457EDFDDC2D1DBD3EF7 |

Runner actually executed: source `dedb92bbcf2b911d6ff29a84b128e2500b30289d`, bundle SHA256 `B2181ECA9A6ED213908C2A20221A452DAF346E4B2BEFAAB334A47B7C6AC8A9D5`; assembly SHA256 `78FE3A3BF894B1CE3341BE49AFC2EB76F31F8F059BED8745AFE043826EF288BB`. Later candidate changes were explicitly reverted; current runner source files match this tested source. Historical failed revision43 observations retain their original pins.

## Physical acceptance of the focused correction

Four independently supervised published-main pilots passed all declared required actions. Each contains ordinary physical release, Escape assertion before compensation, selection/anchor/geometry checks, following ordinary physical drag and owned restoration/exit. This is a one-observation functional pilot for each surface/backend, not a three-observation performance mean or Full acceptance.

| Backend | Surface | Scenario ms | Correlated own GUI events | Verified cleanup receipts |
|---|---|---:|---:|---:|
| Managed | Preview | 19517.2238 | 8 | 3/3 |
| Managed | Editor | 16241.6799 | 21 | 7/7 |
| Native | Preview | 17583.7268 | 8 | 3/3 |
| Native | Editor | 23975.6507 | 20 | 7/7 |

All four results: CompletedRoute=true, Comparable=true, AllRequiredActionsPassed=true, OwnedPrimaryExited=true. Backend runtime identity was established; invalid backend events and malformed log lines were zero. New worker hashes: Managed `2392E82E558CBF1CBD8F631B9ADC630410C1D0A7D5396EE7521BE8D41BC6644B`; Native `921EF67BE7FD9914CEB14C057DADB8DDA2630BE8E6BF80B5D29AF52BCFC5D21E`. Original and read-only postmortem unverified cleanup counts were zero. No shared stand lock or foreign process termination was used.

## Output pilot and precise remaining runner gate

Managed OutputMenus pilot completed in 105784.7226ms, comparable, own primary exited; 19 actions PASS, two actions ERROR, no missing/unexpected actions. All eight Page/Thumbnail × Download/Print × Selected/All chooser/cancel cases passed. Both empty-selection disabled checks passed. Actual temporary PDF Selected/All export/reopen content checks passed, including one versus three output pages. Print submission was disabled. Five cleanup receipts verified; 39 own correlated GUI events, no invalid/malformed events.

The two failures are `output-guard-revision-Page` and `output-guard-revision-Thumbnail`: `InvalidOperationException:ContextMenuNotOpened`. Short reproducer: select page1 → open the owned menu → expand DownloadSelected → invoke actual visible toolbar FlipHorizontal through UIA → wait Undo enabled → original popup is now closed → asking for its disabled leaf fails. Mutation is undone and selection restored; cleanup remains successful. Reopening would recapture the new revision and would not test the old scope. This is a **runner observation gap**, not a demonstrated product stale-command defect.

A candidate retained visible UIA leaf providers and later inspected IsEnabled without reopening or invoking hidden commands. Its controlled own-WPF regression timed out (`CapturedGuardDisabled:Editor.DownloadSelected`): previously hidden groups did not provide the required fresh disabled observation. Candidate commits `1f9c5d3c`, `2b7d3581` were reverted by `ad4afcb0`, `85a952ed`; no candidate product pilot was executed. Candidate bundle `5F4F5960A8599B2A1A76F463AADA06DEC6FE81694534C31498BB9B2DE4DA570A` is failed experiment evidence only, not the accepted executable.

Coordinator/A handoff requested: establish an observable real WPF stale-revision negative control without refocusing/closing the menu or recapturing a new snapshot, or explicitly review whether observed automatic closure satisfies the intended negative guard. B must not replace the prescribed disabled assertion with closure or direct hidden-command invocation on its own. Source review confirms `Current()` captures graph revision/active page/annotation/selection at menu.Opened; no runtime disabled-state claim is inferred from source alone.

Because this required targeted gate is open, Native output and new three-observation Core/Full series have not started. Running repeated long routes cannot resolve the observation gap. New worker hashes changed, so the previous 324+66 checks are not repinned to the new pair. Full/heavy/independently displayed PDF/Wang/atomic-output and external domain/equipment gates remain open.

## Evidence

Machine-local root: `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision44`.

- `new-pair-pins.json`, fresh no-SDK preparation smokes and normal parent build receipt.
- `NewPhysicalPreviewManaged`, `NewPhysicalEditorManaged`, `NewPhysicalPreviewNative`, `NewPhysicalEditorNative`: immutable unique invocation roots, input/cancel/post-cancel/restoration/result/identity/cleanup receipts.
- `NewOutputManaged`: immutable original 19-PASS/2-ERROR route and temporary content receipts.
- [Output report and original action CSV](../../audits/agent-b-gui-profiling-corrections-02-2026-10-11/revision44-output-managed/report.md). Its INCOMPLETE_OR_FAILED_RETAINED status is intentionally preserved.

The generic correction exporter requires three observations; its single physical-pilot report is therefore not a performance acceptance report. This document distinguishes the actual one-pilot required-action PASS from that three-observation gate. Source archives were hash-checked before/after every invocation. Product/protected user file, experiments, SQL/cache/schema policies and legacy remain untouched. Integration/main and queued console work were not changed.
