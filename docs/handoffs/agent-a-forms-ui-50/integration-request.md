# A50 → coordinator: exact source and remaining seams

Product pin **624a395681937b1eacaa38e40238b5ff1b45da30**, tree **d1531d17a6b03bd128bd4c8c7c5607328fcf2b9d**. Merge this exact A product commit, not a moving branch. Later report commits contain evidence only. Detailed results: [report](../../audits/agent-a-forms-ui-50-2026-10-12/report.md).

## Common cursor: concrete integration patch, not applied in A baseline

B request inspected at **65bd17202baab049b58a4ec9799bb747519ffe77**; additive implementation pin B **65385ff50db55a3226259fece7585e5b0619dc5d**. B-owned DatabaseWaitCursor/DatabaseActivity were neither edited nor imported. A baseline lacks AttachLogger/EnterPageLoadingAsync, so compiling these calls before integration would break the source. [common-cursor-after-b.patch](common-cursor-after-b.patch) is an exact A-owned composition patch for applying **after** the reviewed B cursor API is integrated. `git apply --check` succeeds against this A source; this is syntax/context verification, not a compiled combined-source test.

The patch attaches/detaches the borrowed common logger before sink disposal and owns a page scope through browser startup, main-document load, error/cancel and the awaited native cleanup. URL resolution remains covered by the existing actual DB scope and A's view-local IsLoading. SignalR starts independently after main-document load and never extends the page scope. A does not write Mouse.OverrideCursor or reset B's counts. Existing local WPF/native loading cursors remain; validate effective cursor over embedded browser HWND during simultaneous DB/page scopes after integration. This hover/parallel integration gate is OPEN; the patch alone does not close it.

No Found-grid composition request exists in the inspected B handoff. A did not change B-owned Found profiles/helpers or MainWindow.Display/ColumnLanguage.

## Remaining acceptance

- Real problematic domain form and its original package/logs: not available; original approximately ten-second EOF cause remains unknown. Actual local MSHTML/SignalR fixture passes, which does not establish domain acceptance.
- Foreground: common ownership/teardown implementation is present. Current RDP probe cannot establish active child foreground; production routes and intentional Alt-Tab require an interactive input desktop. Do not declare focus PASS.
- Signature profile links use existing dbo.URLs key60 and legacy prefix+employee-ID; real domain profile/native signature writes and scanner DB configuration remain unverified. Preferences remain in existing signer chooser.
- Safe local Save stays an explicit unsupported command pending a source-identity-aware write contract under ADR0007; no simulated success or silent source overwrite.
- Per-monitor DPI/main-versus-separate viewer matrix, inaccessible-folder recovery and native page-close notification require additional acceptance; scoped fixtures are documented individually.
- L49-07 TIFF/Wang/stamp and B51 thumbnails belong to B; no A acceptance claim.

No package deployment, integration push, SQL/schema/registry mutation or protected host modification performed. Own invocations release their unique Local mutex and join owned processes; evidence includes cleanup receipts. After own branch push A stops for coordinator review.
