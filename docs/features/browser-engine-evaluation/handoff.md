# WEB-EVAL-01 — preserved checkpoint handoff (NOT REVIEWED)

2026-10-06. **WEB-EVAL-01 is paused, not accepted/completed by coordinator.** This is preservation of coherent already-local work under `docs/tasks/agent-b-combined-validation-hold.md`, received at `8da6d3a18045e0b3f805866e83f8a917b9a61bd9`. No production engine switch/B14 activation, renewed implementation or new GUI run follows this handoff.

Original task: `docs/tasks/agent-b-browser-engine-evaluation.md`; assignment `6151b50d305dda97fa9d57c314c2fe2943da3183`; starting source `416a31360218c9f3bbd8035f140e0b6a2e8d913a`.

**Exact code/tests/research checkpoint:** `0d9bd4b259e97d63157d6a9cf993dbd5c0b3847d` — “Preserve NOT REVIEWED WEB-EVAL-01 browser research checkpoint”. All 33 changes are new files in the two former exclusive browser roots. This documentation handoff and the explicit new readiness path are a subsequent preservation commit; obtain its exact SHA via `git log -1 --format=%H -- docs/audits/combined-validation/agent-b-retirement-readiness.md`. No self-hash is invented.

## Preserved contents

- Source-backed document/selector requirements, actual current/legacy/nested repository SHAs; no real production pages.
- Before-code implementation plan, engine/distribution/privacy/license matrix, measured payload/startup/process-memory metadata, honest candidate/rollback and validation.
- Isolated .NET10 WPF C# WebView2 harness, pinned SDK, lazy view ownership/cancellation/close, bounded neutral bridge and synthetic TCP form.
- Independent finite Windows job supervisor (32 processes/1 GiB), explicit probe/matrix, headless Checks, inventory/export/profile-cleanup scripts.
- Read-only source-linked CEF packaging baseline, three per-file checksum inventories and 13 sanitized result records; no native assets/package/profile/cookie/dump/trace/screenshot committed.
- Exact NuGet SDK LICENSE/NOTICE with scoped Git attributes preserving their upstream bytes/whitespace.

Exact first-commit file list: `git show --name-only --format= 0d9bd4b259e97d63157d6a9cf993dbd5c0b3847d`. Main documents: [requirements](requirements-and-baseline.md), [plan](implementation-plan.md), [options/privacy](options-and-privacy.md), [measurements](measurements.md), [validation](validation.md), [candidate](migration-candidate.md). Sources/reproduction instructions: `experiments/browser-engine-evaluation/README.md`.

## Executed before the hold

Five isolated Release projects built with zero warnings/errors; focused own-file format/verify passed. Headless **29 executed / 29 PASS / 0 FAIL / 0 SKIP**, exit 0. Final explicit matrix: **13 expected supervisor outcomes**, exit 0, all owned jobs empty after cleanup. Eight actual normal form runs completed; remaining cases separately prove injected absence handling, actual missing-directory init failure, initialization cancellation, pending-navigation owner close and forced pre-init harness hang deadline. All optional physical keyboard attempts **BLOCKED: OwnWindowNotForeground**; this was not included as PASS. Current DPI 96/DOM focus/resize only. Own profiles were subsequently deleted by checked cleanup; no Evaluation process remained.

Measured WebView2 FDD app **2,277,985 bytes / 2.172 MiB**, ZIP **643,536 bytes**; matching CEF packaging baseline **419,964,792 bytes / 400.510 MiB**, ZIP **183,502,547 bytes**. Installed Runtime and private .NET are separate costs. One-view first-static median ~739 ms cold/~714 ms warm, sampled summed process working/private memory recorded in measurements; these are local synthetic metrics, not CEF performance superiority or production save evidence.

## Recommendation and pending review

WebView2 is a strong application-payload/interactive synthetic candidate. **Strict full collection/transmission disable through application settings fails** the documented privacy gate. Keep CEF in production; separately installed/versioned CEF dependency is a future distribution candidate. Do not change the user's privacy condition or approve an engine switch from size alone.

Pending: coordinator review of this checkpoint/disposition; actual server form/auth/save compatibility; separate production HWND/IPC/job fault contract; physical keyboard/IME/mixed DPI; real absent-Runtime clean client; exact Runtime distribution terms; matched live CEF timing/memory. Source consolidation/combined tests cannot retrospectively validate this checkpoint.

Combined merge `2a4796342fcc26ad53d46a5ccd6809bc3ff0f320` includes the earlier accepted B14 source, **not these unpublished-at-merge browser files**. Incoming 113 coordinator consolidation paths came through own-branch fast-forward and are not this executor's changes. Linked Browser.Host/Contracts sources did not change between assignment and hold; probes still ran before the coordinator update. No independent A branch import/reset/rewrite push was performed.

Retirement status and exact preservation identity are in `docs/audits/combined-validation/agent-b-retirement-readiness.md`. Coordinator must reconcile this valuable checkpoint before old-branch retirement; await review/new task only.
