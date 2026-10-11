# Main preview detail — continued implementation checkpoint

Work resumed at the user's request. Product `2b9b523c07fe80e6702c5ac2d7aeff58872ae797`, tree `f7959988333d296374bffbf85c54a56a4a2a0fe2`. This is an implementation checkpoint, not final quality acceptance or a replacement of frozen correction packages.

Implemented source ROI in the ordinary `DocumentContentSurface`, using the same pure crop/D4 mapping as the editor. The existing overview and pointer geometry remain. Worker-provided `SourceGeometry` explicitly distinguishes oriented TIFF pixels and PDF points from the legacy stamp grid. Optional unknown/out-of-budget PDF geometry does not introduce a new overview refusal. Parent/Application validate bounded geometry and page/rotation/format correlation. Stamp composition preserves it and technical file evidence.

ROI goes through the existing catalog's fresh authority, metadata/rotation and archive-copy reads, with another check after rendering. Full-page cache eligibility explicitly excludes ROI. One capacity-one intent/consumer retains only the current detail; changed intent cancels pending work, clear/selection/lease cancellation/close prevents stale publication. Known source evidence must match the overview. Detail publication/failure releases lower-priority thumbnail work. Only pending thumbnails are cancelled; idle loaded thumbnails/cache are preserved and are not rebuilt for pan.

Own evidence root: `C:\docView_migration\artifacts\DocView-A-NativeTiff-73693fed55e44f1486692e6977c93a67`.

| Run | Result |
|---|---|
| QualityMainDetailTests1 | 29/29, including native pixels/PDF points mapping, authority-before/after ROI, cancellation-ignoring renderer after Clear, existing content/renderer/session tests |
| QualityMainDetailBuild2 | Managed WPF/GuiProof build passed |
| QualityMainDetailGuiMega1 | 16 actual WPF/worker checks on existing mega TIFF, main detail/pan/rotation/clear plus editor raw-reference checks |
| QualityMainDetailGuiPdfMega1 | 16 actual WPF/worker checks on existing mega PDF; PDF independent pixel oracle remains pending |
| QualityNativeMainFocused1 | 175/178; three unsupported Wang preview cases exposed a session error-type regression |
| QualityNativeSessionContractFix1 | 10/10 after preserving stable private decoder codes and the editor's refusal contract; includes active owned transport crash/restart |
| QualityManagedMainFocused2 | 178/179; TIFF archive-mark validation failed reproducibly |
| QualityManagedArchiveMarkInvestigate1 | 5/6; confirmed the TIFF mark failure, not a transient skip |
| QualityManagedArchiveMarkFix1 | 9/9 after fixing Managed ASCII description conversion; TIFF/PDF marks, unsupported Wang refusals, detail and owned crash lifecycle passed |
| QualityNativeMainFocusedFinal1 | 179/179, 0 skips on product 2b9b523c, after both refusal-contract and ASCII compatibility corrections |
| QualityManagedMainFocusedFinal3 | 180/180, 0 skips; includes idle consumer release of cleared overview pixel memory |
| QualityMainDetailGuiNativeMegaFinal1 / QualityMainDetailGuiNativePdfMegaFinal1 | 16 actual WPF checks each on product 2b9b523c; worker SHA256 EB88933255FCF0AFF47EFAC41C97516E5F77BAE2DE224E2F6F5BC3B6BF3727F9 |
| QualityDetailCloseManaged2 | 33/34; dirty-close retry exposed a retained failed Dispose task after explicit draft discard |
| QualityDetailCloseManaged3 / QualityDetailCloseNative1 | 34/34 each after retry fix; cancellation-ignoring in-flight detail is awaited, cannot publish late, dirty refusal preserves a usable detail slot |

Revision43 docs c3517b0524a8df165dcd1a188e06e31ca3f00cee merged into A's branch with explicit user authorization. User clarified that agent-branch merges are permitted; the integration branch remains coordinator-owned. Product lifecycle follow-up 30214356 drains detail before releasing the view, disposes detailSlot after successful release and resets a failed close task even after PrepareLeave released the registration. The existing protected host was not read or edited. Actual mode-specific contract was published separately as docs commit 5ee77289, while implementation continues.

The session failure was corrected in `ProcessPageRenderer`/`EditingWorkerTransport`: typed private decoder outcomes preserve the existing `DocumentContentException` mapping; public preview errors remain safe. The archive-mark failure came from `Tiff.Managed.Wrap`: libtiff.net's ASCII byte-array representation was formatted as `System.Byte[]`. Only `IMAGEDESCRIPTION` now uses libtiff.net's string conversion; numeric/palette/raw fields are unchanged. Existing mark verification remains strict; no archive overwrite or simulator fallback.

The active-worker crash test terminates the actual retained renderer process while its transport request is pending, observes exit, verifies a defined failure under the instance's existing CPU policy and successful next-request restart. It does not claim that the crash occurred inside native decode itself. Test source is a tiny own temporary fixture, not a new performance corpus.

The successful GUI runs preceded the final idle-thumbnail preservation/error-contract refinements. Their worker SHA256 was `949C4F998F6ECEDC741B41D7588C48C9C64A33A319B1F28FEB847E4F94F6CE37`. All GUI uses real source/worker/WPF and simulated metadata/authorization (`Sql=false`), with unchanged source hashes and confirmed owned-process exit/mutex release. Final exact-source Native/Managed checks and packages remain separate work.

Still open: final same-source backend matrix/GUI; independent main-preview and PDF pixel references; GUI crop/flip/annotation alignment, rapid document/page/zoom changes and active-close; physical DPI/input resize gates; aggregate process-memory/copy/launch-open observations; final immutable quality packages; domain visibility of registered heavy documents. Whole-GUI comparative repeats and independent PDF oracle are B's external acceptance work per revision43, not a reason to hold A's package handoff. No task-complete or production/domain acceptance claim.

Own branch is checked with `git fetch origin` between work phases. Coordinator changes are not merged from moving foreign refs. No new coordinator commits were present in A's remote branch at the last check.
