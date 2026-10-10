## Superseding user direction 10.10.2026 19:21 MSK

After confirming B's GUI-plus-console startup, the user requested merge. Coordinator is combining the independently reported packages as the working base for completing console integration. R2-CONSOLE-ENTRY / R2-CONSOLE-PRODUCERS remain implementation work, not a claim of assembled console readiness. The original hold below records the earlier completed-package gate, now superseded for this intermediate merge only. Final executable verification remains required.

# R2 / console pre-merge gate — CHANGES_REQUIRED

User direction 10.10.2026 18:59 MSK: review both handoffs and merge only if good.
Reviewed immutable heads:
- A: c68077a705c84c8488f0d0fc767ad933b12b1333 (product 2db528fc2567569ba001357480039e985e9ee52e).
- B: 9edfde933cc38ab9b625c869c9f449426f12ee5e (reported product 4221b5a3dfb5b36772ec648673feecf5ff246725).
- Integration before review: 3e88e73b61c2d0f860404cd7fe02c90f6fb3d5aa.

**No product merge performed.** Conditional authorization remains unfulfilled because assigned assembled functionality is not implemented. This is a source/report pre-merge gate, not a completed full code audit or runtime acceptance.

## Confirmed blockers

### R2-CONSOLE-ENTRY — P1, A integration / B contract
Both reports explicitly state INTEGRATION_PENDING. Inspection confirms:
- A and B src/DocView.Presentation.Wpf/Program.cs dispatch native workers then call StartupCommandLine.Parse directly; neither calls ManagementConsoleLaunch.Parse, creates ManagementDiagnosticHost or dispatches ManagementConsoleEntryPoint.
- A src/DocView.Infrastructure/Configuration/StartupCommandLine.cs recognises debug-console and synthetic invocation but does not implement public --console/observer dispatch.
- B supplies src/DocView.Infrastructure/ManagementConsole/ManagementConsoleLaunch.cs and additive contracts, but no current product entrypoint uses them.

A file-tree merge of current heads would retain A Program without console composition. The existence of the component and independent TUI proof is not a functioning public DocView.exe --console.

### R2-CONSOLE-PRODUCERS — P1, A
A's single-instance report explicitly leaves diagnostic host lifetime, SQL execution start/end with original parameters, document/page/save measurements and assembled console proof pending the B typed contract. Current A SqlDatabaseExecutor.cs has existing logger and SQL failure publisher, not IManagementDiagnostics/SqlCommandObservation production wiring. B contract/host exist separately. The combined feature cannot be accepted as complete merely by adding B component files.

### R2-CONSOLE-STARTUP-CONTRACT — RESOLVED_BY_USER_2026_10_10_1920_MSK
User explicitly confirmed at 19:20 MSK that B implemented the intended launch semantics: public --console starts ordinary DocView GUI plus a separate observing console. The previous coordinator offline-only interpretation is withdrawn. See docs/features/management-console-launch.md (CONSOLE-GUI-LAUNCH-01). This is no longer a blocker. Missing assembled entrypoint/producer wiring remains unchanged.

## Evidence retained, not overclaimed

A reports ordinary WPF build 0 warnings/errors; affected tests 54/54; actual-entry single-instance 11/11 and forwarding 3/3; additional controlled UI/save/copy/remainder checks. Source confirms stable SID/session/product route independent of deploymentRoot. Native-modal foreground remains NOT_RUN_FOCUS_PRECONDITION; different actual SID/session BLOCKED_ENV; these are not passes.

B reports 101 affected tests and actual component TUI/resize; 132 native UI interactions with three separately recorded A-owned editor-main popup failures. A later reports its own popup fixes, so B's earlier A-file observations require exact combined-source reconciliation, not automatic new-defect classification. H01/H02/H03 completion and component tests are agent-reported; coordinator did not rerun Windows, inspect private GUI artifacts or claim assembled PASS.

No real database/device/domain tests were performed by coordinator. Remaining ADR0007, external acceptance and fax pause are preserved. No work changed in main, protected user files, product sources or other agents' local checkouts.

## Required next work before completed-package merge
1. RESOLVED: use the user-confirmed B GUI-plus-console startup contract; preserve the existing console-output direction.
2. Make B's exact typed handoff available for a narrow coordinated integration by A; preserve one-file/one-owner and do not import moving branches.
3. Implement public entrypoint, resident host/shutdown/heartbeat and actual SQL/open/page/save producer wiring.
4. Check actual executable console and resident coexistence/exit, SQL execution visibility and operation measurements; retain exact source/binary pins. Distinguish modal/session/environment gates.
5. Re-review completed head(s), then perform the user-authorized merge if acceptance conditions hold.

Publication of this review does not start agents or change their code. Ownership38 remains; no new broad implementation assignment or automatic merge is implied.
