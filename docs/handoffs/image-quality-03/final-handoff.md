# A-IMAGE-QUALITY-FOLLOWUP — scoped final handoff

Status **SCOPED_HANDOFF_WITH_GATES**, 11.10.2026. Available implementation, focused checks and immutable quality packages are delivered. This is not whole-GUI, domain, independent PDF or production acceptance. Agent branch only; integration remains coordinator-owned. The user permitted agent-branch merges, including the exact coordinator docs commit c3517b05; no B product source or integration ref was merged.

Final packaged product `9b7e14a5768efcaa57d393d8d9bfe3477ef27c29`, tree `13821a8df6d1859e6e9dade59f1bf531c4b91122`, clean at both publications. Historical paused d71ff00c/b56bb161 and frozen correction source8ddc8aa0 remain separate. Protected host and unrelated user/untracked files were preserved.

## Result

Main preview and editor display source-derived details while retaining the overview. ROI uses actual TIFF oriented pixels / PDF points, current crop/D4 and full-page logical placement. One coalesced detail intent has priority over pending thumbnails; existing idle thumbnails are retained. Fresh authority/revision/source evidence checks reject obsolete publication. ROI bypasses full-page cache even ON; default remains OFF, schema checks OFF.

CoverageGrayV1 streams admitted unsigned 1-bit/Gray8 MINISBLACK/MINISWHITE blocks, with exact area overlaps and nearest-byte rounding; no axis is upsampled and at least one is reduced. Native/Managed share that policy. Other color/sample/unsupported paths retain existing behavior. One existing serialized worker session is reused; each source document closes per request. No second pool/open-document cache or Native→Managed fallback.

Fixed during verification: private decoder refusal mapping, Managed TIFF ASCII description conversion, missing editor detail drain/disposal, dirty-close retry retaining a failed Dispose task, queued demo shutdown reporting disposed instead of cancelled, duplicate state publication returning before the current projection completed. Cleanup exceptions preserve the original request outcome and separately record full exception-chain evidence through the existing logger.

Detail close invalidates and awaits work before releasing the view, including a cancellation-ignoring delayed provider. Refused dirty close keeps the slot usable; successful release disposes it. Active transport crash/restart and actual heavy CPU cancellation/queued isolation are covered. CPU coverage cancellation is process termination, not cooperative row cancellation.

## Immutable packages

Both contain portable `DocView.exe`, one private shared .NET10.0.12 runtime, existing browser hosts/resources, selected imaging worker, inventories/SBOM/licenses. DeploymentProbe is excluded. Native identity: libtiff4.7.2, ABI1; Managed identity2.4.660.0. Worker identity is probed from the actual executable, not inferred from its name. Apphost hash alone does not uniquely identify backend; complete inventory/compiled backend manifest is authoritative.

| Backend | Directory | ZIP SHA256 | Package manifest SHA256 |
|---|---|---|---|
| Managed | `C:\docView_migration\publish\DocView-Quality03-Managed-20261011-134554` | `659355DB90EB88A2F5EC2DBE17A5C616794FE956F3CAD1E9D64E3AC2613ACF7F` | `6957DD84B59F7615E012556574F617C27DE14680444AC648607C7CB04C0B17D6` |
| Native | `C:\docView_migration\publish\DocView-Quality03-Native-20261011-134554` | `31D98EFA04EA6642D5A57D2DD5C73EA8E50AF9AA5855E6266022F026DD56345B` | `B60D014577D2B9896C29A960DF405D1AA840E2155118AD61666BBB131B1F7294` |

Adjacent `.zip`, `.zip.sha256`, `.tiff-manifest.json` and its checksum are retained. Old correction distributions were not overwritten. Quality contract: [actual modes, source/placement/output and protected publication receipt](quality-contract.md).

## Evidence

Owned root `C:\docView_migration\artifacts\DocView-A-NativeTiff-73693fed55e44f1486692e6977c93a67`; `quality-final-summary.json`, `quality-final-package-pair.json`, all per-run evidence and original failed attempts retained.

| Check | Result |
|---|---|
| QualityDetailCloseManaged3 / QualityDetailCloseNative1 | 34/34 each: delayed detail drain, no late frame, dirty refusal/retry |
| QualityShutdownProjectionRaceFixNative1 | 47/47, after shutdown/projection races were exposed |
| QualityFinalFocusedNativePinFix2 / QualityFinalFocusedManagedPinE4fd1 | 184/184 each, zero skips, at e4fd8bcc; final9b7 changes only WPF receipt and own proof, verified separately below |
| QualityFinalProtectedReceiptGuiManagedTiff1 / NativeTiff1 | 26 actual WPF checks each on existing192Mp×8 TIFF |
| QualityFinalProtectedReceiptGuiManagedPdf1 / NativePdf1 | 21 actual WPF checks each on existing877MB mega PDF |
| QualityIndependentOracleManaged1 / Native1 | 162/162 each, zero decoder errors, zero area mismatches at predeclared0.500001 tolerance, exact packaged workers |
| QualityFinalPublishManaged1 / Native1 | Same clean source/tree, package/backend inventories verified, normal exit/owned cleanup |

Focused filter: `TiffBackends|EditingNativeWorkerTests|PreviewDetailTests|DocumentViewerContentTests|DocumentEditorViewModelTests|EditorDetailGeometryTests|ProcessRendererTests`. This is not the complete solution suite. Covers TIFF sample/codec/refusal paths, PDF/Wang/output/mark compatibility, detail geometry/currentness, process lifecycle and projection completion. Original Native final attempt at4fc6de42 was181/183; its two real races were fixed, not relabelled PASS. Intermediate compiler errors in own proof/test additions remain in their original invocation logs.

GUI checks include source ROI/pan/rapid pan/rotation/clear, crop/flip/filter, preservation of other-page thumbnails, actual frozen bitmap, independent TIFF raw samples and main gray area before/after rotation, actual selected worker identity, protected receipt, queued cancellation preserving an active heavy worker, finite active cancellation/confirmed exit/recovery/source-exclusive read. Existing source hashes remain unchanged. GUI metadata/authorization is simulated (`Sql=false`); source/worker/WPF are real. Filter proof on mega pages is not proof of every actual Wang/annotation overlay.

GUI worker exe SHA256: Managed `75A7169EF3907079A5273662EA78514F7020B055430582E9A1C5B04BE4BABF87`; Native `EAC03CC0FB8934B9C86B0A0684353F622E8C09CB0D9DA96147A786B9A79BC4D5`. These are development GUI workers, not a substitute for the separate packaged inventories above.

Independent toolkit is B's existing frozen `99ffcc9b7c421fb67ea305345bc16d25b98d549d`, ZIP `ABEACD19DF152C119278B151CC7BC1A638BCD1348D56D95E6078A009B676C652`. Eighteen existing33×19 analytical TIFFs, three requested sizes, three process-cold observations each. No new stress corpus/archive rows; B tools and fixtures were read-only. This proves area quality, not whole-GUI timing, native codec CPU or a backend speedup. Its geometry oracle's physical-DPI policy is not universal PixelPercent semantics; use the mode-specific contract.

## Memory and attribution

Allocation limits: detail BGRA16MiB plus frozen WPF copy16MiB; existing overview and its frozen copy separately up to32MiB per view. Pending worker output/scratch, obsolete managed arrays pending GC and native workspaces are additional. Coverage: accumulators32MiB, column map2.4MiB, one source block32MiB, existing sample cache64MiB/128 blocks, worker job512MiB. No full-source BGRA/cache increase.

Observed concurrent peaks, 100ms polling of supervisor-retained PID/start/session/executable identities:

| Final GUI proof | Working set MiB | Private bytes MiB |
|---|---:|---:|
| Managed TIFF | 968.2 | 836.4 |
| Managed PDF | 745.5 | 584.4 |
| Native TIFF | 1002.2 | 870.7 |
| Native PDF | 790.4 | 599.2 |

Scope includes proof process, independent oracle, receipt hashing and observed workers/helpers; excludes supervisor/launcher. Polling misses short-lived/inter-sample peaks; departed identity reads are unavailable. `Complete=false`. This is neither a product-only peak nor a comparison of isolated codec memory. Preflight before publication: free RAM3388MiB, disk22.3GiB; all own heavyweight runs sequential. Earlier9-frame one-shot/session observations remain scoped in the historical checkpoint: equal frames,9 launches versus1, no statistical/full-GUI winner.

## Remaining gates

1. B's independent PDF pixel/text/vector/overlay oracle and exact-package whole-GUI comparative acceptance; aggregate pending/cancelled/stale and complete library/copy/open/CPU attribution remain UNKNOWN.
2. Physical DPI and actual resize/Escape/capture/selection/scroll restoration. New B report9aaf2c59 diagnoses failures in frozen8ddc8aa0 correction packages, including converted output and long compound UI operations. Those are unresolved scoped product/profiler findings, not automatically fixed or accepted by this quality handoff. No second physical-input workaround loop was run by A.
3. Real-domain SQL/SMB visibility of registered heavy documents and external equipment/mail endpoints. Existing-file GUI proofs are not SQL/domain acceptance; no grants/schema/views/archive rows were changed. Print typed-unconfigured/chooser-only evidence remains earlier scoped evidence; no submission, fax paused.
4. OS-level termination failure was not deliberately provoked. Unconfirmed-state test injects that outcome, proves refusal to replace the still-owned worker, then real confirmed teardown/source release. Original failure and cleanup-chain preservation is implemented; actual denied/timeout OS cleanup remains unverified.

All final owned supervisors exited normally, whole-tree exit/pipes confirmed, no forced supervisor cleanup, each unique Local mutex explicitly released. No foreign processes/windows/files were cleaned. Coordinator can review this source pin and give B the immutable quality pair; no integration merge or full acceptance is claimed.
