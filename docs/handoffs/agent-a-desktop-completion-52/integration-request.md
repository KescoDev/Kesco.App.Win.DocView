# A52 exact handoff / SQL120 seams

A52 is in progress in codex/agent-a-forms-ui-2026-10-12. Frozen B dependencies were imported unchanged from **65bd17202baab049b58a4ec9799bb747519ffe77** in separate dependency commit **abc97af3**. Their owner remains B; no other B implementation is imported.

Common cursor wiring is now applied, not merely proposed: AttachLogger in production startup, detach before the startup-owned sink/factory, page scope in ElectronicFormDisplay. NativeBrowserWaitProjection reads the sole shared writer's state and coalesces a scalar DesktopCursor command into the existing owned IPC queue; it never writes Mouse.OverrideCursor. MSHTML leaf cursor hooks are limited to this process/STA under its own browser subtree and released on disposal. CEF native DisplayHandler projects the same flag; its runtime acceptance remains separate. Private protocol version2 is retained, but all strict DTO components must be rebuilt together; old v2 assemblies with the former command shape must not be mixed. MainWindow borrows a non-owning diagnostic lifetime; its close cannot stop the common sink before final observer/cursor records. Final evidence will be in the A52 report.

## SQL120 — exact A-owned budgets for B phase-budget handoff

Coordinator SQL120 docs **41f1841a35bb1c0af72dcf42899c74035a24899d** inspected. Default executor and budget-policy implementation belong to B. No SQL/Dapper/config source imported or changed by A. Please supply the agreed phase-aware hunk/API for these owned routes; an arbitrary outer120s would still cut connection/queue time from the command budget:

- `src/DocView.Application/ElectronicForms/ElectronicFormNavigationService.cs`: ResolveAsync starts `CancelAfter(10s)` before ReadFormAsync and optional dbo.URLs read, both using deadline.Token. This can truncate real SQL120, including sequential reads. Caller cancellation and late-context checks must remain. The unrelated browser main-document40s budget starts later in WPF and must remain unchanged.
- `src/DocView.Application/ElectronicForms/EmployeeProfileNavigation.cs`: ResolveAsync starts `CancelAfter(30s)` before existing key60 URL read. Preserve key60, URI prefix+ID and cancellation, use the agreed SQL connection/command phase budget.
- `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Features.cs`: AdmitFeatureAsync/featureAdmission starts1min before a DB-backed prepare delegate. Need classification per feature before changing a lifetime which may also own filesystem/native work.
- `src/DocView.Presentation.Wpf/MainWindow/MainWindow.ElectronicForms.cs`:90s action scope; `ElectronicFormWorkflowWindow.cs`:70s navigation and `NativeElectronicFormPrintDesktop.cs`:30s preparation. Inspect SQL-bearing preparation separately from actual HTTP/native print startup; no blanket timeout replacement.
- `src/DocView.Presentation.Wpf/MainWindow/MainWindow.LegacyCallbacks.cs`:30s cooperative scopes around callback operations; classify actual SQL reads vs network listener/legacy reply lifetime.

Known SQL120 outer-budget seams are **INTEGRATION_PENDING**, not PASS. There is no permission to duplicate B's policy in these files. Local folder40s deadline is filesystem-only; readonly zoom and native load/IPC deadlines are unrelated and retained.

## B51 decision

DIV-183 records the already approved base-only thumbnail decision from B's `docs/handoffs/agent-b-found-tiff-50/b51-contract-request.md` at the pinned B commit. No thumbnail/TIFF/Found implementation changed by A. The newly assigned B retry loop remains B scope.

No additional frozen cursor implementation edits requested. If actual native leaf hover reveals a shared wait defect, provide exact evidence before changing B API. Real domain form/original dispatcher cause/manual foreground acceptance remain independently reported gates.
